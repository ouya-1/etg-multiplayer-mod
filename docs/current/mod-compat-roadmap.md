# 原版长尾物品与外部内容 Mod 兼容路线图

本文件是原版长尾物品与外部内容 Mod 通用兼容底座（PR01–PR24）的唯一进度表（原总票 #1928 已在 Gitea 删除，待 #1915 合入后恢复 PR01 时再按需建总票）。`PRnn` 是路线图序号，不是 Gitea 票号。只在功能 PR 合入、NAS 回读一致后勾选，并在该行填实际 Issue / PR。文档变更不占序号。

## 开工核对（2026-11-28 更新）：PR01 暂停，0/24

- `git fetch origin` 后，本地 `main` 与 NAS `origin/main` 已推进并同步至 `c1185c59ec6ad70d79b1ace1cfc50bc3bf2fb00c`（左右差均为 0；2026-11-27 实查点为 `32306a798e6ba240e635731d18f98777d7f5be3e`）。当前 `CompatibilityRevision` 仍为 **383**（wire 255），未新增顶层 opcode。这是含 `#1931` 但仍未含 `#1915` 的主线点。
- 9a–9d 已分别随 PR #1919、#1921、#1923、#1925 合入；默认 Sockets 随 PR #1927 合入。显式选择 Legacy 不等于默认后端。
- PR [#1931](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1931)（Issue [#1930](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1930)）已合入 `main`：新增 `src/EtgMultiplayerShadowPlayer.cs`（`enabled = false` 的纯视觉影子 `PlayerController`，`ShadowPlayerGuns` 默认开启）、`src/EtgMultiplayerDrawSmoothing.cs`、60Hz 敌怪增量快照与直飞敌弹 `0 Hz` 同步。
- **[#1915](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1915) 未合。** NAS 功能分支 `feat/codex-items-batch1` 的 `fcfd6d6c` 不是 `origin/main` 的祖先；新增的空投、精神控制和道具外观源码均不在该主线树。候选已用兼容代 **384**，没有开放的合并 PR。票面此前的 9/9 是离线子项，不覆盖随后复核出的三项：空投终态全丢后同层残影、手与枪取不同显示样本、新建默认影子过早取底部中心。前两项为旧离线复现，第三项为源码/安装版 IL；本轮未重跑，未改变旧结论。
- **恢复条件：** #1915 修订、复核并合入后，再 fetch 并以包含上述前置的 `main` 实读值锁定 **C**。若该值为 384，PR10/PR24 的目标分别为 385/386。在此之前不按 383 提前占用 384，不修改原版线格式。

## #1931（ShadowPlayer）衔接注记

- **PR06 / PR11 接入点**：`PR06` 切换武器 `wireId` 映射时须同步改造 `EquipShadowGun`（`src/EtgMultiplayerShadowPlayer.cs:558,:598`）消费 `FromWirePickupId` 本地 ID 并处理未命中回退；`PR11` 放开自定义角色 `>10` 时须解除 `CreateShadowPeerRig`（`src/EtgMultiplayerShadowPlayer.cs:455`）的 `p.charIdentity > 10` 早退并支持加载自定义角色 prefab 或原版回退躯壳。
- **PR13 / PR14 与红灯 ③ 边界**：`EtgMultiplayerShadowPlayer.cs` 当前 22 个中和补丁仅验证覆盖原版枪械；未通过 `CompatApi` 显式声明安全的第三方内容 Mod 枪/光束不得进 `ShadowPlayer` 实例化或驱动 `BasicBeamController.FrameUpdate`（`src/EtgMultiplayerShadowPlayer.cs:768-778`），须自动回退走 `PR13 (0x77 kind=3)` 与 `PR14 (0x79)` 纯视觉外壳/网格中继。`ShadowPlayerGuns` 开启后常规原版枪 `0x77 / 0x79` 已降为 `0 Hz`，`PR13 / PR14` 定位为非枪械弹丸主路径与安全回退路径。
- **PR18 / PR20 与 HarmonyX 约束**：后续在 `Projectile.*` 与 `Exploder.Explode` 新增补丁须尊重 `IsShadowPlayer` / `IsShadowProjectile` / `shadowActionDepth` / `shadowEffectDepth` 防止影子弹/影子爆炸触发真实效果转发或伤害统计；同一 Harmony 实例内严禁对已被补丁的方法（如 `Projectile.OnRigidbodyCollision`、`Projectile.DieInAir`、`Exploder.Explode`）声明不同类型的 `__state`（Unity 2017.4 Mono 2.0 下会触发 `InvalidProgramException`）。

## 功能 PR 勾选表

总纲给定批次、顺序和两次合升；未给逐票题名或第三批具体依赖边。不把推测写成既定设计；恢复时在下列原行补入对应范围和依赖，不另建一份表。

### 第一批：核心底座（严格串行，保持 C）

- [ ] PR01
- [ ] PR02
- [ ] PR03
- [ ] PR04

### 第二批：全链引用映射与联机持久化（PR04 后；按序交付，PR05–08 彼此独立）

- [ ] PR05
- [ ] PR06
- [ ] PR07
- [ ] PR08
- [ ] PR09
- [ ] PR10 — 本批收尾统一合升至 **C+1**

### 第三批：通用视觉兜底、引擎出口泛化、自定义角色/楼层/宝箱（PR10 后，按依赖图）

- [ ] PR11
- [ ] PR12
- [ ] PR13
- [ ] PR14
- [ ] PR15
- [ ] PR16
- [ ] PR17
- [ ] PR18
- [ ] PR19
- [ ] PR20
- [ ] PR21
- [ ] PR22
- [ ] PR23
- [ ] PR24 — 本批收尾统一合升至 **C+2**

## 每行的交付口径

每票单独分支/worktree，独立类配最薄接线。分别记录基线或破坏性负控的预期失败、候选离线正负控与越界/伪造输入拒收、同一安装引用全仓编译（0 错误、相对基线 0 新增警告）。独立静核 C# 5、热路径分配及双端边界；静核不算动态测试。逐提交安全检查、正常 PR 合入、核对 NAS、更新票面并勾本表，再进入下一票。离线 CLR、反编译契约、Unity 实机、真实 Steam 联机四者分列；未运行即未验。源码与方案根本冲突、原版线格式与两次合升不可兼容，或无法自洽修复的编译/回归阻断时，暂停裁决。
