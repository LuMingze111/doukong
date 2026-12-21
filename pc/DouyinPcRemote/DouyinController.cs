using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DouyinPcRemote;

public sealed class RemoteActionException : Exception
{
    public RemoteActionException(string message) : base(message)
    {
    }
}

public sealed record TargetWindow(IntPtr Handle, uint ProcessId, string Title, bool IsMinimized, int Width, int Height);

/// <summary>
/// Finds the real desktop Douyin process (douyin.exe) and injects input into that window only.
/// Browsers are never considered targets, even if a Douyin tab is open in Chrome/Edge.
/// </summary>
public sealed class DouyinController
{
    private readonly RemoteSettings _settings;
    private readonly SemaphoreSlim _actionGate = new(1, 1);
    private readonly object _mouseLock = new();
    private bool _leftMouseDown;
    private bool _rightMouseDown;

    public DouyinController(RemoteSettings settings)
    {
        _settings = settings;
    }

    public void ReleaseMouseButtons()
    {
        lock (_mouseLock)
        {
            ReleaseMouseButtonsLocked();
        }
    }

    private void ReleaseMouseButtonsLocked()
    {
        try
        {
            if (_leftMouseDown)
            {
                Native.SendMouseButton(false, false);
                _leftMouseDown = false;
            }
            if (_rightMouseDown)
            {
                Native.SendMouseButton(true, false);
                _rightMouseDown = false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("松开全局鼠标按键失败：" + ex.Message);
        }
    }

    public TargetWindow? FindDouyinWindow()
    {
        var pidNames = new Dictionary<uint, string>();
        List<TargetWindow> found = new();

        Native.EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!Native.IsWindowVisible(hwnd)) return true;
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0 || pid == (uint)Environment.ProcessId) return true;
                if (!pidNames.TryGetValue(pid, out string? processName))
                {
                    try
                    {
                        using Process process = Process.GetProcessById((int)pid);
                        processName = process.ProcessName;
                    }
                    catch
                    {
                        processName = string.Empty;
                    }
                    pidNames[pid] = processName;
                }

                // Desktop app only. A browser's process name can never pass this check.
                if (!string.Equals(processName, "douyin", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string title = Native.GetWindowTitle(hwnd);
                bool iconic = Native.IsIconic(hwnd);
                Native.GetWindowRect(hwnd, out Native.RECT rect);
                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (!iconic)
                {
                    if (width < 480 || height < 360) return true;
                }
                else
                {
                    Native.GetClientRect(hwnd, out Native.RECT client);
                    width = client.Right - client.Left;
                    height = client.Bottom - client.Top;
                }
                if (width <= 0 || height <= 0) return true;
                found.Add(new TargetWindow(hwnd, pid, title, iconic, width, height));
            }
            catch
            {
                // A window can disappear during enumeration.
            }
            return true;
        }, IntPtr.Zero);

        if (found.Count == 0) return null;
        IntPtr foreground = Native.GetForegroundWindow();
        return found
            .OrderByDescending(w => Score(w, w.Handle == foreground))
            .First();
    }

    private static int Score(TargetWindow window, bool foreground)
    {
        int score = foreground ? 200 : 0;
        if (window.Title == "抖音") score += 120;
        else if (window.Title.Contains("抖音", StringComparison.Ordinal)) score += 70;
        else if (window.Title.Length == 0) score += 20;
        if (!window.IsMinimized) score += 20;
        score += Math.Min(20, (window.Width * window.Height) / 150000);
        return score;
    }

    public async Task<CommandOutcome> ExecuteAsync(string rawCommand)
    {
        if (!Protocol.TryNormalize(rawCommand, out RemoteCommand command))
        {
            return CommandOutcome.Fail("未知指令", "未知指令");
        }
        if (command.WireName == "PING")
        {
            return CommandOutcome.Ok(command.DisplayName);
        }
        if (command.WireName == "MOUSE_STATUS")
        {
            return CommandOutcome.Ok("全局鼠标已开启");
        }
        if (command.WireName.StartsWith("MOUSE_", StringComparison.Ordinal))
        {
            return ExecuteMouseCore(command);
        }

        await _actionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() => ExecuteCore(command)).ConfigureAwait(false);
            return CommandOutcome.Ok(command.DisplayName);
        }
        catch (RemoteActionException ex)
        {
            return CommandOutcome.Fail(command.DisplayName, ex.Message);
        }
        catch (Exception ex)
        {
            AppLog.Write($"执行 {command.WireName} 时发生异常：{ex}");
            return CommandOutcome.Fail(command.DisplayName, "电脑端执行失败，请查看电脑端日志");
        }
        finally
        {
            _actionGate.Release();
        }
    }

    private CommandOutcome ExecuteMouseCore(RemoteCommand command)
    {
        lock (_mouseLock)
        {
            if (command.WireName == "MOUSE_UP")
            {
                ReleaseButton(command.Argument, sendRelease: true);
                return CommandOutcome.Ok(command.DisplayName);
            }
            try
            {
                switch (command.WireName)
                {
                    case "MOUSE_MOVE":
                    {
                        string[] parts = (command.Argument ?? "").Split(' ');
                        int dx = int.Parse(parts[0], CultureInfo.InvariantCulture);
                        int dy = int.Parse(parts[1], CultureInfo.InvariantCulture);
                        Native.SendMouseMoveRelative(dx, dy);
                        break;
                    }
                    case "MOUSE_WHEEL":
                        Native.SendMouseWheelDelta(int.Parse(command.Argument ?? "0", CultureInfo.InvariantCulture));
                        break;
                    case "MOUSE_CLICK":
                        if (command.Argument == "right")
                        {
                            Native.SendMouseButton(true, true);
                            Thread.Sleep(40);
                            Native.SendMouseButton(true, false);
                        }
                        else if (command.Argument == "double")
                        {
                            for (int i = 0; i < 2; i++)
                            {
                                Native.SendMouseButton(false, true);
                                Thread.Sleep(40);
                                Native.SendMouseButton(false, false);
                                if (i == 0) Thread.Sleep(90);
                            }
                        }
                        else
                        {
                            Native.SendMouseButton(false, true);
                            Thread.Sleep(40);
                            Native.SendMouseButton(false, false);
                        }
                        break;
                    case "MOUSE_DOWN":
                        if (command.Argument == "left" && !_leftMouseDown)
                        {
                            Native.SendMouseButton(false, true);
                            _leftMouseDown = true;
                        }
                        else if (command.Argument == "right" && !_rightMouseDown)
                        {
                            Native.SendMouseButton(true, true);
                            _rightMouseDown = true;
                        }
                        break;
                    default:
                        return CommandOutcome.Fail(command.DisplayName, "不支持的鼠标指令");
                }
                return CommandOutcome.Ok(command.DisplayName);
            }
            catch (RemoteActionException ex)
            {
                return CommandOutcome.Fail(command.DisplayName, ex.Message);
            }
            catch (Exception ex)
            {
                AppLog.Write("执行鼠标指令失败：" + ex);
                return CommandOutcome.Fail(command.DisplayName, "电脑端执行鼠标操作失败");
            }
        }
    }

    private void ReleaseButton(string? button, bool sendRelease)
    {
        if (button == "left" && _leftMouseDown)
        {
            if (sendRelease) Native.SendMouseButton(false, false);
            _leftMouseDown = false;
        }
        else if (button == "right" && _rightMouseDown)
        {
            if (sendRelease) Native.SendMouseButton(true, false);
            _rightMouseDown = false;
        }
    }

    private void ExecuteCore(RemoteCommand command)
    {
        TargetWindow? target = FindDouyinWindow();
        if (command.WireName == "LAUNCH_DOUYIN")
        {
            if (target != null)
            {
                if (target.IsMinimized)
                {
                    ActivateWindow(target.Handle);
                    AppLog.Write("抖音电脑版已在托盘/最小化，已恢复窗口");
                }
                else
                {
                    AppLog.Write("抖音电脑版已经在运行，无需启动");
                }
                return;
            }
            LaunchResult launch = DouyinLauncher.LaunchAndWait(FindDouyinWindow);
            if (!launch.Success) throw new RemoteActionException(launch.Message);
            return;
        }

        bool windowOnly = command.WireName is "WINDOW_MINIMIZE" or "WINDOW_MAXIMIZE" or "WINDOW_CLOSE";
        if (target == null)
        {
            if (windowOnly)
            {
                throw new RemoteActionException("未找到抖音电脑版窗口，请先打开抖音电脑版");
            }
            AppLog.Write("未找到抖音窗口，尝试自动查找并启动抖音电脑版…");
            LaunchResult launched = DouyinLauncher.LaunchAndWait(FindDouyinWindow);
            if (!launched.Success) throw new RemoteActionException(launched.Message);
            target = launched.Window;
        }
        if (target == null)
        {
            throw new RemoteActionException("未找到抖音电脑版窗口，请先打开抖音电脑版");
        }

        ActivateWindow(target.Handle);
        switch (command.WireName)
        {
            case "SWIPE_UP":
                SendWheel(target, -Math.Abs(_settings.WheelDelta));
                break;
            case "SWIPE_DOWN":
                SendWheel(target, Math.Abs(_settings.WheelDelta));
                break;
            case "FEATURED":
            case "RECOMMEND":
            case "MESSAGES":
            case "FOLLOWING":
            case "FRIENDS":
            case "MINE":
                ClickNavigation(target, command.WireName);
                break;
            case "WINDOW_FULLSCREEN":
                ClickWindowFullscreen(target);
                break;
            case "TOGGLE_PLAY":
                TapKey(0x20); // Space toggles playback while the Douyin window is active.
                Thread.Sleep(_settings.ActionDelayMs);
                break;
            case "TOGGLE_LIKE":
                ClickReaction(target, "LIKE", "点赞");
                break;
            case "TOGGLE_COMMENT":
                ClickReaction(target, "COMMENT", "评论");
                break;
            case "TOGGLE_FAVORITE":
                ClickReaction(target, "FAVORITE", "收藏");
                break;
            case "TOGGLE_DANMAKU":
                ClickDanmakuToggle(target);
                break;
            case "VOLUME_UP":
                TapKey(0xAF); // Windows media volume up key.
                Thread.Sleep(_settings.ActionDelayMs);
                AppLog.Write("发送系统音量 + 键");
                break;
            case "VOLUME_DOWN":
                TapKey(0xAE); // Windows media volume down key.
                Thread.Sleep(_settings.ActionDelayMs);
                AppLog.Write("发送系统音量 − 键");
                break;
            case "SET_SPEED":
                if (string.IsNullOrWhiteSpace(command.Argument))
                {
                    throw new RemoteActionException("倍速参数无效，支持 0.75 / 1.0 / 1.25 / 1.5 / 1.75 / 2.0 / 3.0");
                }
                SetSpeed(target, command.Argument);
                break;
            case "WINDOW_MINIMIZE":
                Native.ShowWindow(target.Handle, Native.SW_MINIMIZE);
                Thread.Sleep(Math.Max(120, _settings.ActionDelayMs));
                AppLog.Write("已最小化抖音窗口");
                break;
            case "WINDOW_MAXIMIZE":
                Native.ShowWindow(target.Handle, Native.SW_MAXIMIZE);
                Thread.Sleep(Math.Max(150, _settings.ActionDelayMs));
                AppLog.Write("已最大化抖音窗口");
                break;
            case "WINDOW_CLOSE":
                if (!Native.PostMessage(target.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                {
                    throw new RemoteActionException("无法关闭抖音窗口，请重试");
                }
                Thread.Sleep(220);
                AppLog.Write("已向抖音窗口发送关闭请求（抖音按其托盘设置最小化/隐藏到托盘）");
                break;
            default:
                throw new RemoteActionException("这条指令暂不支持");
        }
    }

    private void SetSpeed(TargetWindow target, string speedText)
    {
        if (!double.TryParse(speedText, NumberStyles.Float, CultureInfo.InvariantCulture,
                out double speed)
            || !Protocol.SupportedSpeeds.Any(s => Math.Abs(s - speed) < 0.0001))
        {
            throw new RemoteActionException("倍速参数无效");
        }
        double scale = GetScale(target.Handle);
        Native.GetClientRect(target.Handle, out Native.RECT client);
        int width = client.Right - client.Left;
        int height = client.Bottom - client.Top;
        Native.POINT origin = new(0, 0);
        if (!Native.ClientToScreen(target.Handle, ref origin))
        {
            throw new RemoteActionException("无法定位抖音窗口");
        }

        Point button;
        if (DouyinOcrLocator.TryFindSpeedButton(target.Handle, scale, out Point foundButton))
        {
            button = foundButton;
            AppLog.Write($"OCR 自动定位倍速按钮：client=({button.X},{button.Y})");
        }
        else
        {
            button = new Point(
                width - (int)Math.Round(_settings.SpeedButtonRightOffset * scale),
                height - (int)Math.Round(_settings.SpeedButtonBottomOffset * scale));
            AppLog.Write($"OCR 未定位倍速按钮，使用校准坐标：client=({button.X},{button.Y})");
        }

        bool restore = Native.GetCursorPos(out Native.POINT previous);
        try
        {
            int bx = origin.X + button.X;
            int by = origin.Y + button.Y;
            if (!Native.SetCursorPos(bx, by))
            {
                throw new RemoteActionException("无法把鼠标移到倍速按钮");
            }
            // Douyin's compact bottom-bar labels need a short hover before the click.
            Thread.Sleep(150);
            Native.SendMouseClick(bx, by);
            bool found = false;
            bool menuOpen = false;
            Point option = Point.Empty;
            for (int attempt = 0; attempt < 3 && !found; attempt++)
            {
                Thread.Sleep(attempt == 0 ? 420 : 240);
                found = DouyinOcrLocator.TryFindSpeedOption(target.Handle, scale, speed,
                    button.X, button.Y, out option, out menuOpen);
            }
            if (!found)
            {
                // Close the popup (if any) by clicking the speed control again.
                Native.SetCursorPos(bx, by);
                Thread.Sleep(35);
                Native.SendMouseClick(bx, by);
                Thread.Sleep(100);
                throw new RemoteActionException(menuOpen
                    ? $"没有在倍速菜单里找到 {Protocol.FormatSpeed(speed)}，请重试"
                    : "没有打开抖音的倍速菜单，请确认抖音正在显示视频后重试");
            }

            int ox = origin.X + option.X;
            int oy = origin.Y + option.Y;
            Native.SetCursorPos(ox, oy);
            Thread.Sleep(35);
            Native.SendMouseClick(ox, oy);
            Thread.Sleep(_settings.ActionDelayMs);
            AppLog.Write($"已将抖音倍速设为 {Protocol.FormatSpeed(speed)}（选项位置 client=({option.X},{option.Y})）");
        }
        finally
        {
            if (restore) Native.SetCursorPos(previous.X, previous.Y);
        }
    }

    private void ClickReaction(TargetWindow target, string action, string label)
    {
        double scale = GetScale(target.Handle);
        Thread.Sleep(100);
        if (!DouyinOcrLocator.TryLocateReaction(target.Handle, action, scale, out Point located))
        {
            throw new RemoteActionException(
                $"没有在右侧识别到「{label}」按钮，请确认抖音正在显示视频且窗口没有被遮挡，然后重试");
        }
        AppLog.Write($"OCR 定位右侧「{label}」按钮：client=({located.X},{located.Y})");
        ClickClientAt(target, located.X, located.Y);
        Thread.Sleep(_settings.ActionDelayMs);
    }

    private void ClickDanmakuToggle(TargetWindow target)
    {
        double scale = GetScale(target.Handle);
        Thread.Sleep(100);
        Native.GetClientRect(target.Handle, out Native.RECT client);
        Point point;
        if (DouyinOcrLocator.TryLocateDanmakuToggle(target.Handle, scale, out Point located))
        {
            point = located;
            AppLog.Write($"OCR 定位弹幕开关：client=({located.X},{located.Y})");
        }
        else
        {
            point = new Point(
                (int)Math.Round(_settings.DanmakuX * scale),
                client.Bottom - client.Top - (int)Math.Round(_settings.DanmakuBottomOffset * scale));
            AppLog.Write($"OCR 未定位弹幕开关，使用 settings.json 校准坐标：client=({point.X},{point.Y})");
        }
        ClickClientAt(target, point.X, point.Y);
        Thread.Sleep(_settings.ActionDelayMs);
    }

    private void ClickNavigation(TargetWindow target, string action)
    {
        double scale = GetScale(target.Handle);
        Point located;
        // The left sidebar is the reliable indicator of normal-window layout. In
        // window-fullscreen mode it is absent, so exit fullscreen first (Esc is the
        // standard in-window-fullscreen exit key, independent of custom hotkeys).
        bool sidebarVisible = DouyinOcrLocator.TryLocate(target.Handle, "RECOMMEND", scale, out Point recommendPoint);
        for (int attempt = 0; attempt < 2 && !sidebarVisible; attempt++)
        {
            AppLog.Write($"快捷导航 {action}：左侧栏不可见（可能是窗口全屏），发送 Esc 退出后重试");
            TapKey(0x1B);
            Thread.Sleep(500);
            sidebarVisible = DouyinOcrLocator.TryLocate(target.Handle, "RECOMMEND", scale, out recommendPoint);
        }
        if (!sidebarVisible)
        {
            throw new RemoteActionException("未识别到左侧导航栏；已尝试退出窗口全屏，请手动退出全屏后重试");
        }
        if (action == "RECOMMEND")
        {
            AppLog.Write($"OCR 自动定位 RECOMMEND：client=({recommendPoint.X},{recommendPoint.Y})");
            ClickClientAt(target, recommendPoint.X, recommendPoint.Y);
            return;
        }
        if (DouyinOcrLocator.TryLocate(target.Handle, action, scale, out located))
        {
            AppLog.Write($"OCR 自动定位 {action}：client=({located.X},{located.Y})");
            ClickClientAt(target, located.X, located.Y);
            return;
        }

        AppLog.Write($"OCR 未定位 {action}，使用 settings.json 的校准坐标");
        Native.GetClientRect(target.Handle, out Native.RECT client);
        int width = client.Right - client.Left;
        int x;
        int y;
        switch (action)
        {
            case "FEATURED":
                x = (int)Math.Round(_settings.HomeX * scale);
                y = (int)Math.Round(_settings.HomeY * scale);
                break;
            case "MESSAGES":
                x = width - (int)Math.Round(_settings.MessagesRightOffset * scale);
                y = (int)Math.Round(_settings.MessagesY * scale);
                break;
            case "FOLLOWING":
                x = (int)Math.Round(_settings.FollowingX * scale);
                y = (int)Math.Round(_settings.FollowingY * scale);
                break;
            case "FRIENDS":
                x = (int)Math.Round(_settings.FriendsX * scale);
                y = (int)Math.Round(_settings.FriendsY * scale);
                break;
            case "MINE":
                x = (int)Math.Round(_settings.MineX * scale);
                y = (int)Math.Round(_settings.MineY * scale);
                break;
            default:
                throw new RemoteActionException("未知的导航按钮");
        }
        ClickClientAt(target, x, y);
    }

    private void ClickClientAt(TargetWindow target, int x, int y)
    {
        Native.GetClientRect(target.Handle, out Native.RECT client);
        int width = client.Right - client.Left;
        int height = client.Bottom - client.Top;
        if (x < 0 || y < 0 || x >= width || y >= height)
        {
            throw new RemoteActionException("抖音窗口尺寸不匹配，请先最大化抖音窗口");
        }
        Native.POINT origin = new(0, 0);
        if (!Native.ClientToScreen(target.Handle, ref origin))
        {
            throw new RemoteActionException("无法定位抖音窗口");
        }
        AppLog.Write($"点击导航：client=({x},{y}) clientSize={width}x{height} screen=({origin.X + x},{origin.Y + y})");
        ClickScreen(origin.X + x, origin.Y + y);
    }

    private void ClickWindowFullscreen(TargetWindow target)
    {
        // Douyin's video toolbar has two adjacent icons: "窗口全屏" (CSS fullscreen,
        // the second icon from the right) and "进入全屏" (rightmost). Click the former.
        // The same icon toggles back out, as requested. It is anchored to the bottom-right
        // of the client area, so offsets stay valid when the window is resized.
        double scale = GetScale(target.Handle);
        Native.GetClientRect(target.Handle, out Native.RECT client);
        int width = client.Right - client.Left;
        int height = client.Bottom - client.Top;
        int x = width - (int)Math.Round(_settings.WindowFullscreenRightOffset * scale);
        int y = height - (int)Math.Round(_settings.WindowFullscreenBottomOffset * scale);
        AppLog.Write($"点击窗口全屏按钮（再次点击同一按钮退出）：client=({x},{y})");
        ClickClientAt(target, x, y);
    }

    private void SendWheel(TargetWindow target, int delta)
    {
        Native.GetClientRect(target.Handle, out Native.RECT client);
        Native.POINT origin = new(0, 0);
        if (!Native.ClientToScreen(target.Handle, ref origin))
        {
            throw new RemoteActionException("无法定位抖音窗口");
        }

        int width = client.Right - client.Left;
        int height = client.Bottom - client.Top;
        int x = origin.X + (int)Math.Round(width * _settings.WheelXPercent);
        int y = origin.Y + (int)Math.Round(height * _settings.WheelYPercent);
        if (x < origin.X || y < origin.Y || x >= origin.X + width || y >= origin.Y + height)
        {
            throw new RemoteActionException("抖音窗口尺寸不匹配，请先最大化抖音窗口");
        }

        bool restore = Native.GetCursorPos(out Native.POINT previous);
        try
        {
            if (!Native.SetCursorPos(x, y))
            {
                throw new RemoteActionException("无法把指针移到抖音视频区域");
            }
            Thread.Sleep(35);
            Native.SendMouseWheel(x, y, delta);
            Thread.Sleep(_settings.ActionDelayMs);
        }
        finally
        {
            if (restore) Native.SetCursorPos(previous.X, previous.Y);
        }
    }

    private void ClickScreen(int x, int y)
    {
        bool restore = Native.GetCursorPos(out Native.POINT previous);
        try
        {
            if (!Native.SetCursorPos(x, y))
            {
                int error = Marshal.GetLastWin32Error();
                AppLog.Write($"SetCursorPos({x},{y}) 失败，Win32 错误 {error}");
                throw new RemoteActionException($"无法把鼠标移到抖音导航按钮（坐标 {x},{y}，错误 {error}）");
            }
            Thread.Sleep(35);
            Native.SendMouseClick(x, y);
            Thread.Sleep(_settings.ActionDelayMs);
        }
        finally
        {
            if (restore) Native.SetCursorPos(previous.X, previous.Y);
        }
    }

    private void TapKey(ushort virtualKey)
    {
        Native.SendKey(virtualKey, keyUp: false);
        Thread.Sleep(25);
        Native.SendKey(virtualKey, keyUp: true);
    }

    private double GetScale(IntPtr hwnd)
    {
        if (_settings.DpiScaleOverride > 0)
        {
            return _settings.DpiScaleOverride;
        }
        try
        {
            uint dpi = Native.GetDpiForWindow(hwnd);
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    private void ActivateWindow(IntPtr hwnd)
    {
        if (!Native.IsWindow(hwnd))
        {
            throw new RemoteActionException("抖音窗口已关闭，请重新打开");
        }
        if (Native.IsIconic(hwnd))
        {
            Native.ShowWindow(hwnd, Native.SW_RESTORE);
            Thread.Sleep(180);
        }
        if (!Native.IsWindowVisible(hwnd))
        {
            throw new RemoteActionException("抖音窗口当前不可见");
        }
        if (Native.GetForegroundWindow() == hwnd) return;

        uint currentThread = Native.GetCurrentThreadId();
        IntPtr foreground = Native.GetForegroundWindow();
        List<uint> threads = new();
        if (foreground != IntPtr.Zero)
        {
            uint fgThread = Native.GetWindowThreadProcessId(foreground, out _);
            if (fgThread != 0 && fgThread != currentThread) threads.Add(fgThread);
        }
        uint targetThread = Native.GetWindowThreadProcessId(hwnd, out _);
        if (targetThread != 0 && targetThread != currentThread && !threads.Contains(targetThread))
        {
            threads.Add(targetThread);
        }

        List<uint> attached = new();
        try
        {
            foreach (uint thread in threads)
            {
                if (Native.AttachThreadInput(currentThread, thread, true)) attached.Add(thread);
            }
            Native.BringWindowToTop(hwnd);
            Native.SetForegroundWindow(hwnd);
            WaitForForeground(hwnd, 280);
            if (Native.GetForegroundWindow() != hwnd)
            {
                // Tapping Alt releases Windows' foreground lock in the usual case.
                TapKey(0x12);
                Native.SetForegroundWindow(hwnd);
                Thread.Sleep(80);
            }
            if (Native.GetForegroundWindow() != hwnd)
            {
                // Restoring an already-visible window is a reliable final fallback.
                Native.ShowWindow(hwnd, Native.SW_MINIMIZE);
                Thread.Sleep(45);
                Native.ShowWindow(hwnd, Native.SW_RESTORE);
                Thread.Sleep(220);
                Native.SetForegroundWindow(hwnd);
            }
        }
        finally
        {
            foreach (uint thread in attached)
            {
                Native.AttachThreadInput(currentThread, thread, false);
            }
        }

        if (Native.GetForegroundWindow() != hwnd)
        {
            throw new RemoteActionException("无法将抖音窗口切到前台，请手动点一下抖音窗口");
        }
        Thread.Sleep(_settings.ActivationDelayMs);
    }

    private static void WaitForForeground(IntPtr hwnd, int timeoutMs)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            if (Native.GetForegroundWindow() == hwnd) return;
            Thread.Sleep(15);
        }
    }
}

internal static class Native
{
    internal const int SW_MINIMIZE = 6;
    internal const int SW_MAXIMIZE = 3;
    internal const int SW_RESTORE = 9;
    internal const int WM_CLOSE = 0x0010;

    internal delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;

        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    private const uint INPUT_MOUSE = 0;
    private const uint INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool BringWindowToTop(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AttachThreadInput(uint attachThread, uint attachToThread, bool attach);

    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    internal static string GetWindowTitle(IntPtr hwnd)
    {
        int length = GetWindowTextLength(hwnd);
        if (length <= 0) return string.Empty;
        StringBuilder builder = new(length + 1);
        GetWindowText(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    internal static void SendMouseClick(int x, int y)
    {
        INPUT[] down =
        {
            new() { type = INPUT_MOUSE, mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN } },
        };
        uint sentDown = SendInput(1, down, Marshal.SizeOf<INPUT>());
        if (sentDown != 1)
        {
            throw new RemoteActionException("电脑拒绝了点击输入，请重试");
        }
        Thread.Sleep(45);
        INPUT[] up =
        {
            new() { type = INPUT_MOUSE, mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP } },
        };
        uint sentUp = SendInput(1, up, Marshal.SizeOf<INPUT>());
        if (sentUp != 1)
        {
            throw new RemoteActionException("电脑拒绝了点击输入，请重试");
        }
    }

    internal static void SendMouseWheel(int x, int y, int delta)
    {
        INPUT[] inputs =
        {
            new()
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_WHEEL, mouseData = unchecked((uint)delta) },
            },
        };
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        if (sent != inputs.Length)
        {
            throw new RemoteActionException("电脑拒绝了滚轮输入，请重试");
        }
    }

    private static void SendMouseRaw(int dx, int dy, uint mouseData, uint flags)
    {
        INPUT[] inputs =
        {
            new()
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = mouseData, dwFlags = flags },
            },
        };
        uint sent = SendInput(1, inputs, Marshal.SizeOf<INPUT>());
        if (sent != 1)
        {
            throw new RemoteActionException("电脑拒绝了鼠标输入；如果目标窗口是管理员权限，请也用管理员身份运行抖控");
        }
    }

    internal static void SendMouseMoveRelative(int dx, int dy) =>
        SendMouseRaw(dx, dy, 0, MOUSEEVENTF_MOVE);

    internal static void SendMouseButton(bool right, bool up) =>
        SendMouseRaw(0, 0, 0, right
            ? (up ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP)
            : (up ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP));

    internal static void SendMouseWheelDelta(int delta) =>
        SendMouseRaw(0, 0, unchecked((uint)delta), MOUSEEVENTF_WHEEL);

    internal static void SendKey(ushort virtualKey, bool keyUp)
    {
        // Chromium/Douyin ignores virtual-key-only SendInput records on some systems
        // when no scan code is present. Provide both virtual-key and hardware scan code
        // so letter shortcuts (Z / X / C) work in the Chromium-based Douyin window.
        uint flags = keyUp ? KEYEVENTF_KEYUP : 0;
        uint scan;
        if (virtualKey is 0xAE or 0xAF)
        {
            // VK_VOLUME_DOWN / VK_VOLUME_UP are extended keys. Without the extended-key
            // flag their scan codes (0x2E / 0x30) are interpreted as C / B, which would
            // trigger Douyin's favorite / danmaku shortcuts. Send media keys as proper
            // extended keys with scan code 0 so they only change Windows system volume.
            scan = 0;
            flags |= KEYEVENTF_EXTENDEDKEY;
        }
        else
        {
            scan = MapVirtualKey(virtualKey, 0);
        }
        keybd_event((byte)virtualKey, (byte)scan, flags, UIntPtr.Zero);
    }
}
