# 原生透明子窗口验收

[运行时合成条件](../../../docs/rendering.md#透明子窗口) · [构建原生桥](../../../docs/native.md) · [测试脚本](check.sh)

在目标平台的**真实桌面会话**中使用当前源码构建的完整桥。准备对应的[后端转换工具](../../../docs/publishing.md#选择图形后端)。不要设置 `SDL_VIDEODRIVER=dummy` 或 `offscreen`。Windows 使用 Git Bash，Linux X11 需要启用桌面合成器。

从仓库根目录选一条命令，替换原生库所在目录。此脚本在当前机器编译并启动指定后端。

```bash
NETDOT2D_TEST_BRIDGE_DIR=/absolute/path/to/native bash tests/platform/NativeWindowAlpha/check.sh vulkan
NETDOT2D_TEST_BRIDGE_DIR=C:/path/to/native bash tests/platform/NativeWindowAlpha/check.sh d3d12
NETDOT2D_TEST_BRIDGE_DIR=/absolute/path/to/native bash tests/platform/NativeWindowAlpha/check.sh metal
```

## 人工验收

1. 核对日志中的 GPU 后端为 `vulkan`、`direct3d12` 或 `metal`。**Transparent** 子窗不应出现退回不透明模式的警告。
2. 透过 **Transparent** 的空白区域应能看见底层蓝绿棋盘。半透明红色区域应同时给两种底色染色，白块保持不透明。**Opaque control** 作为对照，必须保持不透明。
3. 依次重复 **Resize**、**Hide / show**、**Close / reopen**。若有不同 DPI 的显示器，再跨屏移动。子窗合成应保持正常，主窗底部的状态块应持续更新。
4. 在两个子窗的不透明区域各点击一次 **Click once**。每次点击计数应立即加一。逐像素透明不代表鼠标事件会穿透。

部分旧 X11 窗口管理器仍会给无边框子窗套上不透明外框。只在隔离的 Xvfb 像素测试中，可配合合成器设置 `SDL_X11_FORCE_OVERRIDE_REDIRECT=1` 来排除外框影响。

## 自动运行

在所选命令前再加 `NETDOT2D_ALPHA_EXERCISE=1`。脚本会打开、调整、隐藏、显示、销毁和重建两个原生子窗，完成后输出标记并退出。自动化环境应设置进程超时，捕获 GPU 停滞。此模式验证生命周期和主循环进度，桌面合成的实际像素仍需人工验收。
