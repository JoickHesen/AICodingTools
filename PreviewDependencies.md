# Nexus Studio 本地预览开发依赖

当前开发环境是 Windows x64、.NET 10、WebView2、当前用户 LocalAppData\Programs\Python\Python312\python.exe 和已授权 Microsoft Word。Word 使用隐藏受保护视图。运行时禁止从网络安装依赖。库根默认 F:\ArcStudio\Cache\Preview，可用 NEXUS_PREVIEW_LIB 指定受信任的项目缓存。Reader.py 由项目复制到输出目录，禁止把可执行库放进用户文档所在目录。

在空库根中使用以下版本。仅在开发时配置一次。ACadSharp 3.8.67 通过 NuGet 恢复。

~~~powershell
$lib='F:\ArcStudio\Cache\Preview'
python -m pip install --target $lib pillow==13.0.0 assimp_py==1.2.0 pypdfium2==5.15.2 imageio-ffmpeg==0.8.2 xlrd==2.0.2 openpyxl==3.1.5 et-xmlfile==2.0.0 comtypes==1.5.0 jdk4py==25.0.5.1
~~~

将以下 Maven Central 坐标对应的 jar 放在库根的 poi 子目录，使用 Eclipse ECJ 3.43.0 编译 Slides.java。构建仅需编译一次，修改 Java 源码后重新执行。运行时使用 jdk4py 内置 Java。

~~~text
org.apache.poi:poi,poi-scratchpad,poi-ooxml,poi-ooxml-lite:5.4.1
org.apache.xmlbeans:xmlbeans:5.3.0
org.apache.commons:commons-compress:1.27.1
org.apache.commons:commons-lang3:3.17.0
org.apache.commons:commons-collections4:4.4
org.apache.commons:commons-math3:3.6.1
commons-io:commons-io:2.18.0
commons-codec:commons-codec:1.18.0
org.apache.logging.log4j:log4j-api:2.24.3
com.github.virtuald:curvesapi:1.08
com.zaxxer:SparseBitSet:1.3
~~~

~~~powershell
$cp=(Get-ChildItem "$lib\poi\*.jar").FullName -join ';'
& "$lib\jdk4py\java-runtime\bin\java.exe" -jar .\ecj.jar -17 -cp $cp -d "$lib\poi" Slides.java
dotnet build -c Debug -m:1
~~~

测试使用 NEXUS_FORMAT_TEST=1、NEXUS_STUDIO_TEST_ROOT 指向含 Tests\sample.* 的专用目录，执行 NexusStudio.exe --self-check。读取 Tests\LastCheck.txt 核对各项记录。Debug 进程的可选变量 NEXUS_PREVIEW_SAMPLES 指向专用样本目录时，工作台使用其同级 DebugProfile 保存试用数据。正常启动请省略该变量。

## 许可边界

本机开发验证使用 ACadSharp 与 openpyxl 的 MIT 许可、Pillow MIT-CMU、Assimp 及 xlrd 的 BSD 系列、Apache POI 的 Apache 2.0、PDFium 及 pypdfium2 的多项许可、OpenJDK 的 GPL 和 Classpath 例外。FFmpeg 二进制和 Python 包装器分别核对许可，保留随包 notices。依赖不随源码提交。分发前需要逐项核对原许可证、第三方通知、对应源码和编解码授权。Microsoft Word 依赖用户本机安装与授权。
