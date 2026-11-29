using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace TrayAccordion;

public sealed record UpdateInfo(Version Version, string Notes, string DownloadUrl, string AssetName);

public static class Updater
{
    private const string LatestReleaseApi =
        "https://api.github.com/repos/mariok0413-lang/tray-launcher/releases/latest";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TrayLauncher-Updater");
        return http;
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    // Returns update info when a newer release exists on GitHub, else null.
    // Throws on network / parse errors; callers decide whether to stay silent.
    public static async Task<UpdateInfo?> CheckAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var json = await Http.GetStringAsync(LatestReleaseApi, cts.Token);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v'), out var latest)) return null;
        if (latest <= CurrentVersion) return null;

        // Prefer the update-dedicated assets so GitHub's download counts
        // can tell in-app updates apart from fresh downloads. Older
        // releases only ship the plain assets, so fall back to those.
        var candidates = OperatingSystem.IsWindows()
            ? new[] { "tray-launcher-update.exe", "tray-launcher.exe" }
            : RuntimeInformation.OSArchitecture == Architecture.Arm64
                ? new[] { "tray-launcher-mac-arm64-update.zip", "tray-launcher-mac-arm64.zip" }
                : new[] { "tray-launcher-mac-x64-update.zip", "tray-launcher-mac-x64.zip" };

        string? url = null;
        var assetName = candidates[^1];
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (var candidate in candidates)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    if (asset.GetProperty("name").GetString() == candidate)
                    {
                        url = asset.GetProperty("browser_download_url").GetString();
                        assetName = candidate;
                        break;
                    }
                }
                if (url is not null) break;
            }
        }
        if (url is null) return null;

        var notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
        return new UpdateInfo(latest, notes, url, assetName);
    }

    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<int>? progress)
    {
        var dir = Path.Combine(Path.GetTempPath(), "tray-launcher-update");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, info.AssetName);

        using var response = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;
        await using var src = await response.Content.ReadAsStreamAsync();
        await using var dst = File.Create(dest);
        var buffer = new byte[81920];
        long read = 0;
        int n;
        while ((n = await src.ReadAsync(buffer)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n));
            read += n;
            if (total > 0) progress?.Report((int)(read * 100 / total));
        }
        return dest;
    }

    // Starts the downloaded update and quits this instance.
    // Windows: the new exe is launched directly (settings are per-user and
    // carry over). macOS: a detached shell script waits for this process to
    // exit, swaps the .app bundle (keeping a backup until the copy works),
    // and reopens the app.
    public static void InstallAndRestart(string downloadedPath)
    {
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo(downloadedPath) { UseShellExecute = true });
            QuitApp();
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            var processPath = Environment.ProcessPath
                ?? throw new InvalidOperationException("process path unknown");
            // .../TrayAccordion.app/Contents/MacOS/TrayAccordion
            var bundle = Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(processPath)!, "..", ".."));
            if (!bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("app bundle not found");

            var extractDir = Path.Combine(Path.GetTempPath(), "tray-launcher-update", "extract");
            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, recursive: true);
            Directory.CreateDirectory(extractDir);
            System.IO.Compression.ZipFile.ExtractToDirectory(downloadedPath, extractDir);
            var newApp = Path.Combine(extractDir, "TrayAccordion.app");
            if (!Directory.Exists(newApp))
                throw new InvalidOperationException("downloaded app not found");

            var scriptPath = Path.Combine(Path.GetTempPath(), "tray-launcher-update", "swap.sh");
            var script = string.Join("\n",
                "#!/bin/sh",
                "PID=\"$1\"; BUNDLE=\"$2\"; NEWAPP=\"$3\"",
                "while kill -0 \"$PID\" 2>/dev/null; do sleep 0.3; done",
                "rm -rf \"$BUNDLE.bak\"",
                "cp -R \"$BUNDLE\" \"$BUNDLE.bak\" || exit 1",
                "rm -rf \"$BUNDLE\"",
                "if cp -R \"$NEWAPP\" \"$BUNDLE\"; then",
                "  rm -rf \"$BUNDLE.bak\"",
                "else",
                "  rm -rf \"$BUNDLE\"",
                "  mv \"$BUNDLE.bak\" \"$BUNDLE\"",
                "fi",
                "open \"$BUNDLE\"",
                "");
            File.WriteAllText(scriptPath, script);
            Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/sh",
                Arguments = $"\"{scriptPath}\" {Environment.ProcessId} \"{bundle}\" \"{newApp}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            QuitApp();
            return;
        }

        throw new PlatformNotSupportedException();
    }

    private static void QuitApp()
    {
        if (Avalonia.Application.Current is App app) app.Quit();
    }
}
