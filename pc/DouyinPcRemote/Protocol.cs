using System.Globalization;
using System.Text;

namespace DouyinPcRemote;

public sealed record RemoteCommand(string WireName, string DisplayName, string? Argument = null);

public sealed record CommandOutcome(bool Success, string Message, string DisplayName)
{
    public static CommandOutcome Ok(string displayName) => new(true, "OK", displayName);
    public static CommandOutcome Ok(string displayName, string message) => new(true, message, displayName);

    public static CommandOutcome Fail(string displayName, string message) =>
        new(false, message, displayName);
}

/// <summary>Newline-delimited UTF-8 protocol shared with MainActivity.java.</summary>
public static class Protocol
{
    public const int Version = 1;

    private static readonly Dictionary<string, RemoteCommand> Commands =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SWIPE_UP"] = new("SWIPE_UP", "下一个视频"),
            ["SWIPE_DOWN"] = new("SWIPE_DOWN", "上一个视频"),
            ["FEATURED"] = new("FEATURED", "精选"),
            ["RECOMMEND"] = new("RECOMMEND", "推荐"),
            ["MESSAGES"] = new("MESSAGES", "消息"),
            ["FOLLOWING"] = new("FOLLOWING", "关注"),
            ["FRIENDS"] = new("FRIENDS", "朋友"),
            ["MINE"] = new("MINE", "我的"),
            ["WINDOW_FULLSCREEN"] = new("WINDOW_FULLSCREEN", "窗口全屏"),
            ["TOGGLE_PLAY"] = new("TOGGLE_PLAY", "播放 / 暂停"),
            ["TOGGLE_LIKE"] = new("TOGGLE_LIKE", "点赞 / 取消点赞"),
            ["TOGGLE_COMMENT"] = new("TOGGLE_COMMENT", "评论 / 关闭评论区"),
            ["TOGGLE_FAVORITE"] = new("TOGGLE_FAVORITE", "收藏 / 取消收藏"),
            ["TOGGLE_DANMAKU"] = new("TOGGLE_DANMAKU", "弹幕（开 / 关）"),
            ["VOLUME_UP"] = new("VOLUME_UP", "音量 +"),
            ["VOLUME_DOWN"] = new("VOLUME_DOWN", "音量 −"),
            ["WINDOW_MINIMIZE"] = new("WINDOW_MINIMIZE", "最小化抖音"),
            ["WINDOW_MAXIMIZE"] = new("WINDOW_MAXIMIZE", "最大化抖音"),
            ["WINDOW_CLOSE"] = new("WINDOW_CLOSE", "关闭抖音"),
            ["LAUNCH_DOUYIN"] = new("LAUNCH_DOUYIN", "启动抖音"),
            ["PING"] = new("PING", "连接检测"),
        };

    private static readonly Dictionary<string, string> Aliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["NEXT"] = "SWIPE_UP",
            ["PREV"] = "SWIPE_DOWN",
            ["PLAY"] = "TOGGLE_PLAY",
            ["LIKE"] = "TOGGLE_LIKE",
            ["COMMENT"] = "TOGGLE_COMMENT",
            ["FAVORITE"] = "TOGGLE_FAVORITE",
            ["DANMAKU"] = "TOGGLE_DANMAKU",
            ["HOME"] = "FEATURED",
            ["FULLSCREEN"] = "WINDOW_FULLSCREEN",
        };

    public static readonly double[] SupportedSpeeds = { 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 3.0 };

    public static string Welcome() => $"WELCOME {Version}\n";

    public static string Ok(string command, string? detail = null) =>
        $"OK {SanitizeToken(command)}{(string.IsNullOrWhiteSpace(detail) ? "" : " " + SanitizeLine(detail))}\n";

    public static string Error(string command, string message) =>
        $"ERR {SanitizeToken(command)} {SanitizeLine(message)}\n";

    public static bool TryNormalize(string token, out RemoteCommand command)
    {
        string trimmed = token.Trim();
        string[] parts = trimmed.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
        string key = parts.Length > 0 ? parts[0] : string.Empty;
        if (Aliases.TryGetValue(key, out string? canonical))
        {
            key = canonical;
        }
        if (string.Equals(key, "SET_SPEED", StringComparison.OrdinalIgnoreCase))
        {
            string raw = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                double matched = SupportedSpeeds.FirstOrDefault(s => Math.Abs(s - value) < 0.0001);
                if (matched > 0)
                {
                    string text = FormatSpeed(matched);
                    string numeric = matched.ToString("0.0#", CultureInfo.InvariantCulture);
                    command = new RemoteCommand("SET_SPEED", "倍速 " + text, numeric);
                    return true;
                }
            }
            command = new RemoteCommand("SET_SPEED", "倍速", null);
            return false;
        }
        if (key.StartsWith("MOUSE_", StringComparison.OrdinalIgnoreCase))
        {
            return TryNormalizeMouse(key.ToUpperInvariant(), parts.Length > 1 ? parts[1] : "", out command);
        }
        if (Commands.TryGetValue(key, out RemoteCommand? found))
        {
            command = found;
            return true;
        }
        command = new RemoteCommand("UNKNOWN", "未知指令");
        return false;
    }

    private static bool TryNormalizeMouse(string key, string raw, out RemoteCommand command)
    {
        command = new RemoteCommand("UNKNOWN", "未知指令");
        string arg = raw.Trim().ToLowerInvariant();
        switch (key)
        {
            case "MOUSE_STATUS":
                command = new RemoteCommand(key, "鼠标权限状态");
                return true;
            case "MOUSE_MOVE":
            {
                string[] parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int dx)
                    || !int.TryParse(parts[1], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int dy)
                    || Math.Abs(dx) > 600 || Math.Abs(dy) > 600) return false;
                command = new RemoteCommand(key, "移动鼠标", dx + " " + dy);
                return true;
            }
            case "MOUSE_WHEEL":
            {
                if (!int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture,
                        out int delta) || delta == 0 || delta % 120 != 0 || Math.Abs(delta) > 2400)
                    return false;
                command = new RemoteCommand(key, "鼠标滚轮", delta.ToString(CultureInfo.InvariantCulture));
                return true;
            }
            case "MOUSE_CLICK":
                if (arg != "left" && arg != "right" && arg != "double") return false;
                command = new RemoteCommand(key,
                    arg == "left" ? "鼠标左键" : arg == "right" ? "鼠标右键" : "鼠标双击", arg);
                return true;
            case "MOUSE_DOWN":
            case "MOUSE_UP":
                if (arg != "left" && arg != "right") return false;
                command = new RemoteCommand(key,
                    (key == "MOUSE_DOWN" ? "按住" : "松开") + (arg == "left" ? "左键" : "右键"), arg);
                return true;
            default:
                return false;
        }
    }

    public static string SanitizeToken(string token)
    {
        string clean = SanitizeLine(token);
        if (clean.Length == 0)
        {
            return "UNKNOWN";
        }
        return clean.Length > 32 ? clean[..32] : clean;
    }

    public static string SanitizeLine(string text) =>
        (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();

    public static string LabelFor(string command) =>
        TryNormalize(command, out RemoteCommand found)
            ? found.DisplayName
            : SanitizeToken(command);

    public static string FormatSpeed(double speed) =>
        speed.ToString("0.0#", CultureInfo.InvariantCulture) + "x";
}
