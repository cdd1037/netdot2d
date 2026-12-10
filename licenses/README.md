# 第三方许可证

- `native/`：随仓库直接维护的原生源码声明。CMake 安装时，也从锁定版本的第三方源码收集对应的许可证。这些声明随原生 NuGet 和直接分发的原生桥保留。
- `fonts/`：内置 Open Sans 和仓库示例字体的声明。
- `shaderc/`：仅随着色器编译工具分发。shaderc 不随游戏发布。

游戏作者可用 `build --include-notices` 生成一份已知运行时组件和随包内置素材的 `THIRD-PARTY-NOTICES.txt`。游戏源码、外加插件及项目自带素材的声明仍由作者维护。
