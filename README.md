# NetDot2D

用 Godot 4.8 .NET 编辑 2D 场景，用 .NET 10 构建和发布桌面游戏。NetDot2D 在构建时读取文本场景、处理素材，并把游戏的 C# 源码与兼容 API 一起编译。玩家运行游戏时无需安装 Godot 或 GodotSharp。

现成的原生包覆盖 **Windows x64、Linux x64 和 macOS arm64**。接入前先查[支持范围](docs/runtime.md#兼容范围)，尤其是场景节点和脚本 API。项目只支持 2D，不提供物理引擎，也不运行 GDScript。

## 试跑内置样例

在仓库根目录运行以下命令。需要 [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)、能还原 NuGet 包的环境和可用的 Vulkan 驱动。macOS 需要 [MoltenVK](docs/publishing.md#选择图形后端)。

```sh
dotnet run --project samples/netdot2d
```

点击窗口中的按钮，计数会更新。样例使用预编译原生桥和内置着色器。没有桌面窗口时，可改跑[离屏检查](docs/development.md#离屏冒烟)。

## 接入一个游戏

在引擎仓库根目录执行一次，生成[游戏宿主](docs/game.md)。将 `../MyGame` 换成含 `project.godot` 的目录。

```sh
dotnet run --project tools/NetDot2D.Cli -- init ../MyGame
```

然后在游戏目录里用标准 .NET 命令运行和发布。

```sh
dotnet run --project netdot2d
dotnet publish netdot2d -c Release -o dist/game
```

发布默认使用 Windows D3D12、macOS Metal 或 Linux Vulkan。只使用内置着色器时无须安装着色器编译工具。默认发布目录包含程序、运行库和 `pack.ndpack`。分发时保留整个目录。升级到 **SND v10** 后，手工维护的旧场景包需要从源工程重新导出。

## 按任务查文档

| 我想做什么 | 从这里开始 |
| --- | --- |
| 设置入口场景、编译 C#、声明动态资源 | [接入游戏](docs/game.md) · [NuGet 包](docs/nuget.md) |
| 查节点、信号、控件、窗口和媒体限制 | [运行时与导出范围](docs/runtime.md) · [窗口与绘制](docs/rendering.md) · [资源与音视频](docs/resources.md) |
| 为玩家打包，选择图形后端、裁剪或 AOT | [发布游戏](docs/publishing.md) · [第三方声明](licenses/README.md) |
| 检查导出结果、编译着色器、截图 | [命令行与诊断](docs/cli.md) |
| 修改引擎、选择测试或编译原生桥 | [代码结构](docs/architecture.md) · [开发与测试](docs/development.md) · [原生构建](docs/native.md) |
| 维护 NuGet 包、查看历史测量或平台计划 | [引擎发包](docs/releases.md) · [设计与实测](docs/design-notes.md) · [平台计划](docs/platform-roadmap.md) |
