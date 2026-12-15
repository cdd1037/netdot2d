# 窗口、画布与 2D 绘制

[运行时与场景兼容范围](runtime.md) · [图片与纹理](resources.md#图片与纹理) · [图形后端](publishing.md#选择图形后端)

## 启动与尺寸

| Godot 设置 | 运行时行为 |
| --- | --- |
| `application/config/name`、`application/config/version` | 用应用名称作为主窗口标题。可通过 `ProjectSettings.GetSetting` 读取，脚本可改 `Window.Title` |
| `application/boot_splash/bg_color` | 主窗口创建后先绘制启动底色。项目图标和启动图片暂不导入 |
| `rendering/environment/defaults/default_clear_color` | 场景渲染的默认清屏色，与启动底色独立 |
| `display/window/size/viewport_width`、`viewport_height` | 定义基准画布。独立导出时每边为 1–4096 |
| 同组的 `window_width_override`、`window_height_override` | 正值分别覆盖初始窗口宽和高，保留基准画布尺寸 |
| 同组的 `resizable` | 控制用户能否调整主窗口尺寸。初始无边框和全屏配置暂不导入 |

原生窗口的实际尺寸由系统和 GPU 限制。离屏截图的 4096 上限只约束截图参数。主窗口实际渲染尺寸发生变化时，即使逻辑画布大小保持不变，也会发出 `SizeChanged`。

### 画布缩放

`display/window/stretch/mode` 支持 `disabled` 和 `canvas_items`。前者按客户区大小确定逻辑尺寸，后者从基准画布和宽高比策略计算布局。暂不支持先以低分辨率渲染再放大的 `viewport` 模式。

| `aspect` | 客户区与画布比例不同时 |
| --- | --- |
| `ignore` | 分数缩放下横纵轴可独立拉伸 |
| `keep` | 保持画布比例，剩余区域留边 |
| `keep_width` | 保持逻辑宽度。高屏扩展逻辑高度，宽屏留边 |
| `keep_height` | 保持逻辑高度。宽屏扩展逻辑宽度，高屏留边 |
| `expand` | 沿有多余空间的方向扩展逻辑画布 |

`scale_mode` 默认为 `fractional`。设为 `integer` 时，先套用宽高比规则，再向下取能放下画布的整数倍，最低 1 倍。客户区过小时，从左上角保留画面，超出部分裁掉。`scale` 必须是有限正数，在整数模式下向下取整且至少为 1。

例如基准画布为 320×180，`keep`、整数缩放且 `scale=1`。在 800×600 的客户区内，画面为 640×360，左右各留 80 像素，上下各留 120 像素。布局、相机和输入都按相同的画布位置换算，DPI 改变后会重新计算命中。

## 窗口与焦点

主窗口支持普通全屏和 SDL 独占全屏。请求独占模式但没有可用模式时会报错。[全屏快捷键与输入投递](runtime.md#输入与焦点)可由项目设置和脚本控制。

点击未激活窗口的内容时，同一次点击会激活窗口并传给界面。窗口焦点通知只发给该窗的节点。在本应用的原生窗口间切换不会触发应用失焦。切换到其他应用时，菜单和 `PopupPanel` 会关闭。

### 子窗口

| 行为 | 默认嵌入 | 独立原生窗口 |
| --- | --- | --- |
| 选择方式 | `display/window/subwindows/embed_subwindows=true` | 将同一设置改为 `false` |
| 外观与交互 | 引擎绘制标题和边框，支持窗口主题、拖动、焦点、置顶和关闭按钮 | 系统绘制边框，客户区使用主题。每个窗口有独立的交换链、尺寸和焦点，共享 GPU 设备与资源 |
| 布局 | 在所属画布内显示 | 可单独设置缩放。使用 `CanvasItems` 时，布局、弹窗边界和命中按逻辑尺寸计算，`Window.Size` 仍用系统窗口单位 |

关闭按钮发出 `CloseRequested` 后，由游戏决定隐藏还是释放窗口。内嵌菜单打开或收起时，所属窗口先收到焦点移出或移入通知，再发菜单可见性信号。

原生子窗支持嵌套 UI。设置 `Transient=true` 才会建立系统所属关系。运行时可切换 `Transient` 和 `Exclusive`。即使系统无法提供原生模态，运行器仍会限制所属窗口的输入。聚焦的临时子窗隐藏或销毁时，焦点归还给仍能交互的所属窗。若用户已切换应用，不主动抢回焦点。

普通可见窗口的改尺寸请求不阻塞等待窗口管理器，同一帧可按请求尺寸居中。画布以系统确认的客户区为准。启动和窗口模式切换仍会同步等待。子窗口上屏也可能阻塞主循环，见[交换链实测](design-notes.md#原生子窗口的等待)。

原生子窗暂不支持独立地图和相机、内部 `SubViewport` 或跨窗拖放。离屏截图与主窗回读不会包含它们。

### 透明子窗口

`Transparent=true` 请求系统合成，`TransparentBg=true` 让画布背景透明。需要内嵌 SDL 的原生桥。透明区域仍可接收鼠标输入。

- Windows Vulkan 依赖 DWM 和驱动。D3D12 使用 DirectComposition，透明子窗使用 SDR 和 VSync。
- Linux X11 Vulkan 需要支持 ARGB 的桌面合成器。Wayland 桌面可通过 XWayland 使用 X11 路径，当前未启用原生 Wayland。
- macOS Metal 使用 Cocoa 的非不透明窗口和图层。

初始化失败时回退到不透明原生窗口。可用 `NETDOT2D_NATIVE_WINDOW_ALPHA=0` 强制关闭透明合成。人工验收步骤见[透明子窗口测试](../tests/platform/NativeWindowAlpha/README.md)。

## 2D 绘制

### 绘制顺序与裁切

同一视口内按画布层、Z 顺序和适用的 Y 排序绘制。移动节点时重新检查 Y 排序，相对顺序稳定时复用绘制顺序。混合、采样和裁切状态一致的相邻矩形可以合批。完全在裁剪区域外的普通精灵会跳过提交。

`ClipContents` 总是矩形。圆角 `Panel` 和 `PanelContainer` 的 `ClipChildren` 可将连续普通混合组内的子节点先合成，再应用一次遮罩透明度。复杂材质、读屏、阴影、嵌套或交错组回退为矩形，命中范围也按矩形处理。[圆角对照结果](design-notes.md#圆角遮罩与透明子窗)

兼容的主窗口可直接绘制到交换链，读屏、截图和原生子窗口使用离屏路径。排查两条路径的差异时可设置 `NETDOT2D_FORCE_OFFSCREEN_CANVAS=1`。普通重复贴图和九宫格可一次提交，特殊材质和采样边界仍可能分次绘制。

### 相机、地图与形状

- **相机**支持边界、位置平滑、最短角度旋转平滑、拖拽边距和非等比缩放。查询坐标和调用 `ForceUpdateScroll()` 不会推进平滑。瞬移后可用 `ResetSmoothing()`。
- **瓦片**支持正交 `TileMapLayer` 的图集、外部 TileSet、边距、间距、负坐标、翻转和逐帧动画。方形图集格支持转置。改格后查询立即生效，不可见的 16×16 分块延后上传。相同地图的实例共享基础 GPU 缓冲，静态分块恢复原状后可重新共享。最后一个图层离树时释放，后续绘制按需创建。
- **线与多边形**支持 `Line2D` 实色线、闭合及抗锯齿，以及 `Polygon2D` 单个简单实色轮廓，包括凹多边形。暂不支持纹理、多轮廓、渐变线或宽度曲线。自绘的负线宽保持一个输出像素。
- **路径与动画**支持 `Curve2D`、`Path2D`、`PathFollow2D`、`SpriteFrames` 图集帧、`AnimatedSprite2D` 和常用 `AnimationPlayer` 值轨。曲线在修改后重新烘焙，按距离采样。暂不支持任意方法、音频或曲线动画轨。

### SubViewport 与回读

`SubViewport` 支持独立相机、透明离屏纹理、固定尺寸和随 `SubViewportContainer` 拉伸，包括 `StretchShrink`。可向 `Sprite2D`、`TextureRect` 导出场景本地的 `ViewportTexture`。脚本也可将它用作 `AnimatedSprite2D` 的帧纹理。

| 场景 | 行为 |
| --- | --- |
| 暂停或改尺寸 | 暂停更新保留同尺寸的末帧。改尺寸后，旧帧不再用于显示和回读，需等待下一次渲染 |
| `WhenParentVisible` | 判断上一级渲染视口的可见性。容器入树或切换显隐时，可见则持续更新，隐藏则停更并保留末帧。两次切换之间脚本可覆盖更新模式 |
| 转发输入 | 容器按显示尺寸转换坐标并转发拖动和键盘焦点。隐藏会取消已转发的按压，重新显示不触发旧点击。单独显示纹理不转发输入 |
| `GetImage()` | 可读取主窗和子视口，需等待 GPU 复制。主窗没有保留帧时，首次读取返回空并请求保留下一帧。等待或订阅 `RenderingServer.FramePostDraw` 会保留该帧，仍需主动读取 |
| 可见性驱动的刷新 | 读取子视口图像会请求下一帧刷新，即使没有画布节点正在使用该纹理 |

不支持原生子窗口回读、嵌套或循环采样、跨视口拖放、运行时临时改绑 `ViewportPath`，也不能将视口纹理用于额外的着色器采样器。

### 画布着色器

支持外置 `canvas_item` 着色器的顶点和片元阶段、`UV`、`COLOR`、`TIME`、标量与向量 uniform、附加片元采样器。构建时转换并编译，不接受运行时编译原始 `.gdshader` 或 C# 内联 `Shader.Code`。

同一视口内的读屏材质默认共享首个快照。`BackBufferCopy` 可按绘制顺序刷新整幅或矩形区域，后续材质读取新内容。读屏可生成 mip，模糊权重与 Godot 有差异。构建工具和选择依据见[着色器准备](cli.md#离线准备着色器编译器)与[设计记录](design-notes.md#着色器选型)。
