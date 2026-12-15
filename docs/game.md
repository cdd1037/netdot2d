# 接入 Godot C# 游戏

[首页](../README.md) · [兼容范围](runtime.md#兼容范围) · [发布游戏](publishing.md)

本文假设你已有一个可以在 Godot 4.8 .NET 中运行的项目。目标是让同一份场景和 C# 脚本也能用 `dotnet run` 启动。先用一个简单场景验证接入，再逐步加入自定义着色器和动态资源。

## 1. 确认项目入口

在 Godot 中设置主场景并保存为 `.tscn`。构建时会读取 `project.godot` 的 `application/run/main_scene`。入口可以是 `res://` 路径或场景 UID。使用 UID 时，导出器会查找匹配的文本场景，找不到或匹配多个都会报错。

## 2. 生成宿主项目

安装 .NET SDK 10。在引擎仓库根目录执行一次，替换为自己的游戏路径。

```sh
dotnet run --project tools/NetDot2D.Cli -- init ../MyGame
```

命令生成 `MyGame/netdot2d/Game.csproj`，保留 Godot 的原项目，已有宿主时停止。源码方式会写入引擎的相对路径，团队成员需保持两个仓库的相对位置。使用[内部工具包](cli.md#创建宿主)时默认引用与工具同版的引擎 NuGet 包。已有宿主的团队成员可直接进入下一步。

宿主自动收集上级游戏目录中的 C# 文件，跳过点号目录、`bin`、`obj` 和含 `.gdignore` 的目录。要排除编辑器脚本，在宿主项目末尾的 `</Project>` 前加入以下内容。

```xml
<ItemGroup>
  <Compile Remove="../Editor/**/*.cs" />
</ItemGroup>
```

引擎不执行 Godot 的 C# 项目。外部依赖要在宿主中引用。已有 `Main` 或顶级语句时，直接从自己的入口调用 `return NetDot2D.Runtime.Bindings.Run(args);`。如果宿主位于游戏目录之外，设置 `NetDot2DProjectDir` 并显式添加 `Compile` 项。

## 3. 构建和运行

以下命令都在 **MyGame 根目录**执行。默认开发后端为 Vulkan，详见[运行环境](publishing.md#选择图形后端)。

```sh
dotnet build netdot2d/Game.csproj
dotnet run --project netdot2d/Game.csproj
```

首次构建会输出 `SOURCE PACK`。构建目标自动生成 `Bindings.g.cs` 和 `pack.ndpack`，前者参与 C# 编译，后者默认放在程序旁。修改普通方法体仍会编译 C#，资源可以复用时会看到 `NetDot2D pack up to date`。无需提交 `bin/`、`obj/` 或手工复制生成文件。

若要临时试跑另一个入口，无需修改 Godot 的主场景。

```sh
dotnet run --project netdot2d/Game.csproj -p:NetDot2DEntryScene=res://scenes/Start.tscn
```

默认宿主把普通参数直接传给游戏。用一个 `--` 结束 `dotnet run` 的选项，脚本即可用 `OS.GetCmdlineUserArgs()` 读到 `--level` 和 `2`。自定义入口和截图模式见[启动参数](cli.md#运行游戏并截图)。

```sh
dotnet run --project netdot2d/Game.csproj -- --level 2
```

## 4. 声明动态资源

导出器跟随场景引用，还会从场景挂载的脚本类中提取 `GD.Load<T>("res://…")`、`ResourceLoader.Load<T>("res://…")` 和 `ChangeSceneToFile("res://…")` 的字符串字面量。缺失的可选资源不会导致构建失败。

运行时拼接的路径、常量和单独的辅助类中的加载调用需要显式声明。在 `project.godot` 中加入以下配置，按需列出场景、图片、着色器或 OGV 视频。显式列出的文件必须存在。

```ini
[netdot2d]
include=PackedStringArray("res://scenes/Chapter2.tscn", "res://assets/icons/map.png")
```

构建和独立导出共用这份配置。旧工程请把 `netdot2d.json` 中的路径合并到这个列表。

## 常见问题

| 现象 | 检查方法 |
| --- | --- |
| 构建成功但没有资源包 | 检查 `OutputType`、`NetDot2DProjectDir` 和 `project.godot`。若启用了[嵌入资源包](publishing.md#资源包放在哪里)，程序旁不会再放一份。 |
| 报主场景 UID 重复 | 查找保留相同 UID 的场景副本。移走副本或用 `.gdignore` 忽略不参与搜索的子目录。 |
| 编译时找不到某个脚本类 | 核对脚本文件名、类名、命名空间和 `Compile` 路径。导出器找到脚本后，C# 编译器也需要能看到它。 |
| 运行时 `GD.Load` 返回空 | 核对大小写和动态资源声明，用[资源包检查命令](cli.md#检查资源包)查看导出索引。 |
| 首次构建尝试下载 shaderc | 项目含外置着色器。离线主机可[预置编译工具](cli.md#离线准备着色器编译器)。 |
| 切换版本后旧包无法加载 | 用当前宿主重新构建。手工导出的目录及归档要从源工程重新生成，格式见[包版本](architecture.md#修改包格式)。 |

要分发给其他人，请按[发布游戏](publishing.md)生成发布目录。需要改引擎源码时，改用[源码宿主](development.md#用源码调试游戏)。
