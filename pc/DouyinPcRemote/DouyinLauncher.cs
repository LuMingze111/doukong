using System.Diagnostics;
using Microsoft.Win32;

namespace DouyinPcRemote;

public sealed record LaunchResult(bool Success, string Message, TargetWindow? Window);

/// <summary>
/// Finds and launches the desktop Douyin client without a hard-coded installation path.
/// Sources: Uninstall registry entries, App Paths, Start Menu / Desktop shortcuts, and
/// common per-user / per-machine install folders. Works for installs on any drive.
/// </summary>
public static class DouyinLauncher
{
    public static LaunchResult LaunchAndWait(Func<TargetWindow?> findTarget,
        int timeoutMs = 12000)
    {
        TargetWindow? running = findTarget();
        if (running != null)
        {
            return new LaunchResult(true, "抖音电脑版已经在运行", running);
        }

        List<string> candidates = DiscoverLaunchTargets();
        AppLog.Write("查找抖音安装位置，候选数量=" + candidates.Count +
                     (candidates.Count > 0 ? "：" + string.Join(" | ", candidates) : ""));
        if (candidates.Count == 0)
        {
            return new LaunchResult(false,
                "没有找到抖音电脑版安装位置。请先手动安装/打开一次抖音电脑版，之后电脑端会自动尝试启动。",
                null);
        }

        foreach (string candidate in candidates)
        {
            try
            {
                if (candidate.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start(new ProcessStartInfo(candidate) { UseShellExecute = true });
                }
                else
                {
                    Process.Start(new ProcessStartInfo(candidate)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = Path.GetDirectoryName(candidate) ?? string.Empty,
                    });
                }
                AppLog.Write("已尝试启动抖音：" + candidate);
            }
            catch (Exception ex)
            {
                AppLog.Write("启动候选失败：" + candidate + " / " + ex.Message);
                continue;
            }

            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                Thread.Sleep(220);
                TargetWindow? window = findTarget();
                if (window != null)
                {
                    AppLog.Write("抖音启动成功，窗口=" + window.Title);
                    return new LaunchResult(true, "已启动抖音电脑版", window);
                }
            }
            return new LaunchResult(false,
                "已尝试启动抖音电脑版，但没有等到窗口。请稍等几秒再试一次。", null);
        }

        return new LaunchResult(false, "抖音电脑版启动失败，请手动打开一次。", null);
    }

    public static List<string> DiscoverLaunchTargets()
    {
        List<string> result = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        // Installed programs registered with Windows. This is the most reliable source
        // for installs on non-system drives (the install may live on D:\ or E:\ etc.).
        ScanUninstall(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", result, seen);
        ScanUninstall(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", result, seen);
        ScanUninstall(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", result, seen);

        // App Paths registration, if the installer provided it.
        ScanAppPaths(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\douyin.exe", result, seen);
        ScanAppPaths(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\douyin.exe", result, seen);
        ScanAppPaths(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\douyin.exe", result, seen);

        // Start Menu and Desktop shortcuts named 抖音 / Douyin.
        string[] shortcutRoots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        foreach (string baseDir in shortcutRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir)) continue;
            string programs = Path.Combine(baseDir, "Programs");
            string searchRoot = Directory.Exists(programs) ? programs : baseDir;
            try
            {
                foreach (string link in Directory.EnumerateFiles(searchRoot, "*.lnk", SearchOption.AllDirectories))
                {
                    string file = Path.GetFileNameWithoutExtension(link);
                    if (!file.Contains("抖音", StringComparison.OrdinalIgnoreCase)
                        && !file.Contains("douyin", StringComparison.OrdinalIgnoreCase)) continue;
                    string? resolved = ResolveShortcut(link);
                    if (resolved != null) AddPath(result, seen, resolved);
                    // Even if COM resolution fails, launching the .lnk itself goes through
                    // Explorer and handles target arguments / working directory correctly.
                    if (resolved == null || !File.Exists(resolved))
                    {
                        AddPath(result, seen, link);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("扫描快捷方式失败：" + baseDir + " / " + ex.Message);
            }
        }

        // Common installer folders.
        string[] roots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };
        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            ScanAppFolder(Path.Combine(root, "Programs"), result, seen);
            ScanAppFolder(root, result, seen);
        }

        return result;
    }

    private static void ScanAppFolder(string root, List<string> result, HashSet<string> seen)
    {
        if (!Directory.Exists(root)) return;
        try
        {
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (!name.Contains("douyin", StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("抖音", StringComparison.OrdinalIgnoreCase)) continue;
                string? exe = FindExecutable(directory, 3);
                if (exe != null) AddPath(result, seen, exe);
            }
        }
        catch
        {
            // Unreadable root folders are skipped.
        }
    }

    private static void ScanAppPaths(RegistryKey root, string path, List<string> result, HashSet<string> seen)
    {
        try
        {
            using RegistryKey? key = root.OpenSubKey(path);
            if (key == null) return;
            AddRegistryValue(result, seen, key.GetValue(null) as string);
            AddRegistryValue(result, seen, key.GetValue("Path") as string);
            AddRegistryValue(result, seen, key.GetValue("Icon") as string);
        }
        catch
        {
            // Optional registry source.
        }
    }

    private static void ScanUninstall(RegistryKey root, string path, List<string> result, HashSet<string> seen)
    {
        try
        {
            using RegistryKey? uninstall = root.OpenSubKey(path);
            if (uninstall == null) return;
            foreach (string name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? item = uninstall.OpenSubKey(name);
                    if (item == null) continue;
                    string displayName = item.GetValue("DisplayName") as string ?? string.Empty;
                    if (!displayName.Contains("抖音", StringComparison.OrdinalIgnoreCase)
                        && !displayName.Contains("douyin", StringComparison.OrdinalIgnoreCase)) continue;

                    AddRegistryValue(result, seen, item.GetValue("InstallLocation") as string);
                    AddRegistryValue(result, seen, item.GetValue("DisplayIcon") as string);
                    string uninstallString = item.GetValue("UninstallString") as string ?? string.Empty;
                    string? uninstaller = ExtractExecutablePath(uninstallString);
                    if (uninstaller != null)
                    {
                        string? directory = Path.GetDirectoryName(uninstaller);
                        if (directory != null)
                        {
                            string? exe = FindExecutable(directory, 2);
                            if (exe != null) AddPath(result, seen, exe);
                            string? parent = Directory.GetParent(directory)?.FullName;
                            if (parent != null)
                            {
                                exe = FindExecutable(parent, 1);
                                if (exe != null) AddPath(result, seen, exe);
                            }
                        }
                    }
                    AppLog.Write("卸载注册表命中：" + displayName + " / "
                                 + (item.GetValue("InstallLocation") as string ?? ""));
                }
                catch
                {
                    // Skip one unreadable uninstall entry.
                }
            }
        }
        catch
        {
            // Registry source unavailable or access denied.
        }
    }

    private static void AddRegistryValue(List<string> result, HashSet<string> seen, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        string? exe = ExtractExecutablePath(value);
        if (exe != null)
        {
            if (File.Exists(exe) && Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                if (Path.GetFileName(exe).Contains("douyin", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(exe).Contains("抖音"))
                {
                    AddPath(result, seen, exe);
                }
            }
            else if (Directory.Exists(exe))
            {
                string? found = FindExecutable(exe, 3);
                if (found != null) AddPath(result, seen, found);
            }
        }
        // InstallLocation is a directory without .exe: try adding douyin.exe / searching.
        string expanded = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
        if (Directory.Exists(expanded))
        {
            string? found = FindExecutable(expanded, 3);
            if (found != null) AddPath(result, seen, found);
        }
    }

    private static string? ExtractExecutablePath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());
        if (s.StartsWith("\"", StringComparison.Ordinal))
        {
            int end = s.IndexOf('"', 1);
            if (end > 1) s = s[1..end];
        }
        else
        {
            int comma = s.IndexOf(',');
            if (comma > 0) s = s[..comma];
            // Strip command arguments after an existing .exe path.
            int exeIndex = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex > 0) s = s[..(exeIndex + 4)];
            int space = s.IndexOf(" /", StringComparison.Ordinal);
            if (space > 0) s = s[..space];
        }
        s = s.Trim().Trim('"');
        return s.Length > 0 ? s : null;
    }

    private static string? FindExecutable(string directory, int maxDepth)
    {
        if (!Directory.Exists(directory)) return null;
        try
        {
            string direct = Path.Combine(directory, "douyin.exe");
            if (File.Exists(direct)) return direct;
            if (maxDepth <= 0) return null;
            foreach (string sub in Directory.EnumerateDirectories(directory))
            {
                string name = Path.GetFileName(sub);
                if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                string? found = FindExecutable(sub, maxDepth - 1);
                if (found != null) return found;
            }
        }
        catch
        {
            // Skip folders we cannot enumerate.
        }
        return null;
    }

    private static void AddPath(List<string> result, HashSet<string> seen, string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch
        {
            return;
        }
        if (!File.Exists(full)) return;
        if (seen.Add(full)) result.Add(full);
    }

    private static string? ResolveShortcut(string linkPath)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(linkPath);
            string target = shortcut.TargetPath as string ?? string.Empty;
            return string.IsNullOrWhiteSpace(target) ? null : Environment.ExpandEnvironmentVariables(target);
        }
        catch
        {
            return null;
        }
    }
}
