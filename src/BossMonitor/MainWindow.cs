using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using Microsoft.Win32;

namespace BossMonitor;
public class MainWindow : Window
{
    private const double DefaultWindowWidth=900,DefaultWindowHeight=700;
    private const string PmcTitle = "AI PMC";
    internal const bool WinterEnabledByDefault = true;
    private readonly bool winterEnabled = WinterEnabledByDefault;
    internal const bool HalloweenEnabledByDefault = false;
    private readonly bool halloweenEnabled = HalloweenEnabledByDefault;
    private const string ScourgeRole = "bossScourgeEventLab";
    private const string SupportPageUrl = "https://buymeacoffee.com/wjdtjdwls9p";
    private static readonly TimeSpan EndedRaidDisplayTime=TimeSpan.FromMinutes(10);
    private AppSettings settings=AppSettings.Load();
    private readonly LogReader reader=new();
    private readonly DispatcherTimer timer=new() {Interval=TimeSpan.FromSeconds(1)};
    private readonly TextBlock map=Theme.Label(I18n.T("게임 경로 설정 대기","等待设置游戏路径"),26),connection=Theme.Label("",13,Theme.Muted),raidLabel=Theme.Label("",13,Theme.Muted);
    private readonly TextBlock playerKillsCaption=new() {FontSize=13,Foreground=Theme.Muted,TextAlignment=TextAlignment.Right,Margin=new Thickness(0,0,0,2)};
    private readonly TextBlock playerKills=new() {FontSize=34,FontWeight=FontWeights.Bold,FontFamily=new FontFamily("Consolas"),Foreground=Theme.Amber,TextAlignment=TextAlignment.Right};
    private readonly Border killsBadge=new() {Visibility=Visibility.Collapsed,BorderBrush=Theme.Line,BorderThickness=new Thickness(1,0,0,0),Padding=new Thickness(18,0,0,0),Margin=new Thickness(16,0,0,0),VerticalAlignment=VerticalAlignment.Center};
    private readonly StackPanel bosses=new();
    private readonly StackPanel eventMobs=new();
    private readonly StackPanel eventSection=new() {Margin=new Thickness(0,14,0,0),Visibility=Visibility.Collapsed};
    private readonly StackPanel pmcs=new();
    private readonly StackPanel waiting=new();
    private readonly Border loggingGuide = CreateLoggingGuide();
    private readonly Grid raidColumns=new();
    private readonly ScrollViewer monitorScroll=new() {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
    private readonly Border updateBanner=new() {Visibility=Visibility.Collapsed,Background=Theme.Soft,BorderBrush=Theme.Green,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),Padding=new Thickness(12,8,8,8),Margin=new Thickness(0,6,0,0)};
    private readonly Forms.NotifyIcon tray;
    private readonly DockPanel monitor;
    private readonly ContentControl page = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private SettingsView? settingsView;
    private WindowState restoreWindowState = WindowState.Normal;
    private bool subpage;
    private bool busy,closed,configuring,exitRequested;
    private string rendering="",retryRoot="";
    private CardChangeTracker? cardChanges;
    private readonly HashSet<string> notifiedBosses=new(StringComparer.OrdinalIgnoreCase);
    private DateTime hiddenAt=DateTime.MaxValue;
    private DateTime lastConfig=DateTime.MinValue;
    private DateTime nextUpdateCheckUtc=DateTime.MinValue;
    private bool checkingForUpdates,updateNotified;
    public MainWindow()
    {
        // The installer configures the machine path. Adopt it in the actual desktop user's profile.
        try
        {
            string installed=Maintenance.State().GameRoot;
            if(installed!="" && !installed.Equals(settings.GamePath,StringComparison.OrdinalIgnoreCase))
            {
                settings.GamePath=Paths.ValidateGame(installed);settings.Save();
            }
        }
        catch { }
        Theme.ApplyMode(settings.Theme);
        Title="Tarkov Boss Monitor";Width=DefaultWindowWidth;Height=DefaultWindowHeight;MinWidth=620;MinHeight=450;Topmost=settings.AlwaysOnTop;Theme.WindowIcon(this);
        monitor = CreateMonitor();
        Content = CreateShell(monitor);
        var menu=new Forms.ContextMenuStrip();menu.Items.Add(I18n.T("창 열기","打开窗口"),null,(s,e)=>Dispatcher.BeginInvoke(ShowMain));menu.Items.Add(I18n.T("설정","设置"),null,(s,e)=>Dispatcher.BeginInvoke(()=>{ShowMain();OpenSettings();}));menu.Items.Add(I18n.T("종료","退出"),null,(s,e)=>Dispatcher.Invoke(ExitApplication));
        using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/Assets/boss-monitor.ico")).Stream;
        tray=new Forms.NotifyIcon {Icon=new System.Drawing.Icon(stream),Text="Tarkov Boss Monitor",Visible=true,ContextMenuStrip=menu};tray.DoubleClick+=(s,e)=>Dispatcher.Invoke(ShowMain);
        tray.BalloonTipClicked+=(s,e)=>Dispatcher.Invoke(ShowMain);
        StateChanged += (s, e) =>
        {
            if (WindowState != WindowState.Minimized)
                restoreWindowState = WindowState;
        };
        timer.Tick+=async(s,e)=>await Tick();
        Loaded+=async(s,e)=>
        {
            timer.Start();await Tick();FitWindowToContent();
        };
        if(string.IsNullOrWhiteSpace(settings.GamePath))OpenSettings(true);
        else Render(DisplayRaid(reader.Current), Paths.LoggingReady(settings.GamePath));
        Closing+=(s,e)=>
        {
            if(exitRequested)return;
            if(settings.CloseToTray){e.Cancel=true;HideToTray();}
            else if(settingsView?.IsApplying==true || configuring)
            {e.Cancel=true;MessageBox.Show(this,I18n.T("로그 설정 작업이 완료된 후 종료해 주세요.","请等待日志设置操作完成后再退出。"),"Tarkov Boss Monitor");}
        };
        Application.Current.SessionEnding+=(s,e)=>{exitRequested=true;};
        SystemEvents.UserPreferenceChanged += SystemThemeChanged;
        Closed+=(s,e)=>{closed=true;SystemEvents.UserPreferenceChanged-=SystemThemeChanged;timer.Stop();tray.Visible=false;tray.Dispose();};
    }

    private DockPanel CreateShell(UIElement initialPage)
    {
        var picker = new ComboBox
        {
            SelectedValuePath = "Tag", MinWidth = 105, MinHeight = 32, Margin = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        picker.Items.Add(new ComboBoxItem { Tag = "dark", Content = I18n.T("다크", "深色") });
        picker.Items.Add(new ComboBoxItem { Tag = "light", Content = I18n.T("라이트", "浅色") });
        picker.Items.Add(new ComboBoxItem { Tag = "system", Content = I18n.T("시스템", "跟随系统") });
        picker.SelectedValue = Theme.NormalizeMode(settings.Theme);
        var themeLabel = new Label
        {
            Content = I18n.T("테마", "主题"), Foreground = Theme.Muted, Target = picker,
            Padding = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetLabeledBy(picker, themeLabel);
        picker.SelectionChanged += (sender, args) =>
        {
            if (picker.SelectedValue is not string mode || mode == Theme.NormalizeMode(settings.Theme))
                return;

            if (!SaveTheme(mode))
                picker.SelectedValue = Theme.NormalizeMode(settings.Theme);
        };

        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(themeLabel);
        controls.Children.Add(picker);
        var branding = new TextBlock
        {
            FontFamily = new FontFamily("Consolas"), FontSize = 17, FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        };
        branding.Inlines.Add(new System.Windows.Documents.Run("TARKOV ") { Foreground = Theme.Amber });
        branding.Inlines.Add(new System.Windows.Documents.Run("BOSS MONITOR") { Foreground = Theme.Text });
        var version = CompactLabel($"v{UpdateChecker.CurrentVersion.ToString(3)}", 12, Theme.Muted);
        version.VerticalAlignment = VerticalAlignment.Center;
        var bar = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(controls, Dock.Right);
        DockPanel.SetDock(branding, Dock.Left);
        bar.Children.Add(controls);
        bar.Children.Add(branding);
        bar.Children.Add(version);
        var chrome = new Border
        {
            Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(20, 10, 20, 10), Child = bar
        };
        var shell = new DockPanel();
        DockPanel.SetDock(chrome, Dock.Top);
        shell.Children.Add(chrome);
        page.Content = initialPage;
        shell.Children.Add(page);
        return shell;
    }

    private bool SaveTheme(string mode)
    {
        string previous = settings.Theme;
        settings.Theme = mode;
        try
        {
            settings.Save();
        }
        catch (Exception ex)
        {
            settings.Theme = previous;
            MessageBox.Show(this, ex.Message, I18n.T("테마 설정을 저장하지 못했습니다.", "无法保存主题设置。"));
            return false;
        }

        if (settingsView != null)
            settingsView.Settings.Theme = mode;
        ApplyTheme();
        return true;
    }

    private void SystemThemeChanged(object sender, UserPreferenceChangedEventArgs args)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!closed && Theme.NormalizeMode(settings.Theme) == "system")
                ApplyTheme();
        });
    }

    private void ApplyTheme()
    {
        if (Theme.ApplyMode(settings.Theme))
            Theme.UpdateTitleBar(this);
    }

    private DockPanel CreateMonitor()
    {
        var root = new DockPanel { Margin = new Thickness(20, 14, 20, 14) };
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        raidLabel.Visibility = Visibility.Collapsed;
        connection.Visibility = Visibility.Collapsed;
        header.Children.Add(new Border
        {
            Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3), Padding = new Thickness(14, 8, 14, 8), Child = CreateRaidHeader()
        });
        header.Children.Add(connection);
        header.Children.Add(updateBanner);
        var footer = CreateMonitorFooter();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        BuildRaidColumns();
        var body = new Grid { Margin = new Thickness(0, 12, 0, 6) };
        body.Children.Add(raidColumns);
        body.Children.Add(waiting);
        body.Children.Add(loggingGuide);
        monitorScroll.Content = body;
        root.Children.Add(monitorScroll);
        return root;
    }

    internal static Border CreateLoggingGuide()
    {
        var title = CompactLabel(I18n.T("AI 상세 로그를 켜 주세요", "请启用 AI 详细日志"), 27, Theme.Amber);
        System.Windows.Automation.AutomationProperties.SetHeadingLevel(title, System.Windows.Automation.AutomationHeadingLevel.Level1);
        var content = new StackPanel();
        content.Children.Add(title);
        content.Children.Add(Theme.Label(I18n.T("보스와 AI의 상태를 표시하려면 상세 로그가 필요합니다.",
            "显示首领和 AI 的状态需要详细日志。"), 16));
        var steps = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        string[] instructions =
        [
            I18n.T("타르코프를 완전히 종료하세요.", "请完全退出塔科夫。"),
            I18n.T("모니터의 설정 → 로그 설정 자동 적용을 누르세요.", "在监视器中选择「设置」→「自动应用日志设置」。"),
            I18n.T("적용이 완료되면 타르코프를 다시 실행하세요.", "应用完成后，重新启动塔科夫。")
        ];
        for (int i = 0; i < instructions.Length; i++)
        {
            var step = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            var number = CompactLabel($"{i + 1}.", 17, Theme.Amber);
            number.Width = 30;
            step.Children.Add(number);
            step.Children.Add(CompactLabel(instructions[i], 17));
            steps.Children.Add(step);
        }
        content.Children.Add(steps);
        return new Border
        {
            Visibility = Visibility.Collapsed,
            Background = Theme.Card,
            BorderBrush = Theme.Amber,
            BorderThickness = new Thickness(4, 1, 1, 1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(22, 15, 20, 13),
            Child = content
        };
    }

    private DockPanel CreateMonitorFooter()
    {
        var footer = new DockPanel();
        var supportLabel = I18n.T("개발자에게 후원하기", "赞助开发者");
        var ink = Theme.Color("#563200");
        var cup = new System.Windows.Shapes.Path
        {
            // The heart above the cup stays readable in the small footer button.
            Data = Geometry.Parse("M 4,10 H 17 V 14 A 5,5 0 0 1 12,19 H 9 A 5,5 0 0 1 4,14 Z M 17,11 H 19 A 2.5,2.5 0 0 1 19,16 H 17 M 3,22 H 19 M 10.5,7 C 4,3 8,0 10.5,3 C 13,0 17,3 10.5,7 Z"),
            Stroke = ink,
            StrokeThickness = 1.7,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Width = 21,
            Height = 21,
        };
        var caption = new TextBlock
        {
            Text = supportLabel,
            Foreground = ink,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var reveal = new Border { Child = caption, Width = 0, ClipToBounds = true };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(reveal);
        content.Children.Add(cup);
        var supportStyle = new Style(typeof(Button), Application.Current.TryFindResource(typeof(Button)) as Style);
        supportStyle.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Color("#F6C35E")));
        var supportHover = new Trigger { Property = IsMouseOverProperty, Value = true };
        supportHover.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Color("#EDAA3E")));
        supportStyle.Triggers.Add(supportHover);
        var support = new Button
        {
            Content = content,
            Style = supportStyle,
            Padding = new Thickness(9, 6, 9, 6),
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        System.Windows.Automation.AutomationProperties.SetName(support, supportLabel);
        void AnimateCaption(double width)
        {
            var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 160 : 0);
            reveal.BeginAnimation(WidthProperty, new DoubleAnimation(reveal.Width, width, duration));
        }
        support.MouseEnter += (s, e) =>
        {
            caption.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            AnimateCaption(caption.DesiredSize.Width);
        };
        support.MouseLeave += (s, e) => AnimateCaption(0);
        support.Click += (s, e) => OpenSupportPage();
        DockPanel.SetDock(support, Dock.Right);
        footer.Children.Add(support);

        var actions = new WrapPanel();
        actions.Children.Add(Theme.Action(I18n.T("설정", "设置"), (s, e) => OpenSettings()));
        actions.Children.Add(Theme.Action(I18n.T("트레이로", "最小化到托盘"), (s, e) => HideToTray()));
        footer.Children.Add(actions);
        return footer;
    }

    private void OpenSupportPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(SupportPageUrl) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, I18n.T("후원 페이지를 열 수 없습니다.", "无法打开赞助页面。"), "Tarkov Boss Monitor");
        }
    }

    private Grid CreateRaidHeader()
    {
        var header=new Grid();
        header.ColumnDefinitions.Add(new() {Width=new GridLength(1,GridUnitType.Star)});
        header.ColumnDefinitions.Add(new() {Width=GridLength.Auto});
        var details=new StackPanel();details.Children.Add(raidLabel);details.Children.Add(map);header.Children.Add(details);
        var kills=new StackPanel {MinWidth=64,HorizontalAlignment=HorizontalAlignment.Right};
        kills.Children.Add(playerKillsCaption);kills.Children.Add(playerKills);
        killsBadge.Child=kills;Grid.SetColumn(killsBadge,1);header.Children.Add(killsBadge);
        return header;
    }
    private void BuildRaidColumns()
    {
        raidColumns.ColumnDefinitions.Add(new() {Width=new GridLength(1,GridUnitType.Star)});
        raidColumns.ColumnDefinitions.Add(new() {Width=new GridLength(1,GridUnitType.Star)});
        var bossColumn=MonitorColumn(I18n.T("보스","首领"),bosses,new Thickness(0,0,8,0));
        eventSection.Children.Add(CompactLabel(I18n.T("이벤트","活动"),16,Theme.Text));
        eventSection.Children.Add(eventMobs);bossColumn.Children.Add(eventSection);
        var pmcColumn=MonitorColumn("AI",pmcs,new Thickness(8,0,0,0));Grid.SetColumn(pmcColumn,1);
        raidColumns.Children.Add(bossColumn);raidColumns.Children.Add(pmcColumn);
    }
    private static StackPanel MonitorColumn(string title,StackPanel panel,Thickness margin)
    {
        var column=new StackPanel {Margin=margin};
        column.Children.Add(CompactLabel(title,16,Theme.Text));
        column.Children.Add(panel);
        return column;
    }
    private static TextBlock CompactLabel(string text,double size=13,Brush? color=null)=>new()
    {
        Text=text,FontSize=size,FontWeight=size>=16?FontWeights.SemiBold:FontWeights.Normal,
        Foreground=color??Theme.Text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,5)
    };
    private const double InactiveCardOpacity=0.8;
    // An actual activation takes precedence over an earlier spawn decision.
    private static bool IsInactiveCard(string status,List<BossInstance> instances)=>instances.Count>0
        ? instances.All(i=>i.LifeStatus=="DeadConfirmed" && i.DiedAt!=null)
        : status!="Confirmed";
    private static Grid CardContent(UIElement content, string portrait, EventPalette? palette = null)
    {
        var image = new Image { Source = Portraits.ForRole(portrait), Width = 48, Height = 48, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var well = new Border
        {
            Child = image, Padding = new Thickness(3), Margin = new Thickness(10, 10, 0, 10),
            BorderBrush = palette?.PortraitBorder ?? Theme.Line, BorderThickness = new Thickness(1),
            Background = palette?.PortraitBackground ?? Theme.PortraitWell,
            VerticalAlignment = VerticalAlignment.Top
        };
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(well);
        Grid.SetColumn(content, 1);
        layout.Children.Add(content);
        return layout;
    }

    private static Border MonitorCard(UIElement content, string portrait, Brush accent, bool inactive = false, bool estimatedAlive = false)
    {
        var layout = CardContent(content, portrait);
        layout.Children.Add(new Border
        {
            Background = accent, Width = 3, Margin = new Thickness(-1, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false
        });
        return new Border
        {
            Background = estimatedAlive ? Theme.SurvivorCard : Theme.Card,
            BorderBrush = estimatedAlive ? Theme.SurvivorOutline : Theme.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 8), Child = layout,
            Opacity = inactive ? InactiveCardOpacity : 1
        };
    }
    private Border HighlightCard(Border card,string key)
    {
        var now=DateTimeOffset.UtcNow;
        var change=cardChanges?.Recent(key,now);
        if(change==null)return card;
        var age=now-change.At;
        double strength=1-Math.Clamp((age-CardChangeTracker.HoldDuration).TotalSeconds/(CardChangeTracker.Duration-CardChangeTracker.HoldDuration).TotalSeconds,0,1);
        var remaining=CardChangeTracker.Duration-age;
        var hold=age<CardChangeTracker.HoldDuration?CardChangeTracker.HoldDuration-age:TimeSpan.Zero;
        DoubleAnimationUsingKeyFrames Fade(double highlighted,double normal)
        {
            var animation=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.Stop};
            double current=normal+(highlighted-normal)*strength;
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(current,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if(hold>TimeSpan.Zero)animation.KeyFrames.Add(new LinearDoubleKeyFrame(highlighted,KeyTime.FromTimeSpan(hold)));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(normal,KeyTime.FromTimeSpan(remaining)));
            return animation;
        }
        Color color=(change.Kind switch
        {
            CardChangeTracker.ChangeKind.Activated=>Theme.Green,
            CardChangeTracker.ChangeKind.Planned=>Theme.Amber,
            CardChangeTracker.ChangeKind.Death=>Theme.Death,
            _=>Theme.Muted
        }).Color;
        // 카드의 기본 색과 배치를 유지하면서 변경된 카드만 잠시 강조한다.
        var wash=new Border
        {
            CornerRadius=new CornerRadius(2),IsHitTestVisible=false,
            Background=new LinearGradientBrush(Color.FromArgb(54,color.R,color.G,color.B),Color.FromArgb(15,color.R,color.G,color.B),0),
            BorderBrush=new SolidColorBrush(color),BorderThickness=new Thickness(1),Opacity=0
        };
        var content=card.Child;card.Child=null;
        var surface=new Grid();surface.Children.Add(wash);surface.Children.Add(content);card.Child=surface;
        wash.BeginAnimation(OpacityProperty,Fade(1,0));
        if(card.Opacity<1)
            card.BeginAnimation(OpacityProperty,Fade(1,card.Opacity));
        card.IsVisibleChanged += (_, _) =>
        {
            if (card.IsVisible)
                return;

            wash.BeginAnimation(OpacityProperty, null);
            card.BeginAnimation(OpacityProperty, null);
        };
        return card;
    }
    private static void AddStatusRow(StackPanel content, double size, FontWeight weight, params (string Text, Brush Color)[] statuses)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 5) };
        foreach (var (text, color) in statuses)
        {
            row.Children.Add(new TextBlock
            {
                Text = text, Foreground = color, FontSize = size, FontWeight = weight,
                TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(0, 0, 12, 0)
            });
        }
        content.Children.Add(row);
    }

    private static string SurvivalStatus(bool ended) => ended
        ? I18n.T("종료 시 사망 미확인", "结束时未确认死亡")
        : I18n.T("생존 추정", "推测存活");

    private static string StatusCount(string status, int count) => $"{status} {count}{I18n.T("명", "个")}";

    private static void AddLifeSummary(StackPanel content, int alive, int dead, bool ended, EventPalette? palette = null)
    {
        Brush muted = palette?.Muted ?? Theme.Muted;
        Brush living = palette?.Living ?? Theme.Green;
        Brush death = palette?.Death ?? Theme.Death;
        AddStatusRow(content, 15, FontWeights.SemiBold,
            (StatusCount(SurvivalStatus(ended), alive), alive > 0 ? living : muted),
            (StatusCount(I18n.T("사망 확인", "已确认死亡"), dead), dead > 0 ? death : muted));
    }

    private static void AddBossLifeSummary(StackPanel content, BossState state, bool ended)
    {
        var instances = state.LifeInstances;
        int dead = instances.Count(i => i.LifeStatus == "DeadConfirmed" && i.DiedAt != null);
        if (instances.Count == 0)
            AddStatusRow(content, 15, FontWeights.SemiBold, (I18n.T("생존 기록 없음", "无生存记录"), Theme.Green));
        else if (dead == instances.Count)
        {
            string status = I18n.T("사망 확인", "已确认死亡");
            AddStatusRow(content, 15, FontWeights.SemiBold,
                (dead > 1 ? StatusCount(status, dead) : status, Theme.Death),
                ($"{instances.Max(i => i.DiedAt):HH:mm:ss}", Theme.Muted));
        }
        else if (instances.Count == 1)
            AddStatusRow(content, 15, FontWeights.SemiBold, (SurvivalStatus(ended), Theme.Green));
        else
            AddLifeSummary(content, instances.Count - dead, dead, ended);
    }
    private void FitWindowToContent()
    {
        if(!IsLoaded||!IsVisible||subpage||WindowState!=WindowState.Normal)return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible || subpage || WindowState != WindowState.Normal) return;
            monitorScroll.UpdateLayout();
            double chrome=ActualHeight-monitorScroll.ViewportHeight;
            if(double.IsNaN(chrome)||chrome<=0)return;
            if (!WindowPlacement.TryGetWorkArea(this, out var work)) return;
            double target = Math.Clamp(chrome + monitorScroll.ExtentHeight + 4, MinHeight, Math.Max(MinHeight, work.Height - 24));
            if (Math.Abs(Height - target) <= 1) return;
            ResizeWithinWorkArea(Width, target, work);
        },DispatcherPriority.Loaded);
    }

    private void ResizeWithinWorkArea(double width, double height, Rect workArea)
    {
        var bounds = new Rect(Left, Top, Width, Height);
        var fitted = WindowPlacement.ResizeWithinWorkArea(bounds, new Size(width, height), workArea);
        if (fitted.Left != bounds.Left) Left = fitted.Left;
        if (fitted.Top != bounds.Top) Top = fitted.Top;
        Width = width;
        Height = height;
    }

    internal void ShowMain()
    {
        if (closed) return;
        bool wasHidden = !IsVisible;
        var state = WindowState == WindowState.Minimized ? restoreWindowState : WindowState;
        if (wasHidden) Show();
        if (WindowState != state) WindowState = state;

        var handle = new WindowInteropHelper(this).Handle;
        if (WindowState == WindowState.Normal && WindowPlacement.TryGetWorkArea(this, out var work))
        {
            var bounds = new Rect(Left, Top, Width, Height);
            var recovered = WindowPlacement.RecoverOffscreen(bounds, work);
            if (recovered.Left != bounds.Left) Left = recovered.Left;
            if (recovered.Top != bounds.Top) Top = recovered.Top;
        }

        if (!Activate()) WindowActivation.FlashTaskbar(handle);
        if (wasHidden) FitWindowToContent();
    }
    private void HideToTray()
    {
        if(!IsVisible)return;
        hiddenAt=DateTime.Now;Hide();
        string message = settings.GamePath == ""
            ? I18n.T("트레이로 숨겼습니다. 창을 다시 열어 게임 연결 설정을 완료해 주세요.", "已隐藏到托盘，请重新打开窗口完成游戏连接设置。")
            : I18n.T("트레이로 숨겼습니다. 보스 감시는 계속됩니다.", "已隐藏到托盘，首领监控仍在继续。");
        tray.ShowBalloonTip(4000,"Tarkov Boss Monitor",message+I18n.T(" 알림을 클릭하면 창을 다시 엽니다."," 点击通知可重新打开窗口。"),Forms.ToolTipIcon.Info);
    }
    private void ExitApplication()
    {
        if(settingsView?.IsApplying==true || configuring)
        {
            ShowMain();MessageBox.Show(this,I18n.T("로그 설정 작업이 완료된 후 종료해 주세요.","请等待日志设置操作完成后再退出。"),"Tarkov Boss Monitor");return;
        }
        exitRequested=true;Close();
    }
    private void SetStatus(string text){connection.Text=text;connection.Visibility=text==""?Visibility.Collapsed:Visibility.Visible;}
    private void OpenSettings(bool first=false)
    {
        if(busy || configuring || settingsView!=null)return;
        var view=new SettingsView(settings,reader.ObservedRoles,first);settingsView=view;subpage=true;Topmost=false;page.Content=view;Title=first?I18n.T("처음 시작하기 · Tarkov Boss Monitor","开始使用 · Tarkov Boss Monitor"):I18n.T("설정 · Tarkov Boss Monitor","设置 · Tarkov Boss Monitor");
        if (WindowState == WindowState.Normal && WindowPlacement.TryGetWorkArea(this, out var work))
        {
            double width = Math.Max(Width, Math.Min(DefaultWindowWidth, Math.Max(MinWidth, work.Width - 24)));
            double height = Math.Max(Height, Math.Min(DefaultWindowHeight, Math.Max(MinHeight, work.Height - 24)));
            ResizeWithinWorkArea(width, height, work);
        }
        view.Completed+=saved=>
        {
            if(saved)
            {
                settings=view.Settings;reader.Reset();rendering="";retryRoot="";lastConfig=DateTime.MinValue;
                if(!settings.CheckForUpdates)updateBanner.Visibility=Visibility.Collapsed;
                else {nextUpdateCheckUtc=DateTime.MinValue;_ = CheckForUpdates();}
            }
            settingsView=null;ReturnToMonitor();
            Render(DisplayRaid(reader.Current), settings.GamePath == "" || Paths.LoggingReady(settings.GamePath));
        };
    }
    private void ReturnToMonitor(){subpage=false;page.Content=monitor;Title="Tarkov Boss Monitor";Topmost=settings.AlwaysOnTop;FitWindowToContent();}
    private async Task Tick()
    {
        if(settings.CheckForUpdates && DateTime.UtcNow>=nextUpdateCheckUtc)_ = CheckForUpdates();
        if(busy||closed||(subpage && IsVisible)||settingsView?.IsApplying==true||settings.GamePath=="")return;
        busy=true;
        try
        {
            bool loggingReady = Paths.LoggingReady(settings.GamePath);
            if (!loggingReady && loggingGuide.Visibility != Visibility.Visible)
                Render(DisplayRaid(reader.Current), loggingReady);

            if(DateTime.Now-lastConfig>TimeSpan.FromSeconds(30))
            {
                lastConfig=DateTime.Now;
                bool mismatch = !loggingReady;
                try {var machine=Maintenance.State();mismatch|=machine.PendingTrace || !machine.GameRoot.Equals(settings.GamePath,StringComparison.OrdinalIgnoreCase);}catch{mismatch=true;}
                if(mismatch && !Product.GameRunning() && retryRoot!=settings.GamePath)
                {
                    configuring=true;SetStatus(I18n.T("로그 설정 적용 중","正在应用日志设置"));
                    int code=await Helpers.Elevated("configure",settings.GamePath);
                    configuring=false;
                    if(code!=0)retryRoot=settings.GamePath;
                    loggingReady = Paths.LoggingReady(settings.GamePath);
                }
            }
            await Task.Run(()=>reader.Poll(settings.GamePath,settings));
            if(closed)return;
            var current=DisplayRaid(reader.Current);
            SetStatus("");
            Render(current, loggingReady);
            NotifyBosses(current);
        }
        catch(System.ComponentModel.Win32Exception){configuring=false;retryRoot=settings.GamePath;SetStatus(I18n.T("설정 적용 취소됨","已取消应用设置"));}
        catch (Exception ex) when (!Program.IsRenderThreadFailure(ex))
        {
            configuring = false;
            SetStatus(I18n.T("감시 오류: ", "监控错误：") + ex.Message);
        }
        finally {busy=false;}
    }
    private async Task CheckForUpdates()
    {
        if(checkingForUpdates||closed||!settings.CheckForUpdates)return;
        checkingForUpdates=true;nextUpdateCheckUtc=DateTime.UtcNow.AddDays(1);
        try
        {
            var update=await UpdateChecker.CheckAsync();
            if(update==null||closed||!settings.CheckForUpdates)return;
            string message=string.Format(I18n.T("새 버전 {0}을 사용할 수 있습니다.","新版本 {0} 可用。"),update.Tag);
            var content=new DockPanel();
            var open=Theme.Action(I18n.T("릴리스 페이지 열기","打开发布页面"),(s,e)=>OpenReleasePage());DockPanel.SetDock(open,Dock.Right);content.Children.Add(open);
            content.Children.Add(Theme.Label(message,14,Theme.Green));updateBanner.Child=content;updateBanner.Visibility=Visibility.Visible;FitWindowToContent();
            if(!updateNotified)
            {
                updateNotified=true;
                tray.ShowBalloonTip(6000,I18n.T("새 버전 사용 가능","有新版本可用"),message+I18n.T(" 알림을 클릭하면 창을 다시 엽니다."," 点击通知可重新打开窗口。"),Forms.ToolTipIcon.Info);
            }
        }
        catch(Exception){}
        finally{checkingForUpdates=false;}
    }
    private static void OpenReleasePage()
    {
        try{Process.Start(new ProcessStartInfo(UpdateChecker.ReleasePage){UseShellExecute=true});}catch{}
    }
    private static RaidState DisplayRaid(RaidState raid)
        => raid.Ended && (raid.EndedAt==null || DateTime.Now-raid.EndedAt>EndedRaidDisplayTime) ? new() : raid;
    private void RenderRaidHeader(RaidState raid)
    {
        bool hasRaid=raid.Map!="";
        map.Text=hasRaid?Catalog.MapName(raid.Map):I18n.T("레이드 감지 대기","等待检测战局");
        raidLabel.Text=hasRaid?(raid.Ended?I18n.T("종료된 레이드","已结束战局"):I18n.T("현재 레이드","当前战局")):"";
        raidLabel.Visibility=hasRaid?Visibility.Visible:Visibility.Collapsed;
        playerKillsCaption.Text=I18n.T("내 처치","我的击杀");
        playerKills.Text=hasRaid?raid.PlayerKills.ToString():"";
        killsBadge.Visibility=hasRaid?Visibility.Visible:Visibility.Collapsed;
    }
    private void Render(RaidState raid, bool loggingReady)
    {
        // Kill counts can change without changes to any tracked enemy card.
        RenderRaidHeader(raid);
        if (!loggingReady)
        {
            if (loggingGuide.Visibility != Visibility.Visible)
            {
                cardChanges = null;
                rendering = "";
                raidColumns.Visibility = Visibility.Collapsed;
                waiting.Visibility = Visibility.Collapsed;
                loggingGuide.Visibility = Visibility.Visible;
                FitWindowToContent();
            }
            return;
        }

        loggingGuide.Visibility = Visibility.Collapsed;
        if (raid.Ended || raid.Map == "")
            cardChanges = null;
        else
            (cardChanges ??= new()).Observe(raid, DateTimeOffset.UtcNow);
        var filter=settings.Filter(raid.Map);
        var roles=filter.Mode=="selected"?filter.Roles:raid.Bosses.Keys.ToList();
        if (filter.Mode == "all")
            roles.AddRange(VisibleFollowers(raid).Where(f => f.Status == "Blocked").Select(f => Catalog.FollowerParent(f.Role)));
        if(filter.Mode=="off"||raid.Map=="")roles=[];
        roles=roles.Where(RoleVisibility.IsVisible).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(role=>StatusOrder(raid.Bosses.GetValueOrDefault(role)?.Status))
            .ThenBy(role=>Catalog.BossName(role,settings),StringComparer.CurrentCultureIgnoreCase).ToList();
        var btrLocation=BtrTracker.Estimate(raid,DateTime.Now);
        string signature=raid.Key+raid.Ended+filter.Mode+string.Join("|",roles.Select(r=>r+System.Text.Json.JsonSerializer.Serialize(raid.Bosses.GetValueOrDefault(r))))+System.Text.Json.JsonSerializer.Serialize(raid.Followers)+System.Text.Json.JsonSerializer.Serialize(raid.Pmcs)+System.Text.Json.JsonSerializer.Serialize(raid.SpecialAis)+System.Text.Json.JsonSerializer.Serialize(raid.Scavs)+System.Text.Json.JsonSerializer.Serialize(raid.Btr)+System.Text.Json.JsonSerializer.Serialize(raid.BtrReadyAt)+System.Text.Json.JsonSerializer.Serialize(raid.BtrTaxiAt)+btrLocation?.Key;
        signature += System.Text.Json.JsonSerializer.Serialize(raid.OtherBlockedRoles);
        if (winterEnabled)
            signature += System.Text.Json.JsonSerializer.Serialize(raid.Gifter);
        // HALLOWEEN_EVENT_BEGIN
        if (halloweenEnabled)
        {
            signature+=System.Text.Json.JsonSerializer.Serialize(raid.InfectedScreamer);
            signature+=System.Text.Json.JsonSerializer.Serialize(raid.InfectedTagilla);
        }
        // HALLOWEEN_EVENT_END
        bool animateWaiting = raid.Map == "" && SystemParameters.ClientAreaAnimation;
        if (raid.Map == "")
            signature += animateWaiting;
        if(signature==rendering)return;rendering=signature;bosses.Children.Clear();pmcs.Children.Clear();eventMobs.Children.Clear();eventSection.Visibility=Visibility.Collapsed;waiting.Children.Clear();
        if(raid.Map=="")
        {
            raidColumns.Visibility=Visibility.Collapsed;waiting.Visibility=Visibility.Visible;RenderWaiting(waiting, animateWaiting);FitWindowToContent();return;
        }
        waiting.Visibility=Visibility.Collapsed;raidColumns.Visibility=Visibility.Visible;
        RenderPmcs(raid);
        RenderSpecialAis(raid);
        RenderScavs(raid);
        RenderEventMobs(raid, roles.FirstOrDefault(role => role.Equals(ScourgeRole, StringComparison.OrdinalIgnoreCase)));
        RenderBtr(raid,btrLocation);
        if(filter.Mode=="off"){bosses.Children.Add(Theme.Label(I18n.T("이 맵은 감시하지 않도록 설정되어 있습니다.","此地图已设置为不监控。"),16,Theme.Muted));FitWindowToContent();return;}
        if(roles.Count==0){bosses.Children.Add(Theme.Label(filter.Mode=="selected"?I18n.T("선택된 보스가 없습니다. 설정에서 보스를 선택해 주세요.","未选择首领，请在设置中选择。"):I18n.T("모든 보스 감시 중 · 보스 판정 기록 대기","正在监控所有首领 · 等待判定记录"),16,Theme.Muted));FitWindowToContent();return;}
        foreach (string role in roles)
        {
            if (!role.Equals(ScourgeRole, StringComparison.OrdinalIgnoreCase))
                bosses.Children.Add(CreateBossCard(raid, role));
        }
        FitWindowToContent();
    }

    private static IEnumerable<BossState> VisibleFollowers(RaidState raid) =>
        raid.Followers.Values.Where(f => RoleVisibility.IsVisible(f.Role));

    private Border CreateBossCard(RaidState raid, string role)
    {
        var state=raid.Bosses.GetValueOrDefault(role)??new BossState {Role=role};
        bool inactive = IsInactiveCard(state.Status, state.LifeInstances);
        Brush accent = inactive ? Theme.Muted : Theme.Green;
        var content=new StackPanel {Margin=new Thickness(14,8,14,7)};
        content.Children.Add(CompactLabel(Catalog.BossName(role,settings),18));
        if(state.Status=="Confirmed")
        {
            AddBossLifeSummary(content, state, raid.Ended);
        }
        else content.Children.Add(CompactLabel(Helpers.Status(state.Status)+(raid.Ended?I18n.T(" · 레이드 종료"," · 战局已结束"):""),15,accent));
        foreach (var follower in VisibleFollowers(raid).Where(f => f.Status == "Blocked" &&
            Catalog.FollowerParent(f.Role).Equals(role, StringComparison.OrdinalIgnoreCase)))
            content.Children.Add(CompactLabel($"{I18n.T("쫄", "随从")} · {follower.Role} · {Helpers.Status("Blocked")}", 13, Theme.Muted));
        if(state.SpawnChance is int chance)content.Children.Add(CompactLabel($"{I18n.T("스폰 확률", "刷新概率")} {chance}%",13,Theme.Muted));
        if(state.At!=null)content.Children.Add(CompactLabel($"{I18n.T("기록", "记录")} {state.At:HH:mm:ss}",12,Theme.Muted));
        if(state.Status=="Confirmed")
        {
            var followers=VisibleFollowers(raid).Where(f=>Catalog.FollowerParent(f.Role).Equals(role,StringComparison.OrdinalIgnoreCase)).SelectMany(f=>f.LifeInstances).ToList();
            if(followers.Count>0)
            {
                int followerDead=followers.Count(i=>i.LifeStatus=="DeadConfirmed" && i.DiedAt!=null);
                int followerAlive=followers.Count-followerDead;
                string followerLife=raid.Ended?I18n.T("사망 미확인","死亡未确认"):I18n.T("생존 추정","推测存活");
                AddStatusRow(content, 13, FontWeights.Normal,
                    (StatusCount(I18n.T("쫄", "随从"), followers.Count), Theme.Muted),
                    (StatusCount(followerLife, followerAlive), followerAlive > 0 ? Theme.Green : Theme.Muted),
                    (StatusCount(I18n.T("사망 확인", "已确认死亡"), followerDead), followerDead > 0 ? Theme.Death : Theme.Muted));
            }
            if(state.LifeInstances.Count>1)
                foreach(var instance in state.LifeInstances.Where(i=>i.DiedAt!=null))
                {
                    AddStatusRow(content, 12, FontWeights.Normal,
                        ($"{I18n.T("개체", "个体")} {instance.BotId}", Theme.Muted),
                        ($"{I18n.T("사망 확인", "已确认死亡")} {instance.DiedAt:HH:mm:ss}", Theme.Death));
                }
            string zoneDisplay=state.Zone;
            if(I18n.IsChinese && state.Position!="")
            {
                string poi=MapGeo.DescribeLocation(raid.Map,state.Position);
                if(poi!="")zoneDisplay=poi;
            }
            content.Children.Add(CompactLabel($"{I18n.T("최초 구역", "首次区域")}: {(zoneDisplay==""?I18n.T("확인 불가","无法确认"):zoneDisplay)}\n{I18n.T("최초 좌표", "首次坐标")}: {(state.Position==""?I18n.T("확인 불가","无法确认"):state.Position)}",12));
            foreach(var instance in state.LifeInstances.Where(i=>i.LifeStatus=="DeadConfirmed" && i.DiedAt!=null))
            {
                string identity=state.Count>1?$"{I18n.T("개체", "个体")} {instance.BotId} · ":"";
                string position=instance.DeathPosition==""?I18n.T("확인 불가","无法确认"):instance.DeathPosition;
                content.Children.Add(CompactLabel($"{identity}{I18n.T("사망 좌표", "死亡坐标")}: {position}",12));
            }
            if(state.Count>1)content.Children.Add(CompactLabel($"{I18n.T("활성화 개체", "已激活个体")} {state.Count}",12,Theme.Muted));
        }
        bool estimatedAlive = !raid.Ended && state.Status == "Confirmed" && state.Count > 0 && !inactive;
        return HighlightCard(MonitorCard(content, role, accent, inactive, estimatedAlive), $"boss:{role}");
    }
    private static int StatusOrder(string? status)=>status switch {"Confirmed"=>0,"Planned"=>1,"Blocked" or "NotPlanned"=>2,_=>3};
    private void RenderPmcs(RaidState raid)
    {
        var pmc = PmcCardSummary.From(raid);
        var content = new StackPanel { Margin = new Thickness(14, 8, 14, 7) };
        content.Children.Add(CompactLabel(PmcTitle, 18));
        if (pmc.Count == 0 && !pmc.HasWaveRecords)
        {
            content.Children.Add(CompactLabel(I18n.T("AI PMC 웨이브 기록 대기", "等待 AI PMC 波次记录"), 14, Theme.Muted));
            pmcs.Children.Add(MonitorCard(content, "ai-pmc", Theme.Muted, inactive: true));
            return;
        }

        Brush accent = pmc.Alive > 0 ? Theme.Green : Theme.Muted;
        if (pmc.Count > 0)
        {
            AddLifeSummary(content, pmc.Alive, pmc.Dead, raid.Ended);
            // PMC_DIFFICULTY_BEGIN: estimated surviving impossible-difficulty PMCs.
            AddPmcDifficultySummary(content, pmc.Impossible, pmc.Alive, raid.Ended);
            // PMC_DIFFICULTY_END
        }
        else
        {
            string status = pmc.Status == "Unknown" ? I18n.T("스폰 미확인", "未检测到刷新") : Helpers.Status(pmc.Status);
            string ended = raid.Ended ? I18n.T(" · 레이드 종료", " · 战局已结束") : "";
            content.Children.Add(CompactLabel(status + ended, 15, accent));
        }

        foreach (var faction in raid.Pmcs.Where(pair => pair.Value.BlockedSpawns > 0))
        {
            string name = faction.Key.Equals("pmcBEAR", StringComparison.OrdinalIgnoreCase) ? "BEAR" : "USEC";
            content.Children.Add(CompactLabel($"{name} · {Helpers.Status("Blocked")} × {faction.Value.BlockedSpawns}", 13, Theme.Muted));
        }
        bool additionalPlanned = !raid.Ended && pmc.AdditionalSpawnPlanned;
        if (additionalPlanned)
            content.Children.Add(CompactLabel(I18n.T("추가 스폰 예정", "追加刷新已计划"), 13, pmc.Count > 0 ? Theme.Amber : Theme.Muted));
        if (pmc.FirstSpawnedAt is DateTime firstSpawnedAt)
            content.Children.Add(CompactLabel($"{I18n.T("첫 활성화", "首次激活")} {firstSpawnedAt:HH:mm:ss}", 12));
        bool inactive = pmc.Count == 0 || (!additionalPlanned && pmc.Alive == 0);
        pmcs.Children.Add(HighlightCard(MonitorCard(content, "ai-pmc", accent, inactive,
            estimatedAlive: !raid.Ended && pmc.Alive > 0), PmcCardSummary.CardKey));
    }
    private static void AddPmcDifficultySummary(StackPanel content,int impossible,int alive,bool ended)
    {
        if (impossible == 0)
        {
            content.Children.Add(CompactLabel(string.Format(I18n.T("Impossible {0}명", "Impossible {0} 人"), impossible), 12, Theme.Muted));
            return;
        }
        if(ended)
        {
            string count = string.Format(I18n.T("Impossible {0}명", "Impossible {0} 人"), impossible);
            AddStatusRow(content, 13, FontWeights.Normal,
                (count, Theme.Muted), (SurvivalStatus(ended), Theme.Muted));
            return;
        }

        var warning=new StackPanel();
        var title=CompactLabel(string.Format(I18n.T("Impossible {0}명","Impossible {0} 人"),impossible),15,Theme.Death);
        title.FontWeight=FontWeights.SemiBold;
        title.Margin=new Thickness(0,0,0,3);
        warning.Children.Add(title);
        var subset=CompactLabel(string.Format(I18n.T("전체 생존 추정 {0}명에 포함","已计入推测存活的 {0} 人"),alive),12,Theme.Muted);
        subset.Margin=new Thickness(0);
        warning.Children.Add(subset);
        content.Children.Add(new Border
        {
            Background=Theme.Warning,BorderBrush=Theme.Death,
            BorderThickness=new Thickness(2,0,0,0),CornerRadius=new CornerRadius(2),
            Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,5,0,8),Child=warning
        });
    }
    private void RenderScavs(RaidState raid)
    {
        if(Catalog.CanonicalMapId(raid.Map).Equals("laboratory",StringComparison.OrdinalIgnoreCase))return;
        var state=raid.Scavs;
        int dead=state.LifeInstances.Count(i=>i.LifeStatus=="DeadConfirmed" && i.DiedAt!=null);
        int alive=state.Count-dead;
        string name=I18n.T("스캐브","Scav");
        var content=new StackPanel {Margin=new Thickness(14,8,14,7)};
        content.Children.Add(CompactLabel(name,18));
        if (state.Status == "Blocked")
            content.Children.Add(CompactLabel(Helpers.Status(state.Status), 14, Theme.Muted));
        else
        {
            if(state.Count==0)content.Children.Add(CompactLabel(I18n.T("스폰 미확인","未检测到刷新"),14,Theme.Muted));
            AddLifeSummary(content,alive,dead,raid.Ended);
            if(state.At!=null)content.Children.Add(CompactLabel($"{I18n.T("첫 활성화","首次激活")} {state.At:HH:mm:ss}",12));
        }
        pmcs.Children.Add(HighlightCard(MonitorCard(content, "scav", alive > 0 ? Theme.Green : Theme.Muted,
            IsInactiveCard(state.Status, state.LifeInstances), estimatedAlive: !raid.Ended && alive > 0), "scavs"));
    }
    private void RenderEventMobs(RaidState raid, string? scourge)
    {
        // All seasonal/event-only enemies belong in the left Events section below
        // bosses. Add future event mobs here, not to RenderPmcs/RenderSpecialAis.
        // Map eligibility belongs here; the shared card only renders life state.
        if (halloweenEnabled)
        {
            if(!Catalog.CanonicalMapId(raid.Map).Equals("laboratory",StringComparison.OrdinalIgnoreCase))
                RenderEventMobCard(raid,raid.InfectedScreamer,I18n.T("감염자","感染者"),"infectedScreamer", EventPalette.Halloween);
            // Show event bosses when a plan or an actual activation is recorded;
            // their presence is evidence-based rather than a fixed map assumption.
            if(raid.InfectedTagilla.Status!="Unknown" || raid.InfectedTagilla.Count>0)
                RenderEventMobCard(raid,raid.InfectedTagilla,I18n.T("감염된 타길라","感染版塔吉拉"),"infectedTagilla", EventPalette.Halloween);
        }
        if (winterEnabled && raid.Gifter is { } santa && (santa.Status != "Unknown" || santa.Count > 0))
            RenderEventMobCard(raid, santa, I18n.T("산타", "圣诞老人"), "gifter", EventPalette.Winter);

        if (raid.OtherBlockedRoles != null)
        {
            foreach (string role in raid.OtherBlockedRoles.Where(RoleVisibility.IsVisible))
                eventMobs.Children.Add(CompactLabel($"{role} · {Helpers.Status("Blocked")}", 14, Theme.Muted));
        }
        if (scourge != null)
            eventMobs.Children.Add(CreateBossCard(raid, scourge));
        eventSection.Visibility=eventMobs.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
    }
    private void RenderEventMobCard(RaidState raid, BossState state, string name, string portrait, EventPalette? palette = null)
    {
        int dead = state.LifeInstances.Count(i => i.LifeStatus == "DeadConfirmed" && i.DiedAt != null);
        int alive = state.Count - dead;
        Brush text = palette?.Text ?? Theme.Text;
        Brush muted = palette?.Muted ?? Theme.Muted;
        var content = new StackPanel { Margin = new Thickness(14, 8, 14, 7) };
        if (palette != null)
        {
            var heading = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var icon = new Image
            {
                Source = palette == EventPalette.Winter ? WinterSnowflake() : HalloweenPumpkin(),
                Width = 30, Height = 30, Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false
            };
            DockPanel.SetDock(icon, Dock.Right);
            heading.Children.Add(icon);
            var title = new WrapPanel();
            title.Children.Add(CompactLabel(name, 18, state.Count > 0 ? palette.Title : muted));
            title.Children.Add(new Border
            {
                Background = palette.BadgeBackground, CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(9, 0, 0, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = palette.Label, FontSize = 11, Foreground = palette.BadgeText }
            });
            heading.Children.Add(title);
            content.Children.Add(heading);
        }
        else content.Children.Add(CompactLabel(name, 18));

        bool hasDecision = state.Status is "Planned" or "NotPlanned" or "Blocked";
        if (state.Count == 0)
            content.Children.Add(CompactLabel(hasDecision ? Helpers.Status(state.Status) : I18n.T("스폰 미확인", "未检测到刷新"), 14, muted));
        if (state.Count > 0 || !hasDecision)
            AddLifeSummary(content, alive, dead, raid.Ended, palette);
        if (state.SpawnChance is int chance)
            content.Children.Add(CompactLabel($"{I18n.T("스폰 확률", "刷新概率")} {chance}%", 13, muted));
        if (state.At != null)
            content.Children.Add(CompactLabel($"{(state.Count > 0 ? I18n.T("첫 활성화", "首次激活") : I18n.T("기록", "记录"))} {state.At:HH:mm:ss}", 12, text));

        bool inactive = IsInactiveCard(state.Status, state.LifeInstances);
        bool estimatedAlive = !raid.Ended && alive > 0;
        if (palette == null)
        {
            eventMobs.Children.Add(HighlightCard(MonitorCard(content, portrait, alive > 0 ? Theme.Green : Theme.Muted,
                inactive, estimatedAlive), $"event:{state.Role}"));
            return;
        }
        var surface = new Grid();
        surface.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(palette.CornerPath), Stroke = palette.CornerStroke, StrokeThickness = 1,
            Opacity = 0.13, Width = 90, Height = 70, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
        });
        surface.Children.Add(CardContent(content, portrait, palette));
        eventMobs.Children.Add(HighlightCard(new Border
        {
            Background = palette.Surface(estimatedAlive), BorderBrush = palette.Outline(estimatedAlive),
            BorderThickness = new Thickness(3, 1, 1, 1), CornerRadius = new CornerRadius(3),
            Margin = new Thickness(0, 0, 0, 8), Child = surface, Opacity = inactive ? InactiveCardOpacity : 1
        }, $"event:{state.Role}"));
    }

    private static ImageSource WinterSnowflake()
    {
        var drawing = new DrawingGroup();
        var pen = new Pen(Theme.Color("#A8D9F4"), 1.9)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };
        drawing.Children.Add(new GeometryDrawing(Theme.Color("#6594B0"), pen,
            Geometry.Parse("M0 -5L4.33 -2.5V2.5L0 5L-4.33 2.5V-2.5Z")));
        for (int angle = 0; angle < 360; angle += 60)
        {
            var arm = Geometry.Parse("M0 -5V-14M-3.5 -10L0 -7 3.5 -10").Clone();
            arm.Transform = new RotateTransform(angle);
            drawing.Children.Add(new GeometryDrawing(null, pen, arm));
        }
        drawing.Freeze();
        return new DrawingImage(drawing);
    }

    private static ImageSource HalloweenPumpkin()
    {
        var drawing=new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Theme.Color("#8C9560"),null,Geometry.Parse("M 14,8 L 14,2 L 19,0 L 17,8 Z")));
        drawing.Children.Add(new GeometryDrawing(Theme.Color("#E9893F"),new Pen(Theme.Color("#FFB66D"),0.7),Geometry.Parse("M 16,8 C 3,1 0,15 4,24 C 7,31 24,31 28,24 C 33,14 28,2 16,8 Z")));
        drawing.Children.Add(new GeometryDrawing(null,new Pen(Theme.Color("#AB582E"),0.8),Geometry.Parse("M 12,9 C 8,14 8,24 12,28 M 20,9 C 24,14 24,24 20,28")));
        drawing.Children.Add(new GeometryDrawing(Theme.Color("#302027"),null,Geometry.Parse("M 7,14 L 13,17 L 6,18 Z M 25,14 L 19,17 L 26,18 Z M 15,18 L 17,18 L 16,21 Z M 7,22 L 12,24 L 14,22 L 17,25 L 20,22 L 25,21 L 22,27 L 11,27 Z")));
        drawing.Freeze();return new DrawingImage(drawing);
    }
    private void RenderSpecialAis(RaidState raid)
    {
        var roles=Catalog.SpecialAiRolesForMap(raid.Map)
            .Concat(raid.SpecialAis.Where(s=>s.Value.Status is "Confirmed" or "Blocked").Select(s=>s.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(roles.Count==0)return;
        var states=roles
            .Select((role,index)=>(State:raid.SpecialAis.GetValueOrDefault(role)??new BossState {Role=role},Index:index))
            .OrderBy(item=>item.State.Status=="Confirmed"?0:1)
            .ThenBy(item=>item.Index)
            .Select(item=>item.State).ToList();
        foreach(var state in states)
        {
            bool confirmed=state.Status=="Confirmed";
            int dead=state.LifeInstances.Count(i=>i.LifeStatus=="DeadConfirmed" && i.DiedAt!=null);
            int alive=state.Count-dead;
            var content=new StackPanel {Margin=new Thickness(14,8,14,7)};
            content.Children.Add(CompactLabel(Catalog.SpecialAiName(state.Role),18));
            if(confirmed)
            {
                AddLifeSummary(content,alive,dead,raid.Ended);
                if(state.At!=null)content.Children.Add(CompactLabel($"{I18n.T("첫 활성화","首次激活")} {state.At:HH:mm:ss}",12));
                var first=state.LifeInstances.OrderBy(i=>i.SpawnedAt).FirstOrDefault();
                if(first!=null)
                {
                    string zone=FirstSpawnZone(raid.Map,first.Zone,first.Position);
                    string position=first.Position==""?I18n.T("확인 불가","无法确认"):first.Position;
                    content.Children.Add(CompactLabel($"{I18n.T("최초 구역","首次区域")}: {zone} · {I18n.T("최초 좌표","首次坐标")}: {position}",12));
                }
            }
            else content.Children.Add(CompactLabel(state.Status == "Blocked" ? Helpers.Status(state.Status) : I18n.T("스폰 미확인","未检测到刷新"),14,Theme.Muted));
            pmcs.Children.Add(HighlightCard(MonitorCard(content, Catalog.CanonicalSpecialAiRole(state.Role),
                confirmed && alive > 0 ? Theme.Green : Theme.Muted, IsInactiveCard(state.Status, state.LifeInstances),
                estimatedAlive: !raid.Ended && confirmed && alive > 0), $"special:{state.Role}"));
        }
    }
    // MapGeo POI names are Simplified Chinese, so only substitute them for Chinese users.
    private static string FirstSpawnZone(string map,string zone,string position)
    {
        if(I18n.IsChinese && position!="")
        {
            string poi=MapGeo.DescribeLocation(map,position);
            if(poi!="")return poi;
        }
        return zone==""?I18n.T("확인 불가","无法确认"):zone;
    }
    private void RenderBtr(RaidState raid,BtrLocationEstimate? location)
    {
        if (raid.Btr is not BossState state || state.Status is not ("Confirmed" or "Blocked")) return;
        var content=new StackPanel {Margin=new Thickness(14,8,14,7)};
        content.Children.Add(CompactLabel("BTR",18));
        if (state.Status == "Blocked")
        {
            content.Children.Add(CompactLabel(Helpers.Status(state.Status), 14, Theme.Muted));
            pmcs.Children.Add(MonitorCard(content, "btr", Theme.Muted, inactive: true));
            return;
        }
        content.Children.Add(CompactLabel(Helpers.Status(state.Status)+(raid.Ended?I18n.T(" · 레이드 종료"," · 战局已结束"):""),15,Theme.Green));
        if(location!=null)
        {
            content.Children.Add(CompactLabel(location.Summary,15,raid.Ended?Theme.Muted:Theme.Amber));
            if(location.Detail!="")content.Children.Add(CompactLabel(location.Detail,12,Theme.Muted));
        }
        if(state.At!=null)content.Children.Add(CompactLabel($"{I18n.T("기록", "记录")} {state.At:HH:mm:ss}",12,Theme.Muted));
        content.Children.Add(CompactLabel($"{I18n.T("최초 구역", "首次区域")}: {FirstSpawnZone(raid.Map,state.Zone,state.Position)}",12));
        content.Children.Add(CompactLabel($"{I18n.T("최초 좌표", "首次坐标")}: {(state.Position==""?I18n.T("확인 불가","无法确认"):state.Position)}",12));
        pmcs.Children.Add(MonitorCard(content,"btr",Theme.Green));
    }
    private void RenderWaiting(StackPanel target, bool animate)
    {
        var hero=new Grid {Margin=new Thickness(0,0,0,20)};
        hero.ColumnDefinitions.Add(new() {Width=new GridLength(100)});
        hero.ColumnDefinitions.Add(new() {Width=new GridLength(1,GridUnitType.Star)});
        hero.Children.Add(new WaitingRadar(animate));
        var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(text,1);hero.Children.Add(text);
        var status = new DockPanel();
        var dot = Theme.Label("●", 15, Theme.Green);
        dot.Margin = new Thickness(0, 4, 8, 8);
        status.Children.Add(dot);
        status.Children.Add(Theme.Label(I18n.T("감시 중", "正在监控"), 15, Theme.Green));
        text.Children.Add(status);

        if (animate)
        {
            var blink = new DoubleAnimation(1, 0.1, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            hero.IsVisibleChanged += (_, _) => dot.BeginAnimation(OpacityProperty, hero.IsVisible ? blink : null);
        }
        text.Children.Add(Theme.Label(I18n.T("다음 레이드를 기다리고 있습니다","正在等待下一场战局"),20));
        target.Children.Add(new Border {Background=Theme.Card,BorderBrush=Theme.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),Padding=new Thickness(22,18,22,0),Child=hero,Margin=new Thickness(0,0,0,20)});
    }
    private void NotifyBosses(RaidState raid)
    {
        if(raid.Ended || raid.Map=="" || raid.RaidId=="")return;
        var filter=settings.Filter(raid.Map);if(filter.Mode=="off")return;
        var newlyConfirmed=new List<BossState>();
        foreach(var boss in raid.Bosses.Values.Where(b=>b.Status=="Confirmed"))
        {
            if(filter.Mode=="selected" && !filter.Roles.Contains(boss.Role,StringComparer.OrdinalIgnoreCase))continue;
            string key=settings.GamePath+"|"+raid.Key+"|"+boss.Role;
            // Mark visible discoveries too; hiding the window must not re-alert already known bosses.
            if(!notifiedBosses.Add(key) || IsVisible || boss.At==null || boss.At.Value<hiddenAt.AddSeconds(-2))continue;
            newlyConfirmed.Add(boss);
        }
        if(newlyConfirmed.Count==0)return;
        string names=string.Join(", ",newlyConfirmed.Select(b=>Catalog.BossName(b.Role,settings)));
        tray.ShowBalloonTip(6000,$"{Catalog.MapName(raid.Map)} · {I18n.T("보스 스폰 확인", "已确认首领刷新")}",names+I18n.T("의 실제 활성화 기록을 확인했습니다. 클릭하면 감시 화면을 엽니다.","的实际激活记录已确认。点击打开监控界面。"),Forms.ToolTipIcon.Info);
    }
}
