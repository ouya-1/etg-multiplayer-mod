# a8ff6950 最终组合编译与静态检查

2026-11-19，源码为集成树 `a8ff695005644725636ee1b70de7c3c6f1069aaf`，启动时无 src 未提交；主仓构建工具基线 `b5bcfcd87561547bc00f7e82e27b66928a7886d0`。此处只汇总已完成执行，未重跑。
完整命令、退出码与时间见 [checks-a8ff6950.json](checks-a8ff6950.json)，编译结果见 [build-a8ff6950-result.json](build-a8ff6950-result.json)。

| 检查 | 退出码 | 结果 |
|---|---|---|
| 主仓 `tools/build_review_candidate.ps1`，集成 src，fresh TEMP，未保留 DLL | 脚本0 / 编译0 | **542 源文件、102 警告、0 错误**，63 PNG、18 引用 |
| `tests/test_opcode_reachability.ps1 -Detailed` | 0 | 245 pairs、219 values、27 aliases；policy 218 rows 全部 audited，planned=0、reasons=0；classified=218、unclassified=1 |
| `tests/test_protocol_revision_sync.ps1` | 0 | **9 项通过**，wire=255、compat=323、PluginVersion=0.323.0 |

默认 parser 目录缺 Roslyn DLL，opcode 使用脚本支持的 `-ParserDirectory C:\Program Files\PowerShell\7`，未修改脚本；无失败，未追加 baseline 对比。
Crest 0x6c 的 Mod/World 分派引用与 Event/ReliableNoNagle/Audited 策略已被 opcode 检查识别；另有只读源码观察确认 IsWorldPayload 包含 CrestOfferingWire.Message。
opcode 仅验证 AST、值归一、分派引用及策略，不执行完整 envelope ingress、角色/epoch/连接门控或真实收包；编译与静态检查不替代网络 readiness、Unity/游戏或全流程验收，未用 WINDOW。
原输出：`C:\Users\admin\AppData\Local\Temp\etgm-final-a8ff6950-build-20261119-620e2b14`。构建工具已正常删除 scratch 与候选 DLL，cleanup=DELETED，已有只读确认；本次未追加清理或重试旧拒绝。
既有 build/checks JSON 保持不动；本次只补说明，未部署、启动游戏、执行新 IL 或改产品/测试。
