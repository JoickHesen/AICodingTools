# Nexus Studio v1.0.0 · Windows x64

**[下载页](https://github.com/JoickHesen/AICodingTools/releases/tag/v1.0.0)** · [安装版 EXE](https://github.com/JoickHesen/AICodingTools/releases/download/v1.0.0/NexusStudio-1.0.0-Setup.exe) · [便携版 ZIP](https://github.com/JoickHesen/AICodingTools/releases/download/v1.0.0/NexusStudio-1.0.0-Portable.zip) · [使用说明与对应源码](https://github.com/JoickHesen/AICodingTools/tree/8f49f0fc9d8b609607f369f63d46142b1e8a24bb)

## 开始使用

1. 安装 [.NET 10 桌面运行时 x64](https://dotnet.microsoft.com/download/dotnet/10.0) 和 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。
2. 安装版会创建开始菜单入口。使用便携版时，请将整个 ZIP 解压到独立的可写目录，保留 DLL、JSON、`Reader.py` 和 `runtimes` 目录，双击 `NexusStudio.exe`。
3. 点击「工作目录」旁的「＋」添加本机文件夹。文件和待办可离线使用。AI 协同需要本机 Orca，部分文档和媒体预览需要[额外组件](https://github.com/JoickHesen/AICodingTools/blob/8f49f0fc9d8b609607f369f63d46142b1e8a24bb/PreviewDependencies.md)。

## 使用新版

- 在文件区空白处右键选择「新建文件夹」，目录树、文件区和右侧预览会同步显示文件夹图标和名称。按 Enter 创建，按 Esc 取消。
- 按 Ctrl+3 进入关系图谱，选择「打开 UE 工程」并指定本机 `.uproject`，可以只读分析 C++、蓝图、关卡与资产之间的依赖。
- 选中支持的蓝图，点击「查看节点逻辑」追踪已保存的执行线和数据线。静态连线无法反映运行时实际经过的分支。场景工具箱和性能分析使用演示数据。
- 选中 C++ 文件后点击「在 VS Code 打开」，可打开整个工程文件夹并定位到选定的代码行。需要本机安装 Visual Studio Code。

## 升级与校验

使用过编号更高的测试版时，请先退出应用并备份 `Data`，再手动安装或解压到新目录。普通解压版将数据保存在程序旁。如果程序放在 `Releases\<版本>`，数据位于与 `Releases` 同级的 `Data`。本分支可直接下载，内置更新器单独检查 GitHub 正式发布的版本。

应用程序未签名。`SHA256SUMS.txt` 列出了 13 个程序和运行依赖文件的 SHA-256。第三方许可见 `WebView2-LICENSE.txt`、`WebView2-NOTICE.txt`、`ACadSharp-LICENSE.txt` 和 [Microsoft Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。
