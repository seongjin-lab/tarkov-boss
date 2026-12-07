using BossMonitor.Core;
using Xunit;

namespace BossMonitor.Tests;

public class InstallationDiscoveryTests
{
    [Fact]
    public void DefaultSteamInstallIsListedAlongsideTheSavedBsgInstall()
    {
        using var fixture = new LogFixture();
        string bsg = CreateGame(Path.Combine(fixture.Root, "Battlestate Games", "Escape from Tarkov"));
        string steam = Path.Combine(fixture.Root, "Steam");
        string steamGame = CreateGame(Path.Combine(steam, "steamapps", "common", "Escape from Tarkov"));

        var candidates = Paths.Discover(bsg, [steam]);

        Assert.Equal(bsg, candidates[0]);
        Assert.Contains(steamGame, candidates);
        Assert.Equal(steamGame, Paths.Discover(steamGame, [steam])[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SteamBuildInstallIsDiscoveredWithoutASavedGamePath(bool useManifest)
    {
        using var fixture = new LogFixture();
        string steam = Path.Combine(fixture.Root, "Program Files (x86)", "Steam");
        string steamApps = Path.Combine(steam, "steamapps");
        string folder = useManifest ? "Tarkov Steam Folder" : "Escape from Tarkov";
        string gameRoot = Path.Combine(steamApps, "common", folder);
        string build = CreateGame(Path.Combine(gameRoot, "build"));
        File.WriteAllText(Path.Combine(build, "Logging.config"), """{"rules":[]}""");
        Directory.CreateDirectory(Path.Combine(build, "Logs"));

        if (useManifest)
        {
            File.WriteAllText(Path.Combine(steamApps, "appmanifest_3932890.acf"), $$"""
                "AppState"
                {
                    "installdir" "{{folder}}"
                }
                """);
        }

        var candidates = Paths.Discover("", [steam]);

        Assert.Single(candidates, path => path == build);
        Assert.DoesNotContain(gameRoot, candidates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdditionalSteamLibraryUsesItsManifestAndSkipsAnUninstalledGame(bool legacy)
    {
        using var fixture = new LogFixture();
        string steam = Path.Combine(fixture.Root, "Steam");
        string steamApps = Directory.CreateDirectory(Path.Combine(steam, "steamapps")).FullName;
        string extra = Path.Combine(fixture.Root, "Extra Library");
        string extraApps = Directory.CreateDirectory(Path.Combine(extra, "steamapps")).FullName;
        string steamGame = CreateGame(Path.Combine(extraApps, "common", "Tarkov Steam Folder"));
        string escapedLibrary = extra.Replace(@"\", @"\\");
        string entry = legacy ? $"\"1\" \"{escapedLibrary}\"" : $$"""
            "1"
            {
                "path" "{{escapedLibrary}}"
                "apps"
                {
                    "3932890" "12345"
                }
            }
            """;
        File.WriteAllText(Path.Combine(steamApps, "libraryfolders.vdf"), $$"""
            "libraryfolders"
            {
                {{entry}}
            }
            """);
        File.WriteAllText(Path.Combine(extraApps, "appmanifest_3932890.acf"), """
            "AppState"
            {
                "installdir" "Tarkov Steam Folder"
            }
            """);
        const string staleFolder = "Removed Tarkov";
        File.WriteAllText(Path.Combine(steamApps, "appmanifest_3932890.acf"), $$"""
            "AppState"
            {
                "installdir" "{{staleFolder}}"
            }
            """);

        var candidates = Paths.Discover("", [steam, steam + Path.DirectorySeparatorChar]);

        Assert.Single(candidates, path => path == steamGame);
        Assert.DoesNotContain(Path.Combine(steamApps, "common", staleFolder), candidates);
    }

    private static string CreateGame(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "EscapeFromTarkov.exe"), "");
        return folder;
    }
}
