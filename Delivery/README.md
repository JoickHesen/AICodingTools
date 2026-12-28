# Nexus Studio 本地发布准备

在 main 原工程运行 `powershell -NoProfile -ExecutionPolicy Bypass -File .\Delivery\Prepare.ps1`。默认只打印基于 csproj 的发布计划和附件名。先核对版本、中文 Notes.md、提交和许可，再在已放行的构建窗口追加 `-Build -Output F:\ArcStudio\Tasks\main\Updater\Candidate`。要求目标目录尚不存在、已还原 .NET 10 依赖、Windows 自带 Framework64 C# 编译器可用。不会请求 GitHub、打标签、覆盖旧目录或上传。

release.json 是本地预演记录。将来另获发布授权后，核实仓库、历史版本和目标提交，使用全新 vX.Y.Z 标签、Nexus Studio vX.Y.Z 标题、中文正文、正式版和 Latest。只附加 Setup.exe 和 Portable.zip 两个带版本号的文件，GitHub 自动提供源码。勿上传整个输出目录，勿修改 Release 工作树或旧版本。核对 GitHub 便携包 digest 与本地 SHA256SUMS.txt。当前安装包未签名，正式分发前另行核对签名、第三方许可和安装兼容性。

更新仅支持本仓库正式 vX.Y.Z。私库请使用 Windows 凭据管理器普通凭据 NexusStudio/GitHub，密码使用限定此仓库 Contents 只读的细粒度令牌。信任边界为 GitHub HTTPS、仓库发布权限及本机安装目录权限，摘要不能防止仓库维护者或本地可写用户恶意替换程序。启动请始终使用原入口。正常退出将已验证版本标为 pending，下次启动试运行，工作台就绪后才设为 active。若试运行在就绪前崩溃，再次从原入口打开将回到先前版本。旧目录和用户数据保留。
