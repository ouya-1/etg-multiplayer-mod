# #333 勾选复核（2026-11-03）

关联 [#372](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/372) 子项 #333。
本票已于 2026-10-27 合并进 #372，按合并规则「验收口径沿用子票原条款」在此勾选。

## 原条款与今日复核

| #333 原验收 | 证据 | 今日复核 |
|---|---|---|
| 身份门控实现（`Actor.EnemyGuid`，不改协议位） | `src/EtgMultiplayerGullIntroPresentation.cs:103` `IsGullIntroActor` | `git log f857b2be..HEAD` 对该文件**零提交** ⇒ 与修复时逐字相同 |
| `tests/GullIntroIdentityTests.cs` 6 项 | 2026-10-25 `failures=2` 负控通过 | 今日 `GULL_INTRO_IDENTITY checks=6 failures=0`（`build/gull-intro-identity-20261103-055024-104`） |
| R37 实机双端：Gunon 场景客机不再出现 `GULL INTRO voice created` | 2026-10-25 评论 | 未重跑；判据依赖的文件此后未改 |
| #80 Gull 自身回归（g7）不失聪 | 2026-10-25 评论 | 未重跑；同上 |

## 为什么不需要重跑

`git log f857b2be..HEAD -- src/EtgMultiplayerGullIntroPresentation.cs` 输出为空——
从修复提交到今天，Gull 入场回放这一整条路径**一行都没改过**。0xCF 后来唯一的改动是
`e34a5bca` 新增 `FlagDragunTwo=2` 走**播放帧**（`src/EtgMultiplayerBossMusicWire.cs:38`），
与 0x70 BossFrame 的 bit3 是不同报文的不同位，不构成相互影响。

R37 与 g7 是同一份未改动的候选上得到的实机读数，不会因为"隔了两周"失效；
本轮只补一次静态身份检查，确认判据本身还在。

## 边界

- 本轮**没有**新的原生窗口。R37 / g7 是 2026-10-25 的历史实机证据，本次复核只验证代码未变。
- 若日后修改 `EtgMultiplayerGullIntroPresentation.cs` 或 BossFrame 的 bit3 语义，此勾选需重新取证。
