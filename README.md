# 抖控--在安卓设备上控制Windows版抖音。

![抖控项目宣传图](docs/hero.png)

「抖控」是面向桌面短视频操作与跨设备输入控制场景的双端控制原型。项目基于 Android、.NET 8 与 Windows 原生输入接口实现，集成标准蓝牙 SPP 连接、抖音桌面版动作遥控、基于 Windows OCR 的界面按钮定位与点击、七档倍速、系统音量、点赞/评论/收藏/弹幕切换、窗口控制与自动启动，以及电脑触控板的相对鼠标移动、点击、滚轮与拖动。

**手机平台：** Android 8.0+  
**电脑平台：** Windows 10 2004+ / Windows 11 x64  
**开发框架：** AndroidX Material Components / .NET 8 WinForms  
**开发语言：** Java / C#  
**通信方式：** Bluetooth Classic SPP（RFCOMM）  
**当前版本：** v1.7.0  
**开发协助：** DeepSeek Harness

> **快捷键依赖说明：** v1.7.0 起，「点赞」「评论」「收藏」「弹幕」通过 Windows OCR 识别抖音界面按钮并移动鼠标点击；只有「播放 / 暂停」仍发送抖音默认的 `Space`。如果用户在抖音里修改了播放快捷键，它可能失效。

## 界面展示

### 手机端

<p align="center">
  <img src="docs/phone-home.png" width="300" alt="手机端抖音遥控页面">
  <img src="docs/phone-touchpad.png" width="300" alt="手机端电脑触控板页面">
</p>

手机端提供「抖音遥控」与「电脑触控板」两个页面，连接卡片在两个页面均可见；触控板支持手势与下方的固定按键。

### Windows 电脑端

<img src="docs/pc-helper.png" width="760" alt="Windows 电脑端界面">

Windows 电脑端负责蓝牙连接、抖音窗口识别、遥控动作与全局鼠标注入。当前版本默认启用全局鼠标，界面不包含额外开关。

## 已验证功能

- 蓝牙 SPP 连接：手机作为 RFCOMM 服务端，电脑端主动查询并连接，使用标准 SPP UUID；已配对设备可记忆，下次自动尝试连接
- 抖音播放控制：顶部大号「播放 / 暂停」按钮，以及独立的七档倍速按钮（`0.75x`、`1.0x`、`1.25x`、`1.5x`、`1.75x`、`2.0x`、`3.0x`）
- 互动切换：点赞、评论、收藏、弹幕四个按钮由电脑 OCR 定位界面按钮后点击，不使用快捷键；每次点按切换状态——点赞↔取消点赞、打开↔关闭评论区、收藏↔取消收藏、显示↔关闭弹幕。弹幕按钮位于收藏之后；电脑端识别底部最左侧「弹」开关，不点旁边的弹幕设置
- 视频切换：「上一个视频」「下一个视频」支持点按，卡片内不再响应上下滑手势
- 音量控制：音量 + / 音量 − 发送带扩展键标志的 Windows 系统媒体键，只调整电脑系统音量，不再误触收藏或弹幕
- 快捷导航：精选、推荐、消息、关注、朋友、我的六个入口；电脑端通过 Windows OCR 自动定位界面中文标签。窗口全屏下左侧栏隐藏时，会先退出窗口全屏再重新识别，避免沿用普通窗口坐标误点视频
- 窗口全屏：点击抖音视频工具栏倒数第二个「窗口全屏」图标，同一按钮切换进入和退出
- 窗口控制：窗口最小化、最大化、关闭与启动抖音；关闭通过 `WM_CLOSE` 实现
- 自动启动：查找安装位置时读取卸载注册表项、App Paths、开始菜单、桌面快捷方式及常见安装目录，不写死磁盘路径；启动失败或找不到窗口时返回明确提示
- 电脑触控板：相对鼠标移动、左键、右键、双击、滚轮、按住左键拖动；触控区域支持单指滑动、单指点按、双指点按与双指滚动
- 鼠标控制默认启用，不需要在电脑端打开开关；蓝牙断开或关闭电脑端时自动松开鼠标按键
- 双端界面：顶部「抖音遥控 / 电脑触控板」分段导航，统一的深色圆角卡片、二级菜单分类标题及表单弹窗

## 系统组成与运行环境

| 模块 | 职责 |
| --- | --- |
| Android 手机端 | SPP 服务端、连接与等待状态管理、遥控按钮、触控板手势与指令发送 |
| Windows 电脑端 | SPP 客户端、抖音窗口控制、OCR 界面定位、键盘与鼠标输入注入、启动位置发现 |
| 蓝牙链路 | Bluetooth Classic SPP，标准 UUID `00001101-0000-1000-8000-00805F9B34FB` |
| 本地数据 | `%LOCALAPPDATA%\DouyinBtRemote\settings.json` 与 `remote.log` |

手机 APK 不申请 INTERNET 权限；系统不需要 Wi-Fi、账号或云端服务，蓝牙指令只在手机与电脑之间本地传输。

## 软件架构

```text
Android App (Java)
  MainActivity / TouchpadView / Bluetooth SPP Server
                         |
              newline-delimited UTF-8 commands
                         |
Windows Helper (C# / .NET 8 WinForms)
  BluetoothRfcommClient -> DouyinController -> Win32 SendInput / OCR / Window API
                                      -> DouyinLauncher
```

- `MainActivity`：单 Activity 双页面结构，负责连接状态、抖音遥控、倍速与窗口菜单、触控板状态和指令调度。
- `TouchpadView`：自定义触摸控件，处理单指相对移动、左右键轻点、双指滚轮，并将移动事件按约 60Hz 合并发送。
- `BluetoothRfcommClient`：实现手机主动发布 SPP 服务、电脑端连接的通信流程；逐行解析 UTF-8 指令。`MOUSE_MOVE` 与 `MOUSE_WHEEL` 为高频静默流，不逐条回执。
- `DouyinController`：抖音动作入口与全局鼠标快速路径；统一处理倍速、音量、窗口动作以及鼠标移动、点击、滚轮和按键保持状态。
- `DouyinOcrLocator`：使用 Windows 内置 OCR 定位左侧导航、消息入口和倍速菜单；倍速项识别支持 OCR 词合并与固定菜单几何位置兜底。
- `DouyinLauncher`：动态发现抖音安装位置并启动，支持恢复最小化窗口。
- `RemoteSettings` / `SettingsStore`：保存窗口坐标兜底值、动作延迟、手机记忆和日志路径配置。
- `DouyinPcRemote.Tests`：协议解析、配置默认值及鼠标指令边界检查。

## 蓝牙通信协议

应用层使用 UTF-8 文本帧，手机发送一行或一条带参数命令，电脑返回：

```text
WELCOME 1
TOGGLE_PLAY
SWIPE_UP
SET_SPEED 1.5
MOUSE_MOVE 25 15
OK MOUSE_CLICK
ERR MOUSE_CLICK 参数无效
```

主要指令如下：

| 分类 | 指令 |
| --- | --- |
| 抖音导航 | `FEATURED`、`RECOMMEND`、`MESSAGES`、`FOLLOWING`、`FRIENDS`、`MINE` |
| 播放控制 | `TOGGLE_PLAY`、`SWIPE_UP`、`SWIPE_DOWN`、`SET_SPEED <档位>`、`WINDOW_FULLSCREEN` |
| 互动切换 | `TOGGLE_LIKE`、`TOGGLE_COMMENT`、`TOGGLE_FAVORITE` |
| 系统与窗口 | `VOLUME_UP`、`VOLUME_DOWN`、`WINDOW_MINIMIZE`、`WINDOW_MAXIMIZE`、`WINDOW_CLOSE`、`LAUNCH_DOUYIN`、`PING` |
| 全局鼠标 | `MOUSE_MOVE dx dy`、`MOUSE_WHEEL delta`、`MOUSE_CLICK left/right/double`、`MOUSE_DOWN left/right`、`MOUSE_UP left/right`、`MOUSE_STATUS` |

完整帧格式、参数范围与调试方法见 [PROTOCOL.md](PROTOCOL.md)。

## 电脑触控板手势

| 手势 / 按键 | 功能 |
| --- | --- |
| 单指滑动 | 移动电脑鼠标（相对位移，支持多显示器） |
| 单指点按 | 鼠标左键单击 |
| 双指点按 | 鼠标右键单击 |
| 双指上下滑动 | 鼠标滚轮（手指上滑对应向下滚动） |
| 「左键 / 右键 / 双击」 | 固定点击按钮 |
| 「滚轮 ↑ / 滚轮 ↓」 | 向上 / 向下滚动一格 |
| 「按住左键」→ 滑动 →「松开左键」 | 按住鼠标左键拖动；拖动期间禁用轻点避免误触 |

## 权限与边界

- 普通权限可控制桌面、浏览器、资源管理器、Office 和抖音等普通窗口。
- 无法操作 Windows UAC 管理员权限确认框（安全桌面），也无法模拟 `Ctrl+Alt+Del`。
- 控制管理员窗口时，需要以管理员身份运行电脑端助手；仍不能越过 UAC 安全桌面。
- 独占全屏或带反作弊机制的游戏可能忽略模拟输入。
- 「播放 / 暂停」仍依赖抖音默认快捷键 `Space`；修改该快捷键后可能失效。点赞、评论、收藏、弹幕改用 OCR 点击，不依赖快捷键。
- 点右侧互动按钮要求抖音窗口在前台并显示视频；OCR 无法识别时会明确报错，不会用快捷键或普通窗口坐标盲点。窗口全屏下点快捷操作会退出窗口全屏。
- 电脑端仅接受固定鼠标指令，不接受任意脚本或文件传输；关闭窗口或断开蓝牙时自动松开所有按住的鼠标键。

## 下载与安装

编译产物不提交到 Git 仓库，请从 [GitHub Releases](https://github.com/LuMingze111/doukong/releases/latest) 下载：

- 手机：`DouyinRemote-1.7.0.apk`（versionCode 12）
- 电脑：`DouyinPcRemote.exe`（约 73 MB，自包含 .NET 8）
- 完整包：`DouyinBtRemote-1.7.0.zip`

安装与连接步骤：

1. 关闭旧电脑端，运行新的 `DouyinPcRemote.exe`。
2. 手机安装 `DouyinRemote-1.7.0.apk`。公开仓库版包名为 `com.douyinremote.app`；如手机曾安装其他包名的旧版，请先卸载旧版再安装。
3. 手机点击「开启等待连接」，电脑端点击「查找并连接手机」。
4. 连接成功后，手机顶部「抖音遥控」与「电脑触控板」两个页面可直接使用。

## 配置与构建

Android 端需要 JDK 和 Android SDK；电脑端需要 .NET 8 SDK。

```powershell
# Android
cd android
$env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
.\gradlew.bat assembleRelease

# Windows
dotnet publish pc\DouyinPcRemote\DouyinPcRemote.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist\pc

# 协议与配置检查（50 项）
dotnet run --project pc\DouyinPcRemote.Tests -c Release
```

抖音界面改版时，可在 `settings.json` 中调整导航兜底坐标、弹幕开关的相对兜底坐标（`DanmakuX / DanmakuBottomOffset`）、窗口全屏按钮相对偏移和倍速按钮兜底偏移；OCR 正常识别时不需要修改这些值。

## 目录结构

```text
android/
  app/src/main/java/com/douyinremote/app/
    MainActivity.java        双页面控制、指令发送、状态与菜单
    TouchpadView.java        触摸板手势
  app/src/main/res/          布局、图标、主题资源

pc/
  DouyinPcRemote/
    MainForm.cs              电脑端界面与连接状态
    DouyinController.cs      抖音动作与全局鼠标注入
    DouyinOcrLocator.cs      OCR 导航与倍速定位
    DouyinLauncher.cs        动态查找并启动抖音
    BluetoothRfcommClient.cs 蓝牙 SPP 客户端
    Protocol.cs              指令解析与校验
    RemoteSettings.cs        配置与日志路径
  DouyinPcRemote.Tests/      协议与边界检查

docs/
  phone-home.png             手机端抖音遥控页面
  phone-touchpad.png         手机端电脑触控板页面
  pc-helper.png              Windows 电脑端
  hero.png                   项目封面图
```

## 验证情况

已在 Android 真机与 Windows 电脑上验证过蓝牙配对与连接、播放/暂停、倍速、窗口控制、六个快捷导航入口和电脑触控板等既有链路。v1.7.0 在 Windows 电脑上实测了 OCR 打开/关闭评论区、点赞/收藏/弹幕切换与恢复、音量键无误触，以及窗口全屏下「推荐」「消息」快捷导航的退出全屏重试；Android v1.7.0 release 构建通过。电脑端 50 项协议与配置检查全部通过。

## 开发说明

「抖控」的架构设计、Android 与 Windows 双端实现、UI 设计、OCR 定位、蓝牙协议调试、测试与发布文档在 **DeepSeek Harness** 的辅助下完成；需求定义、真机测试与最终验收由项目作者完成。所有功能均经 Android 真机与 Windows 电脑实测验证。
