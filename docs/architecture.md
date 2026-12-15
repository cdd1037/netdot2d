# 项目结构与改动指南

在仓库根目录运行 `dotnet build NetDot2D.slnx` 可以同时编译托管引擎、导出器、检查和微基准。游戏宿主、Godot 对照工程和原生桥各有自己的工具链，按需单独构建。完整命令见[开发与测试](development.md)。

## 从编辑到运行

| 位置 | 负责的内容 | 修改后优先验证 |
| --- | --- | --- |
| [Contract](../src/Contract) | 场景和着色器记录、二进制读写、归档、资源路径 | `check unit resources workflow` |
| [SourceGenerators](../src/SourceGenerators) | 记录编解码、节点工厂、游戏脚本信号 | 构建解决方案并执行 `check unit workflow` |
| [CLI Authoring](../tools/NetDot2D.Cli/Authoring) | Godot 文本解析、脚本绑定、增量打包 | `check unit workflow` 和 `check smoke` |
| [Compatibility](../src/Compatibility) | 游戏可见的 Godot 风格 API、场景生命周期、输入、控件和资源 | `check unit scene ui platform` |
| [Runtime](../src/Runtime) | 场景实例化、设备访问、渲染、音频和玩家宿主 | `check unit host rendering` 和 `check smoke` |
| [NativeBridge](../src/NativeBridge) 与 [native](../src/native) | C# 互操作声明和 SDL、字体、图像、音视频的 C ABI | [原生构建](native.md)后，用新桥运行样例 |
| [游戏构建目标](../src/NetDot2D.Game.targets) 与 [NuGet 工具](../tools/nuget) | 编译绑定、嵌入或复制素材包、生成发布产物 | Linux 上的 `IncrementalPack`、`EmbeddedPack`、`GameTool` 探针 |

导出器和运行器都引用 `NetDot2D.Contract.dll`。兼容层直接使用它校验虚拟路径。单元检查引用实际运行时和导出器程序集，可以在没有 GPU 的环境里验证构造和打包。游戏只加载运行所需的程序集，导出器与 Roslyn 留在构建工具目录。

## 修改包格式

[Model](../src/Contract/Model) 中的位置记录是二进制布局的来源。[PackBinaryGenerator](../src/SourceGenerators/PackBinaryGenerator.cs) 生成静态读写方法。运行时无需用反射遍历记录。类型不受支持或某项记录超过 64 个可选字段时，构建会报 `S2PACK001`。

- 参数顺序、类型、默认值共同决定布局。有默认值的字段占一个掩码位，可选布尔值只用这个位。浮点默认值按位比较，保留负零。
- 记录需要额外约束时，可定义无参数的 `internal void Validate()`。读写两端都会执行。资源依赖和节点类型的验证由相应的加载器处理。
- 修改不兼容的场景布局时更新 `ScenePack.CurrentVersion` 和依赖明确版本的测试数据。场景文件头由此常量生成。着色器描述符使用独立版本，修改其布局时同步更新 `ShaderMagic` 并按[内置着色器流程](development.md)重新构建归档。
- 用 `dotnet build src/Contract -p:EmitCompilerGeneratedFiles=true` 可以在 `obj` 下检查生成代码。所有字段的往返检查见 [PackSchemaChecks.cs](../tests/unit/resources/PackSchemaChecks.cs)。

当前场景头为 SND v10，着色器头为 HND v8。旧版 SND v9 即便在诊断 JSON 中显示 Version 10，也需要从源工程重新导出。正常的游戏构建会通过导出器和契约程序集标识使旧缓存失效。手工导出的目录请重新生成。

## 脚本绑定

两套导出器都会生成 `NodeRecord`。[GameBindings](../tools/NetDot2D.Cli/Authoring/GameBindings.cs) 只遍历合并继承和覆盖后的场景，按脚本归并字段与信号，再写出静态工厂。目标索引只在所属场景内部解析。导出时同一脚本的同名字段类型必须一致。

[ScriptBinding](../src/Runtime/Scenes/ScriptBinding.cs) 按 `ExportFieldKind` 检查读取请求。属性缺失会保留脚本初始化值，显式空纹理和空场景会清除默认引用，类型不匹配会报出节点和字段名。

## 场景、输入和渲染

[SceneBinder](../src/Runtime/Scenes/PackedScenes.cs) 在调用脚本构造函数前检查父节点和所有者索引。它在树外构造节点、应用属性，最后绑定跨节点引用、标签页和信号。失败时释放已创建的节点。写入可变属性时必须保证不同实例彼此独立。

[SceneLifecycle](../src/Compatibility/Scene/SceneLifecycle.cs) 负责进树、就绪和退出。退出回调抛错时，先完成分支移除、解除注册和必要的资源回收，再抛出原始异常。后续异常保存在 `Exception.Data["NetDot2D.CleanupFailures"]`。[SceneScheduling](../src/Compatibility/Scene/SceneScheduling.cs) 管理计时器、补间和帧等待。每一阶段记录开始时的任务数，回调中新建的同类任务在下一次该阶段执行。输入的普通帧和物理帧各自消费按下、释放事件。

[SceneIndex](../src/Runtime/Scenes/SceneIndex.cs) 根据场景树版本创建视口、焦点、纹理使用者和视差层的快照。索引在焦点回调执行前切换。画布顺序由 [CanvasOrder](../src/Runtime/Rendering/Canvas/CanvasOrder.cs) 维护，Y 排序按帧刷新。控件拾取仍依据场景树顺序和画布层级。

## 增量导出

[PackInputs](../tools/NetDot2D.Cli/Authoring/PackInputs.cs) 记录资源哈希、脚本绑定形状、工具标识与场景搜索候选。主场景使用 `uid://` 时，扫描会跳过点号开头的文件和目录、系统隐藏项、符号链接和含 `.gdignore` 的子目录。添加或删除忽略标记导致候选集合变化时，缓存会失效。只改变文件时间或脚本方法体可以复用缓存。输出文件也按内容检查。

[PreparedPack](../tools/NetDot2D.Cli/Authoring/PreparedPack.cs) 先在同一文件系统的临时目录生成完整包。更新已有目录时只替换绑定、素材包和缓存记录，最后写入缓存记录。文件替换发生异常时按相反顺序回滚已完成的替换。进程被强制终止时可能留下备份，下次构建会按哈希重新核对输出。
