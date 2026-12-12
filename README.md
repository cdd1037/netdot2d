# NetDot2D

用 Godot .NET 编辑 2D C# 游戏，用 NetDot2D 在桌面试跑和发布。不启动 Godot 编辑器，也不依赖 GodotSharp 来运行构建产物。NetDot2D 不是完整的 Godot 替代品，请先看[支持的节点和资源](docs/runtime.md#兼容范围)。

## 接入一个游戏

需要 [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) 和 Vulkan 运行环境。普通接入不需要 C/C++、CMake 或 Vulkan SDK。预构建原生桥支持 Windows x64、Linux x64 和 macOS arm64。

**初始化一次。** 在 NetDot2D 源码目录生成工具包：

```sh
dotnet pack tools/NetDot2D.Cli -o ./dist/tools
```

切到你的游戏目录（含 `project.godot`）。没有工具清单时先运行 `dotnet new tool-manifest`，然后从上面的目录安装当前开发版：

```sh
dotnet tool install NetDot2D.Cli --source /path/to/netdot2d/dist/tools --version 0.2.0-preview.1
```

团队可以把工具包放到共享 NuGet 源，提交工具清单；其他成员只需 `dotnet tool restore`，不需要各自克隆引擎。更新本地引擎时，用 `-p:PackageVersion=0.2.0-local.2` 之类的新版本打包，再用 `dotnet tool update` 指向它，不要覆盖同一版本。

**每天使用。** 继续在 Godot 里编辑场景、写 C#。设置项目主场景后，在游戏目录运行：

| 要做什么 | 命令 |
| --- | --- |
| 改完就试跑 | `dotnet tool run netdot2d run` |
| 只构建，不启动 | `dotnet tool run netdot2d build -o dist/dev` |
| 打包给玩家（含 .NET） | `dotnet tool run netdot2d publish` |

普通游戏不用手写宿主项目：工具会在本机缓存生成一个 .NET 游戏项目。发布默认写到 `dist/netdot2d/`，运行其中的 `Game`（Windows 为 `Game.exe`），素材默认收在程序旁的 `pack.ndpack`；分发时保留整个目录。

有自己的游戏宿主时，可以直接对它运行 `dotnet run`、`dotnet build`、`dotnet publish`。发布配置、裁剪、AOT 和自定义目标都由该项目管理；NetDot2D 只准备引擎和资源，不转抄发布设置。[游戏项目接入说明](docs/development.md#接入已有游戏)

## 试跑内置样例

在 NetDot2D 源码目录运行 `dotnet run --project tools/NetDot2D.Cli -- run`。点击按钮可看到计数，样例不需要 shaderc。只做离屏验证则用 `check smoke`。

[引擎开发与测试](docs/development.md) · [原生开发](docs/native.md) · [NuGet 库](docs/nuget.md)
