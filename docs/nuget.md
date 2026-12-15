# NetDot2D 与 NetDot2D.Native

用 Godot 4.8 .NET 编辑 2D 游戏，用 .NET 10 编译 C# 脚本、构建资源并发布桌面程序。玩家无需安装 Godot。接入前请查阅[支持的场景节点与脚本 API](https://github.com/cdd1037/netdot2d/blob/main/docs/runtime.md)。

## 应该引用哪个包

**游戏项目只需引用 `NetDot2D`。** 它提供兼容 API、运行时、资源契约、构建目标、源码生成器和配套导出器，并依赖精确版本的 `NetDot2D.Native`。

`NetDot2D.Native` 提供 C# 互操作声明以及 `win-x64`、`linux-x64`、`osx-arm64` 的原生库。库中内嵌 SDL3，包含文字、音频、文件对话框、图像解码和 OGV 播放支持。单独安装此包不会生成游戏入口或导出场景。

## 运行已有游戏

需要 .NET SDK 10 和可用的 Vulkan 实现。macOS 开发运行时还需要 MoltenVK。发布时 Windows x64、macOS arm64、Linux x64 分别默认使用 D3D12、Metal、Vulkan。构建普通游戏无需安装 CMake、C++ 编译器或单独的 NetDot2D CLI。

在含 `project.godot` 的目录设置主场景。若游戏还没有宿主，按[完整接入示例](https://github.com/cdd1037/netdot2d/blob/main/docs/game.md)创建 `netdot2d/Game.csproj`。若已有普通的 .NET 10 可执行项目，添加以下依赖。

```xml
<ItemGroup>
  <PackageReference Include="NetDot2D" Version="0.2.0-preview.8" />
</ItemGroup>
```

宿主与 `project.godot` 同目录时使用 SDK 默认脚本范围，放在子目录时自动收集上级游戏目录的脚本。若自带 `Main` 或顶级语句，直接调用 `NetDot2D.Runtime.Bindings.Run(args)`。

以下命令假设宿主位于 `netdot2d/`，从游戏根目录执行。

```sh
dotnet run --project netdot2d/Game.csproj
dotnet publish netdot2d/Game.csproj -c Release -o dist/game
```

构建目标把 `Bindings.g.cs` 编入游戏，将 `pack.ndpack` 放在程序旁。发布时保留整个输出目录。需要嵌入素材、覆盖默认图形后端、裁剪或启用 Native AOT 时，参见[发布游戏](https://github.com/cdd1037/netdot2d/blob/main/docs/publishing.md)。

## 直接使用运行库

如果没有设置 `NetDot2DProjectDir`，项目目录和上级目录也没有 `project.godot`，包不会自动运行场景导出。可将同版导出器生成的 `Bindings.g.cs` 和游戏脚本一起编入项目，使用以下入口。

```csharp
return NetDot2D.Runtime.Bindings.Run(args);
```

没有场景脚本时也可调用 `NetDot2D.Runtime.Player.Run(args)`。启动时显式传入资源包路径，或把 `pack.ndpack` 放在程序旁。命令格式见[命令行与诊断](https://github.com/cdd1037/netdot2d/blob/main/docs/cli.md)。

## 版本与分发

本版使用 **SND v10 场景格式和 ABI 2 原生桥**。手工导出的包需按当前版本重新生成。用同一套工具构建脚本绑定和资源包，避免混用不同版本的输出。

游戏项目可通过 `-p:NetDot2DIncludeNotices=true` 输出 `THIRD-PARTY-NOTICES.txt`。生成范围和需要另行整理的内容见[第三方声明](https://github.com/cdd1037/netdot2d/blob/main/licenses/README.md)。
