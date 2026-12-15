# 第三方声明

[游戏发布](../docs/publishing.md) · [原生构建](../docs/native.md) · [引擎发包](../docs/releases.md)

## 生成游戏的声明文件

在游戏根目录执行以下命令。示例假设宿主位于 `netdot2d/`。

```sh
dotnet publish netdot2d/Game.csproj -c Release -p:NetDot2DIncludeNotices=true -o dist/game
```

检查 `dist/game/THIRD-PARTY-NOTICES.txt`。游戏构建会汇总原生桥、运行库自带的 Open Sans 和能够识别的随包字体声明。也可以在宿主的 `PropertyGroup` 中设置 `<NetDot2DIncludeNotices>true</NetDot2DIncludeNotices>`。默认不会向游戏输出目录复制汇总文件。

单独执行 `export … --include-notices` 时只汇总导出资源的声明。分发前还需根据实际内容核对游戏资产、第三方插件、外加字体、.NET 运行时和 MoltenVK 等组件。

## 仓库中的文件

| 位置 | 用途 |
| --- | --- |
| [native/](native/) | 仓库直接维护的原生组件声明。CMake 安装时也从锁定的第三方源码中收集许可证，随原生桥和原生 NuGet 保留 |
| [fonts/](fonts/) | 内置 Open Sans 及仓库测试字体的声明 |
| [shaderc/](shaderc/) | 随着色器编译工具分发的声明。SPIRV-Cross 和 DXC 的声明随各自 GitHub Release 的 ZIP 分发，游戏发布目录不包含这些工具 |
