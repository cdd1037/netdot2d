# 资源加载、图片与音视频

[文本导出范围](runtime.md#独立导出的范围) · [声明动态资源](game.md#4-声明动态资源) · [打包与分发](publishing.md#资源包放在哪里)

## 路径与存档

| 路径或 API | 适用场景 |
| --- | --- |
| `res://` | 按工程中的逻辑路径读取已导出的场景和命名资源。只读，使用正斜杠 |
| `user://` | 读写存档与配置。位置按应用名称和自定义用户目录设置确定 |
| `ProjectSettings.GlobalizePath("res://")` | 普通开发构建有有效的 `netdot2d.devroot` 时可定位源工程。发布目录不复制该标记 |
| 本地绝对路径 | 传给支持本地文件的 API，例如文件选择对话框和外部 OGV 播放器 |

运行时从构建生成的包加载资源。即使开发环境能定位源目录，编辑后的资源也要重新构建才能反映在游戏中。归档使用索引和独立的限界流读取，不会展开成可直接枚举的文件系统目录。

`ConfigFile` 支持 Godot 文本格式的标量、`Vector2` 和 `Vector2I`。读写出错时不会只更新部分数据。暂不支持加密和复杂 Variant。

桌面 `FileDialog` 默认使用 SDL 原生后端。文件系统模式返回本地绝对路径，用户目录模式会检查结果是否位于指定根目录并映射回 `user://`。该检查仅约束对话框结果，不能限制游戏脚本的其他文件操作。

### 动态加载与覆盖

- `GD.Load<T>()` 和 `ResourceLoader.Load<T>()` 使用导出后的资源索引。脚本拼接出来的路径在 [project.godot](game.md#4-声明动态资源) 的 `netdot2d/include` 中声明。文件名和大小写必须匹配。
- `ProjectSettings.LoadResourcePack` 可挂载已导出的 v10 **目录包**。传入现有 `base.pck` 文件时，会读取旁边的 `base.pck.netdot2d/` 目录。只接受 `offset=0`。
- 挂载仅处理命名贴图和动画库，支持覆盖已有资源。内容校验失败时整包拒绝。不会执行包内脚本或场景，也不解析 Godot PCK。单文件 `.ndpack` 暂不能用于增量挂载。

## 图片与纹理

文本导出器读取普通源图，可保留 SVG 缩放和透明边缘修正。特殊压缩、通道转换、`DPITexture` 以及用 `AtlasTexture` 子资源直接充当场景贴图暂不支持。预先处理好的贴图按内容键存储 RGBA 像素，运行时无需重新解码源图。

| 格式 | 支持范围 | 限制 |
| --- | --- | --- |
| PNG | libpng 支持灰度、调色板、透明色、16 位输入和 Adam7。`SavePng` 与 `SavePngToBuffer` 可保留 8 位原通道布局 | 输出 8 位，不做 ICC 或伽马转换 |
| JPEG | 8 位灰度或 RGB | 不支持 CMYK |
| WebP | 静态图片，可带透明度 | 不支持动图 |
| SVG | ThorVG 在 CPU 上栅格化为直通 Alpha 的 RGBA8。支持路径、描边、渐变和裁切 | 不支持外链、内嵌位图、文本、滤镜或动画 |

图片单边上限为 4096。官方原生包包含以上解码器。自建桥可关闭 JPEG、WebP 或 SVG，对应的运行时解码请求会返回 `Error.Unavailable`。源图导出仍需要相应解码器。详见[构建选项](native.md#原生桥与构建配置)。

### 选择纹理更新方式

| 操作 | 行为与成本 |
| --- | --- |
| 读取已打包的贴图 | 相同内容共享 GPU 上传，不同的资源路径可指向同一份像素。切换场景时不会强制清空缓存或触发 GC |
| `ImageTexture.Update(image)` | 要求新旧尺寸和像素格式相同。复用纹理句柄，但仍上传像素 |
| `ImageTexture.SetImage(image)` | 保留资源对象，替换 GPU 分配。可以改变尺寸或格式 |
| `GetImage()` | 返回独立 CPU 图像。图集只裁取区域，不含绘制边距。待上传时复制最新像素，否则可能等待 GPU 回读 |

`Image` 可编辑像素、裁剪和翻转。动态图不走打包纹理缓存，暂不支持 mipmap。普通动态图上传后释放 CPU 像素副本，频繁修改时应自行保留工作图像。视频会复用一块可写的 RGBA 缓冲。

节点、主题、动画或脚本仍有引用时，打包纹理可继续复用。GC 确认无人引用后，运行器在一帧提交后释放 GPU 句柄。动态图也可显式 `Dispose()`。视口图像另有[保留与回读规则](rendering.md#subviewport-与回读)。

## 音频

| 输入 | 处理方式 |
| --- | --- |
| WAV | 单声道或双声道 PCM8、PCM16。PCM8 加载时无损转换为 PCM16，每样本占 2 字节。混音与循环点按样本帧计算 |
| Ogg Vorbis | 预编译桥使用 Xiph Vorbis，自建桥也可选 stb_vorbis |
| MP3 | dr_mp3 从内存按块解码，支持从有大小限制的缓冲区加载。播放时不直接从磁盘流式读取 |

混音采样率为 48 kHz。支持音量、静音、循环、有限多声部、位置衰减和直连 Master 的子总线。暂不支持立体声声像、链式总线、solo、总线效果或 WMA 解码。

普通播放器离树时暂停并保留进度，重新入树后恢复，显式暂停仍生效。`Stop()` 或销毁节点会释放声部。场景暂停和处理模式也作用于 2D 音频及生成音频。需要在暂停菜单里继续播放时，可将处理模式设为 `Always`。

打包的 WAV、Ogg 和 MP3 数据按内容键共享。音频资源与在播声部都不再持有数据后，GC 可回收缓存，下次使用时再读包。

### 播放位置

启动后可缓存一次 `AudioServer.GetOutputLatency()`。估算当前听到的播放位置时，用播放器混音位置加 `AudioServer.GetTimeSinceLastMix()`，再减去缓存延迟。混音时钟会根据 SDL 队列深度校正，驱动延迟仍是估计值。查询本身不会启动设备。生成 PCM 时先用 `GetFramesAvailable()` 判断可写容量。

## OGV 视频

**场景内视频**使用 `VideoStreamPlayer` 和 `VideoStreamTheora`。可以直接引用外部 `.ogv` 或指向它的文本资源。导出器保留原始码流，常规构建将其收进资源包。脚本可按原始 `res://` 路径加载已导出的视频。

支持自动播放、循环、暂停、缩放、音量、缓冲时长、简单总线路由、`SpeedScale` 和 `StreamPosition`。用 C# 订阅 `Finished`，该信号暂不支持场景序列化连接。节点离树时关闭视频流和解码器。

播放倍率为 `Engine.TimeScale × VideoStreamPlayer.SpeedScale`。为零时暂停推进，变速时音高也会随重采样改变。普通音频不随游戏时间缩放。

**外部视频文件**可使用 NetDot2D 的实验性 `OgvPlayer`。下例适用于 NetDot2D 专用代码，在节点入树后调用。传入本地文件绝对路径，`audio: false` 表示静音。

```csharp
var video = new NetDot2D.Experimental.OgvPlayer { Size = new Godot.Vector2(640, 360) };
AddChild(video);
video.Play(path, audio: false);
```

播放器按顺序读取单个 Theora 视频轨及首条单声道或双声道 Vorbis 音轨。可暂停、停止和监听完成事件。暂不支持拖动跳转、多音轨选择、长期音画漂移校准或 WMV 解码。自建桥需要启用[音频和 OGV](native.md#原生桥与构建配置)。
