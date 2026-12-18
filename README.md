# Nexus Studio

把本机工作目录、个人待办和 Orca 管理的开发会话放在同一个 Windows 窗口中。即使没有安装 Orca，也可以离线管理文件和待办。

**[下载 Windows x64 版 ZIP](https://github.com/JoickHesen/AICodingTools/archive/refs/heads/Release.zip)** · [浏览发布文件](https://github.com/JoickHesen/AICodingTools/tree/Release)

## 开始使用

1. Windows x64 需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0) 和 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。
2. 将整个 ZIP 解压到有写入权限的目录，保留 `runtimes`、DLL 和 JSON 文件，双击 `NexusStudio.exe`。
3. 默认入口是 `G:\工作文件` 和 `G:\项目资产`。没有 G 盘时，点击目录栏的「＋」添加本机文件夹。
4. 如需查看机器人消息，启动本机 Orca，打开工作台右上角的设置，选择已有的机器人或关闭自动刷新。

## 日常使用

| 区域 | 操作 |
| --- | --- |
| 文件 | 展开目录树，双击进入文件夹。用 `Ctrl+F` 搜索文件名，可选「含子目录」。用 `F5` 刷新。添加文件会复制原件，重名时自动编号。 |
| 我的待办 | 回车添加，点击标题修改日期、重要性或内容。可从文件菜单关联待办，删除待办不会删除文件。 |
| Orca 动态 | 查看工作状态、开放事项、最近回复和 Orca 管理的 Codex 会话。可标记本地已读、转为待办或打开原聊天。 |
| 关系图谱、灯光与后期 | 内置示例可交互演示，尚未接入 UE 工程。 |

## 本地数据

工作台通过本机 Orca CLI 读取通知，默认机器人名为「技术总监」。开启自动刷新时，工作台显示期间每两分钟刷新一次。标记已读和转为待办只修改本地记录。独立 Codex 客户端消息和系统推送尚未接入。

从 1.0.0 升级时请先关闭旧版，保留原有的 `Data` 目录。新版沿用同一份记录和单实例保护。

解压版在程序目录下的 `Data` 保存设置、文件路径、待办及 WebView2 数据。若程序位于 `Releases\<版本>`，则使用 `Releases` 同级的 `Data`。退出程序后可备份 `workspace.json` 与 `workspace.json.bak`。请勿将个人数据目录提交到仓库。

## 从源码构建

`main` 保存源码，`Release` 保存可运行的 Windows x64 文件。安装 .NET 10 SDK 后，在 PowerShell 中执行以下命令。

```powershell
git clone --branch main https://github.com/JoickHesen/AICodingTools.git AICodingTools\Source
Set-Location AICodingTools\Source
.\Build.ps1
```

构建前请关闭已运行的 Nexus Studio。脚本在源码目录的上一级创建 `Tasks\DesktopV1` 和 `Releases\NexusStudio`，后者包含发布程序。也可直接使用 `dotnet publish .\NexusStudio.csproj -c Release`。

`Program.cs` 管理桌面窗口和界面通信，`Workspace.cs` 管理文件与持久化，`Inbox.cs` 读取 Orca，`UI/` 包含内嵌界面。`DesktopCheck.cs` 用于集成自测，依赖指定的 G 盘目录和本机 Orca。测试输出位于系统临时目录下的 NexusStudio\SelfCheck，可通过环境变量 NEXUS_STUDIO_TEST_ROOT 指定独立路径，正常启动不会运行该测试。
