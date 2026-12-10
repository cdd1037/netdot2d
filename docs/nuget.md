# NuGet 拆分实验

两个包仍在同一仓库开发，暂不对外发布。当前验证范围为 Linux x64、.NET 10、JIT。

- **NetDot2D.Native**：C# 互操作绑定、预编译 SDL3 和原生桥，包含 Vulkan、音频、文字和 OGV。原生文件在 `runtimes/linux-x64/native/`。不引用 Godot 兼容层。
- **NetDot2D**：`NetDot2D.Compatibility.dll` 与 `NetDot2D.Runtime.dll`。包含 Godot 兼容 API、场景、资源包、渲染调度和混音逻辑。它依赖一个确切版本的原生包，不包含第二份原生文件。

只改托管代码时可以继续引用同一个原生版本。原生 ABI 不兼容变更需要升 ABI 版本；引擎启动时会检查 ABI 和原生功能。NuGet 不提供系统 Vulkan 驱动。

## 维护者：生成本地包

```sh
dotnet run --project tools/NetDot2D.Cli -- dev native bridge ./dist/bridge --profile full ogv
tools/nuget/pack.sh native ./dist/bridge ./dist/feed 0.1.0-preview.1
tools/nuget/pack.sh managed ./dist/feed 0.2.0-preview.1 0.1.0-preview.1
```

第一步使用 CMake 和 C/C++ 工具链；两个打包命令本身只用 .NET SDK。原生没有变化时只重跑最后一行，换一个新的托管包版本。不复用同一版本号覆盖本地源上的旧包，以免命中 NuGet 缓存。

## 引擎贡献者：直接改 C# 源码

已有本地源或团队源的原生包时，只需要 .NET SDK 来编译和运行托管测试：

```sh
dotnet build src/Runtime -p:NetDot2DNativeVersion=0.1.0-preview.1 \
  -p:NetDot2DAudio=true -p:NetDot2DText=true -p:RestoreSources=/path/to/feed

dotnet run --project tests/unit -p:NetDot2DNativeVersion=0.1.0-preview.1 \
  -p:RestoreSources=/path/to/feed
```

已有导出包时，可为运行器构建额外传入 `-p:NetDot2DPack=/path/to/export` 与 `-p:NetDot2DGameProject=/path/to/Game.csproj`，再运行编译得到的 `NetDot2D.Runtime.dll`。不传 `NetDot2DNativeVersion` 则保留仓库的源码引用方式；此时运行所需的原生文件仍由原有 CLI / CMake 工作流提供。

## 游戏项目：只引用托管包

在 .NET 10 控制台项目里引用 `NetDot2D`，把最新导出器生成的 `Bindings.g.cs` 和游戏脚本编进该项目。入口可用：

```csharp
return NetDot2D.Runtime.Player.Run(args, NetDot2D.Runtime.Bindings.Create);
```

没有 C# 场景脚本时，可调用 `Player.Run(args)`。发布示例：

```sh
dotnet publish -r linux-x64 --self-contained false -p:RestoreSources=/path/to/feed
dotnet bin/Release/net10.0/linux-x64/publish/Game.dll /path/to/game.ndpack
```

发布目录会携带匹配的桥和 SDL3，不用手动拷贝。目录资源包同样可用。导出和着色器仍由 CLI 负责；外置着色器仍需要 shaderc。这条 NuGet 路线不替代原有最小原生配置、场景裁剪或 Native AOT 发布流程。

## 回归

Linux x64 上运行 `tests/packaging/check.sh /path/to/full-bridge`，需 .NET SDK、FFmpeg 和可用的 Vulkan 驱动。它从空 NuGet 缓存验证包依赖、包消费和引擎源码重建，并检查导出 C# 字段、OGV 画面、PCM 与播放结束。游戏发布和引擎源码构建阶段只在 PATH 提供 `dotnet`。
