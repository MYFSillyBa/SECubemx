# SECubemx ESP 时钟树与 STM32 文件保存复核 · 2027-01-01

工程入口：`src/ESP32CubeMX.Desktop/bin/Release/net10.0/ESP32CubeMX.exe`。开发树内的修改；不代表发布安装包或上板测试。

## ESP：直接输入与依赖重算

- ESP 时钟页保留数值字段及单位，树图、分支、编辑器与生成器共用项目模型。启动 CPU、RTC、DFS、Flash/PSRAM、音频与定时分支按芯片及 SDK 校验。
- GPTimer：选定稳定源后可填整数预分频。例：80 MHz / 26，驱动整数计数频率为 3,076,923 Hz。
- I²S：手填 MCLK 目标可反解 SDK 支持的倍率。例：16 位双声道、48 kHz，18.432 MHz → ×384、12.288 MHz → ×256；两者 BCLK 均为 1.536 MHz。24 位双声道、48 kHz → 27.648 MHz 时，新版 SDK 的 ×576 可用，5.2.7 不提供此枚举。不满足目标或与手填倍率冲突时，不覆盖用户锁定值。
- LEDC 依据 IDF 的 8 位小数分频显示推算值并拒绝已知无法实现的显式源/目标分辨率；MCPWM 支持计数时基，验证预分频、周期、占空与量化后的互补死区。
- LP UART/I²C、TWAI 和 P4 CSI 等只有适配器、芯片和 SDK 都支持的源才写入生成代码。DSI PHY 等受芯片修订/锁相条件影响的内部时钟仍由驱动管理。固定时钟不伪装成手动寄存器项。
- RTC 校准及 Flash/PSRAM 选项参考本地维护的 SDK 与芯片实际组合。配置目标不是测量结论。没有配置的特定板卡振荡器、驱动协商结果、供电/布线时序不作为已验证物理频率。
- 规则取证：ESP-IDF 各目标的 `esp_hw_support/port/<target>/rtc_clk.c`、`esp_pm/pm_impl.c`、`soc/<target>/.../clk_tree_defs.h`、时钟相关 Kconfig、`esp_driver_i2s`、`esp_driver_mcpwm`、`esp_driver_ledc` 和 `esp_driver_gptimer` 的公开驱动实现。输出用真实 SDK 重配及编译另行验收，不烧录。

## 可复现的本地检查

```powershell
dotnet run --project tests/ESP32CubeMX.EspClockEngineeringChecks -c Release -- "$env:IDF_PATH"
dotnet run --project tests/ESP32CubeMX.EspClockEditChecks -c Release -- "$env:IDF_PATH"
dotnet run --project tests/ESP32CubeMX.Hal2PinConfigurationChecks -c Release -- data/stm32-hal2 artifacts/qa-hal2-pins --all
```

- 工程时钟专项：30/30。实际覆盖单位输入、DFS 可达频率、手填预分频、反推倍率、旧 IDF 拦截、显式锁保护、外部 MCLK、序列化读回、派生分支及四款芯片的 AHB/APB。
- HAL2 引脚工程持久化及原有电气/路径测试：3,808 项通过（普通模式；全库 `--all` 的报告另列）。已复现并修复：两个窗口打开同一 C531 工程，B 保存 PC13 后，A 保存 PA0 不再静默丢失 PC13。原文件保持 B 的字节；A 的修改仍可另存至新路径。另存不得静默覆盖无关有效工程，外部删除过的文件也不会被旧编辑器隐式创建。
- 原始本地日志：`artifacts/qa-clock-lead-20270101/`。其他专项：`artifacts/qa-clock-tree-20270101/`（SDK 配置、UI、官方 STM32 对照），`artifacts/qa-esp-clock-sdk-20270101/`（IDF 交叉编译），`artifacts/qa-stm32-cubemx-20270101/`（CubeMX 对照）。本文件仅记本专项，不从单个样例推断所有芯片、引脚、负载或运行时条件都已在实物上验证。

## 完整官方 ESP-IDF 交叉编译（5.5.4）

|目标|生成器实际配置示例|BIN|ELF|
|---|---|---:|---:|
|ESP32-S3|外部 I²S 27.648 MHz，24 位 48 kHz，倍率由目标反算 ×576；Flash/PSRAM 40 MHz、RTC 校准 1234|242,144 B|4,528,528 B|
|ESP32-C6|LP UART / LP I²C 取 XTAL÷2、TWAI 时钟配置；CPU 160 MHz，RTC 校准 777|199,696 B|4,037,248 B|
|ESP32-P4|CSI PHY 取 PLL_F25M；CPU 400 MHz|220,576 B|4,720,080 B|

三项均通过完整构建与官方分区大小校验。分别读取实际生成的 `.esp32mx/sdkconfig`，9 个关键设置均为目标值。实物外部晶振、总线信号与板卡运行时稳定性未测。三 BIN SHA-256（S3 / C6 / P4）：

```
07F5B567351880E491A22B40EC0DCD9D0720CD5972AF573143DAF16A57B3E6D4
5F6FB6ABF598ED499F2C3E4D0353CE8ECB8690B05F98DDBEB4E8297302033892
4B00B7622332D8FB70D1313181BEB52B5D7854F120B478201E183F0D7FBDE39B
```

### 窗口体验的实测边界

ESP 实际桌面窗口直接点击 CPU 框并输入 160 MHz，未按回车即预览 ÷3；未保存文件仍是 240。取消恢复，保存后才写 160。I²S 两个合法目标联动，不可实现的输入保留上次合法图。原生 144 DPI 实验与 100/150/200% 渲染已留存。STM32 各窗口用 Enter/应用后重新求解的场景与 ESP 草稿预览是不同操作，不应混为一谈。

## STM32：官方 CubeMX 对照与差异

- **工程和时钟的证据分层。** 官方生成的 `.ioc`、独立本地推导、器件/数据包声明、生成的 C，以及芯片实测，是不同层次。此轮没有上板；只读、含歧义的结果不伪装成已验证可写。
- **F407。** 旧窗口增加直接手填 SYSCLK（含小数、单位），反算可行 PLL，并刷新总线/Flash。官方模型与数据手册确认主 PLL VCO 100–432 MHz、PLLP 输出 24–168 MHz；HCLK 84 MHz 对应 3.3 V 下 2 个 Flash 等待周期，不能拿 SYSCLK 168 MHz 算成 5。24 MHz 与 168 MHz 官方生成对照，两个工程 Arm GCC 链接通过。
- **STM32CubeMX 生成 / 导入。** F103 三份真实官方工程验证用户的 GPIO、USART、项目名、拆分与库复制管理。38 项导入保存生成与再读回、13 项管理界面、52 项 TrustZone 只读及另存、25 项 IOC 文件存储检查、三种库复制策略 3/3 Arm GCC 链接通过。保留原始只读边界和用户代码；复制完整库与引用库，不是同一种结果。详见 `artifacts/qa-stm32-userflow-20270101/README.md`。
- **覆盖。** 基于官方数据库，对 2,781 个型号图进行了数据级计算，不等同于 2,781 种硬件实测。HAL2 33 图的 1,413 个输出中，1,311 个默认计算与声明一致，102 个有歧义。98 个输出无论按文字默认还是记录索引都不同于端点声明；4 个 H7P SPI2/3 输出是文字默认与记录索引不一致。程序保留并解释两条路径，避免静默改写上游或宣称芯片实测。
- **界面。** F103 / F407 / H723 的三档缩放真实渲染留档，原有 11 组字/框遮挡已消除；H723 不再把没有的 HRTIM 与 USB 叠画，存在 HRTIM 的 H742 保留。证据见 `artifacts/qa-clock-tree-20270101/stm-visual-fixed` 与独立原生 UI 记录。
- **更多实测。** `artifacts/qa-clock-20270101/hardware/README.md`（芯片、官方驱动、PLL、差异双路重算）；`artifacts/qa-clock-tree-20270101`（用户流程、主动保护、HAL2 普通 GPIO 与跨系列编译）；`artifacts/qa-stm32-cubemx-20270101/official`（官方源样例）。各计数覆盖不同维度，不应简单相加。

## 最终桌面版及补充回归

- **启动：** 在本地运行 `src\ESP32CubeMX.Desktop\bin\Release\net10.0\ESP32CubeMX.exe`。这是普通多文件桌面输出，请保留同目录 DLL/资源，不要单独搬走 EXE。最终主解决方案 Release 零警告、零错误，冒烟 672/672；核心 DLL SHA-256：`A62115409D4D05B078F96A125F838B444F8B4F6FF863829D70A10BBCD5C42ED4`。独立原生时钟 96 项通过；运行日志在 `artifacts/qa-clock-lead-20270101`。
- **真实芯片图：** G474RE 不再显示不存在的 LCD 专属框，保留共享 RTC；具有 LCD 的 L433CB、具有 HRTIM 的 H742 均保留对应框。导入 F103C8 真实官方工程，文件未存的 FLITFCLK（8 MHz）与主 PLL 输入（4 MHz）仅标为本地推导，不伪称来自 IOC；原始 IOC 字节不变。截图与实测记录在 `artifacts/qa-clock-tree-20270101/stm-visual-final` 及同名日志。
- **F407 原生导入：** 对这个 24 MHz 官方工程，虽然磁盘同时保留未启用的 `PLLSource.Ext=HSI`，实际启用的 `PLLSourceVirtual=HSE` 对应 8 MHz ÷8 ×144 ÷6 = **24 MHz**。旧导入误用 HSI，致 18 项翻倍。修复只纠正活动选择器与占位键的优先级，不用缓存输出反推源、不改源文件。换向、真实 HAL 选择、故意错误输出缓存均纳入持久回归。
- **独立官方对照：** 七份去重原厂 IOC 的 169 个频率均在 ±1 Hz 内，0 错误、0 缺失，七份原文件 SHA-256 原样。修复前是 151/169。F407 24 MHz 样本 20/20，F407 168 MHz / HCLK 84 MHz 样本 19/19。严格比较器含真/假/缺输入/旧模式兼容在内的 7 个回归均通过。见 `artifacts/qa-clock-tree-20270101/stm-seven-verified.json`。
