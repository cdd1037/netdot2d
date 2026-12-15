# NetDot2D

用 Godot .NET 编辑 2D C# 游戏，用 NetDot2D 在桌面试跑和发布。不启动 Godot 编辑器，也不依赖 GodotSharp 来运行构建产物。NetDot2D 不是完整的 Godot 替代品，请先看[支持的节点和资源](docs/runtime.md#兼容范围)。

## 接入一个游戏

需要 [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) 和 Vulkan 运行环境，不需要 C/C++ 或 CMake。预构建原生桥支持 Windows x64、Linux x64 和 macOS arm64。

在游戏目录创建并提交一个普通的 .NET 宿主项目，让它引用支持自动资源构建的 `NetDot2D` NuGet 包。[可复制的项目文件](docs/development.md#游戏自己的-net-项目)也可以用 CLI 的 `init --version VERSION` 生成。开发中的版本请使用[本地或团队 NuGet 源](docs/nuget.md#维护者发布或打包)；不要拿已发布但不含此功能的旧预发行版替代。

游戏开发和发布只用 .NET SDK，例如宿主位于 `netdot2d/Game.csproj`：

```sh
dotnet run --project netdot2d/Game.csproj
dotnet build netdot2d/Game.csproj
dotnet publish netdot2d/Game.csproj -o dist/game
```

项目自己的发布配置和目标生效。NetDot2D 随 NuGet 提供同版导出器，自动准备绑定和素材，默认在程序旁生成 `pack.ndpack`。游戏成员无需安装 CLI 或克隆引擎。

## 试跑内置样例

在 NetDot2D 源码目录运行 `dotnet run --project samples/Host/Game.csproj`。点击按钮可看到计数，样例不需要 shaderc。离屏验证可运行 `dotnet run --project tools/NetDot2D.Cli -- check smoke`。

## 参与引擎开发

在仓库根目录运行 `dotnet build NetDot2D.slnx`，再用 `dotnet run --project tests/unit --no-build` 执行托管检查。升级到场景格式 v10 后，请重新导出手工维护的旧场景包。

[项目结构与改动指南](docs/architecture.md) · [引擎开发与测试](docs/development.md) · [原生开发](docs/native.md) · [NuGet 库](docs/nuget.md)
