# ESP 时钟树真实界面检查

从仓库根目录执行：

```powershell
dotnet run --project tests/ESP32CubeMX.EspClockWorkspaceChecks -c Release -- artifacts/clock-ui-evidence "$env:IDF_PATH"
```

第一个参数是可写的证据目录；脚本会在那里写测试工程（clock-workspace.espmx）和截图，请使用专门的新目录。第二个参数是安装的 ESP-IDF 根路径，可不传；不同版本 SDK 启用的字段可能不同。

例如，S3 时钟图可以直接点击 CPU 框，输入 `160 MHz`；保持焦点、不按 Enter 即可看到 480 MHz PLL / 3。Esc 撤销本框，Enter 提交一批修改，Ctrl+S 保存工程。I²S 支持保持采样率、直接输入 MCLK Hz 并求倍率；失败的目标保留上次有效预览，且不会落盘。

检查实际 Avalonia MainWindow、Skia 渲染和输入事件（隔离窗口，不借用系统焦点），而非用字符串搜索实现。范围包括按芯片出现的手填字段、树节点→字段映射、缩放、链路、图框防重叠、时钟目标与可实现分频、跨字段原子应用和失败回滚、保存/重开。输出完整树图 100%、150%、200% 和 1080×700 / 1440×900 两种窗口截图。渲染比例不同于更改 Windows 系统 DPI；不修改用户显示设置，不连接硬件。

另有 STM32 原厂图视觉回归（需本机安装 STM32CubeMX；不启动其 GUI）：

```powershell
dotnet run --project tests/ESP32CubeMX.EspClockWorkspaceChecks -c Release -- --stm-visual artifacts/stm-clock-ui-evidence
```

F103/F407/H723 图在 100%、150%、200% 渲染完整画布，读取真实原厂 XML、底图和生产窗口控件位置，检测文本与字段的重叠。H723 必须保留 USB，且不显示 MCU descriptor 明确不存在的 HRTIM；以 H742 真正具备 HRTIM 的设备为反例，禁止全局隐藏。G474 也必须保留 RTC 共用 MUX、不显示实际芯片缺失的 LCD，另查真实 LCD 模型 L433。

可选第三个参数是原厂 F103C8 的非默认 IOC（HSI 8 MHz / 2 × 12，系统频率 48 MHz，APB1 24 MHz，文件本身不包含 VCOOutput2Freq_Value/FLITFCLKFreq_Value）。传入时还验证真实窗口两项缺值以 4 / 8 MHz 的蓝字显示，并验证只读及原文件字节未改；另截图 G474 实际时钟图。
