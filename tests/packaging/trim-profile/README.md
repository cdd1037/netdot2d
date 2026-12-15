# 节点裁剪对照实验

[玩家发布设置](../../../docs/publishing.md#单文件裁剪和-aot) · [引擎包准备](../../../docs/releases.md#本地验证) · [测试脚本](check.sh)

本实验回答一个问题。在 .NET 已启用完整裁剪时，按场景生成节点工厂还能减少多少发布体积，同时保持脚本创建的节点和场景属性正确？

## 复现

准备 Linux x64、.NET SDK 10、可用的 Vulkan 驱动和一个**独立的本地 NuGet 源**。本地源需要包含传入版本的 `NetDot2D.Native`。脚本会向该源写入一份实验用托管包，所有变体都使用这个版本。

```bash
bash tests/packaging/trim-profile/check.sh /path/to/feed 0.2.0-local.1
```

当本地源或全局缓存已有对应 RID 的运行时与 ILLink 包时，可设置 `NETDOT2D_TRIM_OFFLINE=true`。脚本打印保留分析结果和截图的临时目录。

## 如何比较

| 变体 | 用途 |
| --- | --- |
| `full` | 验证默认应用保留原始程序集 |
| `plain-keep` 与 `plain-slim` | 对比同样开启完整裁剪时，通用工厂与场景工厂的影响 |
| `demo-keep` 与 `demo-slim` | 对照内置样例的离屏画面和程序集 |
| `tree-slim`、`rich-slim` | 检查脚本直接 `new Tree()` 和派生自 `RichTextLabel` 的脚本属性仍然有效 |

各组都使用 JIT 和同一份预编译原生桥。检查程序比较 Compatibility 与 Runtime 的类型和方法、样例截图以及原生库字节。部分引擎级类型检查仍会保留相关成员，例如 `GodotObject.IsInstanceValid` 可以保留 `TreeItem` 及其有效性访问器。

## 历史结果

在 Linux x64、.NET SDK 10.0.100 上，与同样使用完整裁剪的通用工厂相比，场景工厂让两份引擎 DLL 合计缩小约 176–186 KiB（22%–23%）。计入自包含应用和资源包后，完整目录约减少 230–240 KiB，压缩后约减少 100 KiB。SDL 和原生桥保持不变。不要把从未裁剪应用到已裁剪应用的全部差异归因于节点工厂。

场景工厂在启动时增加一个对象，节点创建与属性应用时有委托调用，普通帧没有这部分开销。新增节点时，需要检查专用属性绑定和引擎级具体类型引用。节点裁剪继续作为可选发布设置。
