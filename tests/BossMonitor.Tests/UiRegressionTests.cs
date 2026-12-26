using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BossMonitor.Core;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace BossMonitor.Tests;

public class UiRegressionTests
{
    [Fact]
    public void MonitorUsesSoftwareRenderingAndLetsFatalRenderErrorsLeaveTheDispatcher()
    {
        OnStaThread(() =>
        {
            var previousMode = RenderOptions.ProcessRenderMode;
            var dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                Program.ConfigureWpf(dispatcher);
                Assert.Equal(RenderMode.SoftwareOnly, RenderOptions.ProcessRenderMode);

                var renderFailure = new COMException("Simulated WPF render failure", unchecked((int)0x88980406));
                bool reported = false;
                dispatcher.UnhandledException += (_, e) => reported = ReferenceEquals(e.Exception, renderFailure);
                new DispatcherSynchronizationContext(dispatcher).Post(_ => throw renderFailure, null);
                dispatcher.BeginInvokeShutdown(DispatcherPriority.ApplicationIdle);

                Assert.Same(renderFailure, Assert.Throws<COMException>(Dispatcher.Run));
                Assert.True(reported);
            }
            finally
            {
                dispatcher.InvokeShutdown();
                RenderOptions.ProcessRenderMode = previousMode;
            }
        });
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void ImpossibleCountIsASubsetOfSurvivorsAndShowsZeroOnDeathOrRaidEnd(string language)
    {
        OnStaThread(() =>
        {
            string? previous=Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE",language);
                var (window,panel)=CreateRenderer("factory4_day","all");
                var raid=new RaidState {Map="factory4_day",Key="impossible-threat"};
                var threat=new BossInstance {PmcDifficulty="impossible"};
                var usecThreat=new BossInstance {PmcDifficulty="impossible"};
                var bear=new PmcState
                {
                    Role="pmcBEAR",
                    LifeInstances=[threat,new(),new() {PmcDifficulty="impossible",LifeStatus="DeadConfirmed",DiedAt=new(2000,1,1)}]
                };
                raid.Pmcs["pmcBEAR"]=bear;
                raid.Pmcs["pmcUSEC"]=new()
                {
                    Role="pmcUSEC",
                    LifeInstances=[usecThreat,new(),new() {LifeStatus="DeadConfirmed",DiedAt=new(2000,1,1)}]
                };
                string Risk(int count)=>string.Format(I18n.T("Impossible {0}명","Impossible {0} 人"),count);
                string Subset(int count)=>string.Format(I18n.T("전체 생존 추정 {0}명에 포함","已计入推测存活的 {0} 人"),count);
                IEnumerable<string> PmcLabels()=>Text(Assert.IsType<Border>(panel.Children[0]));
                Render(window,raid);
                Assert.Contains(Risk(2),PmcLabels());
                Assert.Contains(Subset(4),PmcLabels());
                Assert.Contains($"{I18n.T("생존 추정","推测存活")} 4{I18n.T("명","个")}",PmcLabels());
                Assert.Contains($"{I18n.T("사망 확인","已确认死亡")} 2{I18n.T("명","个")}",PmcLabels());
                Assert.Single(PmcLabels().Where(text=>text.Contains("Impossible")));
                Assert.DoesNotContain(PmcLabels(),text=>text is "BEAR" or "USEC");

                threat.LifeStatus="DeadConfirmed";threat.DiedAt=new(2000,1,1);
                Render(window,raid);
                Assert.Contains(Risk(1),PmcLabels());
                Assert.Contains(Subset(3),PmcLabels());
                usecThreat.LifeStatus="DeadConfirmed";usecThreat.DiedAt=new(2000,1,1);
                Render(window,raid);
                Assert.Equal(Risk(0), Assert.Single(PmcLabels(), text => text.Contains("Impossible")));
                Assert.DoesNotContain(Subset(2), PmcLabels());
                raid.Ended=true;Render(window,raid);
                Assert.Equal(Risk(0), Assert.Single(PmcLabels(), text => text.Contains("Impossible")));
                raid.Ended=false;

                bear.LifeInstances.Add(new() {PmcDifficulty="impossible"});
                Render(window,raid);
                Assert.Contains(Risk(1),PmcLabels());
                Assert.Contains(Subset(3),PmcLabels());
                raid.Ended=true;Render(window,raid);
                Assert.Contains(Risk(1),PmcLabels());
                Assert.DoesNotContain(Subset(3),PmcLabels());
                Assert.Contains(I18n.T("종료 시 사망 미확인","结束时未确认死亡"),PmcLabels());
            }
            finally {Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE",previous);}
        });
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void WaitingBossesAndEventsRemainIndividualDetailedCards(string language)
    {
        OnStaThread(() =>
        {
            string? previous=Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE",language);
                var (window,_)=CreateRenderer("Shoreline","selected", halloweenEnabled: true);
                var settings=Field<AppSettings>(window,"settings");
                settings.Maps["Shoreline"].Roles=["bossSanitar","bossKnight","bossTagilla"];
                var raid=new RaidState {Map="Shoreline",Key="detailed-cards"};
                raid.Bosses["bossSanitar"]=new() {Status="Confirmed",LifeInstances=[new()]};
                raid.Bosses["bossKnight"]=new() {Status="NotPlanned",SpawnChance=23};
                raid.InfectedTagilla.Status="NotPlanned";
                Render(window,raid);
                var bosses=Field<StackPanel>(window,"bosses");
                var events=Field<StackPanel>(window,"eventMobs");
                Assert.Equal(3,bosses.Children.Count);
                Assert.Equal(2,events.Children.Count);
                Assert.DoesNotContain(bosses.Children.OfType<Border>(),card=>card.Child is Expander);
                Assert.DoesNotContain(events.Children.OfType<Border>(),card=>card.Child is Expander);
                Assert.Contains(Catalog.BossName("bossTagilla",settings),Text(bosses));
                Assert.Contains(I18n.T("확인 불가","无法确认"),Text(bosses));
                Assert.Contains(I18n.T("스폰 예정 없음","未计划刷新"),Text(bosses));
                Assert.Contains($"{I18n.T("스폰 확률","刷新概率")} 23%",Text(bosses));
                Assert.Contains(I18n.T("스폰 미확인","未检测到刷新"),Text(events));
                Assert.Contains(I18n.T("스폰 예정 없음","未计划刷新"),Text(events));
                Assert.Equal(0.8,bosses.Children.OfType<Border>().Single(card=>Text(card).Contains(Catalog.BossName("bossTagilla",settings))).Opacity);
                Assert.Equal(0.8,bosses.Children.OfType<Border>().Single(card=>Text(card).Contains(Catalog.BossName("bossKnight",settings))).Opacity);
                raid.Bosses["bossKnight"].Status = "Blocked";
                Render(window, raid);
                Assert.Contains(I18n.T("스폰 차단", "刷新被阻止"), Text(bosses));
                Assert.Contains($"{I18n.T("스폰 확률","刷新概率")} 23%", Text(bosses));
                raid.Bosses["bossKnight"].Status="Confirmed";
                raid.Bosses["bossKnight"].LifeInstances.Add(new());
                raid.InfectedTagilla.Status="Confirmed";
                raid.InfectedTagilla.LifeInstances.Add(new());
                Render(window,raid);
                Assert.Equal(3,bosses.Children.Count);
                Assert.Equal(2,events.Children.Count);
                Assert.Contains(Text(events),text=>text.Contains($"{I18n.T("생존 추정","推测存活")} 1"));
            }
            finally {Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE",previous);}
        });
    }
    [Fact]
    public void RecentChangesAnimateWithoutChangingCardLayoutOrLosingHalloweenDecoration()
    {
        OnStaThread(() =>
        {
            var (window,panel)=CreateRenderer("Lighthouse","all", halloweenEnabled: true);
            using var source = new HwndSource(new HwndSourceParameters("Card highlight test")
            {
                Width = 760,
                Height = 620,
                WindowStyle = unchecked((int)0x80000000) // Hidden WS_POPUP
            }) { RootVisual = Field<Grid>(window, "raidColumns") };
            var raid=new RaidState {Map="Lighthouse",Key="highlight-fixture"};
            raid.InfectedTagilla.Status="NotPlanned";
            Render(window,raid);
            var events=Field<StackPanel>(window,"eventMobs");
            var original=Assert.IsType<Border>(events.Children[0]);
            Color[] Palette(Border card) => Assert.IsType<LinearGradientBrush>(card.Background)
                .GradientStops.Select(stop => stop.Color).ToArray();
            var basePalette = Palette(original);
            Assert.Equal(basePalette, Palette(Assert.IsType<Border>(events.Children[1])));
            raid.InfectedScreamer.LifeInstances.Add(new());
            raid.InfectedScreamer.Status="Confirmed";
            raid.Scavs.LifeInstances.Add(new());
            Render(window,raid);
            var infected=Assert.IsType<Border>(events.Children[0]);
            Assert.False(basePalette.SequenceEqual(Palette(infected)));
            Assert.NotEqual(original.BorderBrush.ToString(), infected.BorderBrush.ToString());
            Assert.Contains(I18n.T("할로윈", "万圣节"), Text(infected));
            var surface=Assert.IsType<Grid>(infected.Child);
            var wash=Assert.IsType<Border>(surface.Children[0]);
            Assert.False(wash.IsHitTestVisible);
            Assert.True(wash.HasAnimatedProperties);
            Assert.Equal(original.Margin,infected.Margin);
            Assert.Equal(original.BorderThickness,infected.BorderThickness);
            var scavs=panel.Children.OfType<Border>().Single(card=>Text(card).Contains(I18n.T("스캐브","Scav")));
            Assert.True(Assert.IsType<Border>(Assert.IsType<Grid>(scavs.Child).Children[0]).HasAnimatedProperties);
            // A death briefly restores legibility, with the dimmed value kept as
            // the base so WPF returns to it after the animation completes.
            raid.Scavs.LifeInstances[0].LifeStatus="DeadConfirmed";
            raid.Scavs.LifeInstances[0].DiedAt=DateTime.Now;
            Render(window,raid);
            scavs=panel.Children.OfType<Border>().Single(card=>Text(card).Contains(I18n.T("스캐브","Scav")));
            Assert.True(scavs.HasAnimatedProperties);
            Assert.Equal(0.8,(double)scavs.GetAnimationBaseValue(UIElement.OpacityProperty));
            Assert.Same(Theme.Card, scavs.Background);
            Assert.Same(Theme.Line, scavs.BorderBrush);
            var deathWash = Assert.IsType<Border>(Assert.IsType<Grid>(scavs.Child).Children[0]);
            Assert.True(scavs.IsVisible);
            Assert.True(deathWash.HasAnimatedProperties);

            // Even a new activation in the final update must be shown without animation.
            raid.InfectedTagilla.Status = "Confirmed";
            raid.InfectedTagilla.LifeInstances.Add(new());
            raid.Ended = true;
            Render(window, raid);
            Assert.False(scavs.HasAnimatedProperties);
            Assert.False(deathWash.HasAnimatedProperties);
            Assert.All(events.Children.OfType<Border>().Concat(panel.Children.OfType<Border>()), card =>
            {
                Assert.False(card.HasAnimatedProperties);
                Assert.DoesNotContain(Assert.IsType<Grid>(card.Child).Children.Cast<UIElement>(), child => child.HasAnimatedProperties);
            });
            Assert.All(events.Children.OfType<Border>(), card => Assert.Equal(basePalette, Palette(card)));
        });
    }

    [Theory]
    [InlineData("ko-KR", "Lighthouse", "exUsec", "all")]
    [InlineData("en-US", "Lighthouse", "exUsec", "all")]
    [InlineData("zh-CN", "Lighthouse", "exUsec", "all")]
    [InlineData("ko-KR", "RezervBase", "pmcBot", "selected")]
    [InlineData("en-US", "RezervBase", "pmcBot", "off")]
    [InlineData("zh-CN", "RezervBase", "pmcBot", "all")]
    [InlineData("ko-KR", "laboratory", "pmcBot", "all")]
    [InlineData("en-US", "laboratory", "pmcBot", "all")]
    [InlineData("zh-CN", "laboratory", "pmcBot", "all")]
    public void MainRenderKeepsSpecialAiWithScavsAndLocalizedPmcDifficulty(string language, string map, string specialRole, string filter)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, panel) = CreateRenderer(map, filter, halloweenEnabled: true);
                var raid = new RaidState { Map = map, Key = "fixture" };
                raid.Pmcs["pmcBEAR"] = new()
                {
                    Role = "pmcBEAR",
                    LifeInstances = [new() { PmcDifficulty = "impossible" }, new() { PmcDifficulty = "impossible", LifeStatus = "DeadConfirmed", DiedAt = new(2000, 1, 1) }, new()]
                };
                raid.SpecialAis[specialRole] = new() { Role = specialRole, Status = "Confirmed", LifeInstances = [new() { Position = "1, 2, 3" }] };
                Render(window, raid);
                var labels = Text(panel).ToList();
                Assert.Contains(Catalog.SpecialAiName(specialRole), labels);
                Assert.DoesNotContain(labels, text => text is "BEAR" or "USEC");
                string impossible = Assert.Single(labels.Where(t => t.Contains("Impossible")));
                Assert.EndsWith(language.StartsWith("ko") ? "1명" : language.StartsWith("zh") ? "1 人" : "1", impossible);
                string infected = I18n.IsChinese ? "感染者" : I18n.IsKorean ? "감염자" : "Infected";
                Assert.Equal(map == "laboratory" ? 0 : 1, labels.Count(t => t == (language.StartsWith("ko") ? "스캐브" : "Scav")));
                Assert.DoesNotContain(infected, labels);
                var eventPanel = Field<StackPanel>(window, "eventMobs");
                var events = Field<StackPanel>(window, "eventSection");
                var left = Assert.IsType<StackPanel>(Field<StackPanel>(window, "bosses").Parent);
                Assert.Same(left, events.Parent);
                Assert.True(left.Children.IndexOf(events) > left.Children.IndexOf(Field<StackPanel>(window, "bosses")));
                Assert.Equal(map!="laboratory",Text(eventPanel).Contains(infected));
                Assert.Equal(map == "laboratory" ? Visibility.Collapsed : Visibility.Visible, events.Visibility);
                Assert.DoesNotContain(I18n.T("추가 스폰 감시 중","正在监测追加刷新"),Text(panel).Concat(Text(eventPanel)));
                if (language == "en-US")
                    Assert.DoesNotContain(labels.Concat(Text(eventPanel)), t => System.Text.RegularExpressions.Regex.IsMatch(t, "[가-힣\u4e00-\u9fff]"));

                // Updating an existing raid must invalidate Render's signature.
                raid.Pmcs["pmcBEAR"].LifeInstances[0].LifeStatus = "DeadConfirmed";
                raid.Pmcs["pmcBEAR"].LifeInstances[0].DiedAt = new(2000, 1, 1);
                Render(window, raid);
                string zero = string.Format(I18n.T("Impossible {0}명", "Impossible {0} 人"), 0);
                Assert.Equal(zero, Assert.Single(Text(panel), t => t.Contains("Impossible")));
                Assert.DoesNotContain(I18n.T("추가 스폰 감시 종료","追加刷新监测已结束"),Text(panel).Concat(Text(eventPanel)));
                raid.Ended = true;
                Render(window, raid);
                Assert.Equal(zero, Assert.Single(Text(panel), t => t.Contains("Impossible")));
            }
            finally { Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous); }
        });
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void HalloweenDisabledHidesBothCardsAndEmptySection(string language)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, _) = CreateRenderer("Shoreline", "all", halloweenEnabled: false);
                var raid = new RaidState { Map = "Shoreline", Key = "fixture" };
                raid.InfectedTagilla.Status = "Planned";
                Render(window, raid);
                Assert.Empty(Field<StackPanel>(window, "eventMobs").Children);
                raid.InfectedScreamer.Status = raid.InfectedTagilla.Status = "Confirmed";
                raid.InfectedScreamer.LifeInstances.Add(new());
                raid.InfectedTagilla.LifeInstances.Add(new());
                foreach (bool ended in new[] { false, true })
                {
                    raid.Ended = ended;
                    Render(window, raid);
                    Assert.Empty(Field<StackPanel>(window, "eventMobs").Children);
                    Assert.Equal(Visibility.Collapsed, Field<StackPanel>(window, "eventSection").Visibility);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous);
            }
        });
    }

    [Theory]
    [InlineData("ko-KR", "스폰 차단")]
    [InlineData("en-US", "Spawn blocked")]
    [InlineData("zh-CN", "刷新被阻止")]
    public void BlockedRolesRenderInTheirOwnSections(string language, string blocked)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, ai) = CreateRenderer("Lighthouse", "all", halloweenEnabled: false);
                var raid = new RaidState { Map = "Lighthouse", Key = "blocked" };
                raid.Pmcs["pmcBEAR"] = new() { BlockedSpawns = 1 };
                raid.Scavs.Status = "Blocked";
                raid.Btr = new() { Status = "Blocked" };
                raid.SpecialAis["pmcBot"] = new() { Role = "pmcBot", Status = "Blocked" };
                raid.OtherBlockedRoles = ["fixtureRole", "blackDivision", "pmcBotBlackDiv", "PMCBOTBLACKDIVSEASON"];
                raid.Bosses["bossSanitar"] = new() { Status = "Confirmed", LifeInstances = [new()] };
                raid.Followers["followerSanitar"] = new() { Role = "followerSanitar", Status = "Blocked" };
                Render(window, raid);
                Assert.Contains($"BEAR · {blocked} × 1", Text(ai));
                Assert.Equal(3, Text(ai).Count(label => label == blocked));
                Assert.Equal($"fixtureRole · {blocked}", Assert.Single(Text(Field<StackPanel>(window, "eventMobs"))));
                Assert.Contains(Text(Field<StackPanel>(window, "bosses")), t => t.Contains($"followerSanitar · {blocked}"));
                Assert.DoesNotContain(I18n.T("첫 활성화", "首次激活"), string.Join(" ", Text(ai)));
            }
            finally
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous);
            }
        });
    }

    [Theory]
    [InlineData("ko-KR", "산타", "겨울")]
    [InlineData("en-US", "Santa", "Winter")]
    [InlineData("zh-CN", "圣诞老人", "冬季")]
    public void SantaUsesWinterCardOnlyWhenEvidenceExists(string language, string name, string badge)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                foreach (string theme in new[] { "light", "dark" })
                {
                    Theme.ApplyMode(theme);
                    var (window, ai) = CreateRenderer("Shoreline", "all", halloweenEnabled: false, winterEnabled: true);
                    var raid = new RaidState { Map = "Shoreline", Key = "winter" };
                    var events = Field<StackPanel>(window, "eventMobs");
                    Border Card() => Assert.Single(events.Children.OfType<Border>());
                    raid.Gifter = new() { Role = "gifter", SpawnChance = 100 };
                    Render(window, raid);
                    Assert.Empty(events.Children);
                    raid.Gifter.Status = "Planned";
                    Render(window, raid);
                    Assert.Equal(0.8, Card().Opacity);
                    Assert.Contains(I18n.T("스폰 예정", "计划刷新"), Text(events));
                    Assert.False(Card().HasAnimatedProperties);
                    var resting = Card().BorderBrush.ToString();
                    raid.Gifter.Status = "Blocked";
                    Render(window, raid);
                    Assert.Contains(I18n.T("스폰 차단", "刷新被阻止"), Text(events));
                    raid.Gifter.Status = "Confirmed";
                    raid.Gifter.At = new DateTime(2000, 1, 1, 1, 5, 9);
                    raid.Gifter.LifeInstances.Add(new());
                    Render(window, raid);
                    Assert.Contains(name, Text(events));
                    Assert.Contains(badge, Text(events));
                    Assert.Contains($"{I18n.T("스폰 확률", "刷新概率")} 100%", Text(events));
                    Assert.Contains($"{I18n.T("첫 활성화", "首次激活")} 01:05:09", Text(events));
                    Assert.DoesNotContain(name, Text(ai));
                    Assert.DoesNotContain(name, Text(Field<StackPanel>(window, "bosses")));
                    Assert.Same(Portraits.ForRole("gifter"), CardPortrait(Card()).Source);
                    Assert.NotSame(Portraits.ForRole("custom-boss"), CardPortrait(Card()).Source);
                    Assert.Equal(1, Card().Opacity);
                    Assert.NotEqual(resting, Card().BorderBrush.ToString());
                    raid.Ended = true;
                    Render(window, raid);
                    Assert.Equal(resting, Card().BorderBrush.ToString());
                    Assert.False(Card().HasAnimatedProperties);
                    Assert.Contains(Text(events), t => t.Contains(I18n.T("종료 시 사망 미확인", "结束时未确认死亡")));
                    var (disabled, _) = CreateRenderer("Shoreline", "all", halloweenEnabled: true, winterEnabled: false);
                    Render(disabled, raid);
                    var labels = Text(Field<StackPanel>(disabled, "eventMobs")).ToList();
                    Assert.DoesNotContain(name, labels);
                    Assert.Contains(I18n.T("할로윈", "万圣节"), labels);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous);
            }
        });
    }

    [Theory]
    [InlineData("all")]
    [InlineData("selected")]
    public void BlackDivisionStaysHiddenWithoutChangingTrackedRoles(string mode)
    {
        OnStaThread(() =>
        {
            var (window, _) = CreateRenderer("Shoreline", mode);
            var settings = Field<AppSettings>(window, "settings");
            settings.Maps["Shoreline"].Roles = ["bossBully", "pmcBotBlackDivSeason"];
            var raid = new RaidState { Map = "Shoreline", Key = "hidden" };
            raid.Bosses["pmcBotBlackDivSeason"] = new() { Status = "Planned" };
            raid.OtherBlockedRoles = ["pmcBotBlackDiv", "blackDivision"];
            raid.Followers["bossBullyBlackDiv"] = new() { Role = "bossBullyBlackDiv", Status = "Blocked" };
            Render(window, raid);
            Assert.Equal(Visibility.Collapsed, Field<StackPanel>(window, "eventSection").Visibility);
            var bosses = Field<StackPanel>(window, "bosses");
            if (mode == "all") Assert.Empty(bosses.Children.OfType<Border>());
            raid.Bosses["bossBully"] = new() { Role = "bossBully", Status = "Confirmed", LifeInstances = [new()] };
            raid.Followers["followerBullyBlackDiv"] = new() { Role = "followerBullyBlackDiv", Status = "Confirmed", LifeInstances = [new()] };
            Render(window, raid);
            Assert.Single(bosses.Children.OfType<Border>());
            Assert.DoesNotContain(Text(bosses), t => t.Contains("BlackDiv", StringComparison.OrdinalIgnoreCase) ||
                t.Contains(I18n.T("쫄", "随从")));
            Assert.Single(raid.Followers["followerBullyBlackDiv"].LifeInstances);
            Assert.Contains("pmcBotBlackDivSeason", settings.Maps["Shoreline"].Roles);
        });
    }

    [Fact]
    public void MainRenderShowsNewInfectedCountsWithoutReplacingSpecialAi()
    {
        OnStaThread(() =>
        {
            var (window, panel) = CreateRenderer("Lighthouse", "all", halloweenEnabled: true);
            var raid = new RaidState { Map = "Lighthouse", Key = "fixture" };
            Render(window, raid);
            var events = Field<StackPanel>(window, "eventMobs");
            string before = string.Join("\n", Text(events));
            raid.InfectedScreamer.Status = "Confirmed";
            raid.InfectedScreamer.LifeInstances.Add(new());
            Render(window, raid);
            Assert.NotEqual(before, string.Join("\n", Text(events)));
            Assert.DoesNotContain(I18n.T("감염자", "感染者"), Text(panel));
            Assert.Contains(Catalog.SpecialAiName("exUsec"), Text(panel));
        });
    }

    [Theory]
    [InlineData("ko-KR", false)]
    [InlineData("en-US", false)]
    [InlineData("zh-CN", false)]
    [InlineData("ko-KR", true)]
    [InlineData("en-US", true)]
    [InlineData("zh-CN", true)]
    public void RaidHeaderShowsKillsWithoutOpaqueRaidIdsAndUpdatesWithoutCardChanges(string language, bool ended)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, _) = CreateRenderer("Lighthouse", "all");
                var raid = new RaidState { Map = "Lighthouse", RaidId = "opaqueInternalRaidId", PlayerKills = 7, Ended = ended };
                Render(window, raid);
                var kills = Field<TextBlock>(window, "playerKills");
                var status = Field<TextBlock>(window, "raidLabel");
                Assert.Equal("7", kills.Text);
                Assert.Equal(I18n.T("내 처치", "我的击杀"), Field<TextBlock>(window, "playerKillsCaption").Text);
                Assert.Equal(Visibility.Visible, Field<Border>(window, "killsBadge").Visibility);
                Assert.Equal(1, Grid.GetColumn(Field<Border>(window, "killsBadge")));
                Assert.Equal(ended ? I18n.T("종료된 레이드", "已结束战局") : I18n.T("현재 레이드", "当前战局"), status.Text);
                Assert.DoesNotContain(raid.RaidId, status.Text + kills.Text);
                raid.PlayerKills = 8; raid.RaidId = "";
                Render(window, raid);
                Assert.EndsWith("8", kills.Text);
                Assert.Equal(Visibility.Visible, Field<Border>(window, "killsBadge").Visibility);
                typeof(MainWindow).GetMethod("RenderRaidHeader", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [new RaidState()]);
                Assert.Equal("", kills.Text);
                Assert.Equal(Visibility.Collapsed, Field<Border>(window, "killsBadge").Visibility);
                Assert.Equal(Visibility.Collapsed, status.Visibility);
            }
            finally { Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous); }
        });
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void InfectedTagillaAppearsOnlyInEventsAndShowsProbabilityDecisionAndLifeChanges(string language)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, panel) = CreateRenderer("factory4_day", "all", halloweenEnabled: true);
                var raid = new RaidState { Map = "factory4_day", Key = "eventBoss" };
                var events = Field<StackPanel>(window, "eventMobs");
                string name = I18n.T("감염된 타길라", "感染版塔吉拉");
                Render(window, raid);
                Assert.DoesNotContain(name, Text(events));
                raid.InfectedTagilla.Status = "NotPlanned"; raid.InfectedTagilla.SpawnChance = 6;
                Render(window, raid);
                Assert.Contains(name, Text(events));
                Assert.Contains(I18n.T("스폰 예정 없음", "未计划刷新"),Text(events));
                Assert.Contains($"{I18n.T("스폰 확률", "刷新概率")} 6%", Text(events));
                Assert.DoesNotContain(name, Text(panel));
                Assert.DoesNotContain(name, Text(Field<StackPanel>(window, "bosses")));
                raid.InfectedTagilla.Status = "Planned";
                Render(window, raid);
                Assert.Contains(I18n.T("스폰 예정", "计划刷新"), Text(events));
                raid.InfectedTagilla.Status = "Confirmed";
                raid.InfectedTagilla.LifeInstances.Add(new());
                Render(window, raid);
                var card = events.Children.OfType<Border>().Single(card=>card.Child is not Expander && Text(card).Contains(name));
                Assert.Contains(I18n.T("할로윈", "万圣节"), Text(card));
                Assert.Contains(Text(card), t => t.Contains($"{I18n.T("생존 추정", "推测存活")} 1"));
                raid.InfectedTagilla.LifeInstances[0].LifeStatus = "DeadConfirmed";
                raid.InfectedTagilla.LifeInstances[0].DiedAt = new(2000, 1, 1);
                Render(window, raid);
                Assert.Contains(Text(events.Children.OfType<Border>().Single(card=>card.Child is not Expander && Text(card).Contains(name))), t => t.Contains($"{I18n.T("사망 확인", "已确认死亡")} 1"));
            }
            finally { Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous); }
        });
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void MergedPmcCardShowsSpawnDecisionUntilActivationWithoutInitialSpawnRow(string language)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, panel) = CreateRenderer("factory4_day", "all");
                var raid = new RaidState { Map = "factory4_day", Key = "pendingPmc" };
                var bear = new PmcState { Role = "pmcBEAR", PlannedWaves = 1, InitialPlannedWaves = 1 };
                IEnumerable<string> PmcLabels() => Text(Assert.IsType<Border>(panel.Children[0]));
                raid.Pmcs["pmcBEAR"] = bear;
                raid.Pmcs["pmcUSEC"] = new() { Role = "pmcUSEC", NotPlannedWaves = 1 };
                var pmcColumn = Assert.IsType<StackPanel>(panel.Parent);
                var pmcHeading = Assert.IsType<TextBlock>(pmcColumn.Children[0]);
                Render(window, raid);
                Assert.Equal("AI", pmcHeading.Text);
                Assert.Equal("AI PMC", PmcLabels().First());
                Assert.Contains(I18n.T("스폰 예정", "计划刷新"), PmcLabels());
                Assert.DoesNotContain(PmcLabels(), t => t.Contains("Impossible"));
                Assert.DoesNotContain(I18n.T("스폰 예정 없음", "未计划刷新"), Text(panel));
                Assert.DoesNotContain(I18n.T("초기 스폰 예정", "初始刷新已计划"), Text(panel));

                bear.PlannedWaves = 0; bear.InitialPlannedWaves = 0;
                Render(window, raid);
                Assert.Contains(I18n.T("스폰 미확인", "未检测到刷新"), PmcLabels());
                bear.NotPlannedWaves = 1;
                Render(window, raid);
                Assert.Contains(I18n.T("스폰 예정 없음", "未计划刷新"), PmcLabels());
                var bearPmc = new BossInstance();
                bear.LifeInstances.Add(bearPmc);
                bear.FirstSpawnedAt = new(2000, 1, 1, 11, 12, 52);
                var usec = raid.Pmcs["pmcUSEC"];
                usec.FirstSpawnedAt = new(2000, 1, 1, 11, 12, 51);
                usec.LifeInstances.Add(new() { PmcDifficulty = "impossible" });
                usec.LifeInstances.Add(new() { LifeStatus = "DeadConfirmed", DiedAt = new(2000, 1, 1) });
                raid.Scavs.LifeInstances.Add(new());
                Render(window, raid);
                Assert.Equal("AI", pmcHeading.Text);
                Assert.DoesNotContain(I18n.T("스폰 미확인", "未检测到刷新"), PmcLabels());
                Assert.DoesNotContain(I18n.T("스폰 예정", "计划刷新"), Text(panel));
                Assert.DoesNotContain(I18n.T("초기 스폰", "初始刷新"), Text(panel));
                string aliveLabel = I18n.T("생존 추정", "推测存活");
                string deadLabel = I18n.T("사망 확인", "已确认死亡");
                string unit = I18n.T("명", "个");
                Assert.Contains($"{aliveLabel} 2{unit}", PmcLabels());
                Assert.Contains($"{deadLabel} 1{unit}", PmcLabels());
                Assert.Equal($"{I18n.T("첫 활성화", "首次激活")} 11:12:51", Assert.Single(PmcLabels().Where(t => t.Contains(I18n.T("첫 활성화", "首次激活")))));
                bearPmc.LifeStatus = "DeadConfirmed";
                bearPmc.DiedAt = new(2000, 1, 1);
                Render(window, raid);
                Assert.Contains($"{aliveLabel} 1{unit}", PmcLabels());
                Assert.Contains($"{deadLabel} 2{unit}", PmcLabels());
                bear.AdditionalPlannedWaves=1;
                Render(window,raid);
                Assert.Contains(I18n.T("추가 스폰 예정","追加刷新已计划"),PmcLabels());
                raid.Ended=true;
                Render(window,raid);
                Assert.Equal("AI", pmcHeading.Text);
                Assert.Equal("AI PMC", PmcLabels().First());
                string unconfirmedLabel = I18n.T("종료 시 사망 미확인", "结束时未确认死亡");
                Assert.Contains($"{unconfirmedLabel} 1{unit}", PmcLabels());
                Assert.Contains($"{deadLabel} 2{unit}", PmcLabels());
                Assert.DoesNotContain(I18n.T("추가 스폰 예정","追加刷新已计划"),PmcLabels());
                Assert.DoesNotContain(I18n.T("추가 스폰 감시 종료","追加刷新监测已结束"),Text(panel));
            }
            finally { Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous); }
        });
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public void NarrowPmcCardMovesTheWholeDeathCountToTheNextLine(string language)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, panel) = CreateRenderer("factory4_day", "all");
                var raid = new RaidState { Map = "factory4_day", Key = "status-layout", Ended = true };
                raid.Pmcs["pmcBEAR"] = new()
                {
                    Role = "pmcBEAR",
                    LifeInstances = [new(), new() { LifeStatus = "DeadConfirmed", DiedAt = new(2000, 1, 1) }]
                };
                Render(window, raid);
                var card = Assert.IsType<Border>(panel.Children[0]);
                card.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, new System.Windows.Media.FontFamily(I18n.FontFamily));
                var content = Assert.Single(Assert.IsType<Grid>(card.Child).Children.OfType<StackPanel>());
                var summary = content.Children.OfType<WrapPanel>().First();
                var living = Assert.IsType<TextBlock>(summary.Children[0]);
                var death = Assert.IsType<TextBlock>(summary.Children[1]);
                Assert.Equal($"{I18n.T("사망 확인","已确认死亡")} 1{I18n.T("명","个")}", death.Text);

                void Arrange(double width)
                {
                    card.Measure(new Size(width, double.PositiveInfinity));
                    card.Arrange(new Rect(0, 0, width, card.DesiredSize.Height));
                    card.UpdateLayout();
                }

                Arrange(274);
                double narrowHeight = death.ActualHeight;
                Assert.True(System.Windows.Media.VisualTreeHelper.GetOffset(death).Y > System.Windows.Media.VisualTreeHelper.GetOffset(living).Y);
                Assert.True(death.ActualWidth <= summary.ActualWidth);
                Arrange(420);
                Assert.Equal(System.Windows.Media.VisualTreeHelper.GetOffset(living).Y, System.Windows.Media.VisualTreeHelper.GetOffset(death).Y);
                Assert.Equal(death.ActualHeight, narrowHeight);
            }
            finally
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous);
            }
        });
    }

    [Theory]
    [InlineData("light", false)]
    [InlineData("light", true)]
    [InlineData("dark", false)]
    [InlineData("dark", true)]
    public void EnemyCardsStayDimBeforeActivationInEitherTheme(string theme, bool ended)
    {
        OnStaThread(() =>
        {
            const string map = "Lighthouse";
            Theme.ApplyMode(theme);
            var (window, ai) = CreateRenderer(map, "selected", halloweenEnabled: true);
            var settings = Field<AppSettings>(window, "settings");
            settings.Maps[map].Roles = ["sectantPriest", "bossKnight", "bossPartisan"];
            var raid = new RaidState { Map = map, Key = "unconfirmed", Ended = ended };
            var bosses = Field<StackPanel>(window, "bosses");
            var events = Field<StackPanel>(window, "eventMobs");
            Border Boss(string role) => bosses.Children.OfType<Border>()
                .Single(card => Text(card).Contains(Catalog.BossName(role, settings)));

            Render(window, raid);
            Assert.Equal(0.8, Assert.IsType<Border>(ai.Children[0]).Opacity);

            raid.Bosses["bossKnight"] = new() { Role = "bossKnight", Status = "Planned" };
            raid.Bosses["bossPartisan"] = new() { Role = "bossPartisan", Status = "NotPlanned" };
            raid.InfectedTagilla.Status = "Planned";
            raid.Pmcs["pmcBEAR"] = new() { PlannedWaves = 1, AdditionalPlannedWaves = 1 };
            Render(window, raid);
            Assert.True(ai.Children.Count >= 3); // PMC, Rogue and Scav
            Assert.Equal(2, events.Children.Count);
            Assert.All(bosses.Children.Cast<UIElement>().Concat(events.Children.Cast<UIElement>()).Concat(ai.Children.Cast<UIElement>()), element =>
            {
                Assert.Equal(0.8, Assert.IsType<Border>(element).Opacity);
                Assert.False(element.HasAnimatedProperties);
            });
            string endLabel = ended ? I18n.T(" · 레이드 종료", " · 战局已结束") : "";
            Assert.Contains(I18n.T("확인 불가", "无法确认") + endLabel, Text(Boss("sectantPriest")));
            Assert.Contains(I18n.T("스폰 예정", "计划刷新") + endLabel, Text(Boss("bossKnight")));
            Assert.Contains(I18n.T("스폰 예정 없음", "未计划刷新") + endLabel, Text(Boss("bossPartisan")));
            Assert.False(raid.Bosses.ContainsKey("sectantPriest"));

            raid.Bosses["bossKnight"].Status = "Confirmed";
            raid.Bosses["bossKnight"].LifeInstances.Add(new());
            raid.Scavs.LifeInstances.Add(new());
            raid.Pmcs["pmcBEAR"].LifeInstances.Add(new());
            raid.SpecialAis["exUsec"] = new() { Role = "exUsec", Status = "Confirmed", LifeInstances = [new()] };
            Render(window, raid);
            Assert.Equal(1, Boss("bossKnight").Opacity);
            Assert.Equal(0.8, Boss("bossPartisan").Opacity);
            Assert.Same(Theme.Card, Boss("bossPartisan").Background);
            var survivorCards = ai.Children.OfType<Border>().Append(Boss("bossKnight"));
            Assert.All(survivorCards, card =>
            {
                Assert.Same(ended ? Theme.Card : Theme.SurvivorCard, card.Background);
                Assert.Same(ended ? Theme.Line : Theme.SurvivorOutline, card.BorderBrush);
            });
        });
    }

    [Theory]
    [InlineData("ko-KR", "AI 상세 로그를 켜 주세요", "타르코프를 완전히 종료하세요.")]
    [InlineData("en-US", "Enable detailed AI logging", "Exit Tarkov completely.")]
    [InlineData("zh-CN", "请启用 AI 详细日志", "请完全退出塔科夫。")]
    public void LoggingGuideReplacesTheRaidBodyUntilLoggingIsReady(string language, string title, string exitStep)
    {
        OnStaThread(() =>
        {
            string? previous = Environment.GetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE");
            try
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", language);
                var (window, ai) = CreateRenderer("laboratory", "all");
                var columns = Field<Grid>(window, "raidColumns");
                var waiting = Field<StackPanel>(window, "waiting");
                var loggingGuide = Field<Border>(window, "loggingGuide");
                var raid = new RaidState { Map = "laboratory", Key = "logging-guide", PlayerKills = 3 };
                Render(window, raid);
                var originalCard = Assert.IsType<Border>(ai.Children[0]);
                Assert.Equal(Visibility.Visible, columns.Visibility);

                Render(window, raid, loggingReady: false);
                Assert.Equal(Visibility.Collapsed, columns.Visibility);
                Assert.Equal(Visibility.Collapsed, waiting.Visibility);
                Assert.Equal(Visibility.Visible, loggingGuide.Visibility);
                Assert.Contains(title, Text(loggingGuide));
                Assert.Contains(exitStep, Text(loggingGuide));
                Assert.Equal(Catalog.MapName(raid.Map), Field<TextBlock>(window, "map").Text);
                Assert.Equal("3", Field<TextBlock>(window, "playerKills").Text);
                Assert.DoesNotContain(raid.Key, Text(loggingGuide));

                raid.Ended = true;
                Render(window, raid, loggingReady: false);
                Assert.Equal(Visibility.Visible, loggingGuide.Visibility);
                Assert.Equal(Visibility.Collapsed, columns.Visibility);
                Assert.Equal(I18n.T("종료된 레이드", "已结束战局"), Field<TextBlock>(window, "raidLabel").Text);

                raid.Ended = false;
                Render(window, raid);
                Assert.Equal(Visibility.Collapsed, loggingGuide.Visibility);
                Assert.Equal(Visibility.Visible, columns.Visibility);
                Assert.NotSame(originalCard, ai.Children[0]);

                var idle = new RaidState();
                Render(window, idle, loggingReady: false);
                Assert.Equal(Visibility.Visible, loggingGuide.Visibility);
                Assert.Equal(Visibility.Collapsed, waiting.Visibility);
                Render(window, idle);
                Assert.Equal(Visibility.Collapsed, loggingGuide.Visibility);
                Assert.Equal(Visibility.Visible, waiting.Visibility);
            }
            finally
            {
                Environment.SetEnvironmentVariable("TARKOV_BOSS_MONITOR_LANGUAGE", previous);
            }
        });
    }

    [Fact]
    public void WaitingCardAnimatesTheRadarSweepAndDotWhileVisible()
    {
        OnStaThread(() =>
        {
            var (window, _) = CreateRenderer("factory4_day", "all");
            var waiting = Field<StackPanel>(window, "waiting");
            using var source = new HwndSource(new HwndSourceParameters("Waiting card test")
            {
                Width = 620,
                Height = 220,
                WindowStyle = unchecked((int)0x80000000) // Hidden WS_POPUP
            }) { RootVisual = waiting };
            var idle = new RaidState();
            Render(window, idle);

            Grid Hero() => Assert.IsType<Grid>(Assert.IsType<Border>(Assert.Single(waiting.Children)).Child);
            var hero = Hero();
            var radar = Assert.IsType<WaitingRadar>(hero.Children[0]);
            var sweep = Assert.IsType<RotateTransform>(Assert.IsType<Image>(radar.Children[2]).RenderTransform);
            var text = Assert.IsType<StackPanel>(hero.Children[1]);
            var status = Assert.IsType<DockPanel>(text.Children[0]);
            var dot = Assert.IsType<TextBlock>(status.Children[0]);
            var caption = Assert.IsType<TextBlock>(status.Children[1]);
            bool allowMotion = SystemParameters.ClientAreaAnimation;
            Assert.True(hero.IsVisible);
            Assert.Equal(allowMotion, dot.HasAnimatedProperties);
            Assert.Equal(allowMotion, sweep.HasAnimatedProperties);
            Assert.True(radar.RenderTransform.Value.IsIdentity);
            Assert.All(radar.Children.Cast<UIElement>().Take(2), layer => Assert.True(layer.RenderTransform.Value.IsIdentity));
            Assert.False(caption.HasAnimatedProperties);
            Assert.Equal(I18n.T("감시 중", "正在监控"), caption.Text);

            Render(window, idle);
            Assert.Same(hero, Hero());
            waiting.Visibility = Visibility.Hidden;
            Assert.False(dot.HasAnimatedProperties);
            Assert.False(sweep.HasAnimatedProperties);
            Assert.Equal(45, sweep.Angle);
            waiting.Visibility = Visibility.Visible;
            Assert.Equal(allowMotion, dot.HasAnimatedProperties);
            Assert.Equal(allowMotion, sweep.HasAnimatedProperties);
            Render(window, new RaidState { Map = "factory4_day" });
            Assert.Empty(waiting.Children);
            Assert.False(dot.HasAnimatedProperties);
            Assert.False(sweep.HasAnimatedProperties);
        });
    }

    [Fact]
    public void ThemeSwitchUpdatesExistingCardsAndKeepsTheirPortraitsAndRaidState()
    {
        OnStaThread(() =>
        {
            var app = new Application();
            Theme.Apply(app);
            var (window, ai) = CreateRenderer("factory4_day", "selected", halloweenEnabled: true);
            var settings = Field<AppSettings>(window, "settings");
            settings.Maps["factory4_day"].Roles = ["bossTagilla", "bossCustom"];
            settings.CustomRoles["bossCustom"] = "Custom";
            var raid = new RaidState { Map = "factory4_day", Key = "theme", PlayerKills = 7 };
            raid.Bosses["bossTagilla"] = new() { Role = "bossTagilla", Status = "Confirmed", LifeInstances = [new()] };
            raid.InfectedTagilla.Status = "Planned";
            Render(window, raid);

            var bosses = Field<StackPanel>(window, "bosses").Children.OfType<Border>().ToList();
            var events = Field<StackPanel>(window, "eventMobs").Children.OfType<Border>().ToList();
            var ordinary = bosses.Single(card => Text(card).Contains(Catalog.BossName("bossTagilla", settings)));
            var custom = bosses.Single(card => Text(card).Contains("Custom"));
            Assert.Same(Portraits.ForRole("bossTagilla"), CardPortrait(ordinary).Source);
            Assert.Same(Portraits.ForRole("custom-boss"), CardPortrait(custom).Source);
            Assert.Same(Portraits.ForRole("infectedTagilla"), CardPortrait(events[1]).Source);
            Assert.Same(Portraits.ForRole("ai-pmc"), CardPortrait(ai.Children[0]).Source);

            var surface = Assert.IsType<System.Windows.Media.SolidColorBrush>(ordinary.Background);
            Assert.Same(Theme.SurvivorCard, surface);
            var light = surface.Color;
            var halloween = events[0].Background.ToString();
            Assert.Equal(halloween, events[1].Background.ToString());
            Assert.True(Theme.ApplyMode("dark"));
            Assert.NotEqual(light, surface.Color);
            Assert.Equal(halloween, events[0].Background.ToString());
            Assert.Equal(halloween, events[1].Background.ToString());
            var liveBosses = Field<StackPanel>(window, "bosses").Children.OfType<Border>();
            Assert.Same(ordinary, liveBosses.Single(card => Text(card).Contains(Catalog.BossName("bossTagilla", settings))));
            Assert.Equal("7", Field<TextBlock>(window, "playerKills").Text);
            Assert.True(Theme.ApplyMode("light"));
            Assert.Equal(light, surface.Color);
            app.Shutdown();
        });
    }

    [Fact]
    public void ScourgeUsesTheEventsColumnAndRespectsBossFilters()
    {
        OnStaThread(() =>
        {
            var (window, ai) = CreateRenderer("laboratory", "selected");
            var settings = Field<AppSettings>(window, "settings");
            settings.Maps["laboratory"].Roles = ["bossScourgeEventLab"];
            var raid = new RaidState { Map = "laboratory", Key = "scourge" };
            raid.Bosses["bossScourgeEventLab"] = new()
            {
                Status = "Confirmed", Zone = "Lab zone", LifeInstances = [new()]
            };
            Render(window, raid);
            var bosses = Field<StackPanel>(window, "bosses");
            var events = Field<StackPanel>(window, "eventMobs");
            var card = Assert.Single(events.Children.OfType<Border>());
            Assert.Same(Theme.SurvivorCard, card.Background);
            Assert.DoesNotContain(I18n.T("할로윈", "万圣节"), Text(card));
            Assert.Same(Portraits.ForRole("bossScourgeEventLab"), CardPortrait(card).Source);
            Assert.Contains(Text(card), line => line.Contains("Lab zone"));
            Assert.Empty(bosses.Children);
            Assert.DoesNotContain(Catalog.BossName("bossScourgeEventLab", settings), Text(ai));

            settings.Maps["laboratory"].Mode = "off";
            Render(window, raid);
            Assert.Empty(events.Children);
        });
    }

    private static Image CardPortrait(UIElement card)
    {
        if (card is Border { Child: Image image })
            return image;
        if (card is Border { Child: UIElement child })
            return CardPortrait(child);
        if (card is Grid grid)
            return CardPortrait(grid.Children.OfType<Grid>().LastOrDefault() ?? grid.Children[0]);
        throw new InvalidOperationException("카드에서 초상화를 찾지 못했습니다.");
    }

    private static (MainWindow Window, StackPanel Panel) CreateRenderer(string map, string filter, bool halloweenEnabled = MainWindow.HalloweenEnabledByDefault,
        bool winterEnabled = MainWindow.WinterEnabledByDefault)
    {
        // Bypass only application startup (tray icon, settings writes, timers).
        // Execute the actual top-level Render method, including section ordering
        // and render-signature invalidation, against real WPF controls.
        var window = (MainWindow)RuntimeHelpers.GetUninitializedObject(typeof(MainWindow));
        var panel = new StackPanel();
        var settings = new AppSettings();
        settings.Maps[map] = new() { Mode = filter };
        Set("settings", settings); Set("pmcs", panel); Set("bosses", new StackPanel());
        Set("waiting", new StackPanel()); Set("raidColumns", new Grid());
        Set("loggingGuide", MainWindow.CreateLoggingGuide());
        Set("halloweenEnabled", halloweenEnabled);
        Set("winterEnabled", winterEnabled);
        Set("eventMobs", new StackPanel()); Set("eventSection", new StackPanel());
        Set("map", new TextBlock()); Set("raidLabel", new TextBlock());
        Set("playerKillsCaption", new TextBlock()); Set("playerKills", new TextBlock()); Set("killsBadge", new Border());
        typeof(MainWindow).GetMethod("BuildRaidColumns", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, []);
        typeof(MainWindow).GetMethod("CreateRaidHeader", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, []);
        return (window, panel);
        void Set(string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);
    }

    private static T Field<T>(MainWindow window, string name)
        => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    private static void Render(MainWindow window, RaidState raid, bool loggingReady = true)
        => typeof(MainWindow).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!.Invoke(window, [raid, loggingReady]);

    private static IEnumerable<string> Text(UIElement element)
    {
        if (element is TextBlock text) yield return new System.Windows.Documents.TextRange(text.ContentStart,text.ContentEnd).Text;
        if (element is Panel panel)
            foreach (UIElement child in panel.Children) foreach (string value in Text(child)) yield return value;
        if (element is Decorator decorator && decorator.Child != null)
            foreach (string value in Text(decorator.Child)) yield return value;
    }

    private static void OnStaThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
