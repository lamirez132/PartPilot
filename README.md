# PartPilot

中文 Mac 建模应用和 SolidWorks 2021 Windows 执行器。用户使用步骤及验证范围见《快速开始.md》。项目优先使用自由描述生成的有序草图与特征计划，并兼容旧的参数模板，Mac 端内置 Replicad 与 Open CASCADE WebAssembly，使用 WebKit 和 Three.js 呈现实体网格。Windows 端使用本机 SolidWorks 的 COM 接口建草图，所有 CAD 接口在 STA 线程执行。

## 构建

在本目录运行 npm ci，然后运行 tools/build-mac.sh。需要 Apple Silicon、Node 22、Swift 命令行工具、Python 3 和系统签名工具。ZIP 和 .app 输出到 dist。运行软件无需安装这些构建工具。

在带有 Mono 及 .NET Framework 4.8 参考程序集的构建机，设置 MONO_ROOT，并将 SW_API_DIR 指向含 SolidWorks.Interop.sldworks.dll 的 2021 API 目录，运行 tools/build-windows.sh。Windows 程序嵌入用到的 interop 类型。使用 tools/package.py 生成 Windows 交付包。

## 试用版本

Mac 0.17 需要 Apple 芯片和 macOS 27 或更高版本。Windows 0.15 用于 SolidWorks 2021 x64。模型服务由使用者自行配置。samples 目录提供 L、U、Z 三个钣金演示件。Mac 预览和任务读取已验证，SolidWorks 实机生成仍待验证。
