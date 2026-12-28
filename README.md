# Nexus Studio

把本机工作目录、个人待办和 Orca 管理的开发会话放在同一个 Windows 窗口中。即使没有安装 Orca，也可以离线管理文件和待办。

**[下载 Windows x64 版 ZIP](https://github.com/JoickHesen/AICodingTools/archive/refs/heads/Release.zip)** · [浏览发布文件](https://github.com/JoickHesen/AICodingTools/tree/Release)

## 开始使用

1. Windows x64 需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0) 和 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。
2. 将整个 ZIP 解压到有写入权限的目录，保留 `runtimes`、DLL 和 JSON 文件，双击 `NexusStudio.exe`。
3. 默认入口是 `G:\工作文件` 和 `G:\项目资产`。点击左侧「添加文件夹」或「＋」可多选本机目录，也可右键粘贴路径，或把资源管理器中的文件夹拖到「添加文件夹」。入口会保留到下次启动，右键移除入口不删除原文件。
4. 如需查看机器人消息，启动本机 Orca，打开右上角的「设置 → AI 协同」，选择已有的机器人或关闭自动刷新。

## 日常使用

| 区域 | 操作 |
| --- | --- |
| 文件 | 单击目录树文件预览，按住 Shift 连选，Ctrl 加选或取消，Ctrl+Shift 追加范围。用 Ctrl+F 搜索，F5 刷新，F2 重命名。 |
| 移动和复制 | 工作台内拖动文件或文件夹可在同一盘内移动，遇到同名项目时跳过。Ctrl 拖动普通文件可复制。外部文件拖入、Ctrl+V 粘贴复制的文件时保留原件，重名自动编号。 |
| 删除 | 按 Delete 直接移入 Windows 回收站，可用 Ctrl+Z 撤销。右键菜单删除时仍会要求确认。Shift+Delete 确认后永久删除，无法撤销。删除文件夹会包括其全部内容。工作根目录受保护。 |
| 撤销 | Ctrl+Z 按批次撤销本次运行内最近 30 步文件操作，可撤销移动、重命名、移入回收站、新建和复制。新建和复制的项目需保持未修改，文件夹需为空。回收站中的原件仍须可用。输入框内保留文本撤销。 |
| 我的待办 | 回车添加，点击标题修改日期、重要性或内容。可从文件菜单关联待办，删除待办不会删除文件。 |
| AI 协同 | 按项目、状态和智能体筛选，同一会话合并显示。顶部角标统计待处理会话。用 `Ctrl+F` 搜索通知，`F5` 刷新。点击会话停留约两秒会标为已读（未读筛选中保留手动操作）。支持批量已读、转待办、上下键切换和 `Ctrl+Enter` 确认回复。草稿按会话临时保留。可核实会话读取最近 100 条记录中的对话，网页需确认打开，本机文件仅定位。 |
| 设置 | 按 `Ctrl+,` 或点击右上角的设置按钮。可切换深色、浅色或跟随系统，选择强调色、缩放和列表密度。通用设置可更改启动页和打开本地数据目录。 |
| 关系图谱 | 查看示例代码、蓝图与资产的关联。 |
| 场景工具箱 | 在「资产体检」筛选问题，勾选后进入「批量处理」预览、试用和撤销。可从「场景巡检」跳转到「漫游辅助」的对应机位。原灯光与后期演示已放到「氛围管理」，保留分区调光、预设与对比。 |
| 性能分析 | 切换示例区域，比较同一段路线的两组帧时间，查看耗时最高的采样点与目标线。 |

以上三个演示页仅使用内置数据。场景规则、采样结果和机位均为示例，不读取或修改 UE 工程，也不触发采集。演示改动仅在本次运行中保留。

外观调整即时预览。保存后下次启动继续使用，取消或按 Esc 撤销预览。「恢复默认外观」只重置外观选项，需要点击保存才会生效。界面缩放相对于窗口自适应大小，小窗口会自动限制放大倍数。图谱和氛围演示内部保留原有配色。

## 本地数据

### AI 协同与交付验收

- 打开「任务总览」可跨项目查看最近同步的状态，点击任务进入会话。已完成的会话默认进入待验收。置顶、收藏、验收、归档均为本机操作。已归档会话可在「已归档」恢复，新的通知版本会重新显示。归档视图仅包含 Orca 仍能返回的会话。
- 展开「交付文件」查看回复中的本机文件链接或代码标注的路径。支持常用图片、Markdown 和文本预览，程序文件仅可定位。文本预览最多 64000 字。
- 可选择或拖入文件，也可粘贴 PNG 截图。截图保存在 `F:\ArcStudio\Documents\Attachments`，即使取消发送也会保留。Orca 接收的是路径文本，接收会话需要访问相同的本机路径。
- 快捷指令先写入草稿。确认发送后，普通消息进入队列，「即时」使用 Orca 的 --now。请求暂停属于即时消息，能否及时暂停取决于接收端。

工作台通过本机 Orca CLI 读取通知，默认机器人名为「技术总监」。开启自动刷新时，工作台或 AI 协同显示期间每两分钟刷新一次。标记已读和转为待办只修改本地记录。独立 Codex 客户端消息和系统推送尚未接入。

从 1.0.x 升级时请先关闭旧版，保留原有的 `Data` 目录。新版沿用同一份记录和单实例保护。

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
