# 运行时与场景兼容范围

[接入游戏](game.md) · [窗口与绘制](rendering.md) · [资源与音视频](resources.md)

NetDot2D 以 Godot 4.8 正式版 .NET 为行为对照。接入时要同时核对**文本场景能否导出**和**脚本 API 是否可用**。有些控件可以用 C# 创建，写在 `.tscn` 中却无法导出。

## 兼容范围

| 要检查的内容 | 当前能力 | 主要限制 |
| --- | --- | --- |
| 场景与脚本 | C# 源码、场景树、信号、分组、计时器、Tween、固定步更新 | 不运行 GDScript、GodotSharp 二进制、GDExtension，不提供物理引擎、3D 或 XR |
| 动画与地图 | 精灵动画、常用属性轨、运行时扁平状态机、正交图集和动态改格 | 不支持任意混合树、地形、导航、碰撞、旧版 `TileMap` 或逐格 Y 排序 |
| [窗口与绘制](rendering.md) | 多窗口、相机、仿射变换、图集、自绘、子视口、部分画布着色器 | 无 2D 灯光或低分辨率 `viewport` 拉伸。原生子窗口不能独立运行地图或相机 |
| 控件与输入 | 布局、滚动、菜单、树形表格、键鼠、焦点、剪贴板、字素编辑与输入法预编辑 | 无完整默认皮肤、RTL 布局、双向文本、手柄或触屏支持 |
| [图片与存档](resources.md) | 命名资源、图像读写、动态图、部分本地文件和配置 API | 不能读取任意 Godot PCK、二进制场景或二进制资源 |
| [音频与视频](resources.md#音频) | WAV、Ogg Vorbis、MP3、48 kHz 混音、OGV 视频 | 总线只支持直连 Master。没有总线效果、立体声声像、视频跳转或多音轨切换 |

目前支持桌面目标。移动端和 Web 的探索见[平台计划](platform-roadmap.md)。

## 独立导出的范围

游戏构建时，导出器读取 `project.godot`、文本场景及源素材。它可以展开继承和实例、应用属性覆盖，不运行脚本或编辑器导入插件。下表列出识别的节点名。每种节点只处理已经实现的属性，遇到超出范围的配置时，先查看错误中的文件、节点和属性。

| 分类 | 可直接写入文本场景的节点 |
| --- | --- |
| 基础与播放 | `Node`、`Timer`、`AnimationPlayer`、`AudioStreamPlayer`、`VideoStreamPlayer` |
| 画布与视口 | `Node2D`、`CanvasLayer`、`Camera2D`、`Parallax2D`、`SubViewport`、`SubViewportContainer`、`BackBufferCopy` |
| 精灵、地图与路径 | `Sprite2D`、`AnimatedSprite2D`、`TileMapLayer`、`Line2D`、`Polygon2D`、`Path2D`、`PathFollow2D` |
| 界面与布局 | `Control`、`Panel`、`PanelContainer`、`MarginContainer`、`CenterContainer`、`HBoxContainer`、`VBoxContainer`、`GridContainer`、`HFlowContainer`、`ScrollContainer`、`TabContainer`、`HSeparator` |
| 文本与图片 | `Label`、`RichTextLabel`、`LineEdit`、`TextureRect`、`ColorRect` |
| 按钮与数值 | `Button`、`CheckBox`、`CheckButton`、`TextureButton`、`OptionButton`、`SpinBox`、`HSlider`、`VSlider`、`ProgressBar` |
| 树与对话框 | `Tree`、`FileDialog` |

节点清单对应[源码中的分类表](../src/SourceGenerators/PackNodeProfileSource.cs)。`Window` 和 `AnimationTree` 有运行时支持，独立文本导出仍不接受它们。部分控件可由脚本创建，例如 `ItemList`、`TextEdit` 和径向 `TextureProgressBar`。后者不支持九宫格和自定义径向着色器。

### C# 脚本

脚本文件需要一个与文件同名的顶层非泛型类。导出器从源码识别公开的 `[Export]` 字段和属性，支持 `int`、`string`、`NodePath`、`Texture2D` 和 `PackedScene`。成员须能由生成的绑定代码赋值。场景中省略属性时保留脚本初始化值，显式空纹理或空场景会清除默认引用。

例如 `Start.cs` 中的 `Start` 可以接收场景里按钮的 `pressed` 信号。以下方法即使是私有方法也可由生成的分部类绑定。

```csharp
using Godot;

public partial class Start : Node
{
    [Export] public int Count { get; set; }

    private void OnPressed()
    {
        Count++;
        GD.Print(Count);
    }
}
```

在 Godot 里把子按钮的 `pressed` 连接到挂载脚本的根节点，选择 `OnPressed`。如果子按钮名为 `Go`，场景中的连接记录如下。

```ini
[connection signal="pressed" from="Go" to="." method="OnPressed"]
```

### 场景信号

| 信号 | 发送节点 | 接收方法签名示例 |
| --- | --- | --- |
| `pressed` | Button、CheckBox、CheckButton、TextureButton、OptionButton | `void OnPressed()` |
| `toggled` | 上述按钮，需启用切换模式 | `void OnToggled(bool pressed)` |
| `value_changed` | SpinBox、HSlider、VSlider、ProgressBar | `void OnValueChanged(double value)` |
| `timeout` | Timer | `void OnTimeout()` |

连接目标须有 C# 脚本。支持普通连接，不支持额外的绑定参数、解绑参数或任意连接标志。其他事件可按兼容层提供的 C# API 在代码中订阅。运行器不通过字符串反射调用任意方法。

## 场景与更新

- **节点查找**支持绝对路径、相对路径、`%Name`、名称通配符和按类型查找。可读取场景声明的分组，在运行时增删成员、按树序查询或广播通知。没有按字符串调用方法的 `CallGroup`。
- **场景切换**使用与普通加载相同的资源缓存，能识别 `TakeOverPath()` 设置的替换或别名。`ChangeSceneToFile()` 找不到场景或发现类型不符时保留当前场景。成功时先移除旧场景，稍后挂载新场景。使用 `SceneChanged` 等待切换完成。
- **普通帧**按 `ProcessPriority`、再按场景树顺序更新。**固定步**按树序调用 `_PhysicsProcess`，不提供独立的固定步优先级或更新分组。帧信号先于相应阶段的节点更新。
- 在更新回调中启用的同类回调从下一轮开始执行，停用或移除的节点会被跳过。相机、计时器和动画有自己的内部更新。计时器和 Tween 在各自阶段开始时确定本轮任务范围。
- 主线程发起的异步续体回到场景线程。后台线程不能直接修改场景树。回调注册与清理规则见[代码结构](architecture.md#场景输入和渲染)。

## 输入与焦点

键盘和鼠标事件按订阅分发，同一阶段按逆树序，并受暂停、视口和模态窗口约束。普通帧与固定步分别消费按下和释放事件。可在控件的 `_Ready()` 中请求焦点。

| 操作 | 事件送往哪里 | 是否更新全局键鼠状态 |
| --- | --- | --- |
| `Viewport.PushInput` | 指定窗口或子视口，其他视口的手势保持不变 | 否 |
| `Input.ParseInputEvent` | 主窗口的输入路径 | 是 |

两种方式都只向引擎投递事件。`GuiDisableInput` 会丢弃该视口已有的手势，并屏蔽后续输入，包括代码注入的事件。

方向键采用 Godot 4.8 新项目的 Balloon 焦点选择，支持显式方向邻居。复杂滚动区域仍有边界差异。主窗的 `ui_toggle_fullscreen` 默认绑定 Alt+Enter，macOS 另支持 Ctrl+Cmd+F。再次触发恢复先前窗口模式。可通过 Input Map 改键，或在 `display/window/size/enable_toggle_fullscreen_shortcut` 关闭快捷键。

## 控件与主题

| 功能 | 使用时要注意 |
| --- | --- |
| 布局 | `HBoxContainer`、`VBoxContainer` 的 `ReverseSort` 改变排列方向，场景树顺序保持不变。手工布局应先应用最终主题，再设置 `Control.Size`。NetDot2D 保留请求尺寸，在布局时按最小尺寸调整，Godot 会立即限制尺寸。 |
| 树与列表 | `Tree` 可导出列数、表头、根节点可见性和选择模式。行由脚本创建，单元格不可编辑。下拉框可查询可选项和选中项元数据，列表可按项设置或关闭提示。 |
| 按钮与滑块 | 普通按钮默认在有效释放时触发。滑块刻度数使用 `tick_count`，点击、拖动和绘制共用主题尺寸。滚动条与滑块可读取主题，自定义滚动箭头暂不绘制。 |
| 数字输入 | `SpinBox.Format` 支持常见数字占位符。编辑时显示数值，结束编辑后恢复格式。可保存 `PluralFormat`，运行器不加载 Godot 翻译目录。 |
| 悬停提示 | 提示显示在鼠标所在的主窗或原生子窗。`SubViewport` 内按视口局部坐标查询。无标签菜单分隔线按样式高度和间距占位。 |

主题查找顺序为本地覆盖、最近的父级主题、项目主题、内置回退。普通 `Node` 或 `Node2D` 会断开主题继承，弹出菜单可回退到触发者。支持多级 `ThemeTypeVariation`。

文本导出支持颜色、常量、字体、字号、源图标、局部覆盖和 `StyleBoxFlat`、`StyleBoxTexture`、`StyleBoxEmpty`。平面样式可设置圆角细分和抗锯齿。自定义样式、`StyleBoxLine`、斜切和边框混色超出当前范围。

### 字体与文本

- 可导出 TTF、OTF 和只包装基础字体的 `FontVariation`。优先使用项目和控件设置的字体。没有指定字体时可使用随引擎提供的 Open Sans。需要稳定字宽和缺字覆盖时，随游戏分发字体，设置显式回退。
- 系统字体匹配使用 Windows DirectWrite、Linux Fontconfig 或 macOS Core Text。可在相应字体资源上设置 `AllowSystemFallback = false`。`Font.HasChar` 检查显式字体，不计入自动系统回退。
- `Label` 和 `RichTextLabel` 的 `ResizeFontToFit` 默认在 10–60 的字号范围内选择，实际范围由 `MinimumFontSize`、`MaximumFontSize` 控制，文字管线支持 6–128 像素。`GetRenderedFontSize()` 返回排版字号。文字、主题或可用尺寸变化会触发重新排版，富文本里的 `[font_size]` 随基础字号等比缩放。
- 字形按输出像素密度栅格化，换行仍按逻辑字号。`OversamplingWithScale` 控制是否随节点变换缩放。支持合成加粗、子像素字形推进、基础 CJK 折行、常用 BBCode 和行内图。
- 暂无完整 Unicode 分行或双向排版。`TextEdit` 的输入法预编辑不会临时重排折行。不同平台的输入法、字体回退和实际 DPI 仍需在目标桌面验证。
