# MicSwitcher 🎤

Windows 麦克风切换工具（个人自用 + 学习），C# + WPF 实现。

常驻系统托盘，支持**手动切换 / 锁定 / 自动按声音切换**麦克风，以及静音、轮流切换、开机自启。

## 功能

| 功能 | 说明 |
|---|---|
| ✋ 手动切换 | 托盘右键 / 设置窗口里点选任意麦克风设为默认 |
| 🔒 锁定模式 | 锁定当前默认麦，Windows 或别的程序改了会被自动改回 |
| 🤖 自动模式 | 两种策略二选一：按声音大小切换 / 按新设备接入切换 |
| 🔄 轮流切换 | 在多个麦克风间轮流设为默认 |
| 🎤 静音 | 全局静音 / 取消静音当前默认麦 |
| 🚀 开机自启 | 写当前用户 `Run` 键，启动后最小化进托盘 |
| 🖥 单实例 | 重复启动会**直接把已运行的窗口唤到前台**（先发唤醒事件，失败再找窗口置前），不弹「已在运行」的提示 |
| ⌨️ 全局热键 | 默认 `Ctrl+Alt+M` 静音、`Ctrl+Alt+N` 下一个、`Ctrl+Alt+P` 上一个；**可录制自定义**，也可从预设里选 |
| 🔊 通信角色同步 | 切默认麦时同时改「通信设备」角色，Teams / 会议软件跟着变 |

## 界面结构

分成**主窗口**和**详细设置**两个窗口，主窗口只放日常操作。

### 主窗口（日常用）

```
┌──────────────────────────────────────────────────────────────┐
│ 🎤 MicSwitcher                                                │
├──────────────┬───────────────────────────────────────────────┤
│ 模式          │ 麦克风设备                                    │
│  ✋ 手动  [●] │ ┌─────────────────────────────────┐  ▲ ▼ ⠿  │
│  🤖 自动  [○] │ │ 麦克风名称                       │          │
│ ──────────── │ │ [默认] 🔇已静音                  │          │
│ 自动策略      │ └─────────────────────────────────┘          │
│  ○ 按声音大小 │ ┌─────────────────────────────────┐  ▲ ▼ ⠿  │
│  ○ 按新设备   │ │ 另一个麦克风                     │          │
│ ──────────── │ └─────────────────────────────────┘          │
│  🔒 锁定当前麦│                                               │
├──────────────┴───────────────────────────────────────────────┤
│ ⚙ 设置                                            刷新        │
└──────────────────────────────────────────────────────────────┘
```

- 左侧「手动 / 自动 / 锁定」三个**互斥单选**，任一时刻只有一个被选中。
- 自动策略区域只在选中「自动」时展开；手动 / 锁定模式下整块收起，不再与模式选项混排。
- 模式会写进 `settings.json` 的 `Mode` 字段（`Manual` / `Auto` / `Locked`），启动时由 `AppServices.RestoreMode()` 恢复，开机自启同样生效。
- 设备卡片右侧：`▲ ▼` 上下移动一位，**两张卡片会像黑板上下两半一样对推交换**（被移动的滑向目标位、另一张反向让位，210ms 缓动后才落定）。
- **长按拖拽排序**：在卡片上按住约 0.2 秒，卡片会「浮起来」——用 `Popup` 承载的幽灵卡片，
  圆角裁剪 + 柔和投影、跟手无延迟，**可以拖出窗口也不会被裁切**；
  拖到别的卡片缝隙时会出现一条带绿色光晕的插入指示线（换位置时轻轻弹一下），
  松手时幽灵卡片先滑入槽位，**这时才真正写入优先级**；按 Esc 可取消。
- 顺序存进 `settings.json` 的 `DevicePriority`。
- 双击卡片 = 设为默认；底部按钮对选中的设备生效。
- 左下角 **⚙ 设置** 打开详细设置窗口。

### 详细设置（低频用）

**左侧分类导航 + 右侧可折叠分组**（点左边某一类，右边只展开那一段）：

| 分类 | 内容 |
|---|---|
| 启动 | 开机自启动、启动时最小化到托盘、**开机自启延迟启动**（等音频服务就绪，可调 1–60 秒） |
| 窗口与托盘 | 关闭时最小化、显示托盘图标、**托盘图标反映静音状态**、同步通信设备角色 |
| 通知 | 自动切换时弹提示 |
| 自动模式 | **静音阈值 / 防抖次数 / 采样间隔** 三个滑杆，改完立即生效 |
| 快捷键 | 总开关 + **每个动作独立开关** + 下拉预设 / 录制 + 冲突检测 |
| 设备管理 | 给设备起**别名**、勾选**排除**（排除的设备不参与自动切换、不进托盘菜单） |
| 关于 | 版本信息 |

### 自动模式有两种策略（二选一）

| 策略 | 行为 |
|---|---|
| 🎚 按声音大小 | 周期性采样所有麦克风电平，谁在说话就切到谁（带 3 次防抖，静音不动） |
| 🔌 按新设备 | 监听新的录音设备接入，插上麦克风就切过去 |

### 设置项一览

| 分组 | 开关 | 作用 | 存哪 |
|---|---|---|---|
| 启动 | 开机自启动 | 登录 Windows 后自动运行 | 注册表 `Run` 键 |
| 启动 | 启动时最小化到托盘 | 启动后不弹设置窗口，直接进托盘 | `settings.json` |
| 窗口与托盘 | 关闭时最小化到托盘 | 点 ✕ 时缩到托盘而非退出 | `settings.json` |
| 窗口与托盘 | 显示托盘图标 | 关掉后托盘不留图标（再次启动程序可唤出设置窗口） | `settings.json` |
| 窗口与托盘 | 同步通信设备角色 | 走「通信」角色的应用（会议软件）是否跟随 | `settings.json` |
| 通知与快捷键 | 自动切换时弹提示 | 自动切麦时弹气泡，关掉则静默切换 | `settings.json` |
| 通知与快捷键 | 启用全局热键 | 见上表三个热键 | `settings.json` |

配置存在 exe 同目录的 `settings.json`；除「开机自启动」写注册表外，其余都是本地偏好。
`DevicePriority` 字段保存设备优先级顺序，托盘菜单和设置窗口都按它排序。

### 热键可自定义

详细设置里三个动作（静音 / 下一个 / 上一个）都能改：

- **录制**：点「录制」后直接按下想要的组合键，立刻生效并写进 `settings.json`
- **预设**：下拉里内置 `Ctrl+Alt+M`、`Ctrl+Alt+N`、`Ctrl+Alt+P`、`Ctrl+Shift+M`、`Ctrl+Alt+1/2`、`Ctrl+Alt+F9/F10`
- 必须含至少一个修饰键（Ctrl / Alt / Shift / Win）；三个动作不能重复
- **冲突检测**：设热键前会用一个独立隐藏窗口「试注册」一次（注册后立刻注销，不影响现有热键）。
  若返回 `ERROR_HOTKEY_ALREADY_REGISTERED(1409)` 说明被系统或别的程序占用，
  会弹窗说明并回退到原来的组合键；面板底部也会汇总显示「哪些没注册上 / 哪些重复」
- 程序启动时若某个热键注册失败，托盘会弹一次气泡提示去设置里更换

### 托盘右键菜单（精简版）

```
🎤 <当前麦克风>            （只读）
────────────────
切换麦克风          ▸  <设备列表，单选打勾>
下一个麦克风
🎤 静音当前麦 / 🔇 取消静音
────────────────
模式                ▸  手动 / 自动·按声音大小 / 自动·按新设备 / 锁定当前麦
🚀 开机自启              （勾选）
────────────────
⚙ 设置…
❌ 退出
```

## 环境要求（本机特有，重要）

- **.NET 8 SDK 装在 `D:\TOOLS\dotnet-sdk`**（不是系统默认 `C:\Program Files\dotnet`，那里面只有运行时、没 SDK）。
- 本机 `C:\Users\qiuke\` 下的 `.dotnet`、`AppData\Roaming\NuGet` 目录**无法写入**，
  所以构建时必须把 `DOTNET_CLI_HOME`、`NUGET_PACKAGES`、`APPDATA` 等重定向到 `D:\TOOLS\dotnet-home`。
- 这些环境变量已经封装进 `build.cmd` / `run.cmd` / `test.cmd`，**直接跑脚本即可，不要裸敲 `dotnet build`**。
- **临时目录用 `D:\TOOLS\dotnet-home\tmp-run`，不是 `…\tmp`**。
  旧 `tmp` 目录积累 330 个历史条目后出现间歇性写入失败：MSBuild 写 `.rsp` 报
  `Access to the path ... is denied`，vstest 的 testhost 则报 `Win32Exception(5) 拒绝访问`。
  后者极易被误判成「权限不足 / 受限令牌」，实际根因是临时目录写不进去。
- 三个脚本都设了 `MSBUILDDISABLENODEREUSE=1` 与 `DOTNET_CLI_USE_MSBUILD_SERVER=0`：
  否则构建结束后 MSBuild 进程会驻留并占住临时文件，与另一个同时构建的进程
  （例如 VS Code 里的码道）互相干扰。

## 测试

`test.cmd` 跑全套 xunit 用例，当前 **154 个全部通过**，约 0.5 秒。

| 测试类 | 用例 | 覆盖什么 |
|---|---|---|
| `HotkeyGestureTests` | 11 | 热键文本解析与格式化往返、非法输入拒绝 |
| `DevicePeakReaderTests` | 15 | float32 与 8/16/24/32-bit PCM 峰值解码、扩展格式归一化、不支持位深 |
| `SwitchPolicyTests` | 15 | 自动切换判定：静音、防抖、相对判据、平局、候选换人 |
| `SwitchCooldownPolicyTests` | 14 | 切换冷却、虚拟→真实回退门槛与真实设备接管门槛：边界值、未达门槛、首切放行 |
| `RecoveryPolicyTests` | 12 | 默认设备失效时的恢复目标：优先级、电平、全虚拟退化 |
| `VirtualDeviceDetectorTests` | 16 | 虚拟声卡关键字识别（正例与真实麦克风反例） |
| `ArrivalPolicyTests` | 9 | 新设备接入比对：空枚举保留基线、拔了再插算新到 |
| `AppConfigTests` | 12 | 优先级排序、别名空值回退、配置序列化往返、旧配置缺字段兜底 |
| `DeviceListOrderingTests` | 10 | 排序 → 排除 → 别名三层规则的叠加顺序 |
| `AudioDeviceServiceTests` | 3 | 设备枚举不抛异常（无音频设备时得到空列表，不断言数量） |

判定、恢复、接入、排序几块都是纯函数，不依赖音频设备；`AudioDeviceServiceTests`
需要真实 Windows 会话。

`smoke.cmd` 覆盖单元测试碰不到的部分：它启动真程序，确认进程活过初始化、
托盘图标创建流程确实跑到了，然后自动关闭。UI 层改动后先跑它，
避免「单元测试全绿但界面根本起不来」。


## 快速开始

```bat
build.cmd          :: 编译整个解决方案（Debug）
run.cmd            :: 编译并启动（托盘常驻，右键托盘操作）
test.cmd           :: 跑单元/集成测试
smoke.cmd          :: 启动冒烟：启动 → 等 9 秒 → 查托盘日志 → 关闭
build.cmd Release  :: 编译 Release 版
```

```powershell
.\部署到桌面.ps1    :: ⭐ 推荐：复制到桌面 + 修正完整性级别 + 启动（托盘图标才会显示）
```

编译产物：`MicSwitcher.App\bin\Debug\net8.0-windows\MicSwitcher.App.exe`

首次运行后，任务栏右下角会多一个图标，右键即可切换麦克风、切换模式、开关自启。

## ⚠️ 必须在「普通目录」运行（托盘图标不显示的唯一原因）

**不要直接从 `D:\works-dsh` 里双击 exe。** 这个工作区被打了 **Low 完整性标签**
（`Mandatory Label\Low Mandatory Level`），从里面启动的进程会继承 Low 权限，导致：

| 现象 | 原因 |
|---|---|
| 托盘图标不显示 | Low 进程向 Medium 的任务栏注册图标 → `Shell_NotifyIcon` 返回 `ERROR_ACCESS_DENIED(5)` |
| 开机自启失败（`Requested registry access is not allowed`）| 同样是 UIPI 拦截 |

**诊断办法**：`icacls "D:\works-dsh"`，若看到 `Mandatory Label\Low Mandatory Level` 即中招。

**正确做法**：把编译产物复制到普通目录（桌面 / `D:\MicSwitcher` 等）再运行。
仓库根目录的 `部署到桌面.ps1` 会自动完成「复制到桌面 + `icacls /setintegritylevel Medium /T` + 启动」：

```powershell
# 右键「使用 PowerShell 运行」，或在该目录下执行：
powershell -ExecutionPolicy Bypass -File .\部署到桌面.ps1
```

手动等价命令（PowerShell 里 `%USERPROFILE%` 不生效，要用 `$env:USERPROFILE`）：

```powershell
robocopy "D:\works-dsh\works\working\MicSwitcher\MicSwitcher.App\bin\Debug\net8.0-windows" "$env:USERPROFILE\Desktop\MicSwitcher" /E
icacls "$env:USERPROFILE\Desktop\MicSwitcher" /setintegritylevel Medium /T /C
Start-Process "$env:USERPROFILE\Desktop\MicSwitcher\MicSwitcher.App.exe"
```

`Shell_NotifyIcon` 的完整性级别规则（Windows UIPI）：**低完整性进程不能向中/高完整性进程发消息**，
而任务栏 `explorer.exe` 固定是 Medium。所以托盘程序必须以 Medium 及以上运行。

### 托盘图标必须是真实 .ico 文件

即使 `Shell_NotifyIcon` 调用成功（托盘里出现一个空槽位），**运行时用 GDI+ 现画的 HICON 也可能显示为空白**。
本项目改用随程序发布的真实多尺寸图标 `MicSwitcher.App/Assets/app.ico`（16/24/32/48/64/128，BMP 格式），
构建时自动复制到输出目录的 `Assets\app.ico`，运行时用 `new Icon(path)` 从磁盘加载，
并用静态字段持有引用防止句柄被 GC 回收。Cherry Studio 等成熟项目也是「发布真实 .ico」这一做法。


## 架构

```
MicSwitcher/
├── MicSwitcher.Core/            # 核心逻辑（无 UI，面向 .NET Standard 可测）
│   ├── Audio/
│   │   ├── Native/PolicyConfig.cs   # 非公开 COM 接口 IPolicyConfig 封装（设默认设备）
│   │   ├── AudioDeviceInfo.cs        # 设备快照模型
│   │   ├── AudioDeviceService.cs     # 枚举/静音/切默认/读系统峰值表（基于 NAudio）
│   │   ├── DevicePeakReader.cs       # 每设备开共享模式 WasapiCapture 实测峰值
│   │   └── VirtualDeviceDetector.cs  # 按设备名识别虚拟声卡
│   ├── AutoSwitch/SwitchPolicy.cs    # 切换判定规则（纯函数，可单测）
│   ├── AutoSwitch/SwitchCooldownPolicy.cs # 切换冷却与虚拟→真实回退门槛（纯函数，可单测）
│   ├── AutoSwitch/RecoveryPolicy.cs  # 默认设备失效时选谁接手（纯函数，可单测）
│   ├── AutoSwitch/ArrivalPolicy.cs   # 新设备接入比对（纯函数，可单测）
│   ├── AutoSwitch/LevelMonitor.cs    # 自动策略①：按电平选最佳麦
│   ├── AutoSwitch/DeviceWatcher.cs   # 自动策略②：监听新麦克风接入
│   ├── Config/DeviceListOrdering.cs  # 排序 → 排除 → 别名（纯函数，可单测）
│   ├── Locking/DefaultGuard.cs       # 锁定守护（IMMNotificationClient + 轮询兜底）
│   └── Startup/AutoStart.cs          # 开机自启（Run 注册表键）
├── MicSwitcher.App/             # WPF 外壳（托盘 + 两个窗口）
│   ├── App.xaml(.cs)             # Application 生命周期 + 组合根（227 行）
│   ├── AppServices.cs            # 服务容器 + 三模式互斥
│   ├── AppMetadata.cs            # 程序名与版本号
│   ├── DiagnosticsService.cs     # tray-diag.log、环境探测、完整性检查
│   ├── NativeMethods.cs          # 全部 Win32 P/Invoke 集中处
│   ├── SingleInstanceService.cs  # 单实例互斥量 + 唤醒事件
│   ├── HotkeyService.cs          # 全局热键注册/注销/按签名重载
│   ├── HotkeyProbe.cs            # 注册前探测组合键是否已被占用
│   ├── TrayIconHost.cs           # 托盘图标、气泡、当前菜单引用
│   ├── TrayMenuBuilder.cs        # 右键菜单构建
│   ├── TrayCommands.cs           # 模式切换、切设备、轮换、静音、自启
│   ├── SettingsWindow.xaml(.cs)  # 主窗口
│   └── PreferencesWindow.xaml(.cs) # 详细设置窗口
└── MicSwitcher.Tests/           # xunit 测试（103 个用例）
```

> **重构进度（2026-11-22）**：`App.xaml.cs` 从 909 行拆到 227 行，分五批执行。
> 已完成：批次 1（`NativeMethods` / `DiagnosticsService`）、2（`HotkeyService`）、
> 3（`SingleInstanceService`）、4a（`TrayIconHost` / `TrayMenuBuilder`）、
> 4b（`TrayCommands`）。
> **批次 5 未开始**：`AppBootstrapper`（启动编排）、`SettingsWindowCoordinator`、
> `ShutdownCoordinator` 三个类还没建，App 里仍留着 `ShowSettings` / `ApplyConfig` /
> `ExitApp`。需在托盘与退出流程通过真机验收后再排。

## 核心技术 API

| 做什么 | 用什么 |
|---|---|
| 设为默认设备 | 非公开 COM 接口 `IPolicyConfig.SetDefaultEndpoint()`（GUID `F8679F50-850A-41CF-9C72-430F290290C8`） |
| 静音 | `IAudioEndpointVolume.SetMute()`（经 NAudio 封装） |
| 枚举设备 | `IMMDeviceEnumerator.EnumAudioEndpoints()`（经 NAudio） |
| 读输入电平 | `DevicePeakReader`：每个设备一条共享模式 `WasapiCapture`，直接从音频缓冲算峰值（支持 float32 / 8·16·24·32-bit PCM，`WAVE_FORMAT_EXTENSIBLE` 先归一化） |
| 读系统峰值表 | `IAudioMeterInformation.GetPeakValue()`（经 NAudio `MasterPeakValue`），仅作实测失败时的回退 |
| 监听默认设备变动 | `IMMNotificationClient.OnDefaultDeviceChanged`（经 NAudio） |

> `IPolicyConfig` 是 Windows 非公开接口，SoundSwitch、AudioDeviceSwitcher 等工具都用同一机制；
> 它稳定但不受官方担保，界面上把切换封装在 try/catch 里以防未来 Windows 变更。

## 电平自动切换的工作原理

`LevelMonitor` 每 ~300ms 采样一次所有麦克风的峰值（由 `DevicePeakReader` 实测，见下），
维护一个滑动窗口（默认 6 个样本 ≈ 1.8 秒）算平均电平：

1. 最强设备的窗口平均电平 **低于静音阈值**（默认 0.4%）→ 视为没人说话，不动。
2. 最强设备持续达标 **3 个采样周期**（防抖）→ 才自动 `SetDefaultEndpoint` 切过去。
3. 切完触发 `Switched` 事件，托盘弹气泡 + 刷新菜单。

这些参数（采样间隔 / 静音阈值 / 防抖次数）可以在「设置 → 自动模式」里用滑杆调，改完立即生效。

**判定规则是纯函数**：`SwitchPolicy.Evaluate()` 输入各设备的窗口平均电平与当前防抖状态，
输出「切不切、切给谁、下一轮的防抖计数」，不碰 COM、不持状态；
`LevelMonitor` 只负责枚举设备、读电平、执行 `SetDefaultEndpoint` 这些副作用。
好处是判定表可以在任意环境（含 CI、无需音频设备）逐条断言——
这段规则连续出过两次问题（虚拟声卡电平恒 0、默认设备失效死锁），以前只能靠真机试。
测试见 `SwitchPolicyTests`，`tray-diag.log` 的「电平跟踪」行也会打印本轮判定原因。

**为什么不用系统峰值表**：`IAudioMeterInformation.MasterPeakValue` 只反映「有没有客户端在使用该端点」，
虚拟声卡（VB-Cable / Voicemeeter 的 CABLE Output）在没有程序采集时会**恒为 0**，
自动切换就永远看不到它的声音。所以 `DevicePeakReader` 改成**对每个设备开一条共享模式
`WasapiCapture`，直接从音频缓冲算峰值**（打不开时自动回退到系统峰值表）。

**相对电平判据**：除了绝对静音阈值，还会比较「最响设备」和「当前设备」的电平——
只要最响的那台明显更响（≥1.5 倍且超过阈值一半），即使它没到绝对阈值也会切过去，
避免虚拟声卡这类电平偏小的设备被漏掉。默认阈值也调低到 0.4%，设置里可调（0.1%–50%）。

**虚拟声卡优先让位**：虚拟声卡（Mic You / VB-Cable / Voicemeeter 等，按设备名关键字识别）
在「都没声音」时不会一直占着默认麦克风——程序会自动切到一个真实设备待命；
一旦虚拟声卡真的收到声音（比如手机连上了），又会切过去。
可在「设置 → 自动模式」里用「优先使用真实设备」关掉这个行为。

**切换冷却与回退门槛（v1.0.6）**：为消除「真实麦 ↔ 虚拟声卡」频繁拉锯，自动切换引擎加了两道门槛（规则抽在纯函数 `SwitchCooldownPolicy`，可单测）：
- **冷却**：每次切换成功后用 `Stopwatch` 记录时间戳（单调时钟，不受系统时间调整影响），下一次自动切换需至少间隔 `SwitchCooldownMs`（默认 5000ms，夹取 0–60000）。防抖切换与虚拟→真实回退两条路径都受约束。
- **连续静默门槛**：`Silent` 分支累加连续静默轮数，只有连续静默达到 `PhysicalFallbackQuietSamples`（默认 5，夹取 1–100）才允许 `TryPreferPhysical` 回退到真实设备；任一轮检测到有效电平就把计数清零。
- **紧急恢复不受限**：`RecoverFromMissingDefault()` 保持立即执行，不受冷却与静默门槛约束，保证默认麦失效时不断音。
- 每次实际切换都会向 `tray-diag.log` 输出 `自动切换: 源 → 目标（原因=DebouncePassed/PreferPhysical/DefaultMissing，冷却=…ms）`。

**真实设备接管门槛（v1.0.7）**：v1.0.6 解决了「虚拟声卡一安静就被踢回真实麦」的抖动，但只开虚拟麦时真实 USB 麦电平恒为 0，静默达门槛后仍会被让位切回真实麦，形成新的循环。为此给「虚拟→真实」切换加了**真实设备有效输入门槛**（纯函数 `SwitchCooldownPolicy.CanResumePhysical`）：
- 当当前默认是虚拟设备、目标为真实设备时，要求目标设备的窗口平均电平 ≥ `PhysicalResumeThreshold`（默认 0.015，夹取 0.001–0.5）才允许切换；
- `TryPreferPhysical()` 让位路径与按电平的防抖切换路径都应用该门槛；
- 被拦截时向 `tray-diag.log` 输出 `真实设备输入不足: {设备} 窗口平均=… < 门槛=…，保持虚拟`，每轮最多一行；
- 用户对着真实麦正常说话（≥ 1.5%）时仍可按防抖/让位规则切回真实设备。

**默认设备失效的兜底**：每次采样会先检查「当前默认麦克风是否还在可用设备里」。
如果默认设备被禁用/拔掉（此时剩下的麦克风因为不是默认设备，电平可能一直读到 0），
就立刻切到优先级最高的可用麦克风并提示「麦克风已恢复」，
避免出现「默认设备已死 → 新麦读不到电平 → 永远不切换 → 整机没输入」的死锁。

## 性能优化（2026-12）

v1.0.5 针对长时间常驻的空间占用（CPU / 句柄）做了一轮优化，功能与交互行为保持不变：

### COM 资源释放

原有 `AudioDeviceService.EnumerateDevices` / `GetDefaultDevice` / `ReadPeak(s)` 每次调用都会新建 `MMDeviceEnumerator`、`MMDeviceCollection`、`AudioMeterInformation`、`AudioEndpointVolume` 等 COM 包装对象却从不释放，句柄随采样次数线性增长。v1.0.5 在使用后全部释放，长时间运行句柄数趋于稳定。

### 轻量枚举

新增 `AudioDeviceService.EnumerateDeviceIds(AudioFlow)` 与 `EnumerateDeviceIdsAndDefault(AudioFlow)`：周期采样只读取活动设备 id（及默认 id），不再每次读 FriendlyName / 静音状态 / 峰值，减少 COM 调用与临时分配。`DeviceWatcher` 也改用该轻量接口。

### 自适应采样

新增纯函数 `AdaptiveSamplePolicy.Next(...)`（`SamplingDecision`）。自动·按声音模式在连续静默时逐步拉长采样间隔（3 轮翻倍、10 轮四倍，上限 2000ms），检测到声音后立即恢复到用户设定的基础间隔；单轮采样耗时超过基础间隔 80% 时自动增大下一轮间隔（背压），避免采样线程堆积。采样间隔调整会在 `tray-diag.log` 记录原因。仅自动·按声音模式受此策略影响。

### 日志轮转

`DiagnosticsService.Log` 改为常驻 `StreamWriter` 写入，不再每条日志打开/关闭文件；日志超过 2 MB 时由 `LogRetentionPolicy.ShouldRotate` / `RotatedPath` 轮转为 `tray-diag.log.1`（仅保留 1 份历史）。写入失败静默忽略，不影响主流程。

### 性能指标

新增 `PerformanceMonitor`，启动后每 60 秒向同一日志输出一行指标，格式固定以 `perf:` 开头：

```
perf: cpu=0.8% mem=64MB handles=420 threads=18 gc0=12 gc1=3 gc2=0
```

可直接从日志观察 CPU、工作集、句柄数、线程数与 GC 计数，验证优化效果。

### 实测结果（2026-12-11，Release 1.0.5）

测试环境：Windows 11、AMD Ryzen 7 9700X（16 逻辑核）、32GB 内存；自动·按声音模式，麦克风有环境音（300ms 采样与 600ms 静默降频交替）。

| 指标 | 优化前（旧实例） | 优化后（v1.0.5） |
|---|---|---|
| CPU（单核） | 约 50%（13.6 小时累计 24528 秒） | **0.0%–1.2%**（平均约 0.45%） |
| 句柄数 | 8899 且持续增长 | **1000–1400 锯齿稳定**（每约 60 秒 Gen0 回收回落） |
| 内存 | — | 108–114MB 稳定 |
| 线程数 | — | 14–22 稳定 |

实测日志片段：
```
[23:58:30.484] perf: cpu=0.0% mem=112MB handles=1345 threads=19 gc0=1 gc1=0 gc2=0
```

说明：NAudio 2.2.1 的 `MMDeviceCollection` / `AudioMeterInformation` 未实现 `IDisposable`，只能依赖 GC 回收其 RCW；采样热路径分配很少、Gen0 长时间不触发，因此 `AudioDeviceService` 每 200 次枚举主动 `GC.Collect(0, Forced)` 一次（约 60 秒），句柄呈锯齿状稳定而非线性增长。

## 参考项目

- [SoundSwitch](https://github.com/Belphemur/SoundSwitch) — 架构与 `IPolicyConfig` 用法参考
- [MicMute](https://github.com/itsnateai/MicMute) — 托盘 + 热键静音 + Mute Lock 思路参考
- [AudioDeviceSwitcher](https://github.com/josetr/AudioDeviceSwitcher) — 干净的热键切换实现
- [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) — 当前使用的 WPF 托盘库（Hardcodet 的现代 fork，支持 .NET 8）
- [CC Switch](https://github.com/farion1231/cc-switch) / [Cherry Studio](https://github.com/CherryHQ/cherry-studio) — 「开机自启 + 关闭最小化托盘 + 托盘图标」三件套的产品形态参考

## 排查记录：托盘图标为什么不显示

排查过程中逐一排除并留下结论，避免重复踩坑：

| 怀疑点 | 结论 |
|---|---|
| 图标是 GDI+ 现画的无效 | ⚠️ 部分成立：`Shell_NotifyIcon` 成功但图标空白，换成真实 `.ico` 才正常 |
| 托盘库有 bug | ❌ Hardcodet / H.NotifyIcon / WinForms NotifyIcon 表现一致 |
| 应用以管理员权限运行被 UIPI 挡 | ❌ 实际相反：管理员反而能显示（High→Medium 允许） |
| explorer 没运行 / 托盘被隐藏 | ❌ `Shell_TrayWnd`、`Progman` 都在，其他程序图标正常 |
| **进程完整性级别是 Low** | ✅ **根因**：`Shell_NotifyIcon` 返回 `ERROR_ACCESS_DENIED(5)`，托盘槽位都建不起来 |
| **HICON 无效** | ✅ **第二个坑**：槽位有了但图标空白，必须用真实 `.ico` 文件 |

关键诊断代码在 `MicSwitcher.App/App.xaml.cs` 的 `BuildTrayIcon()` / `LogEnvironment()`：
启动时把 `SessionId`、本进程完整性级别、任务栏进程完整性级别、`IsCreated` 写入
exe 同目录的 `tray-diag.log`。
