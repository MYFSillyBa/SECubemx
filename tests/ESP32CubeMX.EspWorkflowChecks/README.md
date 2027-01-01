# ESP 软件验收

所有命令从仓库根目录运行。不会下载 SDK 或烧录硬件。矩阵必须写入一个新的或空的目录，避免覆盖已有工程。

~~~powershell
dotnet run -c Release --project tests/ESP32CubeMX.EspWorkflowChecks
dotnet run -c Release --project tests/ESP32CubeMX.EspWorkflowChecks -- --matrix "$env:TEMP\esp-matrix-new" "$env:IDF_PATH"
dotnet run -c Release --project tests/ESP32CubeMX.EspWorkflowChecks -- --bounds "$env:TEMP\esp-matrix-new\matrix.tsv"
dotnet run -c Release --project tests/ESP32CubeMX.EspUiWorkflowChecks -- "$env:IDF_PATH"
~~~

* 默认入口验证 Wi-Fi STA/AP/APSTA 启用与休眠配置、蓝牙模式和 DAC 的 SDK 门控。
* 矩阵逐一检验目录内每个封装以及开放的目标 × 外设实例，从配置事务到真实项目文件落盘、重开和再生成。LP 外设和 ISP 的依赖分别随 ULP / CSI 一起配置。缺少核实的物理引脚、SDK 未开放、C3 ADC2 硬件限制分别列出；这些条目不算生成通过。可将已安装的 IDF 6.1.x 目录作为最后一个参数；未提供时只创建版本元数据夹具，绝不声称 6.1.x 实编译。结果在 matrix.tsv。
* 边界扫描从矩阵实际生成文件为每种外设选一个合法起点，逐字段尝试越过上下限、小数、空值和溢出，验证不会通过、不会抛异常、不会破坏后续基线。结果在 boundary.tsv。
* 窗口回归创建一次性工程，以 Avalonia 无头窗口逐步操作无线设置、FreeRTOS 任务/队列、Kconfig 搜索→保存→恢复和 Flash 分区；不控制用户桌面，不连接无线网络。
* 矩阵本身验证的是软件生成，不等于在每块真实芯片上联调；ESP32CubeMX.Smoke 的 --idf、--idf-next、--idf-uart-dma 额外调用已安装 SDK 的编译器。

ESP32-S31 的物理 DAC 映射依据[数据手册表 2‑7](https://documentation.espressif.com/esp32-s31_datasheet_en.pdf#page=27)。它具有 DAC 通道，不代表所有 SDK 都已提供驱动；[本项目适配的 v6.1.1 官方能力头](https://github.com/espressif/esp-idf/blob/v6.1.1/components/soc/esp32s31/include/soc/soc_caps.h)未启用 SOC_DAC_SUPPORTED。
