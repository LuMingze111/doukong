using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace DouyinPcRemote;

/// <summary>
/// Locates Douyin's Chinese navigation labels at runtime using Windows' built-in OCR.
/// The window is captured from the screen after it has been activated. Sidebar and right
/// header areas are upscaled 3x, which makes the 14 px UI labels reliably readable.
/// If OCR or the language pack is unavailable, the controller falls back to configurable
/// calibration coordinates in settings.json.
/// </summary>
internal static class DouyinOcrLocator
{
    private static readonly Dictionary<string, string[]> Labels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["FEATURED"] = new[] { "精选", "首页" },
            ["RECOMMEND"] = new[] { "推荐" },
            ["MESSAGES"] = new[] { "消息" },
            ["FOLLOWING"] = new[] { "关注" },
            ["FRIENDS"] = new[] { "朋友" },
            ["MINE"] = new[] { "我的" },
        };

    private static bool _unavailableLogged;

    internal sealed record OcrToken(string Text, RectangleF Rect);

    public static bool TryLocate(IntPtr hwnd, string action, double dpiScale, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        if (!Labels.TryGetValue(action, out string[]? labels))
        {
            return false;
        }
        bool sidebar = action != "MESSAGES";

        try
        {
            // Let the just-activated window repaint its header and sidebar before grabbing.
            Thread.Sleep(160);
            Native.GetClientRect(hwnd, out Native.RECT rc);
            int clientW = rc.Right - rc.Left;
            int clientH = rc.Bottom - rc.Top;
            if (clientW < 640 || clientH < 360) return false;

            OcrEngine? engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"))
                                ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                if (!_unavailableLogged)
                {
                    _unavailableLogged = true;
                    AppLog.Write("未安装中文 OCR 语言包，导航将使用 settings.json 中的校准坐标");
                }
                return false;
            }

            Native.POINT origin = new(0, 0);
            if (!Native.ClientToScreen(hwnd, ref origin)) return false;
            Rectangle region;
            if (sidebar)
            {
                int w = Math.Min(clientW, Math.Max(160, (int)Math.Round(210 * dpiScale)));
                int h = Math.Min(clientH, Math.Max(220, (int)Math.Round(470 * dpiScale)));
                region = new Rectangle(0, 0, w, h);
            }
            else
            {
                int w = Math.Min(clientW, Math.Max(240, (int)Math.Round(400 * dpiScale)));
                int h = Math.Min(clientH, Math.Max(60, (int)Math.Round(90 * dpiScale)));
                region = new Rectangle(clientW - w, 0, w, h);
            }

            using Bitmap? screen = Capture(origin.X, origin.Y, clientW, clientH);
            if (screen == null) return false;
            using Bitmap crop = screen.Clone(region, PixelFormat.Format32bppArgb);

            const int factor = 3;
            using Bitmap enlarged = new(region.Width * factor, region.Height * factor,
                PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(enlarged))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(crop, new Rectangle(0, 0, enlarged.Width, enlarged.Height));
            }

            OcrResult result = RunOcrAsync(engine, enlarged).GetAwaiter().GetResult();
            foreach (string label in labels)
            {
                PointF? match = FindLabel(result, label);
                if (match == null) continue;
                int x = region.X + (int)Math.Round(match.Value.X / factor);
                int y = region.Y + (int)Math.Round(match.Value.Y / factor);
                // Guard against video captions that happen to contain a navigation word.
                bool accepted = sidebar
                    ? x >= 20 * dpiScale && x <= 155 * dpiScale && y >= 55 * dpiScale && y <= 380 * dpiScale
                    : x >= clientW - 390 * dpiScale && y >= 8 * dpiScale && y <= 75 * dpiScale;
                if (!accepted) continue;
                clientPoint = new Point(x, y);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR 定位失败（改用校准坐标）：" + ex.Message);
            return false;
        }
    }

    private static Bitmap? Capture(int screenX, int screenY, int width, int height)
    {
        try
        {
            Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
            using Graphics graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(screenX, screenY, 0, 0, new Size(width, height),
                CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch (Exception ex)
        {
            AppLog.Write("截取抖音窗口区域失败：" + ex.Message);
            return null;
        }
    }

    public static bool TryFindSpeedButton(IntPtr hwnd, double dpiScale, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            Native.GetClientRect(hwnd, out Native.RECT rc);
            int clientW = rc.Right - rc.Left;
            int clientH = rc.Bottom - rc.Top;
            List<OcrToken>? tokens = ReadBottomRightTokens(hwnd, dpiScale, 520, 120,
                clientW, clientH);
            if (tokens == null) return false;
            OcrToken? best = null;
            foreach (OcrToken token in tokens)
            {
                string lower = token.Text.ToLowerInvariant().Replace('×', 'x');
                bool isSpeed = lower == "倍速" || Regex.IsMatch(lower, @"^\d+(?:\.\d+)?x$");
                if (!isSpeed) continue;
                if (token.Rect.Y < clientH - 85 * dpiScale) continue;
                if (token.Rect.X < clientW - 500 * dpiScale) continue;
                if (best == null || token.Rect.Y > best.Rect.Y) best = token;
            }
            if (best == null) return false;
            clientPoint = new Point((int)Math.Round(best.Rect.X + best.Rect.Width / 2),
                (int)Math.Round(best.Rect.Y + best.Rect.Height / 2));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR 查找倍速按钮失败：" + ex.Message);
            return false;
        }
    }

    public static bool TryFindSpeedOption(IntPtr hwnd, double dpiScale, double speed,
        int anchorX, int anchorY, out Point clientPoint, out bool menuOpen)
    {
        clientPoint = Point.Empty;
        menuOpen = false;
        try
        {
            Native.GetClientRect(hwnd, out Native.RECT rc);
            int clientW = rc.Right - rc.Left;
            int clientH = rc.Bottom - rc.Top;
            List<OcrToken>? tokens = ReadBottomRightTokens(hwnd, dpiScale, 460, 620,
                clientW, clientH);
            if (tokens == null) return false;
            // Windows OCR often splits "0.75x" into separate words ("0", "．", "75x"),
            // and can read the dot-zero of "3.0x" as "℃" or split it into multiple
            // tokens. Group nearby words on the same menu row, then rebuild the rate.
            var menuTokens = tokens
                .Where(t => Math.Abs(t.Rect.X + t.Rect.Width / 2 - anchorX) <= 120 * dpiScale
                    && t.Rect.Y + t.Rect.Height / 2 > anchorY - 380 * dpiScale
                    && t.Rect.Y + t.Rect.Height / 2 < anchorY - 8 * dpiScale)
                .OrderBy(t => t.Rect.Y + t.Rect.Height / 2)
                .ThenBy(t => t.Rect.X)
                .ToList();
            var groups = new List<List<OcrToken>>();
            foreach (OcrToken token in menuTokens)
            {
                double cy = token.Rect.Y + token.Rect.Height / 2;
                var group = groups.FirstOrDefault(g =>
                    Math.Abs(g.Average(t => t.Rect.Y + t.Rect.Height / 2) - cy) <= 12 * dpiScale);
                if (group == null)
                {
                    group = new List<OcrToken>();
                    groups.Add(group);
                }
                group.Add(token);
            }

            List<(double Value, OcrToken Token)> rates = new();
            foreach (var group in groups)
            {
                group.Sort((a, b) => a.Rect.X.CompareTo(b.Rect.X));
                string lower = string.Concat(group.Select(t => t.Text)).ToLowerInvariant();
                lower = lower.Replace('×', 'x').Replace('．', '.').Replace('。', '.')
                    .Replace('，', '.').Replace(',', '.').Replace('·', '.')
                    .Replace("℃", ".0")
                    .Replace('o', '0').Replace('ı', '1');
                lower = Regex.Replace(lower, @"\.{2,}", ".");
                Match match = Regex.Match(lower, @"(\d+(?:\.\d+)?)x");
                if (!match.Success) continue;
                if (!double.TryParse(match.Groups[1].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double v)) continue;
                if (v < 0.5 || v > 4.0) continue;
                float left = group.Min(t => t.Rect.X);
                float top = group.Min(t => t.Rect.Y);
                float right = group.Max(t => t.Rect.Right);
                float bottom = group.Max(t => t.Rect.Bottom);
                rates.Add((v, new OcrToken(lower, new RectangleF(left, top,
                    right - left, bottom - top))));
            }
            int distinct = rates.Select(r => Math.Round(r.Value, 3)).Distinct().Count();
            // The popup can be open even when OCR only reads a couple of its small
            // labels; several words inside the popup band still prove it is visible.
            menuOpen = distinct >= 2 || menuTokens.Count >= 3;
            var chosen = rates.Where(r => Math.Abs(r.Value - speed) < 0.0001)
                .OrderBy(r => r.Token.Rect.Width * r.Token.Rect.Height)
                .FirstOrDefault();
            if (chosen.Token == null)
            {
                int index = Array.FindIndex(Protocol.SupportedSpeeds,
                    s => Math.Abs(s - speed) < 0.0001);
                if (menuOpen && index >= 0)
                {
                    // Stable fallback for OCR misses: the popup always lists the seven
                    // speeds in ascending order, 36px apart at 96 DPI, with 0.75x at
                    // anchorY - 261 and its centre ~4px left of the bottom-bar label.
                    clientPoint = new Point(
                        (int)Math.Round(anchorX - 4 * dpiScale),
                        (int)Math.Round(anchorY - 261 * dpiScale + index * 36 * dpiScale));
                    AppLog.Write("倍速菜单 OCR 未完整识别，按菜单位置选择 "
                        + Protocol.FormatSpeed(speed) + "：client=(" + clientPoint.X + "," + clientPoint.Y + ")");
                    return true;
                }
                AppLog.Write("倍速菜单 OCR 未找到目标：menuOpen=" + menuOpen
                    + " rates=[" + string.Join(",", rates.Select(r => r.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))) + "]"
                    + " tokens=[" + string.Join("|", menuTokens.Select(t => t.Text)) + "]");
                return false;
            }
            clientPoint = new Point((int)Math.Round(chosen.Token.Rect.X + chosen.Token.Rect.Width / 2),
                (int)Math.Round(chosen.Token.Rect.Y + chosen.Token.Rect.Height / 2));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR 查找倍速选项失败：" + ex.Message);
            return false;
        }
    }

    private sealed record OcrRow(float CenterX, float CenterY, float Top, string Text);

    /// <summary>
    /// Finds the like / comment / favorite button by reading the right-rail count labels
    /// (for example “6016”, “177”, “660”) and using the known offset from a count label
    /// to the icon directly above it. Works with a shifted rail (comments panel open).
    /// </summary>
    public static bool TryLocateReaction(IntPtr hwnd, string action, double dpiScale,
        out Point clientPoint)
    {
        clientPoint = Point.Empty;
        int index = action switch
        {
            "LIKE" => 0,
            "COMMENT" => 1,
            "FAVORITE" => 2,
            _ => -1,
        };
        if (index < 0) return false;
        try
        {
            Native.GetClientRect(hwnd, out Native.RECT rc);
            int w = rc.Right - rc.Left;
            int h = rc.Bottom - rc.Top;
            if (w < 640 || h < 360) return false;
            int regionWidth = Math.Min(w, Math.Max(360, (int)Math.Round(640 * dpiScale)));
            int narrowWidth = Math.Min(w, Math.Max(100, (int)Math.Round(150 * dpiScale)));
            int top = (int)Math.Round(h * 0.26);
            int bottom = (int)Math.Round(h * 0.94);
            Rectangle narrowRegion = new(w - narrowWidth, top, narrowWidth, bottom - top);
            Rectangle wideRegion = new(w - regionWidth, top, regionWidth, bottom - top);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) Thread.Sleep(180);
                // First try the narrow strip at the right edge: it contains only the
                // rail and is much easier for OCR on busy video frames. The wider crop
                // is needed when the comments panel has shifted the rail to the left.
                foreach (Rectangle region in new[] { narrowRegion, wideRegion })
                {
                    List<OcrToken>? tokens = ReadClientRegionTokens(hwnd, region);
                    if (tokens == null) continue;
                    List<OcrRow> numericRows = BuildOcrRows(tokens, dpiScale)
                        .Where(r => Regex.IsMatch(r.Text, @"^\d[\d,，\.．万wW+%]*$"))
                        .ToList();
                    if (TryPickRailLattice(numericRows, w, h, dpiScale, index, out Point found))
                    {
                        clientPoint = found;
                        return true;
                    }
                }
            }
            AppLog.Write("Interaction OCR: no right-rail count lattice found");
            return false;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR reaction-button locate failed: " + ex.Message);
            return false;
        }
    }

    /// <summary>
    /// OCR can miss one small count label (especially while comments are open). The four
    /// right-rail count labels form a vertical lattice with a pitch of roughly 84..90 px
    /// at 100% DPI. Pick the best count column near the bottom-right, fit its pitch, and
    /// reconstruct the missing rows so the like/comment/favorite icon can still be found.
    /// </summary>
    private static bool TryPickRailLattice(List<OcrRow> rows, int w, int h, double scale,
        int targetIndex, out Point point)
    {
        point = Point.Empty;
        List<List<OcrRow>> clusters = new();
        foreach (OcrRow row in rows.OrderBy(r => r.CenterX).ThenBy(r => r.Top))
        {
            List<OcrRow>? cluster = clusters.LastOrDefault(c =>
                Math.Abs(c.Average(r => r.CenterX) - row.CenterX) <= 12 * scale);
            if (cluster == null)
            {
                cluster = new List<OcrRow>();
                clusters.Add(cluster);
            }
            cluster.Add(row);
        }
        double bestScore = double.MinValue;
        double bestPitch = 0;
        float bestX = 0;
        float bestLowestTop = 0;
        int bestMatched = 0;
        foreach (List<OcrRow> cluster in clusters)
        {
            if (cluster.Count < 2) continue;
            OcrRow lowest = cluster.OrderBy(r => r.Top).Last();
            if (lowest.Top < h * 0.70 || lowest.Top > h * 0.90) continue;
            float meanX = (float)cluster.Average(r => r.CenterX);
            for (double pitch = 70 * scale; pitch <= 105 * scale; pitch += 0.5 * scale)
            {
                int matched = 0;
                double error = 0;
                HashSet<int> levels = new();
                foreach (OcrRow row in cluster)
                {
                    double diff = lowest.Top - row.Top;
                    int level = (int)Math.Round(diff / pitch);
                    if (level < 0 || level > 3) continue;
                    double offset = Math.Abs(diff - level * pitch);
                    if (offset > 4.5 * scale) continue;
                    if (levels.Add(level))
                    {
                        matched++;
                        error += offset;
                    }
                }
                if (matched < 2) continue;
                double score = matched * 100 + (matched >= 3 ? 100 : 0) - error / scale;
                if (meanX < w * 0.55) score -= 100;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPitch = pitch;
                    bestX = meanX;
                    bestLowestTop = lowest.Top;
                    bestMatched = matched;
                }
            }
        }
        if (bestMatched < 2) return false;
        double countTop = bestLowestTop - (3 - targetIndex) * bestPitch;
        point = new Point((int)Math.Round(bestX),
            (int)Math.Round(countTop - 34 * scale));
        return true;
    }

    private static List<OcrRow> BuildOcrRows(List<OcrToken> tokens, double dpiScale)
    {
        // Group tokens into visual text fragments: same line (Y) AND close on X.
        // When the comments panel is open, its text shares Y coordinates with the
        // right-rail counts; a purely vertical grouping would merge both columns into
        // one wide row and discard the count label. Horizontal proximity keeps the
        // rail count as its own row.
        var groups = new List<List<OcrToken>>();
        foreach (OcrToken token in tokens.OrderBy(t => t.Rect.Y + t.Rect.Height / 2)
                     .ThenBy(t => t.Rect.X))
        {
            float centerY = token.Rect.Y + token.Rect.Height / 2;
            List<OcrToken>? group = groups.FirstOrDefault(g =>
                Math.Abs(g.Average(t => t.Rect.Y + t.Rect.Height / 2) - centerY) <= 8 * dpiScale
                && HorizontalGap(g, token) <= 14 * dpiScale);
            if (group == null)
            {
                group = new List<OcrToken>();
                groups.Add(group);
            }
            group.Add(token);
        }
        List<OcrRow> rows = new();
        foreach (List<OcrToken> group in groups)
        {
            List<OcrToken> ordered = group.OrderBy(t => t.Rect.X).ToList();
            float left = ordered.Min(t => t.Rect.X);
            float right = ordered.Max(t => t.Rect.Right);
            float top = ordered.Min(t => t.Rect.Y);
            float bottom = ordered.Max(t => t.Rect.Bottom);
            if (right - left > 112 * dpiScale || bottom - top > 28 * dpiScale) continue;
            rows.Add(new OcrRow((left + right) / 2, (top + bottom) / 2, top,
                string.Concat(ordered.Select(t => t.Text))));
        }
        return rows;
    }

    private static float HorizontalGap(List<OcrToken> group, OcrToken token)
    {
        float left = group.Min(t => t.Rect.X);
        float right = group.Max(t => t.Rect.Right);
        return Math.Max(0, Math.Max(left - token.Rect.Right, token.Rect.X - right));
    }

    /// <summary>
    /// Finds the leftmost “弹” control in the bottom-left video toolbar. That is the
    /// danmaku on/off toggle; the second adjacent icon opens danmaku settings instead.
    /// </summary>
    public static bool TryLocateDanmakuToggle(IntPtr hwnd, double dpiScale, out Point clientPoint)
    {
        clientPoint = Point.Empty;
        try
        {
            Native.GetClientRect(hwnd, out Native.RECT rc);
            int w = rc.Right - rc.Left;
            int h = rc.Bottom - rc.Top;
            Rectangle region = new(0, Math.Max(0, h - (int)Math.Round(115 * dpiScale)),
                Math.Min(w, (int)Math.Round(360 * dpiScale)), (int)Math.Round(115 * dpiScale));
            List<OcrToken>? tokens = ReadClientRegionTokens(hwnd, region);
            if (tokens == null) return false;
            OcrToken? best = null;
            foreach (OcrToken token in tokens)
            {
                if (!token.Text.Contains("弹", StringComparison.Ordinal)) continue;
                float centerX = token.Rect.X + token.Rect.Width / 2;
                float centerY = token.Rect.Y + token.Rect.Height / 2;
                if (centerX > 290 * dpiScale || centerY < h - 85 * dpiScale) continue;
                if (best == null || token.Rect.X < best.Rect.X) best = token;
            }
            if (best == null)
            {
                AppLog.Write("弹幕按钮 OCR 未找到");
                return false;
            }
            clientPoint = new Point(
                (int)Math.Round(best.Rect.X + best.Rect.Width / 2),
                (int)Math.Round(best.Rect.Y + best.Rect.Height / 2));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR 定位弹幕按钮失败：" + ex.Message);
            return false;
        }
    }

    private static List<OcrToken>? ReadBottomRightTokens(IntPtr hwnd, double dpiScale,
        double widthLogical, double heightLogical, int clientW, int clientH)
    {
        int rw = Math.Min(clientW, Math.Max(240, (int)Math.Round(widthLogical * dpiScale)));
        int rh = Math.Min(clientH, Math.Max(80, (int)Math.Round(heightLogical * dpiScale)));
        return ReadClientRegionTokens(hwnd, new Rectangle(clientW - rw, clientH - rh, rw, rh));
    }

    /// <summary>Runs the same upscaled Windows OCR on any client-pixel rectangle.</summary>
    internal static List<OcrToken>? ReadClientRegionTokens(IntPtr hwnd, Rectangle region)
    {
        OcrEngine? engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"))
                            ?? OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
        {
            if (!_unavailableLogged)
            {
                _unavailableLogged = true;
                AppLog.Write("未安装中文 OCR 语言包，倍速定位不可用");
            }
            return null;
        }
        Native.GetClientRect(hwnd, out Native.RECT rc);
        int clientW = rc.Right - rc.Left;
        int clientH = rc.Bottom - rc.Top;
        region.Intersect(new Rectangle(0, 0, clientW, clientH));
        if (region.Width < 2 || region.Height < 2) return null;
        Native.POINT origin = new(0, 0);
        if (!Native.ClientToScreen(hwnd, ref origin)) return null;
        using Bitmap? screen = Capture(origin.X, origin.Y, clientW, clientH);
        if (screen == null) return null;
        using Bitmap crop = screen.Clone(region, PixelFormat.Format32bppArgb);
        const int factor = 3;
        using Bitmap enlarged = new(region.Width * factor, region.Height * factor,
            PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(enlarged))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(crop, new Rectangle(0, 0, enlarged.Width, enlarged.Height));
        }
        OcrResult result = RunOcrAsync(engine, enlarged).GetAwaiter().GetResult();
        List<OcrToken> tokens = new();
        foreach (OcrLine line in result.Lines)
        {
            foreach (OcrWord word in line.Words)
            {
                string text = Normalize(word.Text);
                if (text.Length == 0) continue;
                Windows.Foundation.Rect r = word.BoundingRect;
                tokens.Add(new OcrToken(text, new RectangleF(
                    region.X + (float)(r.X / factor),
                    region.Y + (float)(r.Y / factor),
                    (float)(r.Width / factor),
                    (float)(r.Height / factor))));
            }
        }
        return tokens;
    }

    internal static string DumpRightRailTokens(IntPtr hwnd)
    {
        Native.GetClientRect(hwnd, out Native.RECT rc);
        int w = rc.Right - rc.Left;
        int h = rc.Bottom - rc.Top;
        Rectangle region = new(Math.Max(0, w - 640), (int)Math.Round(h * 0.25),
            Math.Min(640, w), Math.Max(120, (int)Math.Round(h * 0.68)));
        List<OcrToken>? tokens = ReadClientRegionTokens(hwnd, region);
        if (tokens == null) return "(null)";
        return string.Join("\n", tokens.OrderBy(t => t.Rect.Y).ThenBy(t => t.Rect.X)
            .Select(t => $"{t.Text}\t{(int)t.Rect.X},{(int)t.Rect.Y},{(int)t.Rect.Width},{(int)t.Rect.Height}"));
    }

    private static async Task<OcrResult> RunOcrAsync(OcrEngine engine, Bitmap bitmap)
    {
        using MemoryStream stream = new();
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        using IRandomAccessStream randomAccess = stream.AsRandomAccessStream();
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(randomAccess);
        using SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        return await engine.RecognizeAsync(softwareBitmap);
    }

    private static PointF? FindLabel(OcrResult result, string label)
    {
        foreach (OcrLine line in result.Lines)
        {
            IReadOnlyList<OcrWord> words = line.Words;
            for (int i = 0; i < words.Count; i++)
            {
                string first = Normalize(words[i].Text);
                if (first.Length == 0) continue;

                if (first.Contains(label, StringComparison.Ordinal))
                {
                    Windows.Foundation.Rect r = words[i].BoundingRect;
                    return new PointF((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2));
                }
                if (!label.StartsWith(first, StringComparison.Ordinal)) continue;

                string accumulated = first;
                Windows.Foundation.Rect union = words[i].BoundingRect;
                for (int j = i + 1; j < words.Count && accumulated.Length < label.Length; j++)
                {
                    string next = Normalize(words[j].Text);
                    if (next.Length == 0) continue;
                    accumulated += next;
                    union = Union(union, words[j].BoundingRect);
                    if (accumulated == label)
                    {
                        return new PointF((float)(union.X + union.Width / 2),
                            (float)(union.Y + union.Height / 2));
                    }
                    if (!label.StartsWith(accumulated, StringComparison.Ordinal)) break;
                }
            }
        }
        return null;
    }

    private static string Normalize(string text) =>
        new(text.Where(c => !char.IsWhiteSpace(c) && c != '·' && c != '-' && c != '_').ToArray());

    private static Windows.Foundation.Rect Union(Windows.Foundation.Rect a, Windows.Foundation.Rect b)
    {
        double left = Math.Min(a.X, b.X);
        double top = Math.Min(a.Y, b.Y);
        double right = Math.Max(a.X + a.Width, b.X + b.Width);
        double bottom = Math.Max(a.Y + a.Height, b.Y + b.Height);
        return new Windows.Foundation.Rect(left, top, right - left, bottom - top);
    }
}
