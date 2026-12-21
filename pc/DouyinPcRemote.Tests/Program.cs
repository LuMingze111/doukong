using System.Text;
using DouyinPcRemote;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length > 0 && args[0] == "--ocr-rail")
{
    DouyinController probeController = new(new RemoteSettings());
    TargetWindow? probe = probeController.FindDouyinWindow();
    if (probe == null)
    {
        Console.WriteLine("TARGET NOT FOUND");
        return 2;
    }
    foreach (string action in new[] { "LIKE", "COMMENT", "FAVORITE" })
    {
        bool found = DouyinOcrLocator.TryLocateReaction(probe.Handle, action, 1.0, out System.Drawing.Point p);
        Console.WriteLine($"LOCATE {action}: {found} {p.X},{p.Y}");
    }
    Console.WriteLine(DouyinOcrLocator.DumpRightRailTokens(probe.Handle));
    List<DouyinOcrLocator.OcrToken>? narrow = DouyinOcrLocator.ReadClientRegionTokens(
        probe.Handle, new System.Drawing.Rectangle(1780, 300, 140, 700));
    if (narrow != null)
    {
        foreach (DouyinOcrLocator.OcrToken token in narrow.OrderBy(t => t.Rect.Y))
        {
            Console.WriteLine($"NARROW {token.Text}\t{token.Rect.X:0},{token.Rect.Y:0},{token.Rect.Width:0},{token.Rect.Height:0}");
        }
    }
    return 0;
}

if (args.Length > 0 && args[0] == "--find-douyin")
{
    List<string> targets = DouyinLauncher.DiscoverLaunchTargets();
    Console.WriteLine($"DOUYIN LAUNCH CANDIDATES: {targets.Count}");
    foreach (string target in targets) Console.WriteLine(target);
    return targets.Count > 0 ? 0 : 1;
}

if (args.Length > 0 && args[0] == "--list-phones")
{
    List<PairedPhone> phones = await BluetoothRfcommClient.GetPairedPhonesAsync();
    Console.WriteLine($"PAIRED BLUETOOTH DEVICES: {phones.Count}");
    foreach (PairedPhone phone in phones)
    {
        Console.WriteLine($"{phone.AddressHex}  {phone.Name}");
    }
    return 0;
}

if (args.Length > 1 && args[0] == "--connect-phone")
{
    if (!ulong.TryParse(args[1], System.Globalization.NumberStyles.HexNumber, null, out ulong address))
    {
        Console.WriteLine("Invalid phone address. Expected 12 hex digits.");
        return 2;
    }
    BluetoothRfcommClient client = new(async command =>
        await Task.FromResult(CommandOutcome.Ok(Protocol.LabelFor(command))));
    client.CommandCompleted += (outcome, raw) =>
        Console.WriteLine($"COMMAND {raw}: {(outcome.Success ? "OK" : "FAIL")} {outcome.Message}");
    PhoneConnectResult result = await client.ConnectAsync(new PairedPhone(address, "手机"));
    Console.WriteLine($"CONNECT: {(result.Success ? "OK" : "FAIL")} {result.Message}");
    if (!result.Success)
    {
        client.Dispose();
        return 1;
    }
    await Task.Delay(2500);
    client.Dispose();
    return 0;
}

if (args.Length > 1 && args[0] == "--exec")
{
    RemoteSettings settings = SettingsStore.Load();
    DouyinController liveController = new(settings);
    TargetWindow? target = liveController.FindDouyinWindow();
    Console.WriteLine(target == null
        ? "TARGET NOT FOUND (will try auto launch when supported)"
        : $"TARGET hwnd=0x{target.Handle.ToInt64():X} pid={target.ProcessId} title={target.Title} size={target.Width}x{target.Height}");
    int exit = 0;
    foreach (string raw in args.Skip(1))
    {
        if (!Protocol.TryNormalize(raw, out RemoteCommand command))
        {
            Console.WriteLine($"UNKNOWN {raw}");
            exit = 2;
            continue;
        }
        string wire = command.Argument != null ? command.WireName + " " + command.Argument : command.WireName;
        CommandOutcome outcome = await liveController.ExecuteAsync(wire);
        Console.WriteLine($"{wire}: {(outcome.Success ? "OK" : "FAIL")} {outcome.Message}");
        if (!outcome.Success) exit = 1;
        await Task.Delay(450);
    }
    return exit;
}

int passed = 0;
int failed = 0;

void Check(bool condition, string name)
{
    if (condition)
    {
        passed++;
        Console.WriteLine("PASS " + name);
    }
    else
    {
        failed++;
        Console.WriteLine("FAIL " + name);
    }
}

Check(Protocol.TryNormalize("SWIPE_UP", out RemoteCommand next) && next.WireName == "SWIPE_UP", "SWIPE_UP normalized");
Check(Protocol.TryNormalize(" swipe_down ", out RemoteCommand prev) && prev.WireName == "SWIPE_DOWN", "lower-case command + trimming");
Check(Protocol.TryNormalize("NEXT", out RemoteCommand alias) && alias.WireName == "SWIPE_UP", "NEXT alias");
Check(Protocol.TryNormalize("HOME", out RemoteCommand legacyHome) && legacyHome.WireName == "FEATURED", "HOME alias -> FEATURED");
Check(Protocol.TryNormalize("FULLSCREEN", out RemoteCommand fsAlias) && fsAlias.WireName == "WINDOW_FULLSCREEN", "FULLSCREEN alias");
Check(!Protocol.TryNormalize("rm -rf", out _), "unknown command rejected");
Check(Protocol.Welcome() == "WELCOME 1\n", "welcome frame ends with newline");
Check(Protocol.Ok("HOME") == "OK HOME\n", "ok frame");
Check(Protocol.Error("MINE", "第一行\n第二行") == "ERR MINE 第一行 第二行\n", "error text is flattened");
Check(Protocol.LabelFor("TOGGLE_PLAY") == "播放 / 暂停", "label lookup");

RemoteCommand[] expected =
{
    new("SWIPE_UP", "下一个视频"),
    new("SWIPE_DOWN", "上一个视频"),
    new("FEATURED", "精选"),
    new("RECOMMEND", "推荐"),
    new("MESSAGES", "消息"),
    new("FOLLOWING", "关注"),
    new("FRIENDS", "朋友"),
    new("MINE", "我的"),
    new("WINDOW_FULLSCREEN", "窗口全屏"),
    new("TOGGLE_PLAY", "播放 / 暂停"),
};
foreach (RemoteCommand item in expected)
{
    Check(Protocol.TryNormalize(item.WireName, out RemoteCommand parsed) &&
          parsed.WireName == item.WireName && parsed.DisplayName == item.DisplayName,
        $"protocol exposes {item.WireName}");
}

RemoteSettings defaults = new();
Check(defaults.HomeX == 86 && defaults.HomeY == 99, "home calibration defaults");
Check(defaults.RecommendY == 138 && defaults.MineY == 326, "feed/profile calibration defaults");
Check(defaults.MessagesRightOffset == 281 && defaults.MessagesY == 41, "messages header fallback calibration");
Check(defaults.FollowingY == 243 && defaults.FriendsY == 285, "following/friends fallback calibration");
Check(defaults.WindowFullscreenRightOffset == 78 && defaults.WindowFullscreenBottomOffset == 32,
    "window-fullscreen button fallback calibration");
Check(defaults.WheelDelta == 120, "wheel notch default");
Check(BluetoothRfcommClient.ServiceUuid == new Guid("00001101-0000-1000-8000-00805F9B34FB"),
    "standard SPP UUID");
Check(Protocol.TryNormalize("MESSAGES", out RemoteCommand msgCmd) && msgCmd.WireName == "MESSAGES",
    "messages command");
Check(Protocol.TryNormalize("WINDOW_FULLSCREEN", out RemoteCommand wfCmd) && wfCmd.DisplayName == "窗口全屏",
    "window fullscreen command (not enter-fullscreen)");
Check(Protocol.TryNormalize("SET_SPEED 1.5", out RemoteCommand speedCmd) &&
      speedCmd.WireName == "SET_SPEED" && speedCmd.Argument == "1.5" &&
      speedCmd.DisplayName == "倍速 1.5x", "SET_SPEED argument parsing");
Check(Protocol.TryNormalize("set_speed 3.0", out RemoteCommand speedCmd2) &&
      speedCmd2.Argument == "3.0" && speedCmd2.DisplayName == "倍速 3.0x", "SET_SPEED case-insensitive");
Check(!Protocol.TryNormalize("SET_SPEED 2.5", out _), "unsupported speed rejected");
Check(!Protocol.TryNormalize("SET_SPEED", out _), "missing speed argument rejected");
Check(Protocol.SupportedSpeeds.Length == 7, "seven supported speeds");
Check(Protocol.TryNormalize("VOLUME_UP", out RemoteCommand volUp) && volUp.DisplayName == "音量 +",
    "volume-up command");
Check(Protocol.TryNormalize("WINDOW_CLOSE", out RemoteCommand winClose) && winClose.DisplayName == "关闭抖音",
    "window-close command");
Check(Protocol.TryNormalize("LAUNCH_DOUYIN", out RemoteCommand launchCmd) &&
      launchCmd.DisplayName == "启动抖音", "launch-douyin command");
Check(defaults.SpeedButtonRightOffset == 208 && defaults.SpeedButtonBottomOffset == 19,
    "speed button fallback calibration");
Check(Protocol.TryNormalize("MOUSE_MOVE -12 8", out RemoteCommand mm) &&
      mm.WireName == "MOUSE_MOVE" && mm.Argument == "-12 8", "mouse move parsing");
Check(!Protocol.TryNormalize("MOUSE_MOVE 999 0", out _), "oversized mouse move rejected");
Check(Protocol.TryNormalize("MOUSE_WHEEL -120", out RemoteCommand mw) &&
      mw.Argument == "-120", "mouse wheel parsing");
Check(Protocol.TryNormalize("MOUSE_CLICK double", out RemoteCommand mc) &&
      mc.Argument == "double", "mouse double-click parsing");
Check(Protocol.TryNormalize("MOUSE_DOWN left", out RemoteCommand md) &&
      md.Argument == "left", "mouse button down parsing");
Check(Protocol.TryNormalize("MOUSE_UP right", out RemoteCommand mu) &&
      mu.Argument == "right", "mouse button up parsing");
Check(!Protocol.TryNormalize("MOUSE_CLICK middle", out _), "unknown mouse button rejected");
Check(Protocol.TryNormalize("MOUSE_STATUS", out RemoteCommand ms) &&
      ms.WireName == "MOUSE_STATUS", "mouse status command");
Check(Protocol.TryNormalize("TOGGLE_LIKE", out RemoteCommand tl) && tl.WireName == "TOGGLE_LIKE",
    "like toggle command");
Check(Protocol.TryNormalize("TOGGLE_COMMENT", out RemoteCommand tc) && tc.WireName == "TOGGLE_COMMENT",
    "comment toggle command");
Check(Protocol.TryNormalize("TOGGLE_FAVORITE", out RemoteCommand tf) && tf.WireName == "TOGGLE_FAVORITE",
    "favorite toggle command");
Check(Protocol.TryNormalize("TOGGLE_DANMAKU", out RemoteCommand td) && td.WireName == "TOGGLE_DANMAKU" &&
      Protocol.TryNormalize("DANMAKU", out RemoteCommand tdAlias) && tdAlias.WireName == "TOGGLE_DANMAKU",
    "danmaku toggle command and alias");

Console.WriteLine($"RESULT passed={passed} failed={failed}");
return failed == 0 ? 0 : 1;
