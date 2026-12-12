<p align="center">
  <img src="docs/images/cute-fox.png" width="130" alt="酒狐">
  <img src="docs/images/cute-mic.png" width="130" alt="麦克风小可爱">
</p>

<h1 align="center">MicSwitcher 🎤</h1>

<p align="center">
  <b>谁在说话，就用谁。</b><br>
  一个常驻托盘的 Windows 麦克风切换工具：手动一键切、自动按声音切、还能锁死不让别人抢。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square" alt=".NET">
  <img src="https://img.shields.io/badge/license-MIT-2EA04F?style=flat-square" alt="License">
  <img src="https://img.shields.io/github/v/release/qiukela4-rgb/MicSwitcher?style=flat-square" alt="Release">
  <img src="https://img.shields.io/github/stars/qiukela4-rgb/MicSwitcher?style=flat-square" alt="Stars">
</p>

---

## 😩 你是否也有这些烦恼？

- 打游戏用桌面麦，开会换耳机麦，**每次都要点开 Windows 声音设置翻半天**；
- 桌面上插着三四个麦克风，系统**永远默认到错的那个**，说话对方听不见；
- 手机当麦克风（Mic You / VB-Cable 之类），插上电脑**认不出该用哪个**，来回手动切；
- 想静音得先找到设置窗口——等你找到，话已经说完了；
- 装了会议软件后，它**偷偷把默认麦改成别的**，你毫不知情；
- 剪视频 / 直播时不小心把系统声音录进去，忘了关麦……

**MicSwitcher 就是为这些事写的。**

它常驻在系统托盘，随时可以：

| | |
|---|---|
| 🖱 **一键切麦** | 托盘右键 → 选设备，立刻生效，所有程序一起跟随 |
| 🤖 **自动切换** | 谁在说话就切到谁；或者「插上新麦克风就切过去」 |
| 🔒 **锁定麦克风** | 锁住当前麦克风，被 Windows 或其他软件改动会**立刻改回来** |
| 🎤 **静音开关** | 托盘 / 快捷键随时静音，托盘图标会变灰带红杠 |
| ⌨️ **全局热键** | 默认 `Ctrl+Alt+M` 静音、`Ctrl+Alt+N/P` 切麦，**键位可自定义** |
| 🚀 **开机自启** | 登录即用，还能设置「延迟启动」等音频服务就绪 |
| 🎚 **灵敏度可调** | 静音阈值 / 防抖次数 / 采样间隔 都能拖滑杆调 |
| 🏷 **设备别名 + 排除** | 给设备起短名字；把不想用的设备直接排除 |

---

## ✨ 它凭什么能用

市面上不少「自动切麦」工具切不到虚拟声卡，是因为踩了同一个坑：

> `IAudioMeterInformation.MasterPeakValue` 只反映「**有没有客户端在使用这个端点**」，
> 虚拟声卡（VB-Cable / Voicemeeter 的 `CABLE Output`）在没有程序采集时会**一直报 0**。

MicSwitcher 改成**对每个设备开一条共享模式的 `WasapiCapture`，直接从音频缓冲区算峰值**，
所以虚拟声卡和真实麦克风**一视同仁**，谁响切谁。

另外还有两个细节：

- **默认设备失效兜底**：当前默认麦克风被禁用 / 拔掉时，立刻按优先级切到可用的（不等电平），
  避免「默认麦已经死了 → 新麦读不到电平 → 永远不切换 → 整机没输入」的死锁；
- **虚拟声卡优先让位**：都没声音时优先待在**真实设备**上，虚拟声卡真来声音了再切过去。

---

## 📥 下载安装

1. 到 [Releases](../../releases) 下载最新的发布包；
2. 解压到**任意普通目录**（桌面、`D:\MicSwitcher` 都行）；
3. 双击运行，右下角托盘会出现绿色麦克风图标。

> 📌 **首次运行如果托盘没有图标**，99% 是因为程序放在了带「低完整性」标签的目录
> （某些沙箱 / 同步目录会这样）。把文件夹复制到桌面再跑即可，详见 [常见问题](#-常见问题)。

---

## 🚀 快速上手

```
托 盘 图 标
├─ 🎤 <当前麦克风>            ← 只看
├─ 切换麦克风 ▸               ← 设备列表，打勾的就是当前
├─ 下一个麦克风
├─ 🎤 静音当前麦 / 🔇 取消静音
├─ 模式 ▸  手动 / 自动·按声音 / 自动·按新设备 / 锁定当前麦
├─ 🚀 开机自启
├─ ⚙ 设置…
└─ ❌ 退出
```

双击托盘图标（或再启动一次程序）可以唤出主窗口：

- **左侧**：手动 / 自动 / 锁定三个互斥单选；选中「自动」时才展开自动策略，手动和锁定模式下自动设置会收起
- 当前模式会写入配置文件，下次启动（包括开机自启）自动恢复
- **右侧**：麦克风卡片列表，`▲▼` 调顺序，`⠿` 按住可拖动排序
- **左下角**：`⚙ 设置`，里面是启动 / 托盘 / 通知 / 灵敏度 / 快捷键 / 设备管理 / 关于

---

## 🛠 从源码构建

需要 **.NET 8 SDK**（Windows）。

```bat
build.cmd    :: 编译
test.cmd     :: 单元测试
run.cmd      :: 编译并启动
smoke.cmd    :: 启动冒烟：起得来、托盘建了、再自动关掉
```

Debug 产物在 `MicSwitcher.App\bin\Debug\net8.0-windows\`，
Release 产物在 `MicSwitcher.App\bin\Release\net8.0-windows\`。

开发笔记、架构说明、以及这一路踩过的坑都在 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。

---

## 🎯 真实设备接管门槛修复（v1.0.7）

只开虚拟麦（如 CABLE）时，真实 USB 麦电平恒为 0；旧版在连续静默后仍会「让位」切回真实麦，
于是又在真实麦与虚拟麦之间反复横跳。v1.0.7 为「虚拟→真实」切换加上**真实设备有效输入门槛**：

- **虚拟→真实必须有输入**：只有目标真实设备的窗口平均电平 ≥ `PhysicalResumeThreshold`（默认 0.015，即 1.5%，范围 0.001–0.5）时才回切真实设备；
- **两条路径统一约束**：`PreferPhysical` 让位与按电平的防抖切换都应用该门槛；
- **无输入时保持虚拟**：真实设备电平不足时保持虚拟设备为默认，并在 `tray-diag.log` 记录 `真实设备输入不足: … 窗口平均=… < 门槛=…，保持虚拟`；
- **正常接管不受影响**：用户对着真实麦正常说话（电平 ≥ 1.5%）时，仍按防抖/让位规则切回真实设备。

---

## 🎯 切换抖动修复（v1.0.6）

真实麦克风与虚拟声卡（Mic You / VB-Cable / Voicemeeter 等）之间此前会出现**频繁来回切换**：
虚拟声卡一有声音就切过去，声音一停下一轮又立刻切回真实麦，形成拉锯。

v1.0.6 加了两个门槛，从根上消除抖动：

- **切换冷却**：每次自动切换成功后至少等 5 秒（`SwitchCooldownMs`，默认 5000ms，可配置）才允许下一次自动切换，防抖切换与「虚拟声卡让位」两条路径统一受约束；
- **虚拟→真实延迟回退**：只有当前默认是虚拟声卡、且所有设备窗口平均电平**连续静默 5 轮**（`PhysicalFallbackQuietSamples`，可配置）后才切回真实设备，任一轮检测到有效电平就清零计数；
- **紧急恢复不受限**：默认设备从活动列表消失时仍立即恢复，保证默认麦失效时整机不断音；
- **切换可观测**：每次实际切换都会在 `tray-diag.log` 输出 `自动切换: 源 → 目标（原因=…，冷却=…ms）`，便于确认抖动消失。

---

## ⚡ 性能与资源占用（v1.0.5）

v1.0.5 针对长时间常驻的空闲占用与句柄增长做了一轮优化，用户可见的切换行为保持不变：

- **COM 资源释放**：设备枚举与峰值读取后正确释放 `MMDeviceEnumerator` / `MMDeviceCollection` / `MMDevice` 等包装对象，长时间运行句柄不再随采样次数线性增长。
- **轻量枚举**：周期采样只读设备 id 的轻量枚举接口，不再每次都读设备名、静音状态与峰值。
- **自适应采样**：自动·按声音模式在静默时逐步拉长采样间隔，检测到声音后立即恢复；单轮采样过慢时自动背压，避免线程堆积。
- **日志轮转**：`tray-diag.log` 超过 2 MB 自动轮转为 `tray-diag.log.1`，不再无限膨胀。
- **性能指标**：运行中每 60 秒输出一行 `perf: cpu=... mem=... handles=... threads=... gc...`，可直接从日志验证优化效果。

实测（2026-12-11，Release 1.0.5，16 逻辑核）：自动模式 CPU 0.0%–1.2% 单核（旧版约 50%），句柄稳定在 1000–1400（旧版 8899 且持续增长），内存 108–114MB。

---

## ❓ 常见问题

<details>
<summary><b>托盘图标不显示 / 开机自启失败</b></summary>

程序所在目录被打了**低完整性标签**（`Mandatory Label\Low`），
从这种目录启动的 exe 继承低权限，Windows 会拒绝它注册托盘图标、写注册表 `Run` 键。

确认：命令行执行 `icacls "程序目录"`，看有没有 `Mandatory Label\Low`。
解决：把程序复制到桌面等普通目录再运行（或 `icacls "目录" /setintegritylevel Medium /T`）。

如果是 **explorer（任务栏）重启后图标消失**，v1.0.4 起会自动重建：
程序监听任务栏重建广播，并每 3 秒核对任务栏进程；几秒内图标会自己回来，不用重启程序。
</details>

<details>
<summary><b>用语音输入 / 虚拟声卡时收不到声音</b></summary>

语音输入软件会接管默认麦克风。程序在**锁定模式**下会把默认设备抢回来，两边互抢就听不到声音。

v1.0.4 起检测到短时间内被反复改默认设备会**临时让路 8 秒**。
要持续用语音输入，建议切到**手动模式**（托盘 → 模式 → 手动），让语音输入软件自由使用麦克风。
</details>

<details>
<summary><b>自动模式切不到虚拟声卡</b></summary>

老版本用系统峰值表，虚拟声卡恒为 0。现版本已改成自己开采集流实测，应该正常。
如果仍不行，看看程序目录下 `tray-diag.log` 里的「电平跟踪」行，会打印每个设备的实时电平。
</details>

<details>
<summary><b>两个麦克风来回抢</b></summary>

检查是否有别的切麦工具（旧脚本、其他托盘软件）同时在跑——两个程序会互相拉锯。

如果只在「真实麦 ↔ 虚拟声卡」之间反复切换，v1.0.6 起已内置**切换冷却 + 连续静默门槛**：
每次自动切换后至少间隔 5 秒，且虚拟声卡需连续静默若干轮（默认 5 轮）才回退到真实麦，
可在 `settings.json` 的 `SwitchCooldownMs` / `PhysicalFallbackQuietSamples` 里调整。
</details>

<details>
<summary><b>热键没反应</b></summary>

设置 → 全局快捷键 里会显示每个热键的注册状态。
显示「注册失败」说明被别的程序占用了，换一个组合键即可（支持直接按键录制）。
</details>

---

## 💛 支持这个项目

如果它帮到了你，**点个 ⭐ Star 就是最好的支持**！

- ⭐ [给个 Star](../../stargazers)
- 🐛 [反馈问题 / 提建议](../../issues)
- 🔀 欢迎 PR

---

## 🙏 致谢

- [SoundSwitch](https://github.com/Belphemur/SoundSwitch) —— `IPolicyConfig` 设置默认设备的用法参考
- [MicMute](https://github.com/itsnateai/MicMute) —— 托盘 + 热键静音的思路
- [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) —— WPF 托盘库
- [CC Switch](https://github.com/farion1231/cc-switch)、[Cherry Studio](https://github.com/CherryHQ/cherry-studio) —— 托盘 + 开机自启 + 关闭最小化 的产品形态参考
- [Ghost Downloader](https://github.com/XiaoYouChR/Ghost-Downloader-3) —— 设置页布局参考
- [NAudio](https://github.com/naudio/NAudio) —— 音频设备枚举与采集

---

## 📄 License

[MIT](LICENSE) © nian

<p align="center">
  <img src="docs/images/cute-mic.png" width="80" alt="mic">
  <br>
  <sub>祝你每次开口，麦克风都是对的 🎤</sub>
</p>
