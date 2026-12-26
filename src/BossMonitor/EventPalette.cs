namespace BossMonitor;

// Only event cards opt into these brushes. The shared theme stays unchanged.
internal sealed class EventPalette
{
    internal static readonly EventPalette Halloween = new(false);
    internal static readonly EventPalette Winter = new(true);

    private readonly bool winter;
    private EventPalette(bool winter) => this.winter = winter;

    internal string Label => winter ? I18n.T("겨울", "冬季") : I18n.T("할로윈", "万圣节");
    internal Brush Title => Theme.Color(winter ? "#AADAF5" : "#FFBA79");
    internal Brush Text => Theme.Color(winter ? "#E2EDF3" : "#F3E4D7");
    internal Brush Muted => Theme.Color(winter ? "#B5C6D1" : "#C4AFA5");
    internal Brush Living => Theme.Color(winter ? "#C2EBFF" : "#FFD09B");
    internal Brush Death => Theme.Color(winter ? "#F2B4AD" : "#F3A195");
    internal Brush BadgeText => Theme.Color(winter ? "#B2DAEF" : "#F2B177");
    internal Brush BadgeBackground => Theme.Color(winter ? "#344E61" : "#493023");
    internal Brush PortraitBorder => Theme.Color(winter ? "#516D81" : "#785240");
    internal Brush PortraitBackground => Theme.Color(winter ? "#1C2934" : "#312521");
    internal Brush CornerStroke => Theme.Color(winter ? "#ACD7EA" : "#C18B64");
    internal string CornerPath => winter
        ? "M90 0L19 41M90 0L49 71M33 33L18 29M33 33L29 49M49 24L29 19M49 24L44 44M59 54L43 58M59 54L64 69M69 36L54 40M69 36L75 55M71 11L55 8M79 19L84 34"
        : "M 90,0 L 0,70 M 90,0 L 35,70 M 90,0 L 0,18 M 90,0 L 90,70 M 67,0 Q 67,17 90,19 M 43,0 Q 43,34 90,39 M 18,0 Q 18,52 90,60";

    internal Brush Outline(bool alive) => winter
        ? Theme.Color(alive ? "#83B6D1" : "#506B80")
        : Theme.Color(alive ? "#E3A15E" : "#9C5834");

    internal LinearGradientBrush Surface(bool alive)
    {
        var (start, end) = (winter, alive) switch
        {
            (true, true) => ("#253747", "#242E34"),
            (true, false) => ("#1E2B36", "#1B2226"),
            (false, true) => ("#3D2A2B", "#292C2B"),
            (false, false) => ("#302027", "#1B2226")
        };
        return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(start),
            (Color)ColorConverter.ConvertFromString(end), 35);
    }
}
