using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace DouyinPcRemote;

/// <summary>
/// Reads Douyin's Chromium accessibility tree. Buttons are found by semantic name or
/// by their stable position in the right-rail count column; no screenshot/OCR/DPI pixel
/// guessing is involved. Coordinates returned are client coordinates for the current
/// live control, so resize and DPI changes are handled automatically by UI Automation.
/// </summary>
internal static class DouyinUiaUi
{
    private sealed record Row(AutomationElement Element, RectangleF Rect)
    {
        public float CenterX => Rect.X + Rect.Width / 2;
        public float CenterY => Rect.Y + Rect.Height / 2;
    }

    public static bool TryLocateNavigation(IntPtr hwnd, string action, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || !c.IsEnabled) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 4 || r.Height < 4) continue;
                    float cx = r.X + r.Width / 2;
                    float cy = r.Y + r.Height / 2;
                    bool isMessage = action == "MESSAGES";
                    if (isMessage)
                    {
                        if (c.ControlType != ControlType.ListItem && c.ControlType != ControlType.Hyperlink) continue;
                        if (!Regex.IsMatch(c.Name ?? "", @"^消息\s*\d*$")) continue;
                        if (cx < origin.X + client.Width * 0.65 || cy > origin.Y + client.Height * 0.18) continue;
                    }
                    else
                    {
                        if (c.ControlType != ControlType.Hyperlink) continue;
                        if (!MatchesNavName(c.Name, action)) continue;
                        if (cx < origin.X || cx > origin.X + client.Width * 0.25 ||
                            cy < origin.Y || cy > origin.Y + client.Height * 0.55) continue;
                    }
                    int sx = (int)Math.Round(cx);
                    int sy = (int)Math.Round(cy);
                    clientPoint = new Point(sx - origin.X, sy - origin.Y);
                    return true;
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 导航读取失败：" + ex.Message);
        }
        return false;
    }

    private static bool MatchesNavName(string? name, string action)
    {
        name ??= "";
        return action switch
        {
            "FEATURED" => name is "精选" or "首页",
            "RECOMMEND" => name == "推荐",
            "FOLLOWING" => name == "关注",
            "FRIENDS" => Regex.IsMatch(name, @"^朋友\s*\d*$"),
            "MINE" => name == "我的",
            _ => false,
        };
    }

    /// <summary>
    /// Douyin keeps hidden sidebar links in its UIA tree in window-fullscreen. The
    /// danmaku input, however, moves left by the sidebar width when the sidebar is
    /// hidden (normal: ~435 logical px from client left, fullscreen: ~275 at 100%).
    /// Returns false when the page has no danmaku input to use as a marker.
    /// </summary>
    public static bool TryIsSidebarVisible(IntPtr hwnd, double dpiScale, out bool visible)
    {
        visible = false;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            AutomationElement? edit = root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, "发一条友好的弹幕吧"));
            if (edit == null) return false;
            AutomationElement.AutomationElementInformation c = edit.Current;
            RectangleF r = ToRectangle(c.BoundingRectangle);
            if (r.Width < 4 || r.Height < 4) return false;
            // Normal layout: input left is about 35% of client width; when the
            // sidebar is hidden in window-fullscreen it moves left to about 26-27%.
            // Use a width-relative boundary so maximized 1920 and narrower windows
            // are both detected correctly.
            visible = r.X - origin.X >= client.Width * 0.31;
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 状态读取失败：" + ex.Message);
            return false;
        }
    }

    public static bool TryInvokeReaction(IntPtr hwnd, string action)
    {
        return TryFindReaction(hwnd, action, out AutomationElement? target, out _) &&
               target != null && TryInvoke(target);
    }

    public static bool TryLocateReaction(IntPtr hwnd, string action, out Point clientPoint) =>
        TryFindReaction(hwnd, action, out _, out clientPoint);

    private static bool TryFindReaction(IntPtr hwnd, string action,
        out AutomationElement? targetElement, out Point clientPoint)
    {
        targetElement = null;
        clientPoint = Point.Empty;
        int index = action switch { "LIKE" => 0, "COMMENT" => 1, "FAVORITE" => 2, _ => -1 };
        if (index < 0) return false;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            var rows = new List<Row>();
            var textCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, textCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || string.IsNullOrWhiteSpace(c.Name) ||
                        !Regex.IsMatch(c.Name.Trim(), @"^\d[\d,\.]*万?$")) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    float cx = r.X + r.Width / 2;
                    float cy = r.Y + r.Height / 2;
                    if (r.Width < 4 || r.Width > 120 || r.Height < 4 || r.Height > 42) continue;
                    if (cx < origin.X + client.Width * 0.45 || cx > origin.X + client.Width) continue;
                    if (cy < origin.Y + client.Height * 0.24 || cy > origin.Y + client.Height * 0.93) continue;
                    rows.Add(new Row(element, r));
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
            }

            var clusters = new List<List<Row>>();
            foreach (Row row in rows.OrderBy(r => r.CenterX))
            {
                List<Row>? cluster = clusters.FirstOrDefault(c =>
                    Math.Abs(c.Average(r => r.CenterX) - row.CenterX) <= 12);
                if (cluster == null)
                {
                    cluster = new List<Row>();
                    clusters.Add(cluster);
                }
                cluster.Add(row);
            }
            List<Row>? best = null;
            foreach (List<Row> cluster in clusters)
            {
                List<Row> ys = cluster.OrderBy(r => r.CenterY).ToList();
                for (int i = 0; i + 3 < ys.Count; i++)
                {
                    float g1 = ys[i + 1].CenterY - ys[i].CenterY;
                    float g2 = ys[i + 2].CenterY - ys[i + 1].CenterY;
                    float g3 = ys[i + 3].CenterY - ys[i + 2].CenterY;
                    if (g1 < 30 || g2 < 30 || g3 < 30) continue;
                    float max = Math.Max(g1, Math.Max(g2, g3));
                    float min = Math.Min(g1, Math.Min(g2, g3));
                    if (max - min <= max * 0.38f) { best = ys.GetRange(i, 4); break; }
                }
                if (best != null) break;
            }
            if (best == null) return false;

            AutomationElement node = best[index].Element;
            AutomationElement target = node;
            for (int depth = 0; depth < 4; depth++)
            {
                AutomationElement? parent = TreeWalker.RawViewWalker.GetParent(node);
                if (parent == null) break;
                RectangleF pr = ToRectangle(parent.Current.BoundingRectangle);
                if (pr.Width >= 24 && pr.Height >= 50 && pr.Height <= 140)
                {
                    target = parent;
                    break;
                }
                node = parent;
            }
            RectangleF tr = ToRectangle(target.Current.BoundingRectangle);
            if (tr.Width < 8 || tr.Height < 8) return false;
            int sx = (int)Math.Round(tr.X + tr.Width / 2);
            int sy = (int)Math.Round(tr.Y + tr.Height * 0.33f);
            clientPoint = new Point(sx - origin.X, sy - origin.Y);
            targetElement = target;
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 互动按钮读取失败：" + ex.Message);
            return false;
        }
    }

    public static bool TryLocateDanmakuToggle(IntPtr hwnd, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            AutomationElement? container = null;
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (!c.IsOffscreen && (c.ClassName ?? "").Contains("danmakuContainer", StringComparison.OrdinalIgnoreCase))
                    {
                        container = element;
                        break;
                    }
                }
                catch (ElementNotAvailableException) { }
            }
            if (container == null) return false;
            float bestX = float.MaxValue, bestY = 0;
            foreach (AutomationElement element in container.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 16 || r.Width > 36 || r.Height < 16 || r.Height > 36) continue;
                    float centerX = r.X + r.Width / 2;
                    if (centerX < bestX)
                    {
                        bestX = centerX;
                        bestY = r.Y + r.Height / 2;
                    }
                }
                catch (ElementNotAvailableException) { }
            }
            if (bestX == float.MaxValue) return false;
            clientPoint = new Point((int)Math.Round(bestX) - origin.X, (int)Math.Round(bestY) - origin.Y);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 弹幕开关读取失败：" + ex.Message);
            return false;
        }
    }

    public static bool TryLocateWindowFullscreen(IntPtr hwnd, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || (c.ClassName ?? "").IndexOf("xgplayer-page-full-screen",
                            StringComparison.OrdinalIgnoreCase) < 0) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 12 || r.Height < 12) continue;
                    clientPoint = new Point(
                        (int)Math.Round(r.X + r.Width / 2) - origin.X,
                        (int)Math.Round(r.Y + r.Height / 2) - origin.Y);
                    return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 窗口全屏按钮读取失败：" + ex.Message);
        }
        return false;
    }

    public static bool TryLocateSpeedButton(IntPtr hwnd, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out _, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || (c.ClassName ?? "").IndexOf("xgplayer-playback-setting",
                            StringComparison.OrdinalIgnoreCase) < 0) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 8 || r.Height < 8) continue;
                    clientPoint = new Point(
                        (int)Math.Round(r.X + r.Width / 2) - origin.X,
                        (int)Math.Round(r.Y + r.Height / 2) - origin.Y);
                    return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 倍速按钮读取失败：" + ex.Message);
        }
        return false;
    }

    public static bool TryLocateSpeedOption(IntPtr hwnd, double speed, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out _, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            string wanted = Protocol.FormatSpeed(speed);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || (c.ClassName ?? "").IndexOf("xgplayer-playratio-item",
                            StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var texts = element.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                    var label = new System.Text.StringBuilder();
                    foreach (AutomationElement text in texts)
                    {
                        try { label.Append((text.Current.Name ?? "").Trim()); }
                        catch (ElementNotAvailableException) { }
                    }
                    if (!string.Equals(label.ToString().Replace(" ", ""), wanted,
                            StringComparison.OrdinalIgnoreCase)) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 8 || r.Height < 8) continue;
                    clientPoint = new Point(
                        (int)Math.Round(r.X + r.Width / 2) - origin.X,
                        (int)Math.Round(r.Y + r.Height / 2) - origin.Y);
                    return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 倍速选项读取失败：" + ex.Message);
        }
        return false;
    }

    public static bool TryLocatePlayPause(IntPtr hwnd, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || !string.Equals(c.ClassName?.Trim(), "xgplayer-play",
                            StringComparison.OrdinalIgnoreCase)) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 16 || r.Height < 16 || r.Width > 100 || r.Height > 100) continue;
                    int cx = (int)Math.Round(r.X + r.Width / 2) - origin.X;
                    int cy = (int)Math.Round(r.Y + r.Height / 2) - origin.Y;
                    if (cx < 0 || cy < 0 || cx >= client.Width || cy >= client.Height) continue;
                    clientPoint = new Point(cx, cy);
                    return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 播放按钮读取失败：" + ex.Message);
        }
        return false;
    }

    public static bool TryLocateVideoAreaCenter(IntPtr hwnd, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            if (!TryGetClient(hwnd, out Rectangle client, out POINT origin)) return false;
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            double bestArea = 0;
            float bestX = 0, bestY = 0;
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen) continue;
                    string[] tokens = (c.ClassName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (!tokens.Contains("xgplayer")) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < client.Width * 0.5f || r.Height < client.Height * 0.4f) continue;
                    double area = (double)r.Width * r.Height;
                    if (area <= bestArea) continue;
                    float cx = r.X + r.Width / 2;
                    float cy = r.Y + r.Height / 2;
                    float localX = cx - origin.X, localY = cy - origin.Y;
                    if (localX < 0 || localY < 0 || localX >= client.Width || localY >= client.Height) continue;
                    bestArea = area;
                    bestX = localX;
                    bestY = localY;
                }
                catch (ElementNotAvailableException) { }
            }
            if (bestArea <= 0) return false;
            clientPoint = new Point((int)Math.Round(bestX), (int)Math.Round(bestY));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 视频区域读取失败：" + ex.Message);
            return false;
        }
    }

    private static bool TryInvoke(AutomationElement element)
    {
        try
        {
            ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            return true;
        }
        catch (Exception) { return false; }
    }

    public static bool TryCloseMessages(IntPtr hwnd)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || (c.ClassName ?? "").IndexOf("closeImPage",
                            StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (TryInvoke(element)) return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex) { AppLog.Write("UIA 关闭消息 Invoke 失败：" + ex.Message); }
        return false;
    }

    public static bool TryInvokeNavigation(IntPtr hwnd, string action)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            AutomationElement? fallback = null;
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.ControlType != ControlType.Hyperlink || !MatchesNavName(c.Name, action)) continue;
                    // Do not use visibility/coordinates: InvokePattern sends the control's
                    // own action, so it also works when the sidebar is hidden/fullscreen.
                    if (!c.IsOffscreen && TryInvoke(element)) return true;
                    fallback ??= element;
                }
                catch (ElementNotAvailableException) { }
            }
            return fallback != null && TryInvoke(fallback);
        }
        catch (Exception ex)
        {
            AppLog.Write("UIA 导航 Invoke 失败：" + ex.Message);
            return false;
        }
    }

    public static bool TryInvokePlayPause(IntPtr hwnd)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || !string.Equals(c.ClassName?.Trim(), "xgplayer-play",
                            StringComparison.OrdinalIgnoreCase)) continue;
                    if (TryInvoke(element)) return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex) { AppLog.Write("UIA 播放 Invoke 失败：" + ex.Message); }
        return false;
    }

    public static bool TryInvokeWindowFullscreen(IntPtr hwnd)
    {
        return TryInvokeVisibleByClass(hwnd, "xgplayer-page-full-screen");
    }

    private static bool TryInvokeVisibleByClass(IntPtr hwnd, string classPart)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (!c.IsOffscreen && (c.ClassName ?? "").IndexOf(classPart,
                            StringComparison.OrdinalIgnoreCase) >= 0 && TryInvoke(element)) return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex) { AppLog.Write("UIA 控件 Invoke 失败：" + ex.Message); }
        return false;
    }

    public static bool TryInvokeSpeedOption(IntPtr hwnd, double speed)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            string wanted = Protocol.FormatSpeed(speed);
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen || (c.ClassName ?? "").IndexOf("xgplayer-playratio-item",
                            StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var texts = element.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                    var label = new System.Text.StringBuilder();
                    foreach (AutomationElement text in texts)
                    {
                        try { label.Append((text.Current.Name ?? "").Trim()); }
                        catch (ElementNotAvailableException) { }
                    }
                    if (string.Equals(label.ToString().Replace(" ", ""), wanted,
                            StringComparison.OrdinalIgnoreCase) && TryInvoke(element)) return true;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        catch (Exception ex) { AppLog.Write("UIA 倍速选项 Invoke 失败：" + ex.Message); }
        return false;
    }

    public static bool TryInvokeDanmakuToggle(IntPtr hwnd)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            AutomationElement? container = null;
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (!c.IsOffscreen && (c.ClassName ?? "").IndexOf("danmakuContainer",
                            StringComparison.OrdinalIgnoreCase) >= 0) { container = element; break; }
                }
                catch (ElementNotAvailableException) { }
            }
            if (container == null) return false;
            AutomationElement? best = null;
            float bestX = float.MaxValue;
            foreach (AutomationElement element in container.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                try
                {
                    AutomationElement.AutomationElementInformation c = element.Current;
                    if (c.IsOffscreen) continue;
                    RectangleF r = ToRectangle(c.BoundingRectangle);
                    if (r.Width < 16 || r.Width > 36 || r.Height < 16 || r.Height > 36) continue;
                    float cx = r.X + r.Width / 2;
                    if (cx < bestX && element.TryGetCurrentPattern(InvokePattern.Pattern, out _))
                    {
                        bestX = cx;
                        best = element;
                    }
                }
                catch (ElementNotAvailableException) { }
            }
            return best != null && TryInvoke(best);
        }
        catch (Exception ex) { AppLog.Write("UIA 弹幕 Invoke 失败：" + ex.Message); return false; }
    }

    private static bool TryGetClient(IntPtr hwnd, out Rectangle client, out POINT origin)
    {
        if (!GetClientRect(hwnd, out RECT rc)) { client = Rectangle.Empty; origin = new POINT(); return false; }
        client = new Rectangle(0, 0, rc.Right - rc.Left, rc.Bottom - rc.Top);
        origin = new POINT();
        if (!ClientToScreen(hwnd, ref origin) || client.Width < 320 || client.Height < 240) return false;
        return true;
    }

    private static RectangleF ToRectangle(dynamic r) =>
        r.IsEmpty ? new RectangleF((float)r.X, (float)r.Y, 0, 0)
            : new RectangleF((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
}
