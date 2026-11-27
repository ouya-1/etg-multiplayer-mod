# 原版长尾物品与外部内容 Mod 兼容路线图

本文件是原版长尾物品与外部内容 Mod 通用兼容底座（PR01–PR24）的唯一进度表（原总票 #1928 已删除；每个功能 PR 关联独立子票）。`PRnn` 是路线图序号，不是 Gitea 票号。只在功能 PR 合入、NAS 回读一致后勾选，并在该行填实际 Issue / PR。文档变更不占序号。

## 开工核对（2026-11-28）

- 已执行 `git fetch origin`；本地 `main` 与 NAS `origin/main` 同为 `220b7c142c1d91abaa2218b0c9cf6f893388da3b`，`CompatibilityRevision = 383`（wire 255），含 #1931，不含 #1915。
- 按用户决策不等 #1915，以当前 main (C=383) 直接启动 PR01，继续预留 0x38–0x3A 不撞号。
- 9a–9d 已分别随 PR #1919、#1921、#1923、#1925 合入；默认 Sockets 随 PR #1927 合入。显式选择 Legacy 不等于默认后端。
- PR [#1931](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1931)（Issue [#1930](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1930)）已合入 `main`：新增 `src/EtgMultiplayerShadowPlayer.cs`（`enabled = false` 的纯视觉影子 `PlayerController`，`ShadowPlayerGuns` 默认开启）、`src/EtgMultiplayerDrawSmoothing.cs`、60Hz 敌怪增量快照与直飞敌弹 `0 Hz` 同步。
- **[#1915](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1915) 未合。** NAS 功能分支 `feat/codex-items-batch1` 的 `fcfd6d6c` 不是 `origin/main` 的祖先；新增的空投、精神控制和道具外观源码均不在该主线树。候选已用兼容代 **384**，没有开放的合并 PR。票面此前的 9/9 是离线子项，不覆盖随后复核出的三项：空投终态全丢后同层残影、手与枪取不同显示样本、新建默认影子过早取底部中心。前两项为旧离线复现，第三项为源码/安装版 IL；本轮未重跑，未改变旧结论。
- **批末版本：** PR10 → 384；PR24 → 385。#1915 若日后合入，须基于届时主线重新协商兼容代，不能让两套语义共用 384。原失败和缺证原样保留。

## #1931（ShadowPlayer）衔接注记

- **PR06 / PR11 接入点**：`PR06` 切换武器 `wireId` 映射时须同步改造 `EquipShadowGun`（`src/EtgMultiplayerShadowPlayer.cs:558,:598`）消费 `FromWirePickupId` 本地 ID 并处理未命中回退；`PR11` 放开自定义角色 `>10` 时须解除 `CreateShadowPeerRig`（`src/EtgMultiplayerShadowPlayer.cs:455`）的 `p.charIdentity > 10` 早退并支持加载自定义角色 prefab 或原版回退躯壳。
- **PR13 / PR14 与红灯 ③ 边界**：`EtgMultiplayerShadowPlayer.cs` 当前 22 个中和补丁仅验证覆盖原版枪械；未通过 `CompatApi` 显式声明安全的第三方内容 Mod 枪/光束不得进 `ShadowPlayer` 实例化或驱动 `BasicBeamController.FrameUpdate`（`src/EtgMultiplayerShadowPlayer.cs:768-778`），须自动回退走 `PR13 (0x77 kind=3)` 与 `PR14 (0x79)` 纯视觉外壳/网格中继。`ShadowPlayerGuns` 开启后常规原版枪 `0x77 / 0x79` 已降为 `0 Hz`，`PR13 / PR14` 定位为非枪械弹丸主路径与安全回退路径。
- **PR18 / PR20 与 HarmonyX 约束**：后续在 `Projectile.*` 与 `Exploder.Explode` 新增补丁须尊重 `IsShadowPlayer` / `IsShadowProjectile` / `shadowActionDepth` / `shadowEffectDepth` 防止影子弹/影子爆炸触发真实效果转发或伤害统计；同一 Harmony 实例内严禁对已被补丁的方法（如 `Projectile.OnRigidbodyCollision`、`Projectile.DieInAir`、`Exploder.Explode`）声明不同类型的 `__state`（Unity 2017.4 Mono 2.0 下会触发 `InvalidProgramException`）。

## 功能 PR 勾选表

每行在开工时就地写入工程范围。第一批依次交付稳定拾取键、已安装内容发现、确定性双向 wireId 表、两端目录协商；未完成全链映射前不对旧端开放新编号。第三批按下列 #1931 衔接约束和前序依赖串行交付。

### 第一批：核心底座（严格串行，保持 C）

- [x] PR01 — #1933 / PR #1934 已合并同步。`CompatApi.RegisterPickup` 将同一键分别解析为主机 900 / 客机 901；离线 33/33，固定 900 变异实败 2 项。全编 663 源 0 错、48 警无新增；静核无产品阻断。未改线上包、未实机。
- [x] PR02 — #1935 / PR #1936 已合并同步。按原生槽位和 EncounterGuid 建目录，显式注册优先但仍参与 GUID 判重；首候选交叉注册反例实败，修订后 17/17、PR01 回归 33/33、允许重复的变异实败 2 项。664 源 0 错、48 警无新增；未实机。
- [x] PR03 — #1937 / PR #1938 已合并同步。688 个原版槽保留原号、136 个空槽不直通，外部键占 824–65534。离线 14/14、反序变异实败 2 项，PR02 回归 17/17；首候选超容量反复建表已复现并修复。665 源 0 错、48 警无新增；业务包尚不启用，未实机。
- [x] PR04 — #1939 / PR #1940 已合并同步。外部或缺槽目录在 Hello / 分座回执追加两个 64 位兼容摘要；完整原版保持 64/52 B。旧 383 短握手不能证明无未声明的附加被动。周期维护只重发已验证席位。PR10 前不放行异布局；握手 73/73、映射 19/19、忽略布局负控双端均检出。666 源 0 错、48 警无新增；未实机。

### 第二批：全链引用映射与联机持久化（PR04 后；按序交付，PR05–08 彼此独立）

- [ ] PR05 — #1941，地面消息（掉落、定义、结算、出售）的主物品及合枪引用双向映射；既有磁盘装备编码不改。旧 journal 内的原始网络 datagram 不得当新 wireId 重放；含外部引用的记录须在网络格式中标识，完整持久化迁移留 PR09。
- [ ] PR06 — 武器姿态、定义与射击所用的枪引用；影子机偶只实例化已声明安全的外部枪，未命中不取同号本地 prefab。枪声停发子项不单验音效。
- [ ] PR07 — 背包、生命状态、主动/被动道具的装备引用；收端用本地物品执行原有权限检查。
- [ ] PR08 — 商店、NPC 奖励及世界交互上下行的拾取引用；交易序号、货币数量与物品编号分域。
- [ ] PR09 — 联机检查点、个人 journal、待重发操作保存稳定身份；恢复时重建本地引用并识别旧格式。
- [ ] PR10 — 核完同一物品到各业务出口的引用后，才解除 PR04 的同布局限制；本批统一合升至 **C+1**，隔离双开验收。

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

每票单独分支/worktree，独立类配最薄接线。分别记录基线或破坏性负控的预期失败、候选离线正负控与越界/伪造输入拒收、同一安装引用全仓编译（0 错误、相对基线 0 新增警告）。独立静核 C# 5、热路径分配及双端边界；静核不算动态测试。逐提交安全检查、正常 PR 合入、核对 NAS、更新票面并勾本表，再进入下一票。离线 CLR、反编译契约、Unity 实机、真实 Steam 联机四者分列；未运行即未验。遇到冲突先保留失败证据，自行修订并重验；无证不勾。PR10、PR24 及关键视觉 PR 用隔离存档、正式目录只读校验的同机双开探针。960×540 主机左上、客机左下，静音；逐图核实，记录双端 PASS、异常计数、同步指标、相同场景基线与候选 P50/P95。公网 Steam 不在该验收范围。
