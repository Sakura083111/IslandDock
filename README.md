# IslandDock · 浮岛 Dock

给 Windows 11 的桌面工具。用悬浮 Dock 管理窗口，从顶部菜单栏查看状态和调节系统设置。

![Dock 悬停放大](docs/screenshots/dock.png)

## 一键安装

1. 打开 [GitHub Releases](https://github.com/Sakura083111/IslandDock/releases/latest)，展开 **Assets**，下载 `IslandDock-Setup-*-x64.exe`。
2. 在 Windows 11 x64 上运行安装程序。安装后可直接启动 IslandDock，也可以从开始菜单再次打开。
3. 使用旧版安装包手动升级或卸载前，请从 Dock 右键菜单退出。卸载入口在 **设置 → 应用 → 已安装的应用 → IslandDock**。

安装只针对当前 Windows 账户，无需管理员权限。安装包目前没有代码签名，Windows 可能提示未知发布者。发布页附有 `SHA256SUMS.txt` 供核对。

首次运行会预留上下栏空间，并默认隐藏桌面图标。右键 Dock 可显示桌面图标或退出。安装时可勾选天气，首次使用时单击天气卡片选择城市。详见[隐私政策](PRIVACY.md)。

## 软件内更新

从 v0.3.0 开始，浮岛会每天在后台检查一次 GitHub 最新正式版。发现新版后点 **立即更新**，浮岛会下载、校验并自动重启，保留常驻区、天气城市、小组件位置和自启动等设置。全屏时会推迟显示提示。**v0.1.0 和 v0.2.0 用户需要先手动安装一次 v0.3.0 或更高版本。**

- 手动检查或关闭自动检查，请点左上角 **浮岛图标 → 检查更新…**，也可右键 Dock 进入。关闭后仍可手动检查。
- 检查仅获取发布信息。只有点击更新后才会下载安装包。下载或校验失败时保留当前版本，可在更新窗口重试。
- v0.3.4 起，优先读取 GitHub 最新正式版的 `SHA256SUMS.txt`，核对版本标签和文件名，通常不消耗 REST API 配额。附件请求失败时可使用官方 API 备用通道，遇到 API 限流会在当前会话内等待重置。旧版若无法检查更新，可手动安装本版一次。
- 代理连接不稳定时，可在更新窗口勾选「连接失败时允许直连 GitHub 发布附件」。默认关闭，开启后 GitHub 可能看到直连出口 IP。
- 使用正式版校验文件或 API 返回的 SHA-256 验证下载完整性。该校验与发布者的数字签名不同，请只安装你信任的版本。

## Code signing policy

项目正在申请 SignPath Foundation 免费开源签名。v0.6.0 仍为未签名版本。请查看 [Code signing policy](CODE_SIGNING.md)、[Windows 自动构建](https://github.com/Sakura083111/IslandDock/actions/workflows/windows.yml)及 [MIT 许可证](LICENSE)。

## v0.6.0 访达

单击 Dock 最左侧的笑脸打开访达，再次单击可找回已打开或最小化的窗口。访达固定在第一个位置，其他常驻应用保留原有相对顺序。也可以在顶部「前往」菜单打开。

- 侧栏可访问个人文件夹、桌面、下载、文稿、图片、音乐、影片和磁盘。点星标收藏当前文件夹，右键可移除收藏。
- Ctrl + T 新建标签页，Ctrl + W 关闭，Ctrl + Tab 切换。Alt + 左右键前进后退，Alt + ↑ 返回上一级。Ctrl + L 输入本机盘符路径，Ctrl + F 在当前文件夹按名称筛选。
- Ctrl + 1 切换图标，Ctrl + 2 切换列表。图标视图每页显示最多 144 项，列表可按名称、大小、修改日期排序。空格快速查看常见图片、文本或项目详情。可打开右侧预览栏。
- 支持多选、Ctrl + C / X / V、拖放复制、F2 重命名、Ctrl + Shift + N 新建文件夹和 Delete 移到回收站。Windows 会处理文件冲突和权限。若磁盘无法回收，请核对系统提示并取消不需要的永久删除。
- 更多菜单可显示隐藏文件或在 Windows 资源管理器中打开当前文件夹。访达不替换系统资源管理器，网络共享路径、云端和特殊设备操作请使用系统工具。

## v0.5.0 调度中心、台前调度与玻璃效果

在右上角 **控制中心** 或左上角 **窗口** 菜单中操作。快捷键被占用时，调度中心会尝试 Ctrl + Alt + M，再尝试 Ctrl + Alt + Shift + M。台前调度会尝试 Ctrl + Alt + Shift + S。以菜单显示的快捷键为准，未显示快捷键时仍可点菜单。

| 操作 | 用法 |
| --- | --- |
| 调度中心 | Ctrl + Alt + ↑ 查看当前 Windows 桌面的窗口，单击切换。方向键选择，回车打开，滚轮或 Page Up / Page Down 翻页，Esc 返回。 |
| 台前调度 | Ctrl + Alt + S 开关。按应用收起主屏其他可最小化窗口。点左侧预览切换最近应用，滚轮翻页。侧栏被遮挡时将鼠标移到主屏最左边，全屏时暂停。 |
| 组合应用 | 按住 Shift 单击侧栏预览，把应用加入当前组。通过控制中心或窗口菜单解散编组。 |

台前调度默认关闭，分组仅在本次开启期间有效。关闭或正常退出时，会尝试恢复由浮岛最小化的窗口，不主动还原原本已最小化的窗口。设置为最小化到托盘的应用可能需要手动唤回。置顶窗口、对话框及部分受保护应用不参与调度。预览由 Windows DWM 在本机合成，最小化或受保护的窗口可能显示静态画面、图标或空白。虚拟桌面仍由 Windows 管理，可用 Win + Tab 查看。

Dock、小组件和快捷面板采用透明渐变、双侧反光和跟随指针的高光。动态高光遵循 Windows 动画设置。实际背景模糊取决于系统合成能力。

## v0.4.0 使用提示

- **当前应用** 左上角的浮岛图标打开设置和更新。旁边的名称随前台窗口变化，单击可管理当前窗口。显示「桌面」时可快速访问文件夹。窄屏会折叠部分入口。
- **窗口平铺** 悬停或右键单击绿灯，或打开顶部「窗口」菜单。选择半屏或四角布局，连续调整后可点「恢复平铺前的位置」。平铺按窗口所在显示器的工作区计算。全屏或固定大小的窗口不显示此选项，部分应用可能限制最小尺寸。
- **启动反馈** 从 Dock 启动未运行的常驻应用时图标会弹跳，遵循 Windows 动画设置。切换已打开的窗口不弹跳。
- **日历** 单击顶部日期，用左右箭头翻月，点「今天」回到本月。

## 功能

- **默认常驻区** 保留访达、所有应用、下载和回收站，优先使用系统默认浏览器。按本机快捷方式、注册信息和商店应用识别微信、QQ 音乐、ChatGPT、VS Code、剪映和 Steam。已有自定义布局会保留，右键「恢复默认常驻应用」可重新检测并重置排列。
- **应用图标** 常驻应用和运行中的窗口优先使用本机程序或商店应用提供的高清图标，统一圆角、尺寸和留白。ChatGPT 优先使用适合浅色背景的原生图案。应用没有高清资源时使用可用的窗口图标或备用图标。
- **Dock** 右键运行中的图标即可固定或取消固定，也可把本机 `.exe` 或 `.lnk` 拖进 Dock，或右键选「添加常驻应用…」。拖动可调整图标顺序。取消固定后，运行中的应用会保留到退出为止。支持悬停放大和窗口吸入 Dock 的动画。
- **菜单栏** 显示时间、电池、Wi‑Fi 和音量。单击图标可调节音量或切换已保存的 Wi‑Fi 网络。
- **顶部胶囊和小组件** 显示媒体、音量及供电状态。点开胶囊，点击歌名或「打开」即可切换到对应的播放应用。音量、Wi-Fi、控制中心和胶囊都支持点击外部收起。提供可拖动和单独开关的时钟、日历、天气和电池小组件。
- **窗口管理** 在最大化时为上下栏预留空间，在全屏时自动隐藏两栏，鼠标到屏幕边缘即可唤回。兼容窗口支持自定义窗口按钮，Visual Studio 使用自身的全屏命令。

### 单击桌面小组件

| 小组件 | 在默认浏览器中打开 | 右键快捷操作 |
| --- | --- | --- |
| 时钟 | [Time.now 世界时钟](https://time.now/zh/) | Windows 时钟 |
| 日历 | [好日历万年历](https://www.haorili.cn/) | 日期和时间设置 |
| 天气 | [Windy](https://www.windy.com/) 所选城市预报，未设置时先选城市 | 刷新天气、选择城市 |
| 电池 | [微软 Windows 节电技巧](https://support.microsoft.com/zh-cn/windows/experience/power-battery/battery-saving-tips-for-windows) | 电源和电池设置 |

拖动小组件可以调整位置，松手不会打开网页。天气离线且没有缓存时，右键选择「刷新天气」即可重试。卡片本身使用 Open-Meteo 数据，Windy 的预报可能不同。

## 界面预览

控制中心里的网络名和状态为演示数据。

![顶部菜单栏](docs/screenshots/menu-bar.png)

| 控制中心 | 桌面小组件 |
| --- | --- |
| ![控制中心](docs/screenshots/control-center.png) | ![时钟、日历、天气与电池](docs/screenshots/widgets.png) |

## 构建和运行

需要 Windows 11 x64、.NET Framework 4.8 或以上版本，以及带有 **使用 C++ 的桌面开发** 工作负载和 Windows 11 SDK 的 Visual Studio。从 **x64 Native Tools Command Prompt for Visual Studio** 进入仓库目录。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\dist\IslandDock.exe
```

将构建生成的 `IslandDock.exe` 和 `IslandGlass.dll` 放在同一目录。若只需要使用备用玻璃效果，为构建命令加上 `-ManagedOnly` 即可仅编译主程序。

如需自己打包安装程序，准备 [NSIS](https://nsis.sourceforge.io/Download)，在同一个 x64 构建环境运行 `powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1`。

### 发布可自动更新的版本

将 build.ps1 和 package.ps1 的默认版本同步为新的三段数字版本。使用仓库的打包脚本生成安装器并在 Windows PowerShell 中运行 tests/Updates.ps1、tests/Desktop.ps1 和 tests/Icons.ps1。发布时使用对应的 v主版本.次版本.修订号 标签，将原名为 IslandDock-Setup-版本号-x64.exe 的安装包和 SHA256SUMS.txt 上传到 Sakura083111/IslandDock 的同一 GitHub Release，设为 Latest 正式版。不要替换同一版本下的附件，请递增版本号再发布。

更新器只接受官方仓库中与标签匹配、有匹配 SHA-256 校验值的 x64 安装包。安装器需要保留现有的 /ISLANDUPDATE 握手流程，先准备新文件，等旧进程退出后再替换和重启。

## 使用和退出

- 右键点 Dock 空白处打开设置，可切换 Windows 任务栏、顶部菜单栏及各个桌面小组件。
- 桌面增强目前以主屏为主。全屏、窗口按钮和动画的效果会随应用的窗口类型而异。
- 从 Dock 右键菜单退出。需要恢复任务栏和桌面图标时，使用菜单里的恢复选项，或运行 `.\dist\IslandDock.exe /restore`。恢复操作也会移除 IslandDock 的登录启动快捷方式。
- 设置保存在程序目录。安装版默认使用 `%LOCALAPPDATA%\Programs\IslandDock`，卸载会保留设置。从顶部「浮岛」菜单可开启天气，右键天气卡片可更换城市。城市搜索及天气数据由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。

IslandDock 是独立的 Windows 项目。第三方产品名称及标识用于识别相应应用。
