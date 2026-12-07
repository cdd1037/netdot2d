# Slim2D · 单一开发主线

面向 Godot 2D C# 工程的独立 Native AOT 发布实验。用官方 Godot 4.8 RC 2 .NET 打开 GodotDemo/project.godot，F5 启动集成样例。运行时不依赖 Godot C++、GodotSharp、MonoGame 或 OpenAL，不做自解包。

- Compatibility：不依赖 SDL 的 Godot C# API 子集。
- Contract：场景、字体、音频、材质的资源契约。
- GodotDemo：场景和游戏脚本；Export.tscn 通过官方引擎展开继承、实例和导入属性。绑定在导出时生成，游戏源码重编，避免运行时反射实例化。
- Runner / Native：SDL 3.4.16 GPU/Vulkan、音频流、可选 FreeType/HarfBuzz 文字模块。原生层只做平台接口；游戏语义在托管层。
- Tools：离线 shaderc 编译与 SDL3 构建配置。

## 构建

Linux x64、Godot 4.8 RC 2 .NET、.NET SDK 10、Vulkan、libshaderc、Python、CMake、C 编译器，SDL 构建需 X11 开发头；音频构建需 ALSA 开发头；文字版需 FreeType 和 HarfBuzz 开发头及对应系统动态库。SDL3 固定官方 release-3.4.16，源码包 SHA-256 为 7322236cd12090c3eb40b9728be4d49c76f66ad17d04369584d4ecad5cf77c68。

```sh
./Tools/build-sdl.sh /path/SDL3-3.4.16 /path/sdl-silent
SLIM_AUDIO=ON ./Tools/build-sdl.sh /path/SDL3-3.4.16 /path/sdl-audio
export GODOT=/path/to/godot SDL_SRC=/path/SDL3-3.4.16
export SDL_BUILD_AUDIO=/path/sdl-audio SDL_BUILD_SILENT=/path/sdl-silent
./build.sh full ./dist/full
cd ./dist/full && ./Slim2D.Runner ./pack
```

**只有一条源码主线、一个发布入口。** full 使用集成场景（GPU、外部 shader、UI、中文 Label、WAV/Vorbis），silent 不带音频，core 不带音频和文字。后三者是同一源码的发布配置。没有复制实现，也不需按游戏重新编译 SDL。已构建包保留主程序、原生库与资源目录。

## 当前兼容范围

- 场景树、节点生命周期、精灵、CanvasLayer、锚点、HBox/VBox、按钮焦点与激活。UI 用简化主题；不宣称像素级复刻。
- 外部 canvas_item .gdshader 子集：顶点位置、片元、UV、COLOR、主纹理与四个 float uniform。导出为 Vulkan SPIR-V，运行时可改 shader 参数。尚无多纹理、屏幕读取、灯光或 C# 内联 Shader.Code。
- PCM16 WAV 与 Ogg Vorbis，48 kHz 混音、动态音量、停止、完成和循环；无总线、特效和 2D 定位。
- Label 支持动态文本、单一显式 TTF、基础 CJK 换行和横纵对齐。FreeType/HarfBuzz 负责栅格化与 shaping，当前缓存整块文字纹理。换行是基础标点规则，未实现完整 Unicode 分行、字体回退、富文本、IME 或双向文本。样例字体只有示例字形，正常项目需给自己的字体。
- 不做 GDScript、2D 物理、3D、XR、原生插件和官方程序集二进制兼容。独立端当前验证 Linux x64 / Vulkan 软件驱动；未验证 Windows、macOS 或 Wayland。

## 验证

日常运行 verify.sh dev，用一份可复用缓存做 JIT 冒烟，不重建 AOT 或其它配置。只在发布或对应模块变更时运行 verify.sh release / 定向测试。发布回归需要 X11 DISPLAY、Vulkan 和 Python Pillow；实体声卡未测。已做过的独立 UI 对照验证了两个尺寸的布局、Tab/Shift+Tab、按钮激活及实际窗口缩放。

当前维护原则：继续补游戏基础（输入动作、帧循环、摄像机、场景切换），暂缓扩控件和文字效果。Canvas Items 按绘制像素密度重栅格化 Label；每个节点的动画缩放不触发重栅格化。

### 游戏基础：输入和帧循环

已导出 project.godot 中声明的 InputMap，支持常用逻辑键、物理键、左/右/中鼠标键；实现按住、按下/松开边沿、GetAxis/GetVector、窗口失焦清理。固定步长独立于显示帧，可运行无物理引擎的 _PhysicsProcess；限制积压，过载时不追完历史步长。手柄、触摸、组合修饰键和默认未声明的 ui_* 动作尚未同步。Checks 项目验证细粒度语义，input_x11.py 用隔离 X11 窗口测试官方与独立 JIT 实际键鼠。

场景基础已补：导出命令可在入口场景和输出目录后附加需要动态加载的 res://*.tscn，运行端可用 GD.Load<PackedScene>()、Instantiate、AddChild、QueueFree、Callable.CallDeferred 和 SceneTree.ChangeSceneToFile。未显式打包的场景不在运行端解析。测试以同一份 C# 跑标题页、独立对象实例、延迟删除、连续覆盖待切换场景、关卡重开。Node 是小范围兼容，不支持任意资源动态解析、反射方法名调用或完整通知系统。

### 游戏基础：Node2D 与 Camera2D

Node2D 支持父子仿射变换（平移、旋转、缩放、斜切），支持坐标互转及设置世界位置。Sprite2D 在本地坐标执行 shader 顶点代码，再应用节点和相机矩阵。Camera2D 支持父节点跟随、缩放、偏移、中心或左上角锚点、可选旋转和当前相机切换；CanvasLayer 上的 HUD 独立于相机。首轮未接平滑、边界限制、拖拽边距和自定义 Viewport。相机按逻辑视口大小计算，Canvas Items 输出缩放独立处理。

GPU 几何接口已更新，旧资源包需用新版导出器重导，GPU shim 需重编；SDL 本身可沿用。运行 `Checks/render_x11.sh camera` 可用同一份 C# 与官方 Godot 做相机坐标和画面对照。

### 游戏基础：TileMapLayer

支持正交方格的静态 TileMapLayer：可用多个 PNG 图集、水平／垂直翻转、负格子坐标和多层；C# 可查格子、转换坐标及切换层的显示和启用。导出复用原图集，并将重复图块定义合并。GPU 以 16×16 格的区块和图集为单位实例化绘制，按相机视口剔除区块；场景实例共享图集和已上传的地图数据。初版不支持运行时写格子、转置、动画瓦片、纹理偏移、Y 排序、瓦片材质、非正交地图和 2D 物理、导航、遮挡。

使用 `Checks/render_x11.sh tiles` 定向对照。当前包格式为 v5，须配套重导资源包与重编 GPU／文字 shim，SDL 可继续复用。

### 文字：Canvas Items 像素密度

读取项目 stretch mode。首版支持 `disabled` 和 `canvas_items`（`keep` 或 `ignore`，fractional，scale=1）。在 canvas_items 模式，布局、相机和输入继续使用逻辑尺寸，画面按 SDL 实际可绘制像素输出；keep 模式会加黑边并裁剪。Label 的换行与行高按逻辑字号计算，绘制时按画布像素密度重新栅格化。例如 24 px 逻辑字号在 2× 输出时用 48 px 重画。字体面按文件复用，只有布局或实际字号改变才刷新纹理；每块文本纹理仍受内存上限保护。

`Checks/canvas_font_x11.sh` 验证同一进程 1× → 2× → 带黑边 2× → 1×、与官方相同的行数和文字边界，以及真实 X11 窗口调整大小后的鼠标点击。抗锯齿像素允许差异。未验证实体高 DPI 系统或跨显示器，不支持 viewport stretch、其他 aspect 策略、整数缩放和逐节点动画重栅格化。

### 游戏基础：Timer

支持场景和 C# 创建的 Timer 节点、Timeout、Autostart、OneShot、循环、暂停、Start/Stop、WaitTime/TimeLeft 及两种回调阶段。固定回调只依赖已有的固定步长，不引入物理引擎。全局 TimeScale 暂未实现；当前两个阶段都使用现有未缩放的帧时间。用 `Checks/timer.sh` 跑固定 60 Hz 下的官方／JIT 对照。

### 游戏基础：帧动画、Tween 与属性动画

- 支持 AnimatedSprite2D / SpriteFrames，含 PNG、无边距的整数 AtlasTexture 区域、独立帧时长、Autoplay、前后播放、暂停、停止、循环及相关信号。AtlasTexture 帧在导出时按内容去重。暂不支持 AnimatedSprite2D 的材质覆盖或 LocalToScene 的可变资源。
- Tween 支持 Node2D 常用变换属性及向量分量，串行／并行、回调／间隔、部分缓动、循环、暂停与完成信号。使用固定属性映射，不依赖反射。SceneTree.CreateTimer 可用单次信号及帧／固定帧阶段；全局时间缩放和树暂停尚未支持。
- AnimationPlayer 的窄范围实现支持已有编辑器动画库、Node2D 连续变换轨道、线性／最近插值、自动播放与手动 Seek。曲线键、方法／音频／离散轨道及跨片段混合均不在本批。
- `Checks/foundation.sh` 验证同一 C# 帧动画、Tween 和属性轨道；有 X11 DISPLAY 时另做图集帧逐像素对照。
