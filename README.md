# IslandDock · 浮岛 Dock

给 Windows 11 的桌面工具。用悬浮 Dock 管理窗口，从顶部菜单栏查看状态和调节系统设置。

![Dock 悬停放大](docs/screenshots/dock.png)

## 一键安装

1. 打开 [GitHub Releases](https://github.com/Sakura083111/IslandDock/releases/latest)，展开 **Assets**，下载 `IslandDock-Setup-*-x64.exe`。
2. 在 Windows 11 x64 上运行安装程序。安装后可直接启动 IslandDock，也可以从开始菜单再次打开。
3. 更新或卸载前，请从 Dock 右键菜单退出。卸载入口在 **设置 → 应用 → 已安装的应用 → IslandDock**。

安装只针对当前 Windows 账户，无需管理员权限。安装包目前没有代码签名，Windows 可能提示未知发布者。发布页附有 `SHA256SUMS.txt` 供核对。

首次运行会预留上下栏空间，并默认隐藏桌面图标。右键 Dock 可显示桌面图标或退出。安装时可勾选天气，首次使用时双击天气卡片选择城市。详见[隐私政策](PRIVACY.md)。

## Code signing policy

项目正在申请 SignPath Foundation 免费开源签名。v0.2.0 仍为未签名版本。请查看 [Code signing policy](CODE_SIGNING.md)、[Windows 自动构建](https://github.com/Sakura083111/IslandDock/actions/workflows/windows.yml)及 [MIT 许可证](LICENSE)。

## 功能

- **Dock** 右键运行中的图标即可固定或取消固定，也可把本机 `.exe` 或 `.lnk` 拖进 Dock，或右键选「添加常驻应用…」。拖动可调整图标顺序。取消固定后，运行中的应用会保留到退出为止。支持悬停放大和窗口吸入 Dock 的动画。
- **菜单栏** 显示时间、电池、Wi‑Fi 和音量。单击图标可调节音量或切换已保存的 Wi‑Fi 网络。
- **顶部胶囊和小组件** 显示媒体、音量及供电状态。点开胶囊，点击歌名或「打开」即可切换到对应的播放应用。音量、Wi-Fi、控制中心和胶囊都支持点击外部收起。提供可拖动和单独开关的时钟、日历、天气和电池小组件。
- **窗口管理** 在最大化时为上下栏预留空间，在全屏时自动隐藏两栏，鼠标到屏幕边缘即可唤回。兼容窗口支持自定义窗口按钮，Visual Studio 使用自身的全屏命令。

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

## 使用和退出

- 右键点 Dock 空白处打开设置，可切换 Windows 任务栏、顶部菜单栏及各个桌面小组件。
- 桌面增强目前以主屏为主。全屏、窗口按钮和动画的效果会随应用的窗口类型而异。
- 从 Dock 右键菜单退出。需要恢复任务栏和桌面图标时，使用菜单里的恢复选项，或运行 `.\dist\IslandDock.exe /restore`。恢复操作也会移除 IslandDock 的登录启动快捷方式。
- 设置保存在程序目录。安装版默认使用 `%LOCALAPPDATA%\Programs\IslandDock`，卸载会保留设置。从顶部「浮岛」菜单可开启天气，右键天气卡片可更换城市。城市搜索及天气数据由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。

IslandDock 是独立的 Windows 项目。第三方产品名称及标识用于识别相应应用。
