# 抖控 · 手机蓝牙遥控抖音 + 电脑触控板

![抖控 1.5](docs/hero.png)

「抖控」由 Android 手机 App 和 Windows 电脑端助手组成。手机是标准蓝牙 SPP 服务端，电脑端主动连接；无需 Wi-Fi、账号或云端。

**当前版本 2.0.2**：抖音界面按钮优先使用 Windows UI Automation 的 **InvokePattern 后台控件动作**：精选/推荐/关注/朋友/我的、点赞/评论/收藏、弹幕、播放/暂停、倍速选项直接调用控件自身动作。2.0.2 修复移动窗口后的坐标失效：窗口部分拖出屏幕时，点击「消息 / 窗口全屏 / 倍速」前会先把窗口移回当前显示器可见工作区；「消息」入口不再依赖侧栏是否可见，因此窄窗口或侧栏隐藏时也能开关。窗口全屏仍采用 UIA 实时定位 + 鼠标点击，因为它暴露的 InvokePattern 实际无效。音量通过 Core Audio 调整并显示百分比。

## 下载文件

编译产物不提交到 Git 仓库，请到 [GitHub Releases](https://github.com/LuMingze111/doukong/releases/latest) 下载：

- 手机：`DouyinRemote-2.0.2.apk`（versionCode 21）
- 电脑：`DouyinPcRemote.exe`（约 73 MB，自包含 .NET 8，无需另装运行时）
- 完整包：`DouyinBtRemote-2.0.2.zip`

## 安装与连接

1. 关闭旧电脑端，运行新的 `DouyinPcRemote.exe`。**旧的「查找并连接手机」记录会保留**。
2. 手机安装 `DouyinRemote-2.0.2.apk`（versionCode 21）。公开仓库版使用中性包名 `com.douyinremote.app`；如果手机曾装过其他包名的版本，请先卸载旧版再安装。
3. 手机点「开启等待连接」，电脑点「查找并连接手机」。
4. 手机顶部「抖音遥控」页面与 1.4 用法相同；点 **「电脑触控板」** 切到鼠标控制页面。

## 抖音遥控

- 顶部醒目的 **播放 / 暂停**，右侧 **倍速**（0.75x / 1.0x / 1.25x / 1.5x / 1.75x / 2.0x / 3.0x）：播放/暂停按 `xgplayer-play` 控件，倍速按 `xgplayer-playback-setting` 控件及 `xgplayer-playratio-item` 选项实时定位，不再发送空格或依赖 OCR。
- **上一个 / 下一个视频**：UIA 找当前可见的视频区域中心后发送滚轮，不再使用窗口百分比坐标。
- 「上一个视频」「下一个视频」只支持点按，已移除卡片内上下滑手势。
- **点赞 / 评论 / 收藏 / 弹幕**：电脑端用 UI Automation 找到对应的界面控件后点击；弹幕按钮在收藏之后。点一下切换一次，再点恢复。
- **音量 + / 音量 −**：通过 Windows Core Audio 调整默认播放设备的系统音量，不发送键盘事件；手机反馈栏会显示当前电脑音量，例如「✓ 电脑音量 42%」。
- **窗口全屏下的快捷操作**：左侧栏隐藏时先发送 Esc 退出窗口全屏，再重新用 UIA 查找导航控件；找不到就明确报错，不再使用普通窗口坐标盲点。
- 快捷操作：**精选、推荐、消息、关注、朋友、我的**（两行三列）。
- **窗口全屏**：抖音视频工具栏倒数第二个图标，点一下进入、再点一下退出。
- **窗口全屏按钮用 UIA 实时定位**：消息面板打开后视频工具栏会左移，也会找到当前可见的 `xgplayer-page-full-screen` 控件，不再按固定坐标点到空白。
- **窗口控制**二级菜单：
  - 分类「窗口操作」：最小化、最大化、关闭抖音
  - 分类「应用」：启动抖音
- 「关闭抖音」发送 `WM_CLOSE`，等同点击窗口关闭按钮（抖音可能按自身设置最小化到托盘）；点「启动抖音」会恢复最小化窗口，或在未运行时动态查找安装位置并启动。
- 1.9.0 倍速改由 UIA 找 `xgplayer-playback-setting` 按钮和 `xgplayer-playratio-item` 选项并点击；找不到就报错，不再退回 OCR 或固定坐标。

## 电脑触控板（1.5 新增）

![电脑触控板](docs/phone-touchpad.png)

### 开启方法

1. 手机先连上电脑，在顶部切到 **「电脑触控板」**。
2. 连接后直接使用，不需要在电脑端另外开启或按任何按钮。
3. 手机页面标题下会显示 **「触控板已就绪 · 滑动即可控制整台电脑鼠标」**。

### 触摸区手势

| 手势 | 功能 |
| --- | --- |
| 单指在触摸区滑动 | 移动电脑鼠标（相对移动，支持多显示器） |
| 单指轻点 | 鼠标左键单击 |
| 双指轻点 | 鼠标右键单击 |
| 双指上下滑动 | 鼠标滚轮（手指上滑 = 向下滚） |
| 点「左键」「右键」「双击」 | 固定点击按钮，更精确 |
| 点「滚轮 ↑」「滚轮 ↓」 | 向上 / 向下滚动一格 |
| 点「按住左键」 | 进入拖动保持状态；手指滑动到目标位置，再点「松开左键」结束 |

拖动保持时按钮会变成红底白字的「松开左键」；此状态会暂时关闭轻点点击，避免误触。切回「抖音遥控」、锁定/离开 App、蓝牙断开或关闭电脑端窗口时，都会自动松开按住的鼠标键。

### 安全设计

- 1.5.1 起全局鼠标**默认可用**，电脑端不再有开关或按钮；连接上手机后触控板就可以直接控制鼠标。
- 控制器收到 `MOUSE_MOVE` / `MOUSE_WHEEL` 属于高频静默流，不逐条回执、不逐条写日志；点击 / 按下 / 松开有回执。
- 断开连接或退出电脑端时，会补发左/右键松开，不会一直“按着左键”。
- 电脑端只接受固定鼠标指令，不接受任意脚本或文件。

### 权限与限制

- 普通权限可以控制桌面、浏览器、资源管理器、Office、抖音等普通窗口。
- **无法点击 UAC 管理员权限确认框（安全桌面）**，也不能模拟 `Ctrl+Alt+Del`。
- 要控制以管理员身份运行的窗口，请也用「以管理员身份运行」启动 `DouyinPcRemote.exe`；仍然不能越过 UAC 安全桌面。
- 独占全屏或带反作弊的游戏可能忽略模拟输入；普通桌面应用可用。
- 蓝牙 SPP 相对鼠标的跟手感取决于电脑与蓝牙环境；移动事件在手机端按约 60Hz 合并发送、超过单包上限自动分批。
- 鼠标加速度由 Windows 指针设置决定；如果觉得快慢不合适，可在 Windows 鼠标设置里调整指针速度。

## UI 统一与导航优化（1.5）

- 顶部新增胶囊分段导航：**抖音遥控 / 电脑触控板**。选中的标签为粉红底白字，未选中为透明底灰字。
- 手机副标题改为「抖音遥控 · 电脑触控板」；电脑端副标题同步为「电脑端 · 抖音遥控与电脑触控板」。
- 「电脑触控板」页面与遥控页面共用同一套深色卡片、圆角、描边与字号层级；连接卡片在两个页面都可见。
- 二级菜单：
  - **窗口控制** 增加分类标题「窗口操作」和「应用」；
  - 倍速菜单保持紧凑可滚动（小屏下也能看到 3.0x），当前倍率带「· 当前」；
  - 所有选项仍是同一款圆角卡片 + 图标 + 标题 + 说明 + `›` 箭头；
  - 所有普通提示弹窗统一为 MaterialAlertDialogBuilder。
- 电脑端 1.5.1 移除了「全局鼠标控制」卡片和按钮，恢复原来的紧凑布局，底部四个按钮重新对齐。

## 协议新增

在原有协议（`WELCOME 1`、`OK <CMD>` / `ERR <CMD> <原因>`）上增加：

| 指令 | 说明 |
| --- | --- |
| `MOUSE_MOVE dx dy` | 相对移动鼠标，`dx/dy` 为 -600~600 的整数；静默无回执 |
| `MOUSE_WHEEL delta` | 滚轮，120 的整数倍（-2400~2400）；静默无回执 |
| `MOUSE_CLICK left` / `right` / `double` | 左键 / 右键 / 左键双击；有回执 |
| `MOUSE_DOWN left|right` | 按住对应鼠标键；有回执 |
| `MOUSE_UP left|right` | 松开对应鼠标键；有回执 |
| `MOUSE_STATUS` | 查询状态；1.5.1 起电脑端始终回 `OK MOUSE_STATUS` |

`MOUSE_MOVE` / `MOUSE_WHEEL` 不逐条回执；`MOUSE_CLICK` / `MOUSE_DOWN` 正常回执。全局鼠标默认启用，不需要授权开关。更详细的坐标/实现说明见 [PROTOCOL.md](PROTOCOL.md)。

## 验证范围（如实）

已做：
- **PC 协议检查 47 项全部通过**（含鼠标移动/滚轮/点击/按下/松开/状态、参数边界、弹幕命令）。
- **PC 鼠标移动实测**：通过 `--exec "MOUSE_MOVE 25 15"` 发送，Windows 光标相对移动了约 (35,20)（系统指针加速）；随后把光标恢复到原位置。`MOUSE_STATUS` 返回 OK。
- **Android 1.5**：Gradle 编译、模拟器安装运行；截图确认顶部两标签和「电脑触控板」页面；触控区、左键/右键/双击/滚轮 ↑/滚轮 ↓/按住左键均可见；未连接时点按只提示连接，不崩溃；两标签来回切换正常，无 AndroidRuntime 崩溃日志。
- **PC 1.5.1 界面**：移除全局鼠标卡片和开关，恢复 780×676 窗口。

未做端到端验证：
- 1.5.0 的电脑触控板用户已反馈“全部都跑通了”（真机蓝牙端到端）；1.5.1 只移除电脑端开关、让鼠标控制默认可用，并更新提示文字，未改蓝牙、输入注入和手势。
- **没有真实演练右键/双击/拖拽的完整鼠标动作**（只验证了代码路径和参数解析）；如果某个动作异常，请告诉我具体按钮和电脑端 `remote.log` 最后几行。
- Windows SPP 蓝牙连接仍沿用 1.2 已验证流程；1.5 未改连接握手。1.2–1.4 的真机连接之前已确认，v1.5 新 APK 未在真机重装验证。
- UIA 是抖音界面控件的优先定位方式；OCR 只在无法从 UIA 布局判断侧栏是否显示时做兜底。没有中文 OCR 且缺少布局标记时，快捷导航会明确报错。

## 更新记录

### 1.5.0
- 新增电脑触控板页面：相对鼠标移动、左/右/双击、滚轮、按住左键拖动、触摸区手势。
- PC 新增「全局鼠标控制」开关（默认关闭）、`SendInput` 鼠标移动/点击/滚轮/按住与松开；断开/关闭时自动释放按键。
- 顶部标签导航、二级菜单分类标题、统一卡片样式；倍速菜单紧凑可滚动。
- 版本号：Android versionCode 8 / versionName 1.5.0；PC ProductVersion 1.5.0。

### 1.5.1
- 移除电脑端「全局鼠标控制」开关和卡片，触控板默认可用，无需电脑端设置。
- 手机提示和帮助去掉“需先在电脑端开启”的说明；状态检查始终返回已就绪。
- 版本号：Android versionCode 9 / versionName 1.5.1；PC ProductVersion 1.5.1。

### 1.5.2（公开仓库版）
- Android 包名/命名空间改为中性标识 `com.douyinremote.app`，Windows 项目公司名改为 `DouyinRemote`。
- 协议文档移除真实手机名和蓝牙地址示例，截图与仓库不包含个人路径或账号。
- 仓库只提交源码、文档和 UI 图；APK/EXE/ZIP 通过 GitHub Releases 发布。
- 版本号：Android versionCode 10 / versionName 1.5.2；PC ProductVersion 1.5.2。

### 1.8.0（基于 1.5.2 的控件版）
- 恢复点赞/评论/收藏/弹幕功能；电脑端改用 Windows UI Automation 控件名称、实时位置和控件结构定位，不使用截图 OCR 或固定坐标。
- 六个快捷导航在窗口全屏下先退出全屏再重新定位；失败不盲点。
- 音量改用 Core Audio API；Android 新增弹幕按钮。
- 版本号：Android versionCode 13 / versionName 1.8.0；PC ProductVersion 1.8.0。

### 1.8.1
- 窗口全屏按钮改用 UIA 实时定位，兼容消息面板打开后的工具栏位移；实测消息面板开关状态下可正常进入/退出窗口全屏。
- 音量调节回执携带当前音量百分比（例如 `OK VOLUME_UP 电脑音量 42%`），手机反馈栏直接显示。
- 版本号：Android versionCode 14 / versionName 1.8.1；PC ProductVersion 1.8.1。

### 1.9.0
- 播放/暂停改用 UIA 的 `xgplayer-play` 控件；倍速按钮及七档选项改用 UIA 的 `xgplayer-playback-setting` / `xgplayer-playratio-item` 控件。
- 上一个/下一个视频的滚轮落点改为 UIA 当前可见视频区域中心；不再使用固定百分比和其他界面按钮坐标。
- 版本号：Android versionCode 15 / versionName 1.9.0；PC ProductVersion 1.9.0。

### 1.9.1
- 修复窗口最大化并进入窗口全屏后，侧栏隐藏状态误判：侧栏可见性改用窗口宽度比例判断；全屏快捷导航会先退出全屏再点击，避免点到隐藏侧栏坐标（如左上角）导致暂停视频。
- 版本号：Android versionCode 16 / versionName 1.9.1；PC ProductVersion 1.9.1。

### 1.9.2
- 修复倍速菜单打不开选项查找失败：倍速菜单是鼠标悬停弹窗，改为点击倍速按钮后保持鼠标在控件上，找到并点击目标倍率后才恢复原光标位置。
- 实测 1.5x 切换成功并恢复到 3.0x；47 项协议检查通过。
- 版本号：Android versionCode 17 / versionName 1.9.2；PC ProductVersion 1.9.2。

### 1.9.3
- 修复普通窗口被误判为左侧栏不可见，导致精选/推荐/消息/关注/朋友/我的全部报“未找到左侧导航控件”的问题：UIA 位置标记或 OCR 识别到侧栏文字任一成立就继续导航，两者都不成立才尝试退出窗口全屏。
- 实测 1920 最大化窗口：普通窗口直接推荐成功；进入窗口全屏后推荐会先检测侧栏不可见、Esc 退出再定位点击。
- 版本号：Android versionCode 18 / versionName 1.9.3；PC ProductVersion 1.9.3。

### 2.0.0
- 抖音界面控件改用 UIA `InvokePattern` 后台直接触发：精选/推荐/关注/朋友/我的、点赞/评论/收藏、弹幕、播放/暂停、窗口全屏、倍速选项不再用鼠标点击。
- 倍速菜单仍由鼠标悬停触发（抖音的菜单是 hover 弹出，没有可用的纯 Invoke 入口），但选中倍率直接 `InvokePattern.Invoke()`，不用鼠标点击。
- 「消息」在 UIA 中没有 InvokePattern（只有 ScrollItemPattern），仍使用 UIA 定位加鼠标点击作为兜底；无其他可用的后台控件动作。
- 版本号：Android versionCode 19 / versionName 2.0.0；PC ProductVersion 2.0.0。

### 2.0.1
- 修复「消息」页面无法关闭：打开后再次点「消息」，UIA 找可见的 `closeImPage` 关闭按钮并直接 `InvokePattern`，无需鼠标。
- 修复「窗口全屏」无反应：`xgplayer-page-full-screen` 虽暴露 InvokePattern，但调用后抖音无动作；改回“UIA 定位当前按钮位置 + 鼠标点击”，继续兼容消息面板造成的工具栏位移。
- 版本号：Android versionCode 20 / versionName 2.0.1；PC ProductVersion 2.0.1。

### 2.0.2
- 修复移动窗口后点击位置失效：窗口部分超出当前显示器工作区时，UIA 算出的屏幕坐标会超出屏幕，鼠标被系统夹到屏幕边界，命中任务栏或视频。现在执行消息、窗口全屏、倍速前先检查窗口矩形，将窗口移回工作区；窗口比工作区大时最大化。
- 修复窄窗口 / 侧栏隐藏时「消息」入口不可用：消息按钮位于顶部，不再先要求侧栏可见；打开后再按消息直接调用 `closeImPage` 的 InvokePattern 关闭。
- 版本号：Android versionCode 21 / versionName 2.0.2；PC ProductVersion 2.0.2。

### 1.4.0
- 倍速、音量、窗口控制、启动抖音、OCR 修复、按钮顺序和图标修订。

### 1.3.0 / 1.2.0 / 1.1.0 / 1.0.0
- 1.3：六个快捷操作 + 窗口全屏 + OCR 导航；1.2：手机 SPP 服务端连接；1.0/1.1：初版。

## 构建与调试

```powershell
# Android
cd android
$env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
.\gradlew.bat assembleRelease

# PC
dotnet publish pc\DouyinPcRemote\DouyinPcRemote.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist\pc

# 协议与配置检查（47 项）
dotnet run --project pc\DouyinPcRemote.Tests -c Release

# 鼠标指令调试（全局鼠标默认启用）
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe --exec "MOUSE_MOVE 25 15"
pc\DouyinPcRemote.Tests\bin\Release\net8.0-windows10.0.19041.0\DouyinPcRemote.Tests.exe --exec MOUSE_STATUS "MOUSE_CLICK left"
```

数据目录：`%LOCALAPPDATA%\DouyinBtRemote\`（`settings.json`、`remote.log`）。沙箱/低完整性环境运行 exe 如遇键鼠注入失败，可 `icacls .\DouyinPcRemote.exe /setintegritylevel Medium`；普通桌面不需要。

## 隐私

- 手机 APK 无 INTERNET、无广告/统计/账号 SDK。
- 蓝牙指令只在本机之间传输；OCR 只在本机内存处理抖音窗口截图，不保存、不上传。
- 手机连接后可直接把整台电脑当触控板使用；电脑端不再有开关或按钮，断开/退出时自动松开鼠标按键。
