# AI 工作台操作结果回归

从仓库根目录运行（末尾路径可换成本机的测试输出目录）：

```powershell
dotnet run -c Release --project tests/ESP32CubeMX.AiWorkspaceActionChecks -- D:\temp\secubemx-tests
```

用 Avalonia Headless 打开真实 ESP32 窗口并调用与 AI 对话相同的本地工具入口。运行时创建独立的 S3 工程、模拟 SDK 版本标记及最近工程历史，不使用 AI 服务、凭据、开发板或编译工具链。

从已有生成文件的工程出发，输入非法时钟后，保存和生成都必须返回失败、不能返回上次的输出路径，也不能改动磁盘或丢弃输入。修正为 160 MHz 后检查实际保存文件；再改为 80 MHz 并生成，检查 SDK 配置确实更新。
