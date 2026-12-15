# 代码结构与改动指南

[首页](../README.md) · [开发与测试](development.md) · [运行时行为](runtime.md)

## 从编辑到运行

游戏宿主把资源导出集成到 .NET 构建中。理解构建产物的去向，能帮助判断错误发生在哪一层。

```text
project.godot、文本场景、源素材、脚本声明
        │
        ▼  导出器解析资源，生成基于场景记录的绑定
        ├── Bindings.g.cs + 游戏 C# 源码 ──► 宿主程序集
        └── scene.ndb + 素材 + 着色器 ─────► pack.ndpack（外置或嵌入）
                                              │
        宿主入口 ──► Player ──► SceneBinder ◄──┘
                         │
                         └──► 场景更新、渲染、音频 ──► 原生桥
```

[NuGet 宿主](../src/Runtime/Packaging/NetDot2D.targets)和[源码宿主](../src/NetDot2D.Game.props)都执行 [NetDot2D.Game.targets](../src/NetDot2D.Game.targets)。游戏使用已编译的绑定，Roslyn 和导出器只参与构建。单元检查直接引用运行时和导出器程序集。

| 模块 | 负责的内容 | 优先运行的单元模块或专项 |
| --- | --- | --- |
| [Contract](../src/Contract) | 场景与着色器记录、二进制读写、归档索引、路径校验 | `resources workflow` |
| [SourceGenerators](../src/SourceGenerators) | 记录编解码、节点工厂、脚本信号 | `resources workflow`、`SceneSignals` |
| [CLI Authoring](../tools/NetDot2D.Cli/Authoring) | 文本解析、脚本绑定、增量导出 | `workflow`、`SourceExport`、`SampleScenes` |
| [Compatibility](../src/Compatibility) | 游戏可见的 Godot 风格 API、生命周期、输入和控件 | `scene ui platform` |
| [Runtime](../src/Runtime) | 实例化场景、设备访问、渲染、音频和宿主 | `host rendering`、`check smoke` |
| [NativeBridge](../src/NativeBridge) 与 [native](../src/native) | C# 互操作声明与 C ABI | [构建原生桥](native.md)并用新桥跑相关样例 |
| [构建目标](../src/NetDot2D.Game.targets) 与 [NuGet 工具](../tools/nuget) | 打包、嵌入资源、复制发布文件 | `IncrementalPack`、`EmbeddedPack`、`GameTool` |

例如，修改场景导出后，运行 `dotnet run --project tests/unit -- resources workflow` 检查托管代码，再用 `check probe SourceExport` 做集成测试。完整命令和平台要求见[开发与测试](development.md)。

## 修改包格式

[Model](../src/Contract/Model) 中记录的主构造函数定义二进制布局。[PackBinaryGenerator](../src/SourceGenerators/PackBinaryGenerator.cs) 生成静态读写代码，运行时无需反射遍历字段。

| 内容 | 当前标识 | 修改时检查 |
| --- | --- | --- |
| `scene.ndb` | SND v10 | `ScenePack.CurrentVersion` 决定文件头。变动后同步更新带显式版本的测试数据和工作流 |
| `programs/*.ndb` | HND v8 | `ShaderMagic` 独立控制描述格式。修改后[重建内置着色器](development.md#重建内置着色器) |
| `pack.ndpack` | NDPK v1 | 归档保存条目和索引，不二次压缩。修改索引需同时检查独立文件与嵌入资源的读取 |

- 参数顺序、类型、默认值共同决定布局。有默认值的参数各占一个掩码位，可选布尔值只占这一位。浮点数默认值按位比较，保留负零。类型不支持或单条记录超过 64 个可选字段会报 `S2PACK001`。
- 可在记录中声明无参 `internal void Validate()` 增加读写两端的约束。跨资源引用和节点类型由加载器校验。
- 修改不兼容的布局时，更新对应版本并从源工程重新导出。普通游戏构建会因工具和契约程序集标识变化而刷新缓存。

使用 `dotnet build src/Contract -p:EmitCompilerGeneratedFiles=true` 查看生成代码。全字段往返和损坏输入的检查见 [PackSchemaChecks](../tests/unit/resources/PackSchemaChecks.cs) 与 [PackBinaryChecks](../tests/unit/resources/PackBinaryChecks.cs)。

## 新增节点或脚本绑定

1. 在 [Compatibility](../src/Compatibility) 实现游戏使用的类型。需要直接写入文本场景时，在 [PackNodeProfileSource](../src/SourceGenerators/PackNodeProfileSource.cs) 中选择对应分类，补充导出属性和运行时绑定。
2. [独立导出器](../tools/NetDot2D.Cli/Authoring)和[Godot 对照导出器](../tests/lib/reference-export/export)都生成 `NodeRecord`。[GameBindings](../tools/NetDot2D.Cli/Authoring/GameBindings.cs) 遍历已合并继承与实例覆盖的记录，按脚本归并字段和信号。连接目标只在所属场景内解析。
3. 同一脚本的同名字段类型必须一致。[ScriptBinding](../src/Runtime/Scenes/ScriptBinding.cs) 按 `ExportFieldKind` 检查读取请求，区分缺失值和显式空引用。
4. [SceneBinder](../src/Runtime/Scenes/PackedScenes.cs) 在调用脚本构造函数前检查父节点和所有者索引。它先在树外构造节点并应用属性，再处理跨节点引用、标签页和信号。失败时要释放已创建的节点，不同实例不能共享可变属性数组。
5. 补充[导出检查](../tests/unit/workflow)和[实例化检查](../tests/unit/scene/SceneConstructionChecks.cs)。同步[支持清单](runtime.md#独立导出的范围)。涉及节点工厂时，同时检查通用工厂和[裁剪后的工厂](../tests/packaging/trim-profile/README.md)。

## 场景、输入和渲染

[SceneLifecycle](../src/Compatibility/Scene/SceneLifecycle.cs) 负责进树、就绪和退出。退出回调抛错时，先完成分支移除、解除注册和资源回收，再抛出原始异常。后续异常保存在 `Exception.Data["NetDot2D.CleanupFailures"]`。

[FrameLoop](../src/Compatibility/Scene/FrameLoop.cs) 在每次更新时设置对应输入状态，结束时恢复之前的状态。[SceneScheduling](../src/Compatibility/Scene/SceneScheduling.cs) 分阶段推进计时器和 Tween，并在阶段结束后集中移除已完成项。回调中创建的同类任务不会重复消耗当前阶段的时间。

[SceneIndex](../src/Runtime/Scenes/SceneIndex.cs) 按场景树版本收集视口、控件、纹理使用者和视差层。先切换索引，再触发焦点回调，允许回调查询新树。[CanvasOrder](../src/Runtime/Rendering/Canvas/CanvasOrder.cs) 按帧刷新 Y 排序。控件拾取依据树序和画布层级。

原生侧由 [host.c](../src/native/host.c) 管理设备和窗口生命周期，[gpu_assets.c](../src/native/gpu_assets.c) 管理纹理、管线与几何缓冲，[gpu.c](../src/native/gpu.c) 负责绘制、屏幕复制和回读。

## 增量导出

[PackInputs](../tools/NetDot2D.Cli/Authoring/PackInputs.cs) 记录依赖的内容哈希、脚本类型与导出成员、工具标识、场景候选和输出哈希。只更新时间戳或修改脚本方法体可复用资源包。源文件内容即使保留原时间戳也会被重新检查。

使用 UID 入口时，扫描跳过点号开头的文件和目录、系统隐藏项、符号链接和含 `.gdignore` 的子目录。新增或移除忽略标记导致候选集合变化时，缓存失效。

[PreparedPack](../tools/NetDot2D.Cli/Authoring/PreparedPack.cs) 先在同一文件系统的临时目录生成完整包。更新已有目录时只替换生成的绑定、归档和缓存记录，最后写入缓存记录。替换失败时逆序回滚。进程被强制终止时可能留下备份，下次构建仍会按哈希核对输出。
