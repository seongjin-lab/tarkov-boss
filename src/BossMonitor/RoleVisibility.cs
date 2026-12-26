namespace BossMonitor;

internal static class RoleVisibility
{
    // Keep Black Division out of the UI until its spawn rules are reviewed.
    private static readonly HashSet<string> HiddenRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "blackDivision", "pmcBotBlackDiv", "pmcBotBlackDivSeason",
        "bossBullyBlackDiv", "followerBullyBlackDiv"
    };

    internal static bool IsVisible(string role) => !HiddenRoles.Contains(role);
}
