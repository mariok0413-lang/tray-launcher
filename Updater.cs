using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrayAccordion;

public sealed record UpdateInfo(Version Version, string Notes, string DownloadUrl, string AssetName, string Sha256);

public static class Updater
{
    private const string LatestReleaseApi =
        "https://api.github.com/repos/mariok0413-lang/tray-launcher/releases/latest";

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
    // Stable releases only (releases/latest): betas are distributed and
    // verified through the intro page instead, and the in-app update
    // path itself is verified when a beta is promoted to stable.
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
        string? sha256 = null;
        var assetName = candidates[^1];
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (var candidate in candidates)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    if (asset.GetProperty("name").GetString() != candidate) continue;
                    // The asset must carry GitHub's SHA-256 digest so the
                    // download can be verified before it is installed
                    // (same rule as History Recorder). An asset without
                    // one cannot be checked, so it is not offered.
                    var digest = asset.TryGetProperty("digest", out var d)
                        ? d.GetString() ?? "" : "";
                    if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        continue;
                    url = asset.GetProperty("browser_download_url").GetString();
                    sha256 = digest["sha256:".Length..].ToLowerInvariant();
                    assetName = candidate;
                    break;
                }
                if (url is not null) break;
            }
        }
        if (url is null || sha256 is null) return null;

        var notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
        return new UpdateInfo(latest, notes, url, assetName, sha256);
    }

    // Replaces the executable at `currentExePath` with the downloaded
    // update, in place. Simply launching the download from the temp
    // folder (the previous behavior) left the installed exe untouched,
    // so the next launch from a shortcut ran the old version again.
    // A running exe cannot be overwritten on Windows, but it can be
    // renamed aside: move the current exe to "<exe>.old", copy the
    // download into the original path, and let the caller launch from
    // there. The ".old" file is removed on a later startup (see
    // CleanupOldExecutable). Returns false when the swap could not be
    // completed; the original path is never left empty (a failed copy
    // rolls the old exe back). Public so the file mechanics can be
    // unit-checked off-device.
    public static bool TryReplaceExecutable(string currentExePath, string downloadedPath)
    {
        if (string.IsNullOrEmpty(currentExePath) || !File.Exists(currentExePath))
            return false;
        if (string.Equals(Path.GetFullPath(currentExePath),
                Path.GetFullPath(downloadedPath), StringComparison.OrdinalIgnoreCase))
            return true; // already running from the downloaded file itself
        var oldPath = currentExePath + ".old";
        try
        {
            if (File.Exists(oldPath))
            {
                try { File.Delete(oldPath); }
                catch { /* still locked: the Move below fails and we fall back */ }
            }
            File.Move(currentExePath, oldPath);
            try
            {
                File.Copy(downloadedPath, currentExePath);
            }
            catch
            {
                if (!File.Exists(currentExePath) && File.Exists(oldPath))
                    File.Move(oldPath, currentExePath);
                throw;
            }
            return true;
        }
        catch (Exception ex)
        {
            Log($"windows install: replace failed: {ex.Message}");
            return false;
        }
    }

    // Best-effort removal of the executable a previous update set
    // aside as "<exe>.old". Called on startup; failures (the old
    // process still shutting down) are retried on the next launch.
    public static void CleanupOldExecutable()
    {
        try
        {
            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe)) return;
            var oldPath = currentExe + ".old";
            if (File.Exists(oldPath)) File.Delete(oldPath);
        }
        catch { /* ignore: retried on the next launch */ }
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
        await using (var src = await response.Content.ReadAsStreamAsync(cts.Token))
        await using (var dst = File.Create(dest))
        {
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, cts.Token)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), cts.Token);
                read += n;
                if (total > 0) progress?.Report((int)(read * 100 / total));
            }
        }

        // Verify the download against the digest GitHub published for
        // the release asset before anything installs it. A mismatch
        // means the file is not what was released: delete it and stop.
        string actual;
        await using (var fs = File.OpenRead(dest))
        {
            var hash = await SHA256.HashDataAsync(fs);
            actual = Convert.ToHexString(hash).ToLowerInvariant();
        }
        if (info.Sha256.Length == 0 ||
            !string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(dest); } catch { /* the throw below is what matters */ }
            Log($"download verification failed: expected {info.Sha256}, got {actual}");
            throw new InvalidDataException(Strings.UpdateHashMismatch);
        }
        return dest;
    }

    // Starts the downloaded update and quits this instance.
    // Windows: the downloaded exe replaces this exe in place (see
    // TryReplaceExecutable) and is launched from the original path, so
    // the installed copy itself becomes the new version. macOS: a
    // detached shell script waits for this process to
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
            // Replace the installed exe in place first, so shortcuts,
            // the Run key and the next launch all run the new version
            // from the original path. If the swap fails, fall back to
            // launching the download directly (the pre-fix behavior).
            var launchPath = downloadedPath;
            var currentExe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(currentExe) &&
                TryReplaceExecutable(currentExe, downloadedPath))
            {
                launchPath = currentExe;
                Log($"windows install: replaced {currentExe} in place; launching it");
            }
            Process.Start(new ProcessStartInfo(launchPath) { UseShellExecute = true });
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
