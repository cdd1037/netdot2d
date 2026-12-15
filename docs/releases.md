# 维护和发布引擎包

[开发与测试](development.md) · [原生构建](native.md) · [游戏发布](publishing.md)

本文面向维护 `NetDot2D` 和 `NetDot2D.Native` 的开发者。游戏作者可直接查看[接入示例](game.md)。

## 发布内容

| 包 | 应包含 | 如何核对 |
| --- | --- | --- |
| `NetDot2D.Native` | 原生互操作程序集、各 RID 的原生库、许可证与汇总声明 | [release_native.py](../tools/nuget/release_native.py) 检查 ABI、导出符号和 SDL 依赖 |
| `NetDot2D` | Contract、Compatibility、Runtime、生成器、MSBuild 目标与导出器 | [verify_release.py](../tools/nuget/verify_release.py) 检查精确原生依赖、还原和发布布局 |
| `NetDot2D.Cli` | 与托管引擎一起打包的独立 .NET 工具 | [GameTool 测试](../tests/workflow/GameTool/check.sh) 使用本地工具包。双包发布流程只上传前两项 |

[引擎包说明](nuget.md)随前两个包分发，[命令行说明](cli.md)随工具包分发。这两个文件需能在 NuGet 页面独立阅读，链接使用完整 URL。

生成器运行在用户的编译器中，放在 `analyzers/dotnet/cs/`。导出器在构建机上作为独立进程运行，放在 `tools/net10.0/`。两者都需要兼容受支持的 .NET SDK。打包导出器时使用可跨平台加载的 Roslyn 程序集，避免复制特定构建机 SDK 中的本机映像。

## 本地验证

在 Linux x64 的仓库根目录使用 Bash。下面的包只带 Linux x64 原生库，可用于本机试装。原生构建依赖见[平台工具链](native.md#平台工具链)。

```bash
dotnet run --project tools/NetDot2D.Cli -- dev native bridge dist/bridge --embed-sdl --profile full mp3 jpeg webp svg xiph_vorbis ogv
bash tools/nuget/pack.sh native dist/bridge dist/feed 0.2.0-local.1
bash tools/nuget/pack.sh managed dist/feed 0.2.0-local.1 0.2.0-local.1
```

`managed` 同时产出 `NetDot2D` 和 `NetDot2D.Cli`。最后两个参数依次为托管版本和原生版本。只改 C# 时，可提高托管版本并继续引用已有的原生版本。每次试装都换用新的本地版本，避免 NuGet 命中旧缓存。游戏端可通过 `-p:RestoreAdditionalProjectSources=/absolute/path/to/dist/feed` 增加本地源。

已有内嵌 SDL 的各平台产物时，按 `runtimes/<RID>/native/<库文件>` 和 `licenses/*.txt` 组织目录，再运行 `bash tools/nuget/pack.sh native-assets ASSET_ROOT LOCAL_FEED VERSION`。打包脚本不会替你编译原生库。

| 验证目标 | 从仓库根目录运行 |
| --- | --- |
| 重新打包，用独立应用和源码运行器检查导出字段、信号、OGV 和音频 | `bash tests/packaging/check.sh dist/bridge`。需要 .NET SDK、Python 3、FFmpeg 和 Vulkan |
| 检查游戏宿主、工具包、裁剪与发布 | `dotnet run --project tools/NetDot2D.Cli -- check probe GameTool`，可追加 `--verify-aot` |
| 检查**三平台完整源**及 Linux 实际启动 | `python3 tools/nuget/verify_release.py packages VERSION --live-games`。源中两个包的版本、仓库固定版本应一致 |
| 复测节点裁剪的体积与画面 | [节点裁剪实验](../tests/packaging/trim-profile/README.md) |

## 发布到 NuGet.org

[发布工作流](../.github/workflows/ci.yml)使用 [release-version.txt](../tools/nuget/release-version.txt) 为两个包指定相同版本。推送到 `main` 时，更新该文件或重试标记 `tools/nuget/reuse-native-run.txt` 会触发流程。从 `main` 手动运行该工作流也可以发包。普通文档或引擎代码提交不会单独触发 NuGet 发布。

1. 核对两个包可用的未发布版本。同步接入示例和包说明中的版本，确认目标原生 ABI 与导出格式。
2. 将版本变更推送到 `main`。工作流分别在 Linux x64、Windows x64、macOS arm64 上构建内嵌 SDL 的完整桥，校验后上传原生产物。
3. Linux 打包任务合并许可证，检查三平台的发布文件，在软件 Vulkan 上运行游戏和打包测试。验证通过后，`nuget` 环境使用 Trusted Publishing 依次推送原生包和托管包。
4. 等两个版本都可还原后，在空缓存中构建带 C# 脚本的项目。确认托管包将原生依赖锁定到目标版本，游戏输出不含导出器或 Roslyn。

重试时先检查失败任务和已上传包的状态。重试标记只在工作流校验来源、提交差异和原生产物有效期后才复用原生桥。发布步骤使用 `--skip-duplicate`，已发布的同版本包不会被新内容替换。

[shaderc](../.github/workflows/shaderc.yml) 与 [SPIRV-Cross、DXC](../.github/workflows/shader-tools.yml) 独立发版。后者在各构建机验证转换或签名，按工具创建版本化 GitHub Release，已有版本不会覆盖。升级时将发布归档对应的 JSON 校验信息同步至 [Tools.json](../tools/NetDot2D.Cli/Shaders/Tools.json)，核对版本和 SHA-256，按[开发指南](development.md#重建内置着色器)重建内置着色器后提交。
