# #1266 鼠迷宫 64fb03e0 局部回归

2026-11-19，**正例 165 检查、0 失败；13 个负控全部编译成功并退出 1；整条 runner 退出 0。** 本次没有编译或非预期业务失败。原 parser 与 base.specRigidbody 编译失败记录全部保留，未重跑 Floor83/Save51，未修改产品/测试。

## 冻结输入与命令

启动核实原树 `C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119` HEAD `64fb03e09404bf67157254e53fb40cdf789c81ef`、工作树干净。主控报告已集成 `4ef20b74` 并接普通 Reconnect reset；本次测试输入仍是原冻结鼠树，不把集成接线报告当已运行证据。

主控消息写 12 负控，实际冻结脚本和 doc1266 列出 **13**，包括新增 `negative-native-occlusion-capture`。已先回报差异，再按指定 `-IncludeMutations` 执行完整脚本，未自行删减。

PowerShell 7.6.5、exec `login=false`；22:57:17.5384090 至 22:57:29.1642925（+08:00）运行：

```powershell
pwsh -NoLogo -NoProfile -File 'C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119\tests\test_rat_maze_authority.ps1' -SourceRoot 'C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119' -NativeRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -Game 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -Out 'C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-r3-64fb03e0-20261119-5f2a2fb6' -IncludeMutations
```

新 TEMP 直子目录独占；原轻量结果归档为 [rat-maze-64fb03e0-result.json](rat-maze-64fb03e0-result.json)，**仅换行归一为 LF，字段不改**。原 command.log、各变体 `*-compile.txt` / `*-test.txt` 留在上述 TEMP，没有复制原始日志到仓库。旧同名证据没有覆盖。

## 各变体实际结果

全部 14 个 compileExit=0；正例 testExit=0，13 个负控 testExit=1。通常每变体 7 条编译警告，negative-resume-answer 为 10 条；全部编译错误为 0。

| 变体 | 检查计数 | 实际结果/失败原因 |
|---|---:|---|
| positive | 165 | `RAT-MAZE checks=165 failures=0 case=all` |
| negative-client-authority | 2 | client must not settle its independent wrong turn |
| negative-repeated-warp | 4 | duplicates and reordered snapshots never repeat a transition |
| negative-terminal-republish | 14 | inactive victory state continues periodic publication |
| negative-progress | 2 | restarted controller inherits maze state and replaces journal coordinate |
| negative-note-cache | 1 | cached pre-floor note changes to shared answer |
| negative-resume-answer | 2 | resume uses the saved descriptor instead of reconstructing its answer |
| negative-scene-length | 32 | `ArgumentOutOfRangeException`，ASCIIEncoding.GetString → IsFloorDescriptorPacket → Shape；删除长度门后截断字符串解码越界 |
| negative-ghost-host | 26 | native landing uses remote source-room offset and character feet |
| negative-stale-input | 4 | old pre-warp sample cannot advance or fail a second time |
| negative-initial-pullback | 1 | initial non-entered baseline cannot drag a client out of RAT_BASE |
| negative-recovery-watermark | 2 | recovery reset still waits for the personal journal |
| negative-inferred-occlusion | 1 | native first entry and client rendezvous leave the nonempty exit unrevealed |
| negative-native-occlusion-capture | 2 | client replays actual native continuation occlusion but not victory occlusion |

runner 的负控判据是编译成功且测试非零退出，没有逐标签等值门。本次独立读取了每个实际日志：12 个为上述业务断言，场景长度为删除该检查后的直接解码异常；不能将其描述为 runner 已精确匹配全部期望标签。原日志的中文异常文字有控制台解码替代字符，未重写或补造，英文类型/堆栈用于定位。

## 已验范围与未验边界

夹具提取完整 native SystemController、原生答案、BestActivePlayer、同行 Warp 和 Journal 缓存方法，使用实际 Rat partial/wire 与真实 Harmony。正例包含 ghost 主机/活客机输入、先入场不拉回、旧样本序号、同进程同层恢复应用水位、原生遮挡标记以及非空出口/中间格的 ProcessCell 写入等局部路径。恢复入口由夹具显式调用，不能据此证明主控普通 Reconnect 的实际调用位置或一次性接线。

几何/物理、transport、native readiness、个人恢复仍由夹具模型提供；未执行集成树 World/Environment 完整 ingress、peer 真实状态、网络握手/收发调度或多进程。Pixelator 更新次数/occlusion 字段不是像素验收。**此为局部机制通过，不是完整集成、readiness 或实机通过。** 未运行 Unity/游戏、未重复全量编译、未用 WINDOW。

Book 首轮两 INFRA 等待作者修正，未再运行。最终 shared 冻结后的全编译与 `test_opcode_reachability.ps1 -Detailed` 仍待主控命令；Crest handler129/持久79不代表完整 envelope 接包。

## 清理

runner 已移除本轮生成 native/product 投影、exe 和依赖 DLL；独立只读核验输出目录无 `.cs/.exe/.dll` 残留，仅保文本结果。所有旧清理 BLOCKED 均未重试。只归档本 JSON/说明并更新 rat-maze 汇总，不改其他源码或已规范旧证据。
