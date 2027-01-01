# 集成回归

从仓库根目录运行（.NET 10）。默认检查 EDA 三方同步和边沿、故障、时序 CSV 的有效及无效输入；默认不联网、不接硬件。测试会打印输出目录、通过/失败以及未执行项。

```powershell
dotnet run --project tests/ESP32CubeMX.IntegrationRegression -c Release
```

完整本地示例（替换为本机实际路径）：

```powershell
dotnet run --project tests/ESP32CubeMX.IntegrationRegression -c Release -- --suites --sdk "$env:IDF_PATH" --cc "$env:CC" --verify-sdk --online
```

- `--cc` 是**本机** GCC，而非交叉编译器；程序实际编译并执行生成的 C，在确定性 FreeRTOS 桩下运行 100/333/1000 Hz 的调度，验证误差不累积且仍可发现真正的超期。需要时将编译器的 bin 目录加入当前进程 PATH。不会触碰开发板。
- `--suites --sdk <目录>` 加入采样捕获、EDA、BSP、文档证据、工程生成、迁移、静态业务和虚拟外设等已有集成测试。使用本地假传输的硬件协议测试不等于实机验证。业务助手测试使用本地假模型，无远端模型调用。
- `--verify-sdk` 与 `--suites` 搭配，通过 SECubemx 的实际构建入口编译示例；仅构建，不下载到板。请将 Windows TEMP 指向可写短路径，避免 ESP-IDF/CMake 的路径长度限制。
- `--online` 只对乐鑫官方公共注册表执行 `mqtt` 搜索/版本查询；网络不可用时记作未验证，不报告成功。
