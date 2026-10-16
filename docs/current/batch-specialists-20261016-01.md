# 专项票批次 01（2026-10-16）

本批交付：**#24、#26、#27、#28、#29 均已由独立跑测方直接贴「通过」并关票**。主控只按票面贴纸跟进，没有独立审计轮或新增关闭条件；下述未覆盖不据此另行改判。

| 票 / 固定用例 | 状态 | 被测身份 | 票面原始回执 | 未覆盖边界 |
| --- | --- | --- | --- | --- |
| #24 `enemy-scripted` | 通过 / closed | A | [1848](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/24#issuecomment-1848) | 有界 Motion 样本，不是密集混合/高级特效整体验收 |
| #26 `enemy-stop-go` | 通过 / closed | A | [1845](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/26#issuecomment-1845) | 同上；不外推所有停走脚本 |
| #27 `enemy-accelerating` | 通过 / closed | B | [1861](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/27#issuecomment-1861) | 本加速轨迹，其他弹种仍各自领票 |
| #28 `enemy-turning` | 通过 / closed | B | [1865](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/28#issuecomment-1865) | 本转弯轨迹，不替代高级原版脚本实例 |
| #29 `enemy-black` | 通过 / closed | C | [1875](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/29#issuecomment-1875) | 回执披露 motion 行限、未做跨端同 tick 逐点坐标比对；不外推全部黑弹特效 |

## 身份（完整值，不以断言/行数/提交数充当完成率）

- **A**：回执绑定源码 `359784a7f578101c4b6b7cc74e99d2279d19587d`；DLL `327D4EED873AD13489B1B3B9E79C6E907135D5B7C2E05D0B0ED2A37CF8C5AC42`，`local/issue4-20261016-041652853-6b3535e5/EtgMultiplayerMod.dll`。旧构建 manifest 原始 HEAD 为 `889101053b8c2cb65b7c991f4777d05e9be3b387`，回执已披露其源集绑定差别；此处不改写旧 manifest。
- **B**：产品源码 `359784a7f578101c4b6b7cc74e99d2279d19587d`；DLL `DFEAEFDB5FA7E83A7D8CCB3D1E4FEE1F4F70127D7ADD398FAC87A151B797FD61`，`local/issue4-20261016-150459076-80ffdc75/EtgMultiplayerMod.dll`。
- **C**：产品/接线源码 `98fb2d44075d96adc07d0202b50e9aa9d6407a63`；DLL `2046CE2697BB34322C56EE2B7A3E33C1451BB50319319257E02BCD89ABC7982E`，`local/issue4-20261016-154134818-1241e735/EtgMultiplayerMod.dll`。#29 实际使用候选二，原候选一备单未派发、未执行，不记作通过；逐输入 SHA 和运行时 HEAD 见原回执。

## 收尾与下一张

- 原跑测终端均在任务结算后释放并核对退出；#28、#29 使用全新 zcode，后续每票/每次重测都全新实例，用完即关，不复用。
- 每轮原始输出、正式/存档审计、进程终态、清理前后占用以表中跑测方回执为准。主控另外退役 #29 未执行候选一的9份重复源码输入：来源身份和退役字节保留在 `build/issue29-prepared-v1-inputs-20261016-153600/`；它们不再是后续实际输入。没有删除正式插件、游戏资源、实际存档或配置，也未动 `local/`。
- 下一跑测票 **#30**：原版 SmokeBullet，已实现并提交，原生/压力仍未执行。用独立冻结 linked worktree `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-frozen-issue30-20261016-155800` 固定 `98fb2d44075d96adc07d0202b50e9aa9d6407a63`，交全新独立 zcode；精确三条命令与目录见 [交单](issue30-round1-task-20261016.md)。冻结树保留必要的原版源码/Roslyn输入，完成后归档轻量证据并删除重复测试树。
- 当前在改 **#31**：原版 HomingRing1 根模式，补其独立根脚本/随机相位/偏移/45逻辑帧与原生清屏用例，不扩 #30 范围。只编译过新模块不记原生通过。
- #17 继续暂缓；#4/#8/#23/#25 伞票不因此关票。#23 只追加本批专项结论，仍不声称整体流畅/全部同步。
