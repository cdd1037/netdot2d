# 运行时与资源契约

NetDot2D 运行自己导出的资源包，以及重新编译后使用 NetDot2D 兼容层的游戏 C# 代码。下面区分**运行时能做什么**与**独立导出器能读取什么**；支持 C# 创建某个节点，不代表能把该节点直接序列化进场景。

## Godot 4.8 基线

以 Godot **4.8 正式版 .NET** 作为编辑器和行为对照，仍使用 .NET 10 与当前预编译原生桥。场景包已升级到 v10，升级运行器后重新导出资源包。

- 主窗口默认使用 `ui_toggle_fullscreen`（Alt+Enter，macOS 另支持 Ctrl+Cmd+F）；再次触发恢复先前的窗口模式。可在项目设置中停用，或在 Input Map 改键。
- 方向键采用 4.8 新项目的 Balloon 焦点选择；支持节点显式方向邻居。复杂滚动区域的焦点边界尚未完整对齐。
- HBox/VBox 支持 `ReverseSort`，不改变场景子节点顺序。SpinBox 支持 `Format` 与常见数字占位符：编辑时显示数值，结束编辑后恢复带格式的显示。支持保存 `PluralFormat`，运行器仍不加载 Godot 翻译目录。
- `Label` 和 `RichTextLabel` 可用 `ResizeFontToFit` 在 `MinimumFontSize` 和 `MaximumFontSize` 之间自动选字号，默认 10–60，`GetRenderedFontSize()` 返回排版用的字号。支持编辑器属性和 C# 修改，文字、主题和可用尺寸变化时重新排版；富文本的 `[font_size]` 随基础字号等比例缩放。字号仍受当前 6–128 像素文字管线限制，分行以现有文字支持范围为准。

## 兼容范围

| 模块 | 支持 | 主要边界 |
| --- | --- | --- |
| 场景与更新 | 生命周期、相对路径和 `%Name`、延迟调用、暂停、场景切换、信号、计时器和 Tween。支持 `_PhysicsProcess` 固定步长。 | 不提供物理引擎；后台线程不可直接修改场景树。 |
| 动画与瓦片 | 可播放包内动画，含精灵动画、常用属性轨和扁平 AnimationTree 状态机；正交图集、翻转、负坐标、逐帧动画和改格。 | 不支持任意混合树、非正交图集、碰撞或导航，不支持旧版 TileMap 或 TileMapLayer 逐格 Y 排序。 |
| 渲染 | Vulkan 2D、可选的 Windows D3D12 与 macOS Metal 发布、仿射变换、相机、CanvasLayer、贴图、图集、自绘、裁切和部分混合模式。 | 无 2D 灯光；不支持完整的低分辨率 viewport 拉伸。Web 暂不支持。 |
| UI | 常用布局容器、按钮、滚动、列表、页签、分栏、弹窗与树形表格，可由 C# 创建径向进度条。 | Tree 单元格不可编辑，径向进度条不支持序列化、九宫格及自定义径向着色器；无完整默认皮肤或 RTL 布局。 |
| 输入与文字 | 键盘、鼠标、焦点、GUI 输入处理、部分 `ui_*` 动作；CJK 基础折行、常用 BBCode、行内图、剪贴板、字素编辑和输入法预编辑。 | 不支持手柄、触屏、完整 Unicode 分行和双向文本。TextEdit 的预编辑不临时折行，实体桌面输入法仍需验收。 |
| 音频 | WAV、Ogg Vorbis、可选 MP3；48 kHz 混音、完成／停止／循环、音量、静音、位置衰减、有限多声部和直连 Master 的子总线；可选 OGV 视频播放。 | 无立体声声像、链式总线或总线效果；OGV 不支持拖动跳转；变速会改变音高。 |
| 资源 | 带版本的 NetDot2D 包、命名素材和部分本地文件 API。 | 不加载官方 GodotSharp 二进制、任意 Godot PCK 或 GDExtension；不支持 GDScript、3D 或 XR。 |

日常图形和交互对照以 Linux x64／X11 为主。Windows MSVC 已实测全功能原生桥构建和 SVG 解码；这不等于每种 Windows DPI、设备或游戏组合已验收。桌面部署条件见[原生构建](native.md#运行与部署)。

## 独立导出的范围

- 读取 Godot 4 文本场景的继承、实例和属性覆盖。支持 Node、Node2D、Sprite2D、Camera2D、Timer、AudioStreamPlayer、VideoStreamPlayer（OGV）和 FileDialog 等。导出器识别同名 C# 类和受支持的公开 `[Export]` 成员，不执行脚本来获取默认值。
- 支持 Control、常用布局容器、HBox/VBox 反向排列、HFlowContainer、HSeparator 和 TabContainer。文本和交互控件包括 Label、RichTextLabel、LineEdit、SpinBox、Tree、OptionButton、Button、CheckBox、CheckButton、TextureButton、HSlider、VSlider 和 ProgressBar。Tree 可导出列数、表头可见性、隐藏根和选择模式，具体行由脚本创建。滑块刻度数使用 Godot 4.8 的 `tick_count`，滑块的点击、拖动和绘制按同一组主题尺寸计算。
- 读取普通源贴图、显式 TTF／OTF、PCM8／PCM16 WAV、Ogg Vorbis、MP3、外置 `.gdshader` 的 ShaderMaterial。保留普通纹理的 SVG 缩放与透明边修正；不支持特殊压缩、通道转换、DPITexture 或把 AtlasTexture 子资源直接作为场景贴图。
- 项目和控件 Theme 可导出颜色、常量、字体、字号、源图标与本地覆盖；支持 StyleBoxFlat（含圆角细分、抗锯齿）、StyleBoxTexture、StyleBoxEmpty，以及只包装基础字体的 FontVariation。无字体设置时可带固定版 Godot 默认 Open Sans（附 OFL）；项目和控件字体优先。
- 不读二进制场景／资源，不运行编辑器导入插件；不支持任意 C# 导出类型、自定义样式、StyleBoxLine、样式盒斜切和边框混色。AnimationTree 和 Window 仍不支持独立文本导出。超出范围时报告文件和节点位置。
- 常用场景信号支持静态绑定到 C# 方法：Button、CheckBox、CheckButton、TextureButton 和 OptionButton 的 pressed／toggled（toggled 需切换按钮），SpinBox、HSlider、VSlider 和 ProgressBar 的 value_changed，以及 Timer 的 timeout。任意信号、连接 flags、附带参数及运行时字符串方法调用不在范围内。

[导出与打包命令](development.md#独立文本导出)。

## 场景、窗口与界面

### 帧更新调度

普通帧与固定步各维护活跃节点名单。普通更新按优先级、再按树顺序；固定步按树顺序。先发帧信号，再更新名单。回调中启用的同类回调下一轮生效，中途停用或移除则跳过；内置相机、计时器和动画可独立更新。主线程发起的异步续体回场景线程。不提供更新分组或固定步优先级。[调度测量](design-notes.md#帧回调调度)

输入按已覆写或显式启用的回调订阅分发，不扫描无回调节点；同阶段保持逆树序和原有的暂停、视口及模态约束。加入新控件时仍可在 `_Ready()` 立即获取焦点；渲染顺序、命中和导航索引则在下一次需要时刷新，不对每次 `AddChild()` 单独重建整棵树。同级节点较多时维护名称索引，小分支继续使用顺序列表。

`ChangeSceneToFile()` 和普通资源加载共用场景树的资源缓存；持有的 `TakeOverPath()` 替换或别名可用于切换。找不到场景或类型不符时，不卸载当前场景。成功切换仍延迟挂载新场景。

### 窗口

- 主窗口支持普通全屏和 SDL 独占全屏。无可用独占模式时明确报错，不静默切换成无边框。
- 点击未激活窗口的内容时，同一次点击既激活窗口，也传给界面。窗口焦点通知只发给该窗内的节点；在本应用的原生窗口之间切换，不算应用失焦。切换到其他应用时，菜单和 PopupPanel 会关闭。 内嵌菜单打开和收起时，所属窗口会先收到焦点移出和移入通知，再发菜单的可见性信号；不触发应用失焦。
- 有焦点的原生 transient 子窗隐藏或销毁时，焦点归还给仍可交互的所属窗。已切到其他应用时不会因此抢回焦点；归还不移动鼠标、不合成点击。
- 默认嵌入普通子窗：标题、边框、焦点、拖动、置顶和关闭按钮可用；标题栏可用嵌入窗口 Theme。收到 `CloseRequested` 后由游戏决定隐藏或释放。
- `display/window/subwindows/embed_subwindows=false` 可用独立原生子窗。支持嵌套的 UI 子窗，SDL 边框由系统绘制，客户区使用主题；多窗口共享 GPU 设备和资源，各有交换链、尺寸和焦点。启用 CanvasItems 时，客户区布局、弹窗边界和命中按逻辑尺寸，而 `Window.Size` 仍为系统窗口单位。原生主窗和子窗的尺寸受操作系统和 GPU 约束，不沿用离屏截图的 4096 上限。普通可见窗口的改尺寸请求不阻塞等待窗口管理器，同一帧的窗口尺寸查询可用于紧接着居中；画布以系统确认的客户区为准。启动和窗口模式切换仍同步。
- 原生子窗只有在 `Transient = true` 时才绑定系统所属窗；这与 GPU 共享无关。可在窗口可见时切换 `Transient` 和 `Exclusive`，引擎同步所属窗的输入限制；系统不支持原生模态时仍保留引擎限制。
- 原生子窗不支持独立地图／相机、内嵌 SubViewport 或跨窗拖放。离屏截图只包含主窗口。
- 原生子窗设置 `Transparent = true` 会尝试逐像素合成，`TransparentBg = true` 让画布背景透明。需要内嵌 SDL 的原生桥：Windows Vulkan 依赖 DWM 与驱动，Linux/X11 Vulkan 需要支持 ARGB 的桌面合成器，Windows D3D12 使用 DirectComposition（透明子窗走 SDR、VSync），macOS Metal 使用 Cocoa 的非不透明窗口和图层。普通窗口不走这些透明路径；初始化不成功时回退到不透明原生子窗。可以设 `NETDOT2D_NATIVE_WINDOW_ALPHA=0` 强制不透明。这不等于鼠标穿透。

常规构建仍用 Vulkan；可单独发布 Windows D3D12 或 macOS Metal。Wayland 桌面可经 XWayland 走 X11 路径，原生 Wayland 暂不启用。继续跟踪 [SDL_GPU 上游透明窗支持](https://github.com/libsdl-org/SDL/issues/15181)，上游覆盖对应后端后再移除本地补丁。

桌面 FileDialog 使用 SDL 原生后端（`NETDOT2D_DIALOG=ON` 默认）。文件系统模式返回本地绝对路径；用户目录模式将结果映射回 `user://` 并检查路径是否在根目录内。此限制不是安全沙箱。

### 控件主题与缩放

节点可用绝对路径和相对路径查询，也可以按名称通配符及类型查找子节点。支持 `.tscn` 声明的节点分组，以及运行时添加、移除、按树顺序查询、广播通知；不做字符串方法名的反射调用（`CallGroup` 不在此范围）。下拉框可查询可选项与选中项元数据，列表可按项设置或关闭提示。控件悬停提示绘制在鼠标所在的主窗或原生子窗；SubViewport 中的提示用该视口的局部坐标查询。

主题按本地覆盖、最近父级、项目和内置回退查找，支持多级 ThemeTypeVariation。普通 Node／Node2D 会断开继承链；弹出菜单保留自己的主题，并回退到触发者。滚动轨道和滑块共用主题，暂不绘制自定义箭头。无标签菜单分隔线按样式高度和间距占位，而不是普通文字行高。

设置 `Control.Size` 时，引擎保存请求尺寸，布局再按当前最小尺寸计算；Godot 会立即按当时的最小尺寸限制。两边共用的手工布局应先让最终主题生效，再设尺寸。

支持 `disabled` 与 `canvas_items` 的 `keep`／`ignore`／`expand` 分数缩放（项目 scale 为 1），不支持 viewport stretch 或整数缩放。布局、相机和输入使用逻辑坐标；DPI 变化后重新计算鼠标命中。字体按输出像素密度栅格化，换行仍按逻辑字号；可用 `OversamplingWithScale` 控制是否随节点变换缩放。

游戏应分发自己的字体。Linux 可通过 Fontconfig 查找系统字体和字重；缺字可按区段回退到包内字体，`--bundled-font-only` 可关闭系统字体查找。支持合成加粗与子像素字形推进。

## 2D 绘制

### 绘制与上屏

兼容的主窗口交换链可直接绘制，省去最终全屏复制；读屏、截图和原生子窗走离屏路径。画布按视口维护绘制顺序；更换离屏渲染目标时由 SDL 延迟回收仍在使用的纹理，桥不额外等待整个 GPU 设备。可用 `NETDOT2D_FORCE_OFFSCREEN_CANVAS=1` 诊断。相邻且混合、采样和裁切状态一致的矩形合批，不改变绘制顺序；完全在裁剪区域外的普通精灵不提交。普通重复贴图和九宫格可用一次绘制，特殊材质或兼容采样边界时保留原路径。

**已知限制：原生子窗的交换链等待。** 主窗和各原生子窗在同一主线程依次上屏。即使尺寸不变，子窗也会用阻塞方式取得交换链图像；图像未就绪时，整个主循环（包括下一帧输入和动画）会一起等。这条路径已从源码确认，尚未量化游戏真机影响。另一个等待点是 SDL/Vulkan 重建或释放原生交换链时会调用 `vkDeviceWaitIdle`，等待整个共享设备，范围不只这个窗口。Linux/X11 软件 Vulkan 上，288 次子窗尺寸更改均触发等待，设备等待中位数约 0.5 ms、最高 4.6 ms；隐藏子窗和调整离屏目标未触发该等待。这不是瓦岗实机帧时间。

暂不改变上屏策略。后续可在 Windows、Linux/X11 真机分别测量常态取图和缩放／销毁两类等待。子窗忙时跳过本次上屏只针对前者；重建／销毁仍需跟踪 SDL 的交换链生命周期。

支持相机边界、位置和最短角度旋转平滑、拖拽边距以及非等比缩放。查询坐标／`ForceUpdateScroll()` 不推进平滑，瞬移用 `ResetSmoothing()`。负线宽保持一个输出像素。

### 矩形裁切与圆角遮罩

`ClipContents` 总是矩形；圆角 Panel／PanelContainer 的 `ClipChildren` 在连续普通混合组中先合成子节点，再乘一次遮罩 Alpha。复杂材质、读屏、阴影、嵌套或交错组回退到矩形；命中仍为矩形。重新导出旧包可带上圆角程序。[对照与取舍](design-notes.md#圆角遮罩与透明子窗)

### 地图、排序和绘制节点

独立导出支持正交 TileMapLayer 的图集、外部 TileSet、边距、间距、负格坐标、动画及翻转。方形图集格支持转置；不支持地形连接、逐格排序、物理和导航。本地改格复用 16×16 分块，格子查询立即生效；不可见分块的 GPU 更新延后，进入画面时直接用当前格子和动画帧。绘制、改格和动画共用可见分块范围：近景按坐标查找，视野很大时只遍历实际存在的分块。同一张地图的渲染实例共享基础 GPU 缓冲，基础格子进入画面后才会分配；完全恢复的静态分块释放私有缓冲并重新共享。最后一个使用它的图层离树时释放，再次绘制时按需创建。稳定相对顺序的 Y 排序范围不会因普通绘制而重新排序。

Line2D 支持实色线、闭合及抗锯齿，Polygon2D 支持单个简单实色轮廓（可凹）；绘制命令复用已有几何缓存。暂不提供纹理、多轮廓和 Line2D 渐变／宽度曲线。

支持 SpriteFrames 图集帧、AnimatedSprite2D 和常用 AnimationPlayer 值轨；不支持任意方法、音频或曲线动画轨。Curve2D、Path2D 和 PathFollow2D 支持常用脚本及场景用法，曲线修改后才重烘焙，采样按距离二分查找。

### SubViewport 离屏画布

对兼容 2D 节点，运行时支持独立相机、透明离屏纹理、固定尺寸或随容器拉伸（含 StretchShrink），以及帧保留。暂停更新时保留同尺寸的末帧；改变尺寸后旧帧不再供纹理显示或回读，等下一次渲染再提供新图像。`WhenParentVisible` 看的是上一级渲染视口，不是场景树里直接父控件的可见性。容器进入场景或显隐切换时，可见则启用持续更新，隐藏则停更并保留末帧；脚本可在切换之间覆盖更新模式。容器按显示尺寸转发点位、拖动和键盘焦点；隐藏时取消已经转发的鼠标按压，重新显示不会触发旧点击；纯纹理副本不转发。独立导出器可读 SubViewport、SubViewportContainer，以及供 Sprite2D／TextureRect 使用的场景本地 ViewportTexture；脚本也可以把它作为 AnimatedSprite2D 的帧纹理。无嵌套／循环采样、跨视口拖放、临时通过 ViewportPath 绑定或额外着色器 sampler 支持。

## 资源与本地 I/O

### 外置着色器与素材

外置 `canvas_item` 由 CLI 转成 GLSL，再用 shaderc 离线编译为 Vulkan SPIR-V；只有自定义源码需要编译器，发布包不带它。同内容的不同源路径共享编译结果，保留各自的资源身份。离线优化保留描述符绑定；优化失败或改变接口时用原版本。

支持顶点／片元、UV／COLOR／TIME、标量和向量 uniform、额外片元采样器。视口内的读屏材质默认共享首个快照；BackBufferCopy 按绘制顺序刷新整幅或矩形，后续材质读取新的内容。可按需生成读屏 mip，但模糊不复刻 Godot 权重。暂不支持运行时编译原始 `.gdshader`、C# 内联 `Shader.Code` 或灯光。[选型与历史测量](design-notes.md#着色器选型)

v10 包将场景和着色器参数写入 `scene.ndb` 和 `programs/*.ndb`，SPIR-V 独立保存。旧版本须重新导出；`dev pack inspect INPUT OUTPUT` 可把元数据读成 JSON。命名贴图保存烘焙像素，不需要运行时再解码，也不携带 Godot 导入缓存。

打包贴图按内容键共享一次 GPU 上传。节点、主题、动画或脚本持有资源时会保留纹理；不再有引用且 .NET GC 确认后，运行器在提交完一帧时释放它。切换场景不主动清空缓存，也不强制 GC。随后重新加载可能再次读包并上传。不同命名路径可以共享同一份 GPU 纹理；动态 `ImageTexture` 不走此缓存。

`ProjectSettings.LoadResourcePack` 可挂载已烘焙的 v10 目录；传入现有 `base.pck` 时读取旁边的 `base.pck.netdot2d/`，不解析官方 PCK。支持命名贴图和动画库覆盖，不执行包中脚本或场景；损坏的包整包拒绝。

主窗口创建时读取 `project.godot` 的 `application/config/name`（不使用存档目录名或可执行文件名）。`ProjectSettings.GetSetting` 可查询该名称和版本；脚本仍可用 `Window.Title` 改显示标题。初始窗口尺寸由正值的 `window_width_override` / `window_height_override` 分别覆盖，用于拉伸的基准画布仍用 `viewport_width` / `viewport_height`；`window/size/resizable` 控制是否允许用户拖动调整大小。上述启动配置需要 ABI 2 的原生桥（源码开发可用 `NetDot2DNativeDir` 指向本地构建的完整桥）。项目图标、启动图片及初始无边框或全屏模式尚未从这些 Godot 配置导入。

### 原生 I/O

| 格式 | 运行时行为 |
| --- | --- |
| PNG | 桥内 libpng，支持灰度、调色板、透明色、16 位输入与 Adam7；输出 8 位，不做 ICC／伽马转换。SavePng 和 SavePngToBuffer 保留 8 位原通道布局。 |
| JPEG／WebP | 可选 8 位灰度或 RGB JPEG、静态 WebP（可含透明度）；不支持 CMYK 或动图。 |
| SVG | 可选 ThorVG CPU 栅格化，输出直通 Alpha 的 RGBA8；支持路径、描边、渐变、裁切，无外链、内嵌位图、文本、滤镜或动画。 |

图片单边上限 4096；关闭可选解码器时运行时返回 `Error.Unavailable`，不影响已烘焙贴图。构建开关见[原生构建](native.md#原生桥与构建配置)。PNG 实测见[方案记录](design-notes.md#png-选型)。

`Image` 支持编辑像素、裁剪、翻转；`GetImage()` 返回独立 CPU 副本，图集只裁取区域、不包含绘制边距。需要 GPU 回读时会等待复制，不适合每帧调用。动态 `ImageTexture.Update()` 要求尺寸和像素格式与原图一致；可复用纹理句柄，但仍上传像素。`SetImage()` 保留资源对象、替换 GPU 分配，允许改变尺寸或格式。当前不支持 mipmap。普通动态图上传成功后释放 CPU 像素副本：有待上传的更新时 `GetImage()` 复制最新的待上传像素，否则在渲染线程从 GPU 回读。需频繁在 CPU 使用像素的调用方可自行保留原 `Image`。视频仍保留一块可写的 RGBA 缓冲，避免每帧重新分配和复制。动态纹理也不由渲染器强引用：显式 `Dispose()` 或 GC 确认无人引用后，GPU 句柄会在一帧提交后释放。

`res://` 只读，`user://` 根据项目的用户目录配置定位。ConfigFile 支持 Godot 文本格式的标量、Vector2／Vector2I，无加密或复杂 Variant；读取或写入出错不会只更新一部分。

### 音频

WAV 支持单／双声道 PCM8 和 PCM16。PCM8 在加载时无损转成 PCM16，混音与循环点按样本帧，缓存每样本占 2 字节。MP3 可选，使用 dr_mp3；在播声部从内存按块解码，不从磁盘流式解码。

普通音频播放器移出树时暂停并保留播放位置，重新入树时恢复；显式暂停不会因此清除。场景暂停和节点（含继承）的处理模式同样约束普通、2D 和生成音频；可用 `Always` 播放不受场景暂停影响的声音。调用 `Stop()` 或销毁节点则停止并释放声部。OGV 仍在播放器退场时关闭流和解码器。

打包的 WAV、Ogg 和 MP3 数据按内容键共享，缓存不长期持有素材字节。音频资源或在播声部仍持有素材时不会重复读取；两者都不再持有后，由 .NET GC 回收。下次使用可能重新读包。

音视频同步可在启动时读一次 `AudioServer.GetOutputLatency()`，随后用混音位置加 `GetTimeSinceLastMix()`，再扣掉缓存延迟。引擎以 SDL 队列深度校正混音时钟，两项查询不会启动音频设备；驱动延迟是估计值。

## 代码分层

[CLI 导出器](../tools/NetDot2D.Cli/Authoring) 和[运行器](../src/Runtime) 共享[包契约](../src/Contract)。[兼容 API](../src/Compatibility) 不依赖 SDL，实际设备由运行器与[原生桥](../src/native)管理；[源生成器](../src/SourceGenerators) 提供静态 C# 绑定。

### 2D 整数画布缩放

`canvas_items` supports Godot's `window/stretch/scale_mode="integer"` and
`window/stretch/scale`. Integer mode rounds down to whole multiples after
applying the requested aspect rule. When the client is smaller than the base
canvas, it crops at 1× from the top-left, matching Godot's Vulkan renderer.
Pointer coordinates follow the same canvas placement as drawing.
This is not low-resolution `viewport` stretch, which is not yet supported.


### 游戏客户端调试和媒体

普通 `dotnet run` 构建产物可用 `ProjectSettings.GlobalizePath("res://")` 找到 Godot 源项目目录。引擎资产仍加载构建生成的包，不在运行时读取源项目；发布目录不复制开发路径，既不冒充 Godot 编辑器，也不替游戏决定存档位置。

`Viewport.PushInput` 支持窗口与独立视口的鼠标、键盘输入，不更新全局状态，也不会结束其他 SubViewport 的点击或按键手势。设置 `GuiDisableInput` 会丢弃已有手势，屏蔽该视口的后续输入，包括代码注入的事件。`Input.ParseInputEvent` 则向主窗路径投递并更新全局键鼠状态，不发送系统级事件。ViewportTexture 的 `GetImage()` 可读主窗和 SubViewport，等待显式 GPU 拷贝；不支持原生子窗回读。主窗没有已保留图像时，第一次读取返回空并请求保留下一帧；等待或订阅 `RenderingServer.FramePostDraw` 会保留这一帧，不会自动回读。读取子视口图像会让仅按可见性更新的子视口在下一帧刷新，即使没有使用该纹理的画布节点。

新增从缓冲区加载有界 MP3、音频混音播放位置、PCM 提交前容量查询和 OGV 播放位置读取；不新增 WMA／WMV 解码和视频 seek。`Font.HasChar` 检查显式字体而非自动系统回退，需要配套的原生桥。
