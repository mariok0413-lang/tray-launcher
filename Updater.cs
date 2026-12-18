using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace TrayAccordion;

public sealed record UpdateInfo(Version Version, string Notes, string DownloadUrl, string AssetName);

public static class Updater
{
    private const string ReleasesApi =
        "https://api.github.com/repos/mariok0413-lang/tray-launcher/releases?per_page=30";

    private static readonly HttpClient Http = CreateHttp(TimeSpan.FromSeconds(30));

    // Downloads get their own client without the short timeout: a 40 MB
    // file on a slow connection legitimately takes longer than 30 s,
    // and the v0.6.6 updater's shared 30 s timeout could abort it.
    private static readonly HttpClient DownloadHttp = CreateHttp(Timeout.InfiniteTimeSpan);

    private static HttpClient CreateHttp(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TrayLauncher-Updater");
        return http;
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    // Install-phase log, written next to the app so a failed update
    // leaves evidence the user can find and share. Set when an install
    // starts; the macOS swap script appends to the same file.
    private static string? _logPath;
    private static string? _tempLogPath;

    private static void Log(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n";
        try
        {
            if (_logPath is not null) File.AppendAllText(_logPath, line);
        }
        catch { /* logging must never break the update itself */ }
        try
        {
            if (_tempLogPath is not null) File.AppendAllText(_tempLogPath, line);
        }
        catch { /* logging must never break the update itself */ }
    }

    /// <summary>
    /// The folder the app itself lives in must be writable for a
    /// self-replace (macOS protects Downloads/Desktop/Documents, and
    /// /Applications is admin-owned). Probe with a throwaway file so the
    /// user can be told before anything is downloaded.
    /// </summary>
    public static bool CheckInstallLocationWritable()
    {
        try
        {
            var processPath = Environment.ProcessPath;
            if (processPath == null) return true; // cannot tell; keep old behavior
            string location;
            if (OperatingSystem.IsMacOS())
            {
                var bundle = Path.GetFullPath(Path.Combine(
                    Path.GetDirectoryName(processPath)!, "..", ".."));
                if (!bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    return true;
                location = Path.GetDirectoryName(bundle)!;
            }
            else
            {
                location = Path.GetDirectoryName(processPath)!;
            }
            var probe = Path.Combine(location,
                ".tray-write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Returns update info when a newer release exists on GitHub, else null.
    // Throws on network / parse errors; callers decide whether to stay silent.
    public static async Task<UpdateInfo?> CheckAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var json = await Http.GetStringAsync(ReleasesApi, cts.Token);
        return SelectUpdate(json, CurrentVersion, AssetCandidates());
    }

    private static string[] AssetCandidates() =>
        OperatingSystem.IsWindows()
            ? new[] { "tray-launcher-update.exe", "tray-launcher.exe" }
            : RuntimeInformation.OSArchitecture == Architecture.Arm64
                ? new[] { "tray-launcher-mac-arm64-update.zip", "tray-launcher-mac-arm64.zip" }
                : new[] { "tray-launcher-mac-x64-update.zip", "tray-launcher-mac-x64.zip" };

    // Picks the update to offer from a GitHub releases-list response.
    // Like the Mac (Swift) updater, prereleases are included so beta
    // builds can be verified through the in-app update path before they
    // are promoted to stable. Only this app's tags count: they start
    // with "v", while StowBoard's releases use "swift-v" and must never
    // be offered here. Among releases newer than `current`, the highest
    // version that actually ships a matching asset wins; when nothing
    // newer exists the result is null. Public so the selection logic
    // can be unit-checked against mock JSON.
    public static UpdateInfo? SelectUpdate(string releasesJson, Version current, string[] candidates)
    {
        using var doc = JsonDocument.Parse(releasesJson);
        UpdateInfo? best = null;
        foreach (var root in doc.RootElement.EnumerateArray())
        {
            var tag = root.TryGetProperty("tag_name", out var tagEl)
                ? tagEl.GetString() ?? "" : "";
            if (!tag.StartsWith("v", StringComparison.Ordinal) ||
                tag.StartsWith("swift-", StringComparison.Ordinal))
                continue;
            if (!Version.TryParse(tag.AsSpan(1), out var version)) continue;
            if (version <= current) continue;
            if (best is not null && version <= best.Version) continue;

            // Prefer the update-dedicated assets so GitHub's download
            // counts can tell in-app updates apart from fresh downloads.
            // Older releases only ship the plain assets, so fall back
            // to those.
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
            if (url is null) continue;

            var notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
            best = new UpdateInfo(version, notes, url, assetName);
        }
        return best;
    }

    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<int>? progress)
    {
        var dir = Path.Combine(Path.GetTempPath(), "tray-launcher-update");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, info.AssetName);

        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        using var response = await DownloadHttp.GetAsync(
            info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;
        await using var src = await response.Content.ReadAsStreamAsync(cts.Token);
        await using var dst = File.Create(dest);
        var buffer = new byte[81920];
        long read = 0;
        int n;
        while ((n = await src.ReadAsync(buffer, cts.Token)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n), cts.Token);
            read += n;
            if (total > 0) progress?.Report((int)(read * 100 / total));
        }
        return dest;
    }

    // Starts the downloaded update and quits this instance.
    // Windows: the new exe is launched directly (settings are per-user and
    // carry over). macOS: a detached shell script waits for this process to
    // exit, swaps the .app bundle (keeping a backup until the copy works),
    // and reopens the app. The script takes no command-line arguments —
    // every path is baked into it — and traces itself into the log file,
    // after the v0.6.6 updater's swap silently never happened.
    public static void InstallAndRestart(string downloadedPath)
    {
        if (OperatingSystem.IsWindows())
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            if (exeDir is not null)
                _logPath = Path.Combine(exeDir, "TrayLauncher-update-log.txt");
            Log($"windows install: launching {downloadedPath}");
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

            _logPath = Path.Combine(Path.GetDirectoryName(bundle)!,
                "TrayLauncher-update-log.txt");
            var tempRoot = Path.Combine(Path.GetTempPath(), "tray-launcher-update");
            Directory.CreateDirectory(tempRoot);
            _tempLogPath = Path.Combine(tempRoot, "TrayLauncher-update-log.txt");
            Log($"mac install start: version={CurrentVersion} bundle={bundle}");

            var extractDir = Path.Combine(Path.GetTempPath(), "tray-launcher-update", "extract");
            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, recursive: true);
            Directory.CreateDirectory(extractDir);
            System.IO.Compression.ZipFile.ExtractToDirectory(downloadedPath, extractDir);
            var newApp = Path.Combine(extractDir, "TrayAccordion.app");
            Log($"extracted to {extractDir}; new app exists: {Directory.Exists(newApp)}");
            if (!Directory.Exists(newApp))
                throw new InvalidOperationException("downloaded app not found");

            string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";
            var scriptPath = Path.Combine(Path.GetTempPath(), "tray-launcher-update", "swap.sh");
            var script = string.Join("\n",
                "#!/bin/sh",
                $"exec >> {Q(_logPath)} 2>&1",
                "echo \"--- swap script started: $(date) ---\"",
                "set -x",
                $"PID={Environment.ProcessId}",
                $"BUNDLE={Q(bundle)}",
                $"NEWAPP={Q(newApp)}",
                "n=0",
                "while kill -0 \"$PID\" 2>/dev/null; do",
                "  n=$((n+1))",
                "  if [ \"$n\" -gt 100 ]; then echo 'gave up waiting for the app to exit'; exit 1; fi",
                "  sleep 0.3",
                "done",
                "echo 'app exited; swapping'",
                "sleep 1",
                "rm -rf \"$BUNDLE.bak\"",
                "cp -R \"$BUNDLE\" \"$BUNDLE.bak\" || exit 1",
                "rm -rf \"$BUNDLE\"",
                "if cp -R \"$NEWAPP\" \"$BUNDLE\" && [ -x \"$BUNDLE/Contents/MacOS/TrayAccordion\" ]; then",
                "  rm -rf \"$BUNDLE.bak\"",
                "  echo 'swap ok'",
                "else",
                "  echo 'swap failed; restoring backup'",
                "  rm -rf \"$BUNDLE\"",
                "  mv \"$BUNDLE.bak\" \"$BUNDLE\"",
                "fi",
                "open \"$BUNDLE\"",
                "echo \"open exit code: $?\"",
                "echo '--- swap script finished ---'",
                "");
            File.WriteAllText(scriptPath, script);
            Log($"swap script written: {scriptPath}");
            Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/sh",
                Arguments = $"\"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Log("swap script started; quitting the app");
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
