# PartPilot · SOLIDWORKS AI 零件建模助手

> “做一个 U 形钣金槽，外底宽 60 mm，长 100 mm，两侧向上折 90°。左边外高 25 mm，右边外高 35 mm，板厚 2 mm，内弯半径 R3。”

把这句话输入 Mac 助手，就能旋转查看成形后的 U 形槽，拖动剖切面检查折弯，再点选一个面继续描述孔位。方案确定后，导出任务包，交给 Windows 助手调用 SOLIDWORKS 2021，按草图和特征重建可编辑的 **SLDPRT 零件**。

[下载 Mac 和 Windows 试用版](https://github.com/lamirez132/PartPilot/releases/tag/v0.17.0) · [查看 U 形槽样件](samples/bend-U-v7.partjob) · [快速开始](快速开始.md)

## 机械设计中可以怎么用

- **看工程图建零件**。添加 PNG 或 JPEG 工程图，配合文字说明尺寸。先建主体，再逐轮补充凸台、切除、倒角和孔位，在三维预览中核对形状。
- **做钣金折弯件**。用板厚、内弯半径和翻边外高描述 L 形支架、U 形槽或 Z 形折板。当前支持沿全宽的平行折弯线，仓库附有三种成形样件。
- **做孔群和阵列**。描述 GB 螺纹盲孔、锥形沉头孔或柱形沉孔，再指定直线、双向或圆周阵列。Windows 端调用原生异形孔向导。
- **改已有零件尺寸**。在 Mac 导入 SLDPRT，输入“把第二次拉伸从 10 改为 14 毫米”。到 Windows 核对匹配的驱动尺寸，重建并保存修改副本。

PartPilot is a **text-to-CAD assistant for SOLIDWORKS 2021**. Describe a mechanical part in Chinese or attach an engineering drawing, preview the model on macOS, and send the feature plan to SOLIDWORKS on Windows. Examples include sheet metal brackets, bent channels and Hole Wizard patterns.

## 构建

在本目录运行 npm ci，然后运行 tools/build-mac.sh。需要 Apple Silicon、Node 22、Swift 命令行工具、Python 3 和系统签名工具。ZIP 和 .app 输出到 dist。运行软件无需安装这些构建工具。

在带有 Mono 及 .NET Framework 4.8 参考程序集的构建机，设置 MONO_ROOT，并将 SW_API_DIR 指向含 SolidWorks.Interop.sldworks.dll 的 2021 API 目录，运行 tools/build-windows.sh。Windows 程序嵌入用到的 interop 类型。使用 tools/package.py 生成 Windows 交付包。

## 试用版本

Mac 0.17 需要 Apple 芯片和 macOS 27 或更高版本。Windows 0.15 用于 SolidWorks 2021 x64。模型服务由使用者自行配置。samples 目录提供 L、U、Z 三个钣金演示件。Mac 预览和任务读取已验证，SolidWorks 实机生成仍待验证。
