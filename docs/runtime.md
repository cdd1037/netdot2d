# 运行时与资源契约

NetDot2D 可用官方 Godot 编辑和预览。发布工具把场景、资源及静态 C# 绑定交给独立运行器；发布直接从支持的文本工程导出，不依赖 Godot。它不是 Godot 编辑器，也不是能直接打开任意 `.tscn`、`.pck` 或官方程序集的通用播放器。

## 代码分层

| 层 | 职责 |
| --- | --- |
| [samples](../samples) | 可在官方 Godot 打开和运行的示例工程。 |
| [tools/NetDot2D.Cli/Authoring](../tools/NetDot2D.Cli/Authoring) | 独立解析 Godot 文本场景，转换源素材并生成包和 C# 绑定。 |
| [src/Contract](../src/Contract) | 场景、纹理、文字、音频、动画和着色器的数据契约；运行器读取 v8 二进制包。 |
| [src/Compatibility](../src/Compatibility) | 不依赖 SDL 的 Godot C# API 子集。按场景、画布、控件、输入、资源、动画和音频组织；公开命名空间仍是 `Godot`。 |
| [src/Runtime](../src/Runtime) | 场景绑定、渲染、输入、平台和音频各自分组；现场帧循环在 `PlayerHost`，离屏截图与探针在 `Diagnostics/`。 |
| [src/native](../src/native) | SDL3 GPU/Vulkan、窗口／输入、音频、字体与图片接口。GPU 和窗口各有实现文件，共用私有宿主状态并编入一个桥。 |
| [src/SourceGenerators](../src/SourceGenerators) | 游戏 C# 的 `[Signal]` 编译期绑定和场景节点工厂；官方工程仍使用自己的生成器。 |
| [tools](../tools) | 构建、原生依赖与离线着色器编译。 |

`Contract` 是导出器和运行器共享的数据定义；两端使用同一个包版本。`Compatibility` 只定义游戏可见的行为，实际设备资源由运行器管理。主窗口、原生子窗和离屏画布共享 GPU 设备；绘制或处理子窗事件时切换当前画布，退出时恢复。

## 兼容范围

下表描述已有的子集。运行时可由 C# 创建的对象，不一定可从场景序列化；导出器会报出不支持的场景属性。运行时渲染和控件主题也不以逐像素复刻官方实现为目标。

| 模块 | 支持 | 边界 |
| --- | --- | --- |
| 场景与帧循环 | 节点生命周期、路径与唯一节点名（`%Name`）、延迟调用、暂停、切换／重开已打包场景、帧／固定帧信号。主线程发起的异步续体回到场景线程。 | 不解析任意 Godot 源资源，不保证后台线程直接修改场景树安全。固定步长可运行 `_PhysicsProcess`，不提供物理引擎。 |
| 时间与动画 | `Engine.TimeScale`、定时器、Tween、`AnimatedSprite2D`、常用变换和贴图／可见性动画轨。支持编辑器动画库与扁平的 `AnimationTree` 状态机。 | 不支持任意混合树、脚本动画轨和完整动画系统。 |
| 输入与窗口 | 逻辑键／物理键、鼠标、滚轮、焦点、快捷键、拖放和 GUI 事件拦截。支持项目动作、部分 `ui_*` 动作及失焦清理。 | 仅验证 Linux X11。无手柄或触屏事件分发。 |
| 2D 渲染 | 父子仿射变换、相机、独立于相机的 CanvasLayer、精灵、图集、裁切、自绘命令及部分混合模式。 | 相机支持边界、位置平滑和固定帧／普通帧更新；无拖拽边距、旋转平滑或 2D 灯光。 |
| 瓦片 | 正交方格、多个图集、横纵翻转、负格子坐标和多层。已导出图集可用 `SetCell`、`EraseCell`、`Clear` 修改；支持图集同步动画（逐帧时长与速度）；编辑或动画换帧仅重建受影响的 16×16 分块。 | 不支持运行时新建图集、随机动画起始、转置、非正交图、碰撞和导航。 |
| UI | 锚点与常用布局容器、按钮、滑条、进度条、滚动容器、列表、页签、分栏、弹窗、树形表格和同窗口模态。支持导出 Tree 节点、主题和选择设置、Ctrl／Shift 多选，以及 C# 创建的径向 `TextureProgressBar`。 | 树项由 C# 创建，支持可变行高、单元格图标和字体、列头事件、自定义绘制与行重排，暂不支持可编辑单元格；径向进度条不支持九宫格、自定义径向着色器或场景序列化。无跨窗口拖放、完整官方默认皮肤或 RTL 布局。 |
| 文字与编辑 | FreeType/HarfBuzz 字形处理；Label、字体主题与常用 LabelSettings、CJK 基础折行、描边，富文本含常用 BBCode 与行内图。LineEdit／TextEdit 支持剪贴板、字素编辑、撤销和 SDL 输入法预编辑；单行和多行输入的文字、点击和光标共用主题内容边距。 | 不提供完整 BBCode、Unicode 分行或双向文本。TextEdit 的预编辑不触发临时文本重新折行；实际桌面输入法候选窗仍需验收。 |
| 音频 | PCM8／PCM16 WAV、Ogg Vorbis、48 kHz 混音、停止／完成／循环、音量和静音。支持运行时文件、位置衰减、直连 Master 的子总线与有限多声部。 | 无立体声声像、链式总线或总线效应。MP3 默认关闭；`NETDOT2D_MP3=ON` 将 dr_mp3 编入音频桥，不依赖系统 MP3 库。 |
| 资源 | 已导出场景、命名贴图、命名着色器、命名动画库、PNG、原始像素及本地文件 I/O 子集。 | 不接受任意 Godot PCK、原生扩展或官方 GodotSharp 二进制；不支持 GDScript、3D、XR、2D 物理或影片。 |

### 本地配置与像素

`ConfigFile` 读写 Godot 文本配置，包括字符串、布尔、整数、浮点数、Vector2 和 Vector2I。支持本地路径与 `user://`，`res://` 只读。出错不会半写文件或部分更新当前配置；暂不支持加密或复杂 Variant 值。

`Image` 可读写单像素、复制和垂直翻转。普通 `ImageTexture` 和包内源贴图可用 `GetImage()` 取独立 CPU 副本；包内图按需从磁盘读，不走 GPU 回读。TextureRect 支持按原像素平铺并裁切末尾。

### 窗口

主窗口支持普通全屏与 `Window.ModeEnum.ExclusiveFullscreen`。独占模式使用 SDL 在主窗口所在显示器上选择最接近桌面分辨率与刷新率的独占模式；设备不提供模式时直接报错，不切换成无边框全屏。

场景可导出带 Control 子树的普通 `Window`，显示在主窗口内部。支持位置、大小、标题、可见性、无边框、标题栏拖动、点击置顶和 `CloseRequested`。由游戏决定收到关闭事件后是否隐藏或释放子窗口。多个嵌入窗口共用主窗口的渲染与输入；嵌入模式不提供独立系统窗口或操作系统级 resize。

嵌入窗口支持 `Theme` 和 `ThemeTypeVariation`，可回退到父级及项目主题。使用 Godot 的 `embedded_border`／`embedded_unfocused_border`、标题高度／字体／颜色／描边，以及 `close`、`close_pressed` 图标和偏移。主题和变体可在运行时修改；没有明确配置时保留简洁外观。标题字体使用文本构建。无边框时隐藏装饰，不影响客户区。

项目设置 `display/window/subwindows/embed_subwindows=false` 时，普通 `Window` 在桌面以独立 SDL 子窗打开；默认仍使用嵌入窗口。可同时打开多个 UI 子窗，也可在原生 UI 子窗下打开另一个原生 UI 子窗，每窗有独立交换链、尺寸和焦点，SDL 事件按窗口 ID 分发；所有窗口共享 Vulkan 设备和资源。客户区继续使用 `Theme`，原生边框由系统绘制。关闭子窗发出自己的 `CloseRequested`，游戏可以隐藏或释放该窗，不会退出主循环。首版仅支持 Control 子树，不支持独立地图／相机或跨窗拖放。嵌套窗口以最近的原生父窗为 SDL owner，父窗隐藏时暂时隐藏其子窗。原生子窗内嵌套 SubViewport 暂未支持。离屏截图仍只包含主窗口。

### 绘制与上屏

普通主窗口在交换链像素格式为 RGBA8／BGRA8 UNORM 且尺寸匹配时直接绘制，省掉最后一次全屏 blit。读屏着色器、BackBufferCopy、截图和子窗口继续走离屏路径；绘制时新出现读屏命令会在同一帧重走离屏。NETDOT2D_FORCE_OFFSCREEN_CANVAS=1 可关闭直绘用于诊断。

普通贴图的平铺用一个矩形和重复采样。平铺按钮的焦点图作为独立覆盖层，只拉伸绘制一次。拉伸、Tile 和 TileFit 九宫格在着色器里计算各区 UV，单次绘制，支持独立横纵模式、图集子区域和隐藏中心。旧资源包、特殊材质及可能改变最近邻取样结果的情况仍可拆块。

普通精灵完全落在视口或当前裁剪区域之外时不提交绘制，节点回调照常执行；自定义顶点着色器和视口纹理保留原路径。相邻且使用同一纹理、采样器、混合状态和裁剪区域的普通矩形合批，包括同图集精灵和矩形描边。合批不改变顺序；切换裁剪、读屏、自定义绘制管线或替换正在绘制的纹理前先提交已有批次。旧资源包没有合批着色器时仍可运行。

### 矩形裁切与圆角遮罩

`ClipContents` 始终用矩形硬件裁切。圆角 `Panel`／`PanelContainer` 的 `ClipChildren`（仅裁切、裁切并绘制）使用同一套 `StyleBoxFlat` 网格来计算遮罩 Alpha；场景和 C# 设置均可生效。先把子节点整组画到按需复用的透明 GPU 纹理，再乘一次遮罩、混回目标。Godot Vulkan 会先复制该区域已画的背景，NetDot2D 的普通组不读屏、不做 GPU 回读，也不要求主窗口退出直绘。鼠标命中仍按矩形。

适用于单个连续绘制组和普通 Alpha 混合。自定义材质、读屏、阴影遮罩、嵌套或绘制顺序与其他节点交错的组保留原有矩形裁切；暂不支持任意纹理遮罩。旧包继续使用矩形路径；重新导出即可带上圆角遮罩程序。

**验收与取舍。** Linux x64 软件 Vulkan，对照 Godot 4.8 RC2。两个遮罩模式在 1×、1.25×、2× 的[专项用例](../tests/rendering/RoundedClip/check.sh)中，各 RGB 通道最多相差 1 级；重叠子节点先合成，再统一乘遮罩 Alpha。瓦岗标题嵌入弹窗（640×460）启用遮罩后，差异由 50 降至 44 个像素（约 0.015%），最大单通道色差由 255 降至 85，残差集中在四角。该差异在此样本中接受：保留透明分组方案，不为逐像素一致引入背景复制。该对照未覆盖原生子窗或主窗口交换链直绘。

**四角残差的定位。** 用同一个瓦岗嵌入弹窗抓取 Godot 的子窗 RGBA、黑底、白底和原背景。黑白底反推的 NetDot2D 预乘 RGB 与 Godot 子窗纹理的 RGB 最多差 1 级。Godot 上屏时把子窗纹理按直通 Alpha 混到主窗口，已经乘过覆盖率的 RGB 又被乘了一次；两边最终用于压住背景的 Alpha 也不同。例如一个边缘像素，Godot 子窗存储 RGB=(50, 50, 50)、Alpha=143，贴到黑底时变成 (28, 28, 28)；NetDot2D 在该像素用预乘 RGB=(50, 50, 50)、有效 Alpha=80，混到黑底仍是 (50, 50, 50)。只在诊断中复现 Godot 的最终混合，原背景、黑底、白底各剩 8 个像素，最大色差均为 1 级。

**上游历史。** 2020 年 3 月，[嵌入子窗提交](https://github.com/godotengine/godot/commit/c7b4dcae2f3b75ad7146e36f196893731f403144)为了让不支持原生子窗的平台也能运行同样的 UI，以普通 Canvas 贴图绘制子窗视口；该提交没有为透明视口单设混合路径。2020 年 10 月，[CanvasGroup 与裁切提交](https://github.com/godotengine/godot/commit/8ab9b397070174aab7b20cdcd97506db25fb919d)复用后台缓冲做分组合成，分组着色器在回到普通混合前会反预乘。2022 年 [#67043](https://github.com/godotengine/godot/pull/67043)明确区分仅裁切和裁切并绘制；父节点 Alpha 用于软边是有意设计。曾试图去掉父 Alpha 的 [#69256](https://github.com/godotengine/godot/pull/69256)会破坏软边，未合并。这里观测到的额外乘法发生在更外层的透明子窗上屏，判断为混合约定没有对齐。NetDot2D 不复刻该行为。

### SubViewport 离屏画布

支持普通 2D 场景内的 `SubViewport`、`SubViewportContainer`、`SubViewport.GetTexture()`。离屏画布有独立像素尺寸和 Camera2D，与主视口共享 GPU 设备；渲染结果直接作为 GPU 纹理使用。容器能固定尺寸或随布局拉伸，支持 `StretchShrink`。编辑器所设的 `ViewportTexture` 可在 `Sprite2D.Texture` 或 `TextureRect.Texture` 导出；C# 可将 `GetTexture()` 返回的纹理赋给这些节点。支持透明背景和保留上一帧的 `Once`／`Disabled`，`WhenVisible` 检查实际用纹理的可见节点；通过自绘第一次请求更新时，最迟下一帧可见。

容器按自身变换和实际显示比例转发鼠标坐标（含 `StretchShrink` 和控件缩放）；按在子控件上后拖出容器，释放仍交回原子视口。点击容器后，键盘、Tab 和文本输入交给它的子视口。设置 `GuiDisableInput` 可关闭转发，`TextureRect`／`Sprite2D` 上的纯纹理副本不会转发。暂不支持跨视口拖放与焦点导航。

每个容器只挂一个离屏视口；不支持嵌套／循环采样、运行时通过 `ViewportPath` 新绑定、`size_2d_override`、ViewportTexture 作为额外着色器采样器或透明纹理自定义混合。用默认画布材质显示透明离屏结果。

### 控件主题

支持控件本地覆盖、从最近的父控件向上查找 Theme、项目主题回退和多级 ThemeTypeVariation。普通 Node／Node2D 会断开父控件的继承链。PanelContainer 在主题变更后使用当前样式和内容边距；MarginContainer、GridContainer、BoxContainer 使用当前主题边距和间距，移除覆盖后恢复默认值；ScrollContainer 支持主题滚动条间距、轨道和滑块；内置滚动条暂不绘制自定义箭头；ProgressBar 的确定进度填充使用主题样式。TabContainer 使用页签栏背景、内容边距与页签间距；悬停不会改变未选中页签的宽度。OptionButton 支持主题箭头、边距和按状态着色；弹出菜单保留自己的主题，缺少的条目从触发按钮的祖先查找。下拉选项可携带图标；弹出菜单支持主题勾选图标和无标签分隔线。滑条支持自定义滑轨、填充、滑块和刻度；复选与开关支持普通、禁用和选中图标。自定义样式和控件状态按已支持的子集渲染。

### 画布缩放与字体

Camera2D 的位置平滑只在选定的回调中推进一次，查询画布坐标或调用 `ForceUpdateScroll()` 不额外推进；瞬移可用 `ResetSmoothing()`。相机 Offset 在边界限制之后应用，可以让画面超出边界。

`disabled` 和 `canvas_items` 的 `keep`、`ignore`、`expand` 分数缩放受支持（项目 scale 为 1）。布局、相机和输入用逻辑坐标。负线宽的画布细线、折线和矩形轮廓保持一个屏幕像素宽；正线宽随画布变换缩放。鼠标保留窗口坐标，DPI 或像素尺寸变化后会按新比例重新计算命中与悬停。文字按实际输出密度重新栅格化，换行仍按逻辑字号计算。可通过 `OversamplingWithScale` 控制是否随节点变换缩放。不提供 viewport stretch 或整数缩放策略。

独立导出保留项目的 `rendering/environment/defaults/default_clear_color`，作为主画布的清屏色；未指定时沿用运行时默认黑色。默认滚动条使用半透明轨道和滑块，随画布背景混色。ScrollContainer、Tree、ItemList、RichTextLabel 和滚动菜单都使用滚动条主题；圆角 StyleBoxFlat 使用可缓存的网格和透明羽化，直角保留矩形快路径。大量同样式、像素对齐的圆角重复绘制会缓存网格的栅格结果，通过普通矩形合批重用。支持样式的圆角细分与抗锯齿配置；启用阴影、自定义材质或旧包缺少圆角着色器时沿用原路径。

打包字体可以是项目 TTF／OTF、仅包装基础字体的 FontVariation，或配套 OFL 的固定版本 Godot 默认字体。示例字体只含示例字形，游戏应带自己的字体。Linux 可通过 Fontconfig 选择 TTF、OTF 或字体集合并指定字重，支持关闭字体内嵌位图。SystemFont 可在字形之间保留半像素或四分之一像素的水平推进；起笔坐标仍由画布定位。FontVariation 的合成加粗会同步调整字形前进距离。缺字时可按区段退回包内字体，可用 `--bundled-font-only` 关闭系统字体查找。

桌面文件对话框使用 SDL 原生打开／保存对话框，保存可建议文件名。根目录限制校验返回路径，不作为安全沙箱。独立 SDL GPU 子窗口不支持桌面逐像素透明。

### 外置着色器与素材

现阶段桌面渲染只推荐 Vulkan，已验证目标为 Linux x64／X11。Metal 和 D3D12 暂不接入，后续按平台需求再评估。

外置 `canvas_item` 着色器由 .NET CLI 转成 GLSL，再调用 shaderc 离线编译为 Vulkan SPIR-V。运行时加载已编译的着色器、创建管线并绑定参数；默认发布包不携带编译工具。支持顶点变换、片元、UV／COLOR／TIME、向量与标量 uniform、额外片元采样器，以及同一帧中共享的第一次屏幕拷贝。支持节点上序列化的外置 ShaderMaterial 和 C# 中参数更新。着色器语言仍为子集，不支持灯光或顶点纹理采样。

离线编译优先使用 shaderc 的性能优化，并保留描述符绑定。工具会与未优化版本核对两个阶段的采样器、uniform 布局和跨阶段接口；接口不一致或优化失败时整组回退。旧版 shaderc 若无法保留绑定，也沿用未优化版本。

Godot 4.8 RC2 的 Vulkan 路径在运行时把 GLSL 交给 glslang（构建时不开内嵌 SPIRV-Tools 优化），缓存还可以用 SMOL-V 编码。Godot 的模板、变体和缓存格式与本引擎不同，不能直接拿双方文件体积比较。历史瓦岗样本的 5 组 Vulkan shader 由 32.41 KiB 降到 20.68 KiB（−36.2%），标题和首战截图一致。这是当时样本的裸 SPIR-V 体积，不计缓存或资源包压缩。维持离线优化；暂不增加跨程序去重或运行时编译器。

同一视口内，默认所有读屏效果共享首个 `hint_screen_texture` 的快照。`BackBufferCopy` 可在节点绘制顺序中刷新整幅画面或指定矩形，后续效果读取更新后的画面。矩形按画布变换后的像素外接矩形裁到视口；读取复制范围外的像素不保证结果。读屏 sampler 支持 `filter_nearest_mipmap`、`filter_linear_mipmap` 和片元阶段的 `textureLod`；GPU 在需要时才生成屏幕 mip 链，每次显式刷新后重新生成。模糊使用 SDL GPU 标准降采样，不复刻 Godot 的模糊权重；普通素材贴图仍不生成 mipmap。

暂不支持运行时从源码编译着色器，包括动态加载原始 `.gdshader` 或在 C# 中设置内联 `Shader.Code`。如果后续需要，可评估随可选组件分发精简版 glslang 做 GLSL → SPIR-V；`.gdshader` 仍需先由 NetDot2D 转成 GLSL。Metal／D3D12 若纳入支持，再按目标后端选择转换工具。

工具体积参考：Linux x64 的 glslang 15.1.0 用 `-O2` 构建并去符号，关闭 HLSL 前端与内嵌 SPIRV-Tools 优化后，标准命令行为 2.53 MiB；实验性最小入口加 LTO 与链接裁剪为 2.06 MiB。关闭着色器优化时，12 个样本阶段生成的 SPIR-V 逐字节一致。这是独立工具实测，未替换现有 shaderc 导出流程。

导出时加入 `--texture res://assets/icon.svg`、`--shader res://shaders/effect.gdshader` 或 `--animation-library res://assets/animations.tres`，即可在运行时用 `GD.Load<T>()` 按原路径读取。SVG 按官方导入结果保存基础层 RGBA，不分发源 SVG 或 mipmap。资源清单与运行时代码配套发布，不把 Godot 的编辑器导入缓存当作运行时资源。

NetDot2D 将场景记录写入 `scene.ndb`，将着色器的绑定和参数描述写入 `programs/*.ndb`；GPU 程序本身仍是独立的 SPIR-V。运行器直接读取带版本的二进制字段，资源包加载不再走 JSON。它不是 Godot 的 PCK/.scn 格式。已有旧包需要重新导出；排查时可用 `netdot2d pack inspect INPUT OUTPUT` 将元数据读成 JSON。

`ProjectSettings.LoadResourcePack` 可挂载已烘焙的 v8 目录。若传入现有 `base.pck`，运行器读取旁边的 `base.pck.netdot2d/`；它识别该目录里的命名贴图和动画库，不解析 PCK 本身，也不运行目录中的脚本或场景。调用方可选择是否覆盖同名资源，损坏文件必须整包拒绝。

### 原生 I/O

PNG 读写统一走编入原生桥的 libpng。发布默认把 zlib 静态编入同一桥；本地系统依赖模式复用系统 zlib。x86-64 显式启用 SSE2 行过滤，ARM64 构建预设启用 NEON（尚未验证）。解码可处理调色板、透明色、灰度、16 位和 Adam7，输出 8 位通道，不做 ICC 或伽马转换，单边最多 4096 像素。

`Image.SavePng(path)` 和 `SavePngToBuffer()` 编码时保留 L8、LA8、RGB8 或 RGBA8；文件保存沿用本地路径与 `user://` 写入规则。

#### PNG 选型依据

Linux x64 单核，三组 1024×1024 RGBA8 输入，预热后交错测 7 组取中位数。不计磁盘、GPU 回读或启动。下表单位为毫秒／张，手写原型用 .NET 10 Release JIT（关闭分层编译），压缩和解压复用 `ZLibStream`。所有读写都做逐像素校验，手写标量与 SSE2 的写出字节一致。

| 场景 | libpng SSE2 | libpng 关 SSE2 | SDL 3.4.16 | 手写 C# 标量 | 手写 C# SSE2 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 解码：地图块，Paeth | 10.62 | 13.14 | 11.50 | 25.90 | 13.24 |
| 解码：同一图，None | 30.05 | 30.12 | 33.51 | 32.38 | 32.34 |
| 解码：细节纹理，混合过滤 | 32.91 | 34.79 | 32.24 | 50.88 | 35.09 |
| 编码：地图块 | 58.22 | 54.54 | 220.94 | 80.22 | 24.36 |
| 编码：细节纹理 | 324.94 | 324.55 | 280.51 | 306.64 | 130.07 |

libpng 的 SSE2 只改读侧的行过滤，Paeth 输入可受益，None 不触发行还原；跨行比较还受输入压缩体积影响。SDL 这版编码写全 None，地图块输出 3.15 MiB，libpng 约 76 KiB，手写版约 72 KiB。跨库的编码差别也包含压缩后端和滤波选择，不能全归给 SIMD。

同源重测 Native AOT（Speed）：手写 SSE2 的 Paeth 解码 **12.68 → 11.80 ms**，地图块编码 **21.95 → 21.68 ms**，细节纹理编码 **131.28 → 139.37 ms**（预热 JIT → AOT）。编码字节一致，未见 AOT 带来稳定编码优势。

**决策**：保留 libpng 统一读写。手写 C# 版只验证了 Linux x64 RGBA8，编码快约 2.4–2.5 倍，解码接近但未稳定领先。当前静态集成使剥离符号后的原生桥从 39,752 B 增至 166,960 B（约 +124 KiB），不另分发 libpng，Linux 复用系统 zlib；这是原生桥增量，未测换回 C# 的整包净差。只有实测批量 PNG 写入成为瓶颈时，再考虑仅为 RGBA8 编码增加快路径，解码仍保留 libpng。

#### 其他图片和平台 I/O

JPEG 和静态 WebP 是同一原生桥里的独立功能，分别用 `NETDOT2D_JPEG=ON` 和 `NETDOT2D_WEBP=ON` 打开。支持 8 位灰度／RGB JPEG 和带透明度的 WebP；不支持 CMYK、动图或单边超过 4096 像素的图片。关闭某个编解码器时，其运行时 API 返回不可用；已导入成像素的贴图不受影响。

`NETDOT2D_SVG=ON` 将锁定上游版本的 ThorVG CPU 光栅化器编入同一个原生桥，不单发动态库。运行时支持 `Image.Load("path.svg")`、`LoadSvgFromBuffer` 和 `LoadSvgFromString`，输出直通 alpha 的 RGBA8。支持基本路径、描边、渐变和裁切；不加载外链或内嵌位图，不支持 SVG 文本、动画或滤镜；缩放后单边上限 4096 像素。关闭时返回 `Error.Unavailable`，不影响编辑器预烘焙的 SVG 贴图。

根窗口和文件选择器由 SDL 提供。使用文件选择器需在 SDL 构建中保持 `NETDOT2D_DIALOG=ON`（默认），并有宿主系统的对话框后端。运行器的 `PACK_DIR -- GAME_ARGS` 把参数传给游戏；`res://` 映射到包目录，`user://` 按导出的项目用户目录设置定位，不解包或还原源资源。

### WAV 读取

外部 WAV 支持单声道和双声道的 8 位、16 位整数 PCM。8 位源在加载时无损转成有符号 PCM16，长度和循环点仍按样本帧计算，混音和重采样继续使用原来的 PCM16 路径。Godot 可以保留 PCM8；本引擎统一缓存 PCM16，因此 8 位源解码后每样本占 2 字节。暂不支持其他位深、浮点或压缩 WAV。

### MP3 构建选项

MP3 开启时使用 Godot 4.8 RC2 随附的 dr_mp3 0.7.4，保留其许可证；解码器只编入支持 MP3 的音频桥，不要求另装库。压缩数据留在内存中，PCM 按块送入已有混音器，长音轨在播放前建立跳转索引。目前仅验证 Linux x64，尚未验证其他平台或从磁盘分块读取压缩 MP3。

### 正式跨平台发布前：原生依赖改造

图形、文字、音频和图片使用一个 `libnetdot2d.so`。SDL3 维持独立的 `libSDL3.so.0`。Linux 发布默认使用 `NETDOT2D_NATIVE_DEPS=static`，把选用的 FreeType、HarfBuzz、Brotli、libpng、zlib 及可选 JPEG、WebP、ThorVG 编到桥里；音频编解码器也随功能编入。CMake 编译固定上游提交的依赖，不需要 Godot 源码树或 Python。上述源文件均启用 full LTO，在单次 native 链接中优化，不跨 SDL 或托管边界。保留 `NETDOT2D_NATIVE_DEPS=system` 是为了本地构建和定向对照；仅改 C# 时复用已编译的桥。SDL、系统 C 运行库和 Vulkan 驱动的部署条件不变。

SDL3、JPEG／WebP、可选 dr_mp3 等其他原生依赖也按目标系统和 CPU 架构逐项核对：只依赖系统公开、稳定的接口；其余明确由包管理器安装、随包提供或静态纳入桥接层。锁定依赖版本和构建选项，保留分发所需的许可文件。发布前在未安装开发工具和第三方库的目标系统上检查实际动态依赖，运行对应功能的用例（文字至少覆盖 CJK、字体回退和测量），并实测发布体积，不把静态链接预设为一定更小。

### Web 可行性实验（2026-12-08，暂缓正式支持）

以 NetDot2D `2f8aa9e` 的 `Mainline.tscn` 样例做过一次独立实验。使用 .NET 11 Mono、Emscripten 6.0.2、SDL 主线 `f1a49093229dc7246ca1417d7307e49bf6c80306` 的实验性 WebGPU 后端。单线程、裁剪托管程序集、不启用托管 AOT。主 WASM 静态链接 SDL、FreeType、HarfBuzz 和音频桥（含 Vorbis 解码），C# 仍以裁剪后的程序集分发。着色器在导出侧试转 WGSL，浏览器不运行转换器。

在 Chromium 的中文环境中测了冷加载响应体（Brotli quality 9，不计 HTTP 头）。主 WASM 原始 **4,891,603 B（4.67 MiB）**，压缩后 **1,642,240 B（1.57 MiB）**。所有加载文件共 **3,011,073 B（2.87 MiB）**，其中样例字体 **8,200 B**，其他场景资源 **12,403 B**。这是启动探针的下载量；样例字体只含少量字形，不能代表游戏包。

已验证浏览器加载资源包、初始化 SDL WebGPU 并进入 C# 场景构造，尚未画出首帧。首个已确认的失败是实验版读取 WGSL 后仍走桌面的 SPIR-V 文件头检查。异常清理又同步调用 `SDL_WaitForGPUIdle()`；该调用尝试挂起，盖住了原始报错。后续恢复实验时，先按后端选择着色器校验，明确 Web GPU 清理边界，再验收真实首帧、输入、音频和存档。当前主线仍只支持桌面构建，未合入 Web 后端。
