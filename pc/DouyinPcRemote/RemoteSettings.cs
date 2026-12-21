using System.Text.Json;
using System.Text.Json.Serialization;

namespace DouyinPcRemote;

/// <summary>
/// Positions are in 96-DPI logical pixels relative to the Douyin client area, measured on
/// the installed desktop app. The helper scales them with the target window's DPI.
/// Override any value in %LOCALAPPDATA%\DouyinBtRemote\settings.json if a future UI moves.
/// </summary>
public sealed class RemoteSettings
{
    public int HomeX { get; set; } = 86;
    public int HomeY { get; set; } = 99;
    public int RecommendX { get; set; } = 86;
    public int RecommendY { get; set; } = 138;
    /// <summary>"消息" is a right-anchored header button, not a sidebar button.</summary>
    public int MessagesRightOffset { get; set; } = 281;
    public int MessagesY { get; set; } = 41;
    /// <summary>Bottom-right "窗口全屏" button, measured from the client area's right/bottom edges.</summary>
    public int WindowFullscreenRightOffset { get; set; } = 78;
    public int WindowFullscreenBottomOffset { get; set; } = 32;
    /// <summary>Bottom-left danmaku toggle fallback when OCR misses the “弹” icon.</summary>
    public int DanmakuX { get; set; } = 170;
    public int DanmakuBottomOffset { get; set; } = 20;
    /// <summary>Bottom-right speed button ("1.0x" / "倍速") fallback when OCR misses it.</summary>
    public int SpeedButtonRightOffset { get; set; } = 208;
    public int SpeedButtonBottomOffset { get; set; } = 19;
    public int FollowingX { get; set; } = 86;
    public int FollowingY { get; set; } = 243;
    public int FriendsX { get; set; } = 86;
    public int FriendsY { get; set; } = 285;
    public int MineX { get; set; } = 86;
    public int MineY { get; set; } = 326;
    public int WheelDelta { get; set; } = 120;
    public double WheelXPercent { get; set; } = 0.52;
    public double WheelYPercent { get; set; } = 0.45;
    public double DpiScaleOverride { get; set; } = 0;
    public int ActionDelayMs { get; set; } = 90;
    public int ActivationDelayMs { get; set; } = 90;
    /// <summary>Last successfully connected phone (12 hex digits, no separators).</summary>
    public string PhoneAddress { get; set; } = "";
    public string PhoneName { get; set; } = "";
}

public static class AppPaths
{
    public static string DataDir
    {
        get
        {
            // Useful for portable runs and automated tests; normal runs use LocalAppData.
            string? overrideDir = Environment.GetEnvironmentVariable("DOUYIN_REMOTE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDir)) return overrideDir;
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DouyinBtRemote");
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogFile => Path.Combine(DataDir, "remote.log");
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static RemoteSettings Load()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            if (File.Exists(AppPaths.SettingsFile))
            {
                RemoteSettings? loaded = JsonSerializer.Deserialize<RemoteSettings>(
                    File.ReadAllText(AppPaths.SettingsFile), Options);
                if (loaded != null)
                {
                    // v1.4.0 shipped a fallback that was ~10px too high and missed the
                    // “倍速” text hit area. Migrate untouched old defaults automatically.
                    if (loaded.SpeedButtonRightOffset == 218 && loaded.SpeedButtonBottomOffset == 30)
                    {
                        loaded.SpeedButtonRightOffset = 208;
                        loaded.SpeedButtonBottomOffset = 19;
                        Save(loaded);
                    }
                    loaded.Normalize();
                    return loaded;
                }
            }
            RemoteSettings defaults = new();
            Save(defaults);
            return defaults;
        }
        catch (Exception ex)
        {
            AppLog.Write("读取设置失败，使用内置配置：" + ex.Message);
            return new RemoteSettings();
        }
    }

    public static void Save(RemoteSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(settings, Options));
        }
        catch (Exception ex)
        {
            AppLog.Write("写入设置失败：" + ex.Message);
        }
    }

    private static void Normalize(this RemoteSettings s)
    {
        s.WheelXPercent = Math.Clamp(s.WheelXPercent, 0.05, 0.95);
        s.WheelYPercent = Math.Clamp(s.WheelYPercent, 0.05, 0.95);
        s.WheelDelta = Math.Clamp(s.WheelDelta, 30, 1200);
        s.ActionDelayMs = Math.Clamp(s.ActionDelayMs, 20, 1500);
        s.ActivationDelayMs = Math.Clamp(s.ActivationDelayMs, 20, 1500);
        s.HomeX = Math.Max(0, s.HomeX);
        s.HomeY = Math.Max(0, s.HomeY);
        s.RecommendX = Math.Max(0, s.RecommendX);
        s.RecommendY = Math.Max(0, s.RecommendY);
        s.MineX = Math.Max(0, s.MineX);
        s.MineY = Math.Max(0, s.MineY);
        s.FollowingX = Math.Max(0, s.FollowingX);
        s.FollowingY = Math.Max(0, s.FollowingY);
        s.FriendsX = Math.Max(0, s.FriendsX);
        s.FriendsY = Math.Max(0, s.FriendsY);
        s.MessagesRightOffset = Math.Max(0, s.MessagesRightOffset);
        s.MessagesY = Math.Max(0, s.MessagesY);
        s.WindowFullscreenRightOffset = Math.Max(0, s.WindowFullscreenRightOffset);
        s.WindowFullscreenBottomOffset = Math.Max(0, s.WindowFullscreenBottomOffset);
        s.DanmakuX = Math.Max(0, s.DanmakuX);
        s.DanmakuBottomOffset = Math.Max(0, s.DanmakuBottomOffset);
        s.SpeedButtonRightOffset = Math.Max(0, s.SpeedButtonRightOffset);
        s.SpeedButtonBottomOffset = Math.Max(0, s.SpeedButtonBottomOffset);
    }
}
