# 抖控蓝牙协议 v1（应用 2.0.2）

本文档描述 **Android 手机端（RFCOMM / SPP 服务端）** 与 **Windows 电脑端（RFCOMM / SPP 客户端）** 的连接方式、应用层协议（1.5 扩展含全局鼠标），以及 1.8.0 起的 UIA 控件定位机制。

实现位置：

- 手机：`android/app/src/main/java/com/douyinremote/app/MainActivity.java`
- 电脑：`pc/DouyinPcRemote/BluetoothRfcommClient.cs`、`Protocol.cs`、`DouyinController.cs`、`DouyinOcrLocator.cs`

## 传输层（1.2 起，1.3 未改）

| 项目 | 值 |
| --- | --- |
| 传输 | Bluetooth Classic RFCOMM（标准 SPP 串口服务，流式套接字） |
| 服务 UUID | `00001101-0000-1000-8000-00805F9B34FB`（Serial Port Profile） |
| 手机端 SDP 服务名 | `DouyinRemote` |
| 角色 | **Android 手机 = RFCOMM 服务端；Windows 电脑 = RFCOMM 客户端** |
| 手机端 | `BluetoothAdapter.listenUsingRfcommWithServiceRecord("DouyinRemote", SPP_UUID)`，随后 `BluetoothServerSocket.accept()` |
| 电脑端 | 枚举 Windows 已配对设备 → `GetRfcommServicesForIdAsync(RfcommServiceId.SerialPort, BluetoothCacheMode.Uncached)` → `StreamSocket.ConnectAsync(..., SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication)` |
| 配对 | 先在 Windows / Android 系统完成经典蓝牙配对 |
| 并发 | 手机一次只接受一个电脑连接；电脑同时只保留一条手机链路 |

> 1.0 / 1.1 的方向（Windows 广播、手机去连接）在真实手机上失败：Windows 日志只有“广播已开始”，完全没收到 RFCOMM 请求。1.2 反转为手机发布 SPP 服务、电脑主动连接，用户真机确认 1.2 可用；1.3 未改这些代码。

### 连接时序

```text
手机：点“开启等待连接”
  └─ listenUsingRfcommWithServiceRecord("DouyinRemote", SPP UUID) → accept()

电脑：点“查找并连接手机”
  ├─ 有上次手机地址先尝试上次的
  ├─ GetRfcommServicesForIdAsync(SerialPort, Uncached)
  │     ├─ Services=0：手机未发布 SPP 服务（App 没点等待 / 旧版 / 等待被中断）
  │     └─ Services=1：取 ConnectionHostName / ConnectionServiceName
  ├─ StreamSocket.ConnectAsync(..., BluetoothEncryptionAllowNullAuthentication)
  ├─ 发送 WELCOME 1
  └─ ReadLoop 等手机指令

手机：accept() 返回 BluetoothSocket
  ├─ 启动读线程等待 OK / ERR
  └─ 用户操作 → 写一行 UTF-8 指令
```

电脑端会将成功连接的手机保存为 `PhoneAddress`（12 位十六进制）和 `PhoneName`；下次先自动尝试。枚举使用 `BluetoothDevice.GetDeviceSelectorFromPairingState(true)` + `DeviceInformation.FindAllAsync` + `BluetoothDevice.FromIdAsync`，按地址去重。实测在完成系统配对的设备中可枚举到目标手机；1.2 真机日志确认 `SDP 查询 <手机名>：Error=Success，Services=1` → `StreamSocket 已连接` → `手机握手成功`。

## 应用层帧格式

- 字符集：UTF-8；帧分隔：`\n`（接收端容忍 `\r\n`，发送端只发 `\n`）
- 每一帧为一行 ASCII 指令或回执；最大接收缓冲 4096 字符
- 指令大小写不敏感，两端去掉首尾空白
- 连接成功后的第一帧由电脑端发：`WELCOME 1`
- 手机可连续发指令，电脑按顺序串行处理并用锁保证动作完成；每条动作产生一条回执

### 指令（手机 → 电脑）

| 指令 | 手机按钮 | 电脑端动作 |
| --- | --- | --- |
| `SWIPE_UP` | 下一个视频（只点按；1.4 已移除滑动触发） | UIA 找当前可见视频区域中心，滚轮 `WHEEL_DELTA = -120`，下一格 |
| `SWIPE_DOWN` | 上一个视频（只点按） | 同上，`WHEEL_DELTA = +120`，上一格 |
| `FEATURED` | 精选 | UIA 找左侧栏超链接「精选」或「首页」并点击其中心 |
| `RECOMMEND` | 推荐 | UIA 找左侧栏超链接「推荐」并点击；它也是侧栏是否可见的判断锚点 |
| `MESSAGES` | 消息 | UIA 找右上角 ListItem「消息」并点击；不把消息当作开关 |
| `FOLLOWING` | 关注 | UIA 找左侧栏超链接「关注」并点击 |
| `FRIENDS` | 朋友 | UIA 找左侧栏超链接「朋友」并点击（允许名称后带未读数） |
| `MINE` | 我的 | UIA 找左侧栏超链接「我的」并点击 |
| `WINDOW_FULLSCREEN` | 窗口全屏 | UIA 找当前可见的 `xgplayer-page-full-screen` 控件中心并点击；消息面板打开、工具栏左移后也能定位；同一图标再点退出 |
| `TOGGLE_PLAY` | 播放 / 暂停 | UIA 找当前可见的 `xgplayer-play` 控件中心并点击；不再发送空格 |
| `TOGGLE_LIKE` | 点赞 / 取消点赞 | UIA 读取右侧计数文本列，找对应按钮容器并点击；不发送 Z 键 |
| `TOGGLE_COMMENT` | 评论 / 关闭评论区 | UIA 读取右侧计数文本列，找评论按钮；评论区展开、侧栏左移后仍按当前控件定位；不发送 X 键 |
| `TOGGLE_FAVORITE` | 收藏 / 取消收藏 | UIA 读取右侧计数文本列，找收藏按钮；不发送 C 键 |
| `TOGGLE_DANMAKU` / `DANMAKU` | 弹幕（收藏后） | UIA 在 `danmakuContainer` 内取最左侧小图标（弹幕开关），避开右侧设置图标；不发送 B 键 |
| `SET_SPEED <倍率>` | 倍速菜单选中的值 | 只接受 `0.75/1.0/1.25/1.5/1.75/2.0/3.0`；UIA 找 `xgplayer-playback-setting` 按钮→点击→UIA 找 `xgplayer-playratio-item` 中目标倍率选项→点击；回 `OK SET_SPEED` |
| `VOLUME_UP` / `VOLUME_DOWN` | 音量 + / 音量 − | 通过 Windows Core Audio `IAudioEndpointVolume.VolumeStepUp/Down` 调整默认输出设备；成功回执带当前值，例如 `OK VOLUME_DOWN 电脑音量 42%`，手机反馈栏显示该详情 |
| `WINDOW_MINIMIZE` | 窗口控制 → 最小化 | `ShowWindow(SW_MINIMIZE)` |
| `WINDOW_MAXIMIZE` | 窗口控制 → 最大化 | 先激活/恢复，再 `ShowWindow(SW_MAXIMIZE)` |
| `WINDOW_CLOSE` | 窗口控制 → 关闭抖音 | `PostMessage(WM_CLOSE)`，等同点击抖音窗口关闭按钮；抖音可能最小化到托盘，不会强制杀进程 |
| `LAUNCH_DOUYIN` | 窗口控制 → 启动抖音（电脑端也有按钮） | 窗口正常时提示已运行；最小化时恢复；找不到时动态查找安装位置并启动，最多等 12 秒 |
| `PING` | 连接检测（可选） | 不执行 UI 动作，直接回执 |
| `MOUSE_MOVE dx dy` / `MOUSE_WHEEL delta` | 电脑触控板高频静默流 | 相对移动 / 滚轮；无回执，不写每次日志；默认允许 |
| `MOUSE_CLICK left` / `right` / `double` | 鼠标点击 | `SendInput` 左键/右键/左键双击；回 `OK`/`ERR` |
| `MOUSE_DOWN left` / `right`、`MOUSE_UP left` / `right` | 按住 / 松开（拖动） | 维护按键状态；断开或关闭窗口自动补 `UP` |
| `MOUSE_STATUS` | 查询状态 | 1.5.1 起电脑端始终回 `OK MOUSE_STATUS` |

兼容别名：`NEXT → SWIPE_UP`、`PREV → SWIPE_DOWN`、`HOME → FEATURED`、`PLAY → TOGGLE_PLAY`、`LIKE → TOGGLE_LIKE`、`COMMENT → TOGGLE_COMMENT`、`FAVORITE → TOGGLE_FAVORITE`、`DANMAKU → TOGGLE_DANMAKU`、`FULLSCREEN → WINDOW_FULLSCREEN`。

> **1.9.0 控件定位：** 六个快捷导航、点赞/评论/收藏/弹幕、窗口全屏、倍速、播放/暂停和滚轮视频落点全部改用 Windows UI Automation 实时控件位置。窗口全屏时通过弹幕输入框的 UIA 位置判断左侧栏不可见（UI 树仍保留隐藏的侧栏链接），发送 Esc（最多两次）退出窗口全屏后重试；仍找不到则返回错误，不回退到旧坐标、不盲点。旧的 OCR 说明仅作为 1.8.1 及以前的历史行为保留。

> **1.9.1 全屏判断修正：** 弹幕输入框在普通窗口的左侧位置约为客户区宽度的 35%，侧栏隐藏的窗口全屏时约为 26–27%；因此侧栏可见性按 `clientWidth * 0.31` 判断。之前使用固定阈值，窗口最大化到 1920 宽后会把全屏隐藏侧栏误判为可见并点击隐藏链接。修正后全屏快捷操作会先发 Esc 退出全屏，再重新定位。

> **1.9.2 倍速菜单修正：** 点击倍速按钮后保持鼠标指针停留在按钮上，不提前恢复；UIA 查找到目标 `xgplayer-playratio-item` 并点击后才恢复原光标。否则悬停菜单关闭，会误报“没有在倍速菜单里找到…”。

> **1.9.3 侧栏判断修正：** 1.9.1 仅用弹幕输入框的 UIA 宽度比例判断侧栏，但输入框位置会随播放器布局状态变化，普通窗口也会误判。1.9.3 改为：UIA 位置标记可见 **或** OCR 在左侧区域识别到“推荐”文字，任一成立就认为侧栏可见；两者都不成立才发送 Esc 退出全屏并重试。

> **2.0.0 后台控件动作：** 对提供 `InvokePattern` 的控件直接调用 `Invoke()`，不发送鼠标点击：六个快捷导航中的精选/推荐/关注/朋友/我的（不依赖侧栏可见性）、点赞/评论/收藏、弹幕开关、播放/暂停、窗口全屏、倍速选项。窗口全屏或窗口部分移出屏幕时这些有 InvokePattern 的控件仍可后台触发。「消息」只有 ScrollItemPattern，没有 InvokePattern，仍保留 UIA 定位后鼠标点击；倍速菜单是 hover 弹出，仍需移动指针悬停在倍速控件上，但选中倍率通过 InvokePattern 完成。

> **2.0.1 修正：** 「窗口全屏」控件虽暴露 InvokePattern，但调用后播放器无变化，已改回 UIA 定位实时位置 + 鼠标点击。消息打开后再次按「消息」时，查找消息面板可见的 `closeImPage` 关闭按钮并直接 InvokePattern；消息入口本身没有 InvokePattern，打开仍用 UIA 定位点击。

> **2.0.2 移动窗口修正：** 用 `GetWindowRect` 与 `Screen.FromHandle(...).WorkingArea` 检查窗口是否部分超出当前显示器；执行 `MESSAGES`（打开时）、`WINDOW_FULLSCREEN`、`SET_SPEED` 前，如有必要用 `SetWindowPos` 把窗口移回可见工作区；窗口大于工作区则先最大化。避免 UIA 屏幕坐标超出屏幕后被 `SetCursorPos` 夹到任务栏。`MESSAGES` 入口不再经过侧栏可见性判断。

`SET_SPEED` 是唯一带参数的命令，参数与命令名用空格分隔，例如 `SET_SPEED 1.5`；非法值（如 2.5、缺少参数）会被电脑端判为未知/无效指令。

> 手机界面的标题从“上滑 / 下滑”改成了动作语义的“下一个视频 / 上一个视频”，但实际发出去的指令和滚轮方向没有变：卡片内上滑 = 下一个，下滑 = 上一个。

### 成功 / 失败回执（电脑 → 手机）

```text
OK <规范化的指令名>
ERR <指令名或原始 token> <单行中文原因>
```

示例：

```text
OK SWIPE_UP
OK FEATURED
OK WINDOW_FULLSCREEN
ERR SWIPE_UP 未找到抖音电脑版窗口，请先打开抖音电脑版
ERR MESSAGES 无法将抖音窗口切到前台，请手动点一下抖音窗口
ERR RM_UNKNOWN 未知指令
```

原因中的换行会压成空格。手机 `OK` 显示为「✓ 已执行 · 指令中文名」；`ERR` 用 Toast 和卡片提示显示。

## 电脑端动作细节

1. **目标判断**：`EnumWindows` 遍历可见顶层窗口 → `GetWindowThreadProcessId` 取 PID → 进程名必须是 `douyin`（即 `douyin.exe`）。Chrome、Edge 等浏览器进程永远不通过。最小化的抖音窗口仍可被选中并自动恢复。
2. **激活**：`ShowWindow(SW_RESTORE)`（最小化时）→ `AttachThreadInput` + `SetForegroundWindow`（必要时 Alt / 恢复回退）。切前台失败返回 `ERR`，不盲目向别的窗口发输入。
3. **鼠标 / 滚轮 / 空格**：`SetCursorPos` 后 `SendInput` 鼠标点击 / 滚轮；空格用 `keybd_event`（补充扫描码，兼容 Chromium）。
4. 每次点击后恢复原来的鼠标光标位置，并写 `remote.log`。
5. **窗口全屏点击（1.8.1 起）**：在 UIA 树中查找当前可见的 `xgplayer-page-full-screen` 控件，点击其矩形中心。消息面板打开会让工具栏左移，UIA 会返回新位置；两个全屏按钮（`xgplayer-fullscreen` 与 `xgplayer-page-full-screen`）中只点前者对应的“窗口全屏”。旧的固定偏移说明仅作为 1.8.0 以前的历史。

## 1.3 的 OCR 自动定位（历史；1.8.0 起导航改用 UIA，仅倍速继续使用 OCR）

`DouyinOcrLocator` 在电脑端每次执行六个导航动作之一时运行：

1. `ActivateWindow` 后等 160 ms 让界面重绘；用 `GetClientRect` + `ClientToScreen` 得客户区，再用 `Graphics.CopyFromScreen` 抓取客户区屏幕图像（此时抖音是前台窗口）。
2. 选择裁剪区域：
   - 侧栏（FEATURED / RECOMMEND / FOLLOWING / FRIENDS / MINE）：`x=0..min(W,210×scale)`，`y=0..min(H,470×scale)`；
   - 右上角（MESSAGES）：`x=W−400×scale..W`，`y=0..90×scale`。`scale = GetDpiForWindow/96`（可被 `DpiScaleOverride` 覆盖）。
3. 把裁剪区域放大 3 倍（高质量双三次插值），PNG 编码成 `SoftwareBitmap`，交给 `OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"))`（失败时用用户配置语言）识别。
4. 对 OCR 的 `OcrLine.Words` 逐词匹配；单字被空格分开时合并相邻 word 的 `BoundingRect`，直到拼出目标两字标签。坐标除以 3 加回裁剪原点，得到客户区像素坐标。
5. 范围校验：侧栏候选要求 `x∈[20,155]×scale`、`y∈[55,380]×scale`，避免把视频字幕里的“我的/朋友”误当导航；消息候选要求 `x≥W−390×scale`、`y∈[8,75]×scale`。
6. 找到则 `ClickClientAt(target, x, y)`；找不到记录 `OCR 未定位 <动作>，使用 settings.json 的校准坐标` 并走上一节的坐标表。OCR 引擎或语言包不可用时只记一次日志并一直使用校准坐标。

本机实测识别到的标签与坐标（客户区，1920×1032、96 DPI）：

| 动作 | OCR 命中的文字 | 坐标约值 |
| --- | --- | --- |
| FEATURED | 精选 | (84, 96) |
| RECOMMEND | 推荐 | (77, 140) 或 (84, 138) |
| MESSAGES | 消息（右上角） | (1639, 41) |
| FOLLOWING | 关注 | (84, 245) |
| FRIENDS | 朋友 | (86, 288) |
| MINE | 我的 | (84, 329) |
| WINDOW_FULLSCREEN | 无文字（固定工具栏图标） | (1842, 1000) |

OCR 是确定性不强的小模型：偶发漏检（例如一个小标签没被识别）时会自动使用校准坐标，动作仍然成功；可按日志确认。

## 1.4 新增动作细节

### 倍速（SET_SPEED）

1. `ExecuteCore` 已激活窗口。`SetSpeed` 先在客户区右下角约 520×120（×DPI）区域抓图并放大 3× 做 OCR，找文字 `倍速` 或匹配 `^\d+(?:\.\d+)?x$` 的当前倍率按钮，取最靠下者；OCR 未命中时使用兜底 `(W − SpeedButtonRightOffset×scale, H − SpeedButtonBottomOffset×scale)`（默认 1920×1032 时为 `(1712,1013)`）。
2. 鼠标光标不恢复到原位，点击该按钮，等待 420ms。抖音弹出竖排倍速菜单（实测 0.75x / 1.0x / 1.25x / 1.5x / 1.75x / 2.0x / 3.0x）。
3. 在右下角约 460×620（×DPI）区域再次抓图并 3× OCR；收集匹配 `(\d+(\.\d+)?)x` 的 token（容忍 `×` 大小写），如果识别到至少 2 个不同倍率才认为菜单已打开。选数值与请求相等的一项，点击其 bounding box 中心。
4. 完成后还原鼠标位置；若未找到菜单/选项，会再点一次倍速按钮关闭弹窗并返回 `ERR`，错误原因区分“没打开倍速菜单”和“菜单里没找到该倍率”。
5. 日志：`OCR 自动定位倍速按钮` / `OCR 未定位倍速按钮，使用校准坐标` / `已将抖音倍速设为 1.5x（选项位置 client=(x,y)）`。本机实测第一步 OCR 未命中走兜底新坐标 `(1712,1013)`；在窗口最大化（客户区 1920×1032）并显示「倍速」文字时，这个位置能点开 7 档菜单。

### 音量

`VOLUME_UP` / `VOLUME_DOWN` 通过 Windows Core Audio 调整默认播放设备，成功回执为 `OK VOLUME_UP 电脑音量 42%`（百分比为调节后的当前主音量）；手机反馈栏直接显示该详情。若 Core Audio 无可用设备或不支持，会返回明确错误。

### 窗口控制与启动

- 1.4 把 `WINDOW_CLOSE` 恢复为**安全的 `WM_CLOSE`**。早期实验发现如果强制结束主进程树，本机抖音启动器只弹出 `douyin_widget.exe` 桌面组件而主窗口无法恢复（详见 README 的已知问题）。因此不强制杀进程；`WM_CLOSE` 的结果取决于抖音自身设置，可能是最小化到托盘。
- `LAUNCH_DOUYIN`：若 `FindDouyinWindow()` 返回最小化窗口，则 `ActivateWindow` 恢复；正常可见则直接返回。否则调用 `DouyinLauncher.LaunchAndWait`。
- `DouyinLauncher.DiscoverLaunchTargets()` 的来源：卸载注册表项（DisplayName 含抖音/Douyin 的 InstallLocation/DisplayIcon/UninstallString 附近递归找 douyin.exe，限深度 2~3）、App Paths、开始菜单+桌面中含抖音/Douyin 的 .lnk（COM WScript.Shell 解析 TargetPath，解析失败则把 .lnk 本身作为候选）、常见安装根目录下名称含 douyin/抖音 的文件夹。无任何固定路径字符串。本机 `--find-douyin` 输出 `E:\douyin\douyin.exe`。
- 候选 exe 用 `Process.Start(UseShellExecute=true, WorkingDirectory=所在目录)` 启动；每个候选最多等 12 秒、每 220ms 用 `FindDouyinWindow()` 查询。若启动抛出异常则继续下个候选。
- `WINDOW_MINIMIZE`/`WINDOW_MAXIMIZE` 使用 `ShowWindow`；`LAUNCH_DOUYIN` 为唯一在未找到窗口时不自动启动的例外（它是专门恢复/启动动作）；`WINDOW_*` 在未找到窗口时返回 ERR 而不试图启动。
- 其它需要有窗口的指令（SWIPE、六个导航、播放/倍速/音量/全屏）在找不到抖音窗口时，会先自动 `LaunchAndWait`，成功后继续执行；失败则 `ERR 未找到… / 没有找到安装位置…`。

## 1.5 新增：全局鼠标 / 电脑触控板

### 默认启用与安全

- 1.5.1 起电脑端始终允许全局鼠标，不再提供开关或设置项；旧 `settings.json` 里的 `AllowGlobalMouse` 会被忽略。
- 蓝牙 `ConnectionChanged(false)` 时主窗体调用 `ReleaseMouseButtons()`；电脑端 `FormClosing` 也会释放。防止出现一直按住左键的状态。
- 鼠标事件在 `ExecuteAsync` 中走独立快速路径，不经过抖音动作的 `_actionGate`，不要求抖音窗口存在。
- `MOUSE_MOVE` / `MOUSE_WHEEL` 由 `BluetoothRfcommClient.ProcessLineAsync` 静默执行：不 `CommandCompleted`、不回 `OK/ERR`，避免 60Hz 吞吐造成蓝牙回执拥塞；其他鼠标指令有回执。
- 无“未开启”状态；用户反馈 1.5.0 真机触控板已全部跑通。

### 指令参数

| 指令 | 参数校验 | 注入方式 |
| --- | --- | --- |
| `MOUSE_MOVE dx dy` | 两个整数，各在 -600..600；手机端 60Hz 合并，超出拆包 | `INPUT_MOUSE`，`MOUSEEVENTF_MOVE`，相对位移 |
| `MOUSE_WHEEL delta` | 非零整数，必须为 120 的整数倍，绝对值 ≤2400 | `MOUSEEVENTF_WHEEL`，`mouseData = delta`（正 = 向上滚） |
| `MOUSE_CLICK left` | 参数 `left` | 左键 down → 40ms → up |
| `MOUSE_CLICK right` | `right` | 右键 down → 40ms → up |
| `MOUSE_CLICK double` | `double` | 两次左键 down/up，中间约 90ms |
| `MOUSE_DOWN left/right` | `left` 或 `right` | 记录状态并发送对应 down；重复 down 不会重复注入 |
| `MOUSE_UP left/right` | `left` 或 `right` | 若记录为按下则发送对应 up；总是清零状态 |

手机端 `TouchpadView` 手势：单指滑动 → 相对移动（1.15× 灵敏度、UI 线程按 16ms 合并）；单指点按（<350ms 且未移动）→ `MOUSE_CLICK left`；双指点按（<450ms 且未滚动）→ `MOUSE_CLICK right`；双指上下滑 → 每 26dp 发出一格 `MOUSE_WHEEL ±120`（手指上滑发 -120，页面下滚）；双指手势结束后剩余单指移动被忽略，避免指针跳动。拖动通过下方「按住左键」→ `MOUSE_DOWN left`，再滑动触摸区，最后「松开左键」→ `MOUSE_UP left`；拖动期间触摸轻点被禁用。

### 手机端菜单与状态

- 顶部两个分类标签：`抖音遥控` / `电脑触控板`；切换时隐藏另一页、把滚动位置归零、释放拖动并重置触摸状态。
- 进入触控板且已连接时发送 `MOUSE_STATUS`。1.5.1 起始终回 `OK MOUSE_STATUS` → 状态条“触控板已就绪 · 滑动即可控制整台电脑鼠标”；若误连旧版电脑端回 ERR，会提示更新电脑端。
- 所有菜单（倍速/窗口控制）继续使用同一 `showOptionsDialog`；1.5 给 `MenuOption` 增加可选 `section` 字段，窗口控制菜单按「窗口操作」「应用」显示分类标题。倍速菜单仍为 7 行紧凑可滚动，3.0x 在列表中。

## 可调设置

`%LOCALAPPDATA%\DouyinBtRemote\settings.json`（1.5.2；不再有全局鼠标开关字段）：

```json
{
  "HomeX": 86, "HomeY": 99,
  "RecommendX": 86, "RecommendY": 138,
  "MessagesRightOffset": 281, "MessagesY": 41,
  "WindowFullscreenRightOffset": 78, "WindowFullscreenBottomOffset": 32,
  "SpeedButtonRightOffset": 208, "SpeedButtonBottomOffset": 19,
  "FollowingX": 86, "FollowingY": 243,
  "FriendsX": 86, "FriendsY": 285,
  "MineX": 86, "MineY": 326,
  "WheelDelta": 120,
  "WheelXPercent": 0.52, "WheelYPercent": 0.45,
  "DpiScaleOverride": 0,
  "ActionDelayMs": 90, "ActivationDelayMs": 90,
  "PhoneAddress": "", "PhoneName": ""
}
```

- 所有坐标基准为 96 DPI 逻辑像素；侧栏坐标相对客户区左上角，`MessagesRightOffset / WindowFullscreenRightOffset` 相对右边缘，`WindowFullscreenBottomOffset` 相对底边缘。实际点击坐标乘当前窗口 DPI 比例（`DpiScaleOverride > 0` 可强制覆盖）。
- `PhoneAddress` / `PhoneName` 自动保存上次成功的手机；清空可忘记该手机。
- 改完重启 `DouyinPcRemote.exe`。

## 调试

```powershell
# 47 项协议 / 配置检查
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe

# 列出 Windows 已配对蓝牙设备
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe --list-phones

# 测试连接指定手机（会真实 SDP + RFCOMM 连接约 2.5 秒）
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe --connect-phone 001122334455

# 真实操作本机已打开的抖音；下面命令会切换页面、全屏，再按需再发一次 WINDOW_FULLSCREEN 退出
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe --exec "SET_SPEED 1.5" VOLUME_UP VOLUME_DOWN WINDOW_MINIMIZE WINDOW_MAXIMIZE TOGGLE_PLAY
```

`remote.log` 关键字：

| 日志 | 含义 |
| --- | --- |
| `准备连接手机：名称 / 地址` | 开始连接 |
| `SDP 查询 名称：Error=Success，Services=0` | 手机可达但没有 SPP 服务（先让手机点“开启等待连接”） |
| `SDP 查询 名称：Error=Success，Services=1` | 找到手机 SPP 服务 |
| `StreamSocket 已连接：名称` / `手机握手成功` | 蓝牙链路和握手成功 |
| `OCR 自动定位 <动作>：client=(x,y)` | 本次点击由 OCR 动态定位 |
| `OCR 未定位 <动作>，使用 settings.json 的校准坐标` | OCR 漏检，用兜底坐标 |
| `OCR 定位失败（改用校准坐标）：…` | OCR/截图异常与原因 |
| `点击窗口全屏按钮（再次点击同一按钮退出）：client=…` | 窗口全屏点击位置 |
| `OCR 自动定位倍速按钮` / `OCR 未定位倍速按钮，使用校准坐标` | 倍速按钮查找结果 |
| `已将抖音倍速设为 1.5x（选项位置 client=(…)）` | 倍速设置成功 |
| `已尝试启动抖音：…` / `已最小化抖音窗口` / `已最大化抖音窗口` / `已向抖音窗口发送关闭请求` | 窗口与启动动作 |

## 为什么这么设计

- **手机 SPP 服务端 + 电脑客户端**：1.1 的 Windows RFCOMM 服务端实际无法被真机发现；反转后 1.2 真机连接成功。
- **OCR 而不是写死坐标**：要求是通用 + 抖音更新后仍可用；中文导航标签是界面上最稳定的信息。文字匹配不受窗口宽高、DPI、深浅色、间距变化影响；找不到时才用兜底坐标。
- **窗口全屏点同一个图标**：这是抖音提供的“窗口全屏”（对应播放器 CSS 全屏）而不是最右侧“进入全屏”；同一按钮天然是切换语义，不依赖键盘焦点。
- **为什么不直接做通用蓝牙 HID**：HID 会向焦点窗口输入，无法保证只控制 `douyin.exe`。当前协议只有固定动作，安全边界清晰。通用“模拟鼠标触控整个电脑”属于后续需求，1.3 未包含。
