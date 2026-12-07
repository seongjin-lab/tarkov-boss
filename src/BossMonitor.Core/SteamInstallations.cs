using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BossMonitor.Core;

internal static class SteamInstallations
{
    // Escape from Tarkov's base game on Steam.
    private const string ManifestName = "appmanifest_3932890.acf";
    private const string DefaultGameFolder = "Escape from Tarkov";
    private static readonly Regex LibraryEntry = new(
        """^\s*"(?:path|[0-9]+)"\s+"([^"]+)"\s*(?://.*)?$""", RegexOptions.IgnoreCase | RegexOptions.Multiline);
    private static readonly Regex InstallDir = new(
        """^\s*"installdir"\s+"([^"]+)"\s*(?://.*)?$""", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static IEnumerable<string?> ClientRoots()
    {
        const string steamKey = @"Software\Valve\Steam";
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            yield return ReadRegistry(RegistryHive.CurrentUser, view, steamKey, "SteamPath");
            yield return ReadRegistry(RegistryHive.LocalMachine, view, steamKey, "InstallPath");
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam");
    }

    public static IEnumerable<string> FindGameFolders(IEnumerable<string?> clientRoots)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string client in clientRoots.Select(LocalLibrary).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            libraries.Add(client);
            string metadata = ReadMetadata(Path.Combine(client, "steamapps", "libraryfolders.vdf"));
            foreach (Match match in LibraryEntry.Matches(metadata))
            {
                // Modern Steam stores paths under "path"; older files use numbered keys.
                string? library = LocalLibrary(match.Groups[1].Value.Replace(@"\\", @"\"));
                if (library != null)
                    libraries.Add(library);
            }
        }

        foreach (string library in libraries)
        {
            string steamApps = Path.Combine(library, "steamapps");
            string common = Path.Combine(steamApps, "common");
            string folder = InstallDir.Match(ReadMetadata(Path.Combine(steamApps, ManifestName))).Groups[1].Value;
            string? gameFolder = null;
            if (folder.Length > 0 && folder is not ("." or "..") && folder.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                gameFolder = FindExecutableFolder(Path.Combine(common, folder));

            gameFolder ??= FindExecutableFolder(Path.Combine(common, DefaultGameFolder));
            if (gameFolder != null)
                yield return gameFolder;
        }
    }

    private static string? FindExecutableFolder(string installFolder)
    {
        const string executable = "EscapeFromTarkov.exe";
        if (File.Exists(Path.Combine(installFolder, executable)))
            return installFolder;

        string buildFolder = Path.Combine(installFolder, "build");
        return File.Exists(Path.Combine(buildFolder, executable)) ? buildFolder : null;
    }

    private static string? LocalLibrary(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return null;

        try
        {
            string? root = Path.GetPathRoot(path);
            return root?.Length == 3 && root[1] == ':' && new DriveInfo(root).DriveType == DriveType.Fixed
                ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string ReadMetadata(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 2_000_000)
                return "";
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A missing or inaccessible Steam file does not prevent finding other installations.
            return "";
        }
    }

    private static string? ReadRegistry(RegistryHive hive, RegistryView view, string path, string name)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name) as string;
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
