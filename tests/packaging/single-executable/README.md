# 单可执行文件打包回归

发布步骤、架构和测量口径见[单文件发布文档](../../../docs/single-executable.md)。本测试面向 Linux x64，需要 Vulkan、FFmpeg、.NET SDK 10、支持 Native AOT 的 C 工具链和包含预编译 NetDot2D.Native 的本地 NuGet 源。

```sh
bash tests/packaging/single-executable/check.sh /path/to/feed 0.2.0-preview.1
```

测试会在指定源里生成一个实验版托管 NuGet，建议使用临时源。已有匹配的 .NET 运行时、链接器和 AOT 包时，可用 `NETDOT2D_SINGLE_OFFLINE=true` 离线运行。没有 Clang 时可用 `NETDOT2D_AOT_CC=gcc`。

测试用同一份原生 NuGet 和资源包发布 JIT、AOT 两个可执行文件，验证：

- 发布目录里只有一个可执行文件；无参数启动能加载贴图、字体并播完 OGV。
- JIT 和 AOT 的离屏画面和 PCM 一致；缓存中的原生桥与预编译文件逐字节相同。
- 可以显式改用外部 `ndpack`，仍无需外置原生桥；坏资源包会报错。
