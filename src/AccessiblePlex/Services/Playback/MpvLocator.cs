using System.IO;

namespace AccessiblePlex.Services.Playback;

public static class MpvLocator
{
    public static string? FindMpvPath(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
        {
            return Path.GetFullPath(configuredPath);
        }

        // App-local bundled tools/mpv/mpv.exe
        var appLocal = Path.Combine(AppContext.BaseDirectory, "tools", "mpv", "mpv.exe");
        if (File.Exists(appLocal))
        {
            return appLocal;
        }

        // PATH lookup
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(dir, "mpv.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        // Common Program Files install locations (e.g., shinchiro.mpv installer)
        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var exact = Path.Combine(root, "MPV Player", "mpv.exe");
            if (File.Exists(exact))
            {
                return exact;
            }
            var exactAlt = Path.Combine(root, "mpv", "mpv.exe");
            if (File.Exists(exactAlt))
            {
                return exactAlt;
            }
        }

        // WinGet links & package directory
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var wingetLink = Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "mpv.exe");
        if (File.Exists(wingetLink))
        {
            return wingetLink;
        }

        var wingetPackages = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(wingetPackages))
        {
            foreach (var dir in Directory.GetDirectories(wingetPackages, "shinchiro.mpv*"))
            {
                var found = Directory.GetFiles(dir, "mpv.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(found))
                {
                    return found;
                }
            }
        }

        return null;
    }
}
