using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace TrayLauncherSetup;

public static class Paths
{
    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "TrayAccordion");

    public static string AppExe => Path.Combine(InstallDir, "tray-launcher.exe");
    public static string UninstallExe => Path.Combine(InstallDir, "uninstall.exe");

    public static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Start Menu", "Programs", "StowBoard.lnk");

    // The shortcut name used up to v0.6.11, before the display name was
    // unified to StowBoard. Removed on install/uninstall so an upgrade
    // does not leave a stale "Tray Launcher" entry in the Start menu.
    public static string LegacyShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Start Menu", "Programs", "Tray Launcher.lnk");

    public static string SettingsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayAccordion");

    public static string SettingsFile => Path.Combine(SettingsDir, "settings.json");

    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValueName = "TrayAccordion";
    public const string UninstallKeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TrayAccordion";
    public const string DisplayVersion = "0.6.35";
}

public static class Installer
{
    // Steps are reported through `progress` as (fraction, logLine).
    public static async Task InstallAsync(
        bool autoStart, bool startMenu,
        IProgress<(double Fraction, string? Log)> progress)
    {
        await Task.Run(() =>
        {
            var step = 0;
            const int totalSteps = 6;
            void Report(string log)
            {
                step++;
                progress.Report(((double)step / totalSteps, log));
            }

            // 1. Install directory
            Directory.CreateDirectory(Paths.InstallDir);
            Report(Strings.StepPrepare);

            // 2. Payload exe (embedded resource)
            WritePayloadWithRetry(Paths.AppExe);
            Report(Strings.StepPayload);

            // 3. uninstall.exe = a copy of this setup exe
            var self = Environment.ProcessPath
                ?? throw new InvalidOperationException("cannot locate setup exe path");
            CopyFileWithRetry(self, Paths.UninstallExe);
            Report(Strings.StepUninstaller);

            // 4. Start Menu shortcut
            if (startMenu)
            {
                ShellLink.CreateShortcut(Paths.ShortcutPath, Paths.AppExe, Paths.InstallDir,
                    "StowBoard");
            }
            try { if (File.Exists(Paths.LegacyShortcutPath)) File.Delete(Paths.LegacyShortcutPath); }
            catch { /* ignore: a stale legacy shortcut is cosmetic */ }
            Report(Strings.StepShortcut);

            // 5. Auto-start + app settings agreement
            using (var run = Registry.CurrentUser.OpenSubKey(Paths.RunKeyPath, writable: true))
            {
                if (run is not null)
                {
                    if (autoStart)
                        run.SetValue(Paths.RunValueName, $"\"{Paths.AppExe}\"");
                    else
                        run.DeleteValue(Paths.RunValueName, throwOnMissingValue: false);
                }
            }
            SyncAppSettings(autoStart);
            Report(Strings.StepAutoStart);

            // 6. Uninstall registration (Apps & features)
            using (var key = Registry.CurrentUser.CreateSubKey(Paths.UninstallKeyPath))
            {
                key.SetValue("DisplayName", "StowBoard");
                key.SetValue("DisplayVersion", Paths.DisplayVersion);
                key.SetValue("Publisher", "StowBoard");
                key.SetValue("InstallLocation", Paths.InstallDir);
                key.SetValue("DisplayIcon", Paths.AppExe);
                key.SetValue("UninstallString", $"\"{Paths.UninstallExe}\" /uninstall");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            Report(Strings.StepRegister);

            // Remove any files that had to be renamed aside while locked
            // (see ReplaceFileWithRetry). Best effort: a still-locked
            // ".old" is inert and is removed with the install folder at
            // uninstall time; tray-launcher.exe.old is also cleaned up
            // by the app itself on its next startup.
            TryDeleteFile(Paths.AppExe + ".old");
            TryDeleteFile(Paths.UninstallExe + ".old");
        });
    }

    // --- File writes with retry -------------------------------------------
    //
    // Copying the setup exe onto uninstall.exe failed in the field with
    // "Access to the path ... is denied": right after files are written,
    // Defender (or another scanner) briefly holds them open, and a plain
    // File.Copy loses that race. The helpers below retry a few times,
    // and if the destination stays locked it is first renamed aside to
    // "<dest>.old" — a locked file can usually still be renamed on
    // Windows — mirroring the main app's update self-replacement
    // (Updater.TryReplaceExecutable), after which the write goes to the
    // freed path. Internal so the mechanics can be unit-checked
    // off-device.
    internal const int CopyMaxAttempts = 5;
    internal static readonly TimeSpan CopyRetryDelay = TimeSpan.FromMilliseconds(500);

    internal static void ReplaceFileWithRetry(string dest, Action write)
    {
        var movedAside = false;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                write();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= CopyMaxAttempts) throw;
                if (!movedAside)
                {
                    TryMoveAside(dest);
                    movedAside = true;
                }
                Thread.Sleep(CopyRetryDelay);
            }
        }
    }

    private static void CopyFileWithRetry(string source, string dest) =>
        ReplaceFileWithRetry(dest, () => File.Copy(source, dest, overwrite: true));

    private static void WritePayloadWithRetry(string dest) =>
        ReplaceFileWithRetry(dest, () =>
        {
            var asm = typeof(Installer).Assembly;
            using var stream = asm.GetManifestResourceStream("payload.exe")
                ?? throw new InvalidOperationException("payload.exe resource not found");
            using var file = File.Create(dest);
            stream.CopyTo(file);
        });

    // Renames a (possibly locked) file to "<path>.old" so its original
    // path becomes writable. Best effort: if the rename also fails, the
    // caller's plain retries may still get through once the lock clears.
    private static void TryMoveAside(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var aside = path + ".old";
            TryDeleteFile(aside);
            File.Move(path, aside);
        }
        catch { /* best effort, see above */ }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore: locked or already gone */ }
    }

    // Keep the main app's settings.json in agreement with the setup choices,
    // so the tray menu's "launch at startup" checkbox shows the same state.
    // Mirrors the main app's Settings defaults when no file exists yet.
    // The write goes through a temp file like the app's own saves,
    // so a crash mid-write cannot truncate the user's settings.
    private static void SyncAppSettings(bool autoStart)
    {
        try
        {
            JsonObject root;
            if (File.Exists(Paths.SettingsFile))
            {
                root = JsonNode.Parse(File.ReadAllText(Paths.SettingsFile)) as JsonObject
                       ?? new JsonObject();
            }
            else
            {
                root = new JsonObject
                {
                    ["Roots"] = new JsonArray(DefaultRoots().Select(r => (JsonNode)r).ToArray()),
                    ["LocationNoticeShown"] = false,
                };
            }
            root["StartWithWindows"] = autoStart;
            Directory.CreateDirectory(Paths.SettingsDir);
            var tmp = Paths.SettingsFile + ".tmp";
            File.WriteAllText(tmp,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, Paths.SettingsFile, overwrite: true);
        }
        catch { /* settings sync is best-effort; the Run key is the source of truth */ }
    }

    private static IEnumerable<string> DefaultRoots()
    {
        var list = new List<string>();
        var candidates = new[]
        {
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos,
        };
        foreach (var c in candidates)
        {
            var p = Environment.GetFolderPath(c);
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !list.Contains(p))
                list.Add(p);
        }
        var downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads) && !list.Contains(downloads))
            list.Insert(Math.Min(2, list.Count), downloads);
        return list;
    }

    public static async Task UninstallAsync(IProgress<string?> progress)
    {
        await Task.Run(() =>
        {
            // Stop the app if it is running (installed name and assembly name).
            foreach (var name in new[] { "tray-launcher", "TrayAccordion" })
            {
                foreach (var proc in Process.GetProcessesByName(name))
                {
                    try { proc.Kill(); proc.WaitForExit(3000); } catch { /* ignore */ }
                    proc.Dispose();
                }
            }

            using (var run = Registry.CurrentUser.OpenSubKey(Paths.RunKeyPath, writable: true))
            {
                run?.DeleteValue(Paths.RunValueName, throwOnMissingValue: false);
            }

            try { if (File.Exists(Paths.ShortcutPath)) File.Delete(Paths.ShortcutPath); }
            catch { /* ignore */ }
            try { if (File.Exists(Paths.LegacyShortcutPath)) File.Delete(Paths.LegacyShortcutPath); }
            catch { /* ignore */ }

            try { Registry.CurrentUser.DeleteSubKeyTree(Paths.UninstallKeyPath, throwOnMissingSubKey: false); }
            catch { /* ignore */ }

            // Remove payload now; the folder (and this uninstall.exe itself)
            // is removed by a detached cmd after we exit.
            try { if (File.Exists(Paths.AppExe)) File.Delete(Paths.AppExe); } catch { /* cmd will retry */ }

            progress.Report(Strings.UninstallDone);

            // Windows が忙しいと、この画面が閉じるのが遅れて消せないことがあるので、消えるまで何度か試す。
            // 消えたらすぐ終える（続けて入れ直された物を消さないため）
            var dir = $"\"{Paths.InstallDir}\"";
            var cmd = $"for /l %i in (1,1,15) do @if exist {dir} (ping 127.0.0.1 -n 3 > nul & rmdir /s /q {dir}) else exit";
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {cmd}",
                WorkingDirectory = Path.GetTempPath(), // 消すフォルダの中で動いていると、フォルダだけ残る
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        });
    }
}

// Minimal IShellLink COM interop for creating the Start Menu shortcut.
internal static class ShellLink
{
    public static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        var link = (IShellLink)new ShellLinkClass();
        link.SetPath(targetPath);
        link.SetWorkingDirectory(workingDir);
        link.SetDescription(description);
        link.SetIconLocation(targetPath, 0);
        ((IPersistFile)link).Save(lnkPath, true);
        Marshal.ReleaseComObject(link);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkClass { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}
