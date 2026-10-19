# #238 GunNut_Chain 甩链锤 驱动核查（A 端）

- 票：Gitea #238「GunNut_Chain 甩链锤时客机稳定卡顿」，父票 #23。
- 状态：**驱动已落盘并验证（driver `6BABE66F…`/config `A7E67B56…`）；v4 原生重跑 wrapper 通过（`NATIVE_OBSERVED_REVIEW_REQUIRED`、`issueClosureEligible=false`）：双端 26/26 checks、attacks 10/10、10 攻各 9 链弹+5 链锤弹、客机 10 窗各 14 发、unbound=0、交叉表 100% 匹配。夹具未复现票面 450+250+250 三连帧；post-load 观测到双端周期性 ~100~127ms GC 单帧停顿（详见 v4 段）。本文件回答 5 个核查问题并记录核对值，不充当性能/关闭验收。**
- 现象（#238 正文与 3 条评论）：客机约每 6.7s 出现 ~450ms + 250ms + 250ms 的三连超 100ms 帧，与主机链锤（chain-ball）弹丸出现/消失对齐；M 轮已修正“冻结副本会跑 AI/本地建弹”的旧归因，现象本身仍未解释。
- 实机授权：`docs/current/NATIVE_TEST_AUTHORIZATION.md`（用户 2026-10-15 长期授权）；本驱动不新增产品行为，不改正式角色配置，只在夹具内运行原版脚本并记录读数。

## 输入身份（本次核对对象）

| 文件 | SHA256 | 说明 |
| --- | --- | --- |
| `tests/RealPlayChainGunnerInstance.cs` | `6BABE66F4BD8A3C3F295121DFC5D2B534B3851671EEDF93D26E97C177FCE7B0C` | 驱动（2692 行，含 baseline 后两处修复） |
| `tests/projectile-instances/chaingunner-chain-spin.json` | `96604531305FEF82C2C9F11D9A136BF0A66A3C1722D79A4AD64C34C3F1534D06` | 实例配置（观察窗口 90s，首跑前固定） |
| `decompiled/GunNutSpin1.cs` | `93F711D0A20106F03C791D2E22F70B74E81CBB71849D60B56A593C53010F204E` | 被测量原版实现（只读证据，不入 Git） |
| `tests/test_chaingunner_chain_spin_native.ps1` | `A522ADA717827C699015EC314ABFDF3CE09786115092AB9502D6FE7365737FA4` | 验收包装脚本（B 所有） |
| `tests/run_real_play_probe.ps1` | `797CE269CEBB8016CA65682C6984D611836BF80DDA7EA4647CEB823BD6AB8EBC` | 原生 runner（B 所有） |
| `docs/current/GOAL_TICKET_ROUND_20261019M-chain-gunner.md` | `5EC523C5BED6DAEC4E43D7E9D3A3658D0F0A9DBA3057554A83EB799253FD4085` | 契约 |
| `docs/current/NATIVE_TEST_AUTHORIZATION.md` | `8B0510D859C70D1CCC9A0DD21E622443EE489673B750C2BA1CEED023E39EE9AC` | 实机授权 |

## 核查结论（5 问）

### Q1 预制体身份：运行时用名字 + GUID 双证，历史 GUID 只做交叉核对

- **做法**：不读任何离线 ID 表当权威。运行时遍历 `EnemyDatabase.Instance.Entries`，对每个条目 `GetPrefab<AIActor>()` 真加载预制体，要求 `bulletBank + healthHaver + behaviorSpeculator` 齐备（`tests/RealPlayChainGunnerInstance.cs:413` `DiscoverChainGunnerActor`）。命中条件不是名字，而是 Q2 的“预制体自己配置的攻击行为能解析出 GunNutSpin1”。命中项按 `entry.name` 序挑唯一一个，要求恰好 1 个，随后发布 `entry.name`、`entry.myGuid`、`prefab.name`、`prefab.EnemyGuid` 四元组（`tests/RealPlayChainGunnerInstance.cs:2407-2411`）。
- **双证**：`objectExists` 组断言 `entry.myGuid == prefab.EnemyGuid`（`:1860-1864`），并发布 `historicalGuidCrossCheck = 463d16121f884984abe759de38418e48` 与 `guidMatchesHistorical` 布尔（`:2407-2408`）。历史 GUID 只来自历史原生日志汇总（[enemy-native-presence-inventory-20261019.md](docs/current/enemy-native-presence-inventory-20261019.md):101、:297、:457），**只作交叉核对，绝不作发现键**。
- **运行时如何验证**：原生跑后看 evidence 的 `matchedEntry/matchedEntryGuid/prefabName/prefabGuid/historicalGuidCrossCheck/guidMatchesHistorical`；`guidMatchesHistorical=true` 说明与历史读数是同一实体，`false` 也必须如实记录并解释（不阻断测试，因为发现键不是 GUID）。
- **失败分类**：0 个命中或多于 1 个候选 → `FAIL_HARNESS`（`:443-477`）；真跑后 GUID 不一致但不是发现键 → 记录事实，不判产品失败。

### Q2 配置的攻击行为 → GunNutSpin1 选择器解析

- **原版身份**：`decompiled/GunNutSpin1.cs:8` `[InspectorDropdownName("GunNut/ChainSpin1")]`，类名 `GunNutSpin1`。配置里记录的 `source_strings/source_members` 已绑定该文件与 SHA256。
- **做法**：读取预制体 `behaviorSpeculator.AttackBehaviors`，同时下钻 `AttackBehaviorGroup.AttackBehaviors[j].Behavior`；对 `ShootBehavior.BulletScript` / `ShootGunBehavior.BulletScript` 调 `BulletScriptSelector.CreateInstance()`，**按真实实例类型**判 `== typeof(GunNutSpin1)`，不按字符串名（`tests/RealPlayChainGunnerInstance.cs:358-411`）。取到的 selector 与来源路径（如 `AttackBehaviors[3].BulletScript`）原样发布（`:2409-2416` 的 `selectorSource/selectorMatches`）。
- **运行时如何验证**：evidence `selectorSource` 必须指到预制体自己的行为字段；`selectorMatches==1`；随后每次攻击的 `attachmentDetail`/`bullets[]` 必须出现真实的 9 链弹 + 5 链锤弹（Q3），证明 selector 不是“解析出来但没跑”。
- **合法替代**：没有。0 命中（预制体没有配置该脚本）或多命中（同一预制体配了多处）都判 `FAIL_HARNESS` 并发布扫描清单 `bankScan`，不拿近似敌人、不手写脚本、不伪造预制体。
- **失败分类**：0/multi → `FAIL_HARNESS`；解析成功但原生跑不出子弹 → 才是 `FAIL_NATIVE`。

### Q3 弹丸 bank key `link` / `ball` / `ball_trail` 的运行时核对

- **原版出处**：`decompiled/GunNutSpin1.cs:19-25` `SpinBullet` 的 `base((!isBall) ? "link" : "ball")`；`:72-76` `BolasBullet` 的 `base((!isBall) ? "link" : "ball_trail")`；`:47-51` 甩链一次 Fire 5 发（-2/+2 为 `isBall:true` → `ball_trail`，-1/0/+1 为 `isBall:false` → `link`），`:136` 初始 9 发中 `i==8` 为 `ball`、其余 8 发为 `link`，`:97` `NumBullets = 9`。
- **做法**：在**真正 spawn 出来的 actor** 的 `AIBulletBank.Bullets` 上逐项读 `Name/BulletObject`，要求 `link`、`ball`、`ball_trail` 都存在且 `BulletObject != null`，否则 `FAIL_HARNESS`（`tests/RealPlayChainGunnerInstance.cs:494-530`）；发布全部 `bankKeys` 与三个布尔（`:2415-2419`）。
- **运行时如何验证（行为级，不只读表）**：`AIBulletBank.OnBulletSpawned` 钩子对每颗真子弹记录 `bullet.BankName`、解析出的预制体名、worldId 与 tick（`OnChainGunnerSpawned`，`:1164-1246`）；`objectExists` 组断言每次攻击 `spinCount>=9 && linkCount>=8 && ballCount>=1`、至少一次 `bolasCount==5 && bolasLinkCount==3 && bolasBallTrailCount==2`（`:1884-1916`）。证据 `bankKeys/hasLink/hasBall/hasBallTrail` 是静态核对，`bullets[]` 与每攻击计数是**实际 Fire 出来的 key** 核对，两者都在。
- **失败分类**：bank 缺 key / BulletObject 为空 → `FAIL_HARNESS`（否则原版 Fire 只会产生 Missing-bank-entry 报错，测的不是原版行为）；key 齐备但实跑计数不符 → `FAIL_NATIVE`。

### Q4 `CanThrowBolas` 三个门槛的运行时取值与取法

- **原版门槛**（`decompiled/GunNutSpin1.cs:194-209`）：①角色过去关且当前角色不是 Bullet → false；② `TIMES_REACHED_CATACOMBS <= 0` 且 `QueryEncounterable(encounterTrackable) < 15` → false；③ `ParentRoom.GetActiveEnemiesCount(RoomClear) >= 2` → false。决策在 `base.Tick == 30`（`:144-147` `CanThrowBolas()` → `StartBolasTell()`），`base.Tick == 120` 置 `ShouldThrowBolas`（`:148-151`）。
- **做法**：驱动**不重实现**判定，只读三个输入并发布，让原版脚本自己判：`ReadGateInputs` 读 `CurrentLevelOverrideState`、`PrimaryPlayer.characterIdentity`、`GetPlayerStatValue(TIMES_REACHED_CATACOMBS)`、`QueryEncounterable`、`ParentRoom.GetActiveEnemiesCount`（`tests/RealPlayChainGunnerInstance.cs:609-641`）；`GateMirror` 只用于预判和 evidence 发布（`:560-606`）。原版的真实决策用 `Bullet.DoTick` postfix 在 tick 31/121 读 `IsTellingBolas/ShouldThrowBolas`（`:335-355`），并核对随后是否真的出现 5 发链锤弹。
- **stats 门槛的构造（仅本会话、仅夹具）**：若只是②失败且房间/过去关正常，用游戏自己的 `GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_REACHED_CATACOMBS, +1)` 抬到满足值；发布 `timesReachedCatacombsBefore/After`、`gateOverrideApplied`，teardown 用 `-1` 还原并发布（`:643-680`）。**不改真实存档**：session 统计只存在于本次运行；不伪造历史文件。
- **不伪造的门槛**：过去关或房间门槛为 false 时**不构造**，发布 `canThrowBolasReason` 并判 `FAIL_HARNESS`（`:665`、`:1143-1147`），链锤分支记为未观测，绝不写成通过。
- **运行时如何验证**：evidence `canThrowBolas / canThrowBolasReason / canThrowBolasInputs{...} / bolasThrows / bolasCount`，以及每攻击 `isTellingBolas/shouldThrowBolas` 与真实 `bolasCount`。若决策为 true 而 5 发未出现，是 `FAIL_NATIVE`（原版行为异常），不是 harness。

### Q5 触发方式：脚本根驱动（已获 Lead 批准），明确非自然 AI 选招

- **做法**：关闭被测 actor 的 `behaviorSpeculator`/`aiShooter`（不让原版 AI 选招、走位、射程检查干扰 N=10 可重复性），在**被匹配行为自己的 `ShootPoint`** 上挂 `BulletScriptSource`，`BulletManager = 真 actor 的真 AIBulletBank`、`BulletScript = 预制体自己配置的 selector`，调 `Initialize()`（`tests/RealPlayChainGunnerInstance.cs:1048-1147`）。这与 `decompiled/ShootBehavior.cs:644-655` 的 `SpawnProjectiles()` 用的是同一个组件、同一 transform、同一 bank 路径。
- **节拍不是编的**：每次原版根真正结束后，等该行为自己序列化的 `Cooldown` 加它自己的方差公式 `Random.Range(-CooldownVariance,+CooldownVariance)`（`BasicAttackBehavior.UpdateCooldowns`），发布读到的 `cooldownSeconds/cooldownVariance/cooldownSource` 与每攻击实际等待（`:533-557`、`:1011-1022`）。一次攻击 = 原版脚本自己的 192 次循环 + 结束 DoTick，断言 `endTick - startTick >= 192`（`:1888-1890`）。
- **边界写法**：evidence `boundary` 明文写“Non-natural AI trigger: behaviorSpeculator is off ... never claims normal attack selection”（`:2493-2497`）；配置 `tests/projectile-instances/chaingunner-chain-spin.json:119` 同样冻结该边界。**不声称**自然选招、不改低产品 cooldown、不减弹丸、不改攻击列表。
- **客机不驱动**：B 端只观测产品的 `remoteProjectiles`（按 worldId）与冻结的 `EtgmEnemy_*` 副本，从不本地跑脚本（`objectExists` 断言 `localRootsObserved == 0`，`:1919-1921`）；攻击窗口按冻结规则 `238-chain-gunner-client-v1` 由复制弹丸爆发重建（`:1435-1533`、evidence `windowRuleVersion/windowRule`）。
- **为什么需要**：N=10 次完整攻击要在 90s 窗口内可重复；自然 AI 的加权选招/移动/射程会让次数不可控，无法把“客机卡帧”与“这次到底打没打链锤”对齐。脚本根驱动保证测的仍是原版脚本 + 原版 bank + 原版 bullets。

## 原生 baseline（2026-10-19 D 首次跑，pre-fix；只作核对，不是验收）

D 的第一轮原生 baseline（`build/238-chaingunner-baseline-20261019-2221`，产品 `9D2FA938…`，冻结输入 v1）完成了双端 90s 窗口；wrapper 因 **驱动自身的 2 个观测/初始化缺陷** 判 `FAIL_NATIVE`（不是产品失败）。两处已按 Lead 批准修复（driver `6BABE66F…`），下面的数字是 pre-fix baseline 的核对值，**不充当验收**。

- Q1 身份（运行时）：唯一命中 `GunNut_Chain`，`entry.myGuid == prefab.EnemyGuid == 463d16121f884984abe759de38418e48`，与历史 GUID 一致（双证成立）。
- Q2 selector（运行时）：`AttackBehaviors[0].AttackBehaviors[0].Behavior.BulletScript`，`selectorMatches=1`（扫描 257 个 EnemyDatabase 条目、1 个命中）。
- Q3 bank keys（运行时）：`bankKeys=[link, ball, ball_trail]` 且 BulletObject 非空、`childAnimatorPresent=true`；10 攻每攻实跑 9 链弹（8 link + 1 ball）+ 5 链锤弹（3 link + 2 ball_trail），`bullets[]` 140 条 = 10×14。
- Q4 CanThrowBolas（运行时）：`levelOverrideState=0`、`TIMES_REACHED_CATACOMBS=636`（>0）、`QueryEncounterable=1736`、房间活动敌数=1 ⇒ 原版门槛打开，`gateOverrideApplied=false`（**未用 stats 覆盖**）；`bolasThrows=10/10`、每攻 `bolasCount=5`。
- Q5 触发（运行时）：10 攻全部完成（首攻 start≈38.75s，phase2Start=38.7496）；每攻 `endTick-startTick≈193`、`spin=9/link=8/ball=1`、`bolas=5/3/2`；实读 `Cooldown=1.5s、CooldownVariance=0`（节拍非编造，90s 窗口充足）。
- 夹具：`fixtureHealth 20/true/true/1/[20]`；arena 双端 layout `64540A3B`、roomIndex 0、identity 一致；`frameRows=18600`、`frameDrops=0`；双端 createObserver installed。
- baseline 暴露的 2 个驱动缺陷（已修，证据字段不变）：① 攻击结束处用 `finished.IsTellingBolas` 覆盖采样值，而 `WasThrown()` 会把它复位为 false ⇒ A 两个 objectExists 假失败（真实 bolas 每攻 5 发已证明甩出）。② setup 期 `BulletScriptSource.Start()` 自动 Initialize 多起一个 root，其 9 发初始链弹（host worldIds 10..18）被产品复制到客机且不属于任何 attack manifest ⇒ B `unbound=9`。修复：decision 标志改为在 root 为 true 时 latch、删除结束覆盖；source 创建即 `enabled=false`、首攻前 `enabled=true` 并在同一调用栈 Initialize；新增 `rootsSeen==attacksStarted && unboundSpawns==0` 断言。
- 性能（pre-fix baseline，**不是验收**；D 独立复算）：A 攻击窗 >100ms 12 帧、B 13 帧，max 116.8/128.6ms，全部为 GC 增量帧（gc0/gc1/gc2 各 +1）；whole-run gc0=gc1=gc2=51 次。只说明 baseline 环境，修复后重跑才是结论来源。
- 引用边界：D 复算 cross `matchedFrames 18600(A)/18800(B)`、`framesOverTolerance=0` 证明交叉表时间基修复有效；但 baseline 是 FAIL_NATIVE，不能写成性能通过。

### 修复后 v2 重跑（2026-10-19，driver `6BABE66F…` + config `A7E67B56…`，freeze v2）

- run：`build/238-chaingunner-baseline-v2-20261019-2235`；wrapper 仍判 FAIL_NATIVE，但原因已不是驱动语义：
- 双端 evidence 原文：`validated=true/passed=true/harnessFailed=false`、checks **26/26 全过（0 failed）**、`attacksCompleted 10/10`、A `rootsSeen=10`/`unboundSpawns=0`、B `unbound=0`、A/B `frameRows 18138/18072`、`frameDrops=0`；两处修复生效。
- wrapper 报错原文：`Peer A published 5 conclusion group(s) instead of the required four.` 根因是 `conclusions` 的 `Dictionary<string,object>` 被 FullSerializer 附加了 `"$type"` 元数据键（4 个语义组 + `$type` = 5 个 PSObject 属性）；`test_chaingunner_chain_spin_native.ps1:148-149` 对 PSObject.Properties 直接计数且未过滤 `$` 前缀。Lead 裁决为 wrapper（B）侧解析修复，driver/config 保持冻结不变；freeze v3 + D 重跑后进行验收，analyzer 在 v2 因 Assert-Peer 提前抛出而未执行。

### v3 重跑（2026-10-19，wrapper `B72D3A78…`，driver/config 不变）

- run：`build/238-chaingunner-baseline-v3-20261019-2242`；wrapper 仍判 FAIL_NATIVE，peer evidence 继续全绿：
  - A：`validated=true/passed=true/harnessFailed=false`、26/26 checks、`attacksCompleted=10`、`frameRows=18055`、`frameDrops=0`；
  - B：同上 26/26、`attacksCompleted=10`、`frameRows=18335`、`frameDrops=0`；analyzer 仍未执行（Assert-Peer 先抛）。
- wrapper 报错原文：`Peer A completed 10 attack(s) instead of the requested          .`（requested 后是 10 个空格）。
- 根因（wrapper，纯 B 侧）：`test_chaingunner_chain_spin_native.ps1:163` 的局部数组变量 `$attacks` 与脚本参数 `$Attacks`（第 24 行，[int]$Attacks=10）**PowerShell 变量名大小写不敏感而冲突**，函数内 `$attacks` 遮蔽了参数；于是 :164 的 `[int]$Peer.attacksCompleted -ne $Attacks` 变成与 10 元数组比较恒为真，报错里 `$Attacks` 插值成 10 个攻击行对象（每个 ToString 为空 ⇒ 10 个空格）。已由 D 复现、Lead 裁定为 wrapper bug；修法=把局部 `$attacks` 改名为 `$attackRows`（不动任何比较语义）。
- 结论：driver/config 无问题，两处修复后的 peer 语义连续两轮全绿；等待 wrapper v4 + D 重跑后进入 analyzer。

### v4 重跑（2026-10-19，freeze v4：wrapper `F797B77F…`，driver/config 不变）——**wrapper 通过**

- run：`build/238-chaingunner-baseline-v4-20261019-2251`；wrapper `status=NATIVE_OBSERVED_REVIEW_REQUIRED`（`issueClosureEligible=false`，观察完成待人工审查，非自动关票）；`childExit=0`、`remainingGamePids=[]`、无 save-audit 失败；analysis `build/.../analysis/chaingunner-analysis.json`（SHA256=`1E4D72439572F7532CB511474C95DD96DCD4970680AD912C67BD0FC460D8973B`）。
- 双端 peer evidence：`validated=true/passed=true/harnessFailed=false`、**26/26 checks 全过**、`attacksCompleted 10/10`；A `rootsSeen=10`、`unboundSpawns=0`、`frameRows=18734`、`frameDrops=0`；B `rootsSeen=0`、`unbound=0`、`frameRows=18818`、`frameDrops=0`。
- 攻击本体（A 实测）：10 攻全部 `spinCount=9`（8 link+1 ball）、`bolasCount=5`（3 link+2 ball_trail）、`endTick-startTick=193`、每攻 14 个真实 worldId；**每攻 `isTellingBolas=true`、`shouldThrowBolas=true`**（修复 1 的证据），`bolasThrows=10`；B 侧 10 个复制窗口各 `received=14`、endTick 193；A/B 窗口逐攻对齐。
- 夹具/观察器：fixture health `20/true/true/1/[20]` 双端；arena 双端 `layoutHash=64540A3B`、`roomIndex=0`、identity `T00ARENA33 guid=etgm-arena33-g138-77c98dcc6f820dcc roomId=1900348985`；createObserver 4 点全装、frameRows 18312/18431、eventRows 140/280、drops 0；overhead 声明为 read-only Harmony（夹具开销，不计入产品时间）。
- 交叉表（分析器）：A `matchedFrames=18734/18734`、`maxAbsMsDiff=0.0005ms`；B `matchedFrames=18818/18818`、`maxAbsMsDiff=0.0ms`；`framesOverTolerance=0` 双端；phase2/3 行完整。
- 性能（analysis 只读值，**不是验收判断**）：post-load 阶段双端均**没有 >250ms 帧**；>100ms 帧全部是 `gc0Delta=gc1Delta=gc2Delta=1` 的 GC 帧：A 36 帧（max 135.1ms，出现在 tail）、B 39 帧（max 124.1ms，出现在 between_attacks）；attack 窗口内 A first 2/repeat 11（max 115.7/127.1ms）、B first 1/repeat 9（max 106.2/123.7ms）；tail 46s 空闲期 A 18/B 20。whole-run 最大 A 3327.4ms/B 4043.5ms 都是 `loading=true` 的加载帧（prep_load），不是链锤战斗帧。间隔上双端约每 2.4~2.5s 出现一次 100~127ms 的 GC 停顿。
- **与 #238 现象的关系（只陈述证据）**：本夹具复现了真实 10 次链锤攻击与客机弹丸复制（每窗 14 发、逐攻对齐），但**没有复现**票面描述的“客机约每 6.7s 出现 450+250+250ms 三连帧”：post-load 无 >250ms 帧、无三连；观察到的是双端同步的周期性 GC 单帧停顿（100~127ms）。这是夹具观测事实；#238 是否关闭、是否把周期性 GC 停顿另立性能问题，由 Lead/用户按证据决定，本文件不宣称性能通过。
- 两处驱动修复的验证结果：decision 标志 10/10 攻击为 true（不再被结束覆盖）；A `rootsSeen=10=attacksStarted`、`unboundSpawns=0`，B `unbound=0`（不再有自动多起的 orphan root）。

- **run4 冻结身份复核（只读）**：`build/238-chaingunner-baseline-v4-20261019-2251/native/source-hashes.json`（SHA256=`113216068349ABEBBB63C6B86CB99378292E9AD3DA4CB66CF568A178E678DB86`）：
  `RealPlayChainGunnerInstance.cs = 6BABE66F4BD8A3C3F295121DFC5D2B534B3851671EEDF93D26E97C177FCE7B0C`、
  `projectile-instance.json = A7E67B561E0681C0A7D8B9295166B6E6EBBBD4064E1E9E5BC5B8CF8A483D3FEA`，
  与 doc 上表 final driver/config **逐一相等**；同文件的 `RealPlayProbe.cs=1E6384B9…8D9E95F2`、`RealPlayProjectileInstanceArena.cs=E5931765…FC0E8AE2` 也与冻结 inputs 一致。driver/config 最终 SHA 在 run2→run3→run4 三轮中未变。

### run1–run4 对比（同一 driver/config 语义下的收敛过程）

| run | 输入 | wrapper | peer evidence | 失败归因 |
| --- | --- | --- | --- | --- |
| run1 baseline（pre-fix） | driver `2D876F1D…` | FAIL_NATIVE | A 2 个 objectExists 假失败；B `unbound=9`（worldIds 10..18） | 驱动 2 个观测/初始化缺陷（结束覆盖复位值；source.Start 自动多起 root） |
| run2（v2） | driver `6BABE66F…` | FAIL_NATIVE | A/B 26/26 checks 全过、attacks 10/10、unbound=0 | wrapper 把 conclusions 的 `$type` 计成第 5 组 |
| run3（v3） | 同上 | FAIL_NATIVE | A/B 26/26 全过 | wrapper 局部 `$attacks` 遮蔽参数 `$Attacks`（大小写不敏感） |
| run4（v4） | 同上 + wrapper `F797B77F…` | **NATIVE_OBSERVED_REVIEW_REQUIRED（PASS）** | A/B 26/26、attacks 10/10、A roots 10/unboundSpawns 0、B unbound 0、cross 18734/18818 全匹配 | 无（进入人工审查；`issueClosureEligible=false`） |

## 编译与命令证据（离线 compile-only）

```
pwsh -NoProfile -File tests/run_real_play_probe.ps1 -ProjectileInstance chaingunner-chain-spin \
  -ProjectileInstanceArena -ProjectileCount 10 -ProjectileSeconds 90 -ProjectileObservation Performance \
  -ProjectileFrameRate 60 \
  -ProductPath local/issue4-20261019-215218725-4944d2f2/EtgMultiplayerMod.dll \
  -OutputDirectory build/a-driver-compile3-20261019-2235 -SaveProtectionWaived
```

- 我的 run：exit 0，无 error（仅 warning：未用字段）；`result.json` `status=COMPILE_ONLY`、`launched=0`；stdout 末尾 `COMPILE-ONLY NOT-LAUNCHED`、`EXPERIENCE_REPORT ...`。**无游戏进程**。
- B 独立复跑（驱动 SHA `819C8A10…` + config `640F846D…` + B 的 probe）：exit=0，error CS=0，同样 `COMPILE-ONLY NOT-LAUNCHED`（`build/chaingunner-compile-20261019-221040`）。
- **交叉表口径修复后的 A 复跑**（驱动 `2D876F1D…` + config `96604531…`）：`build/a-driver-compile2-20261019-2225`，exit 0，无 error CS，stdout `RUN …` / `COMPILE-ONLY NOT-LAUNCHED` / `EXPERIENCE_REPORT …`。
- **baseline 两处修复后的 A 复跑**（驱动 `6BABE66F…` + 编译时 config `96604531…`，产品 `9D2FA938…`）：`build/a-driver-compile3-20261019-2235`，exit 0、无 error CS、`COMPILE-ONLY NOT-LAUNCHED`；`result.json` `status=COMPILE_ONLY`、`launched=0`、`case=96604531…`（之后 config 仅 driver_sha256/说明改为 `A7E67B56…`，B 会在 freeze v2 用最终 config 再跑一次 compile-only）。该目录已在回执核对后删除。**无游戏进程**。
- 说明：第一次 run 冻结的 config 是改备注前的 `0270415…`；之后 config 只改备注/90s/driver_sha256。B 复跑覆盖 `819C8A10…`+config 90s；交叉表 rebase 修复（见下）由 A 复跑覆盖，B 将在冻结前再复跑一次。
- **冻结输入**（B 产出，`build/chaingunner-freeze-20261019-221819/freeze-inputs.json` + `.md`）：wrapper=`4F3F831D070BF1C62BC94A05E13A2E7A2094FF14EB90C55748AFEA86F62B2EC7`、runner=`797CE269CEBB8016CA65682C6984D611836BF80DDA7EA4647CEB823BD6AB8EBC`、analyzer=`B5643D2DCEE68759D209BC912B872ECFC0472168890FE8E8110E6896F2470661`、probe=`1E6384B924FED5F9C8FBFAC772A99C4AE9C30D0BD1B66FBF150F622F8D9E95F2`、arena=`E59317659A6E1C0374253F7601601D6150B11BAF4907F225E43F358DFC0E8AE2`；driver/config 即本文件上表 final。final compile-only=`build/chaingunner-compile-20261019-221726`（exit=0/error CS=0），options 129/0。产品候选 `9D2FA938…`（`local/issue4-20261019-215218725-4944d2f2`）。原生跑由 D 用这组输入执行（v1 已因 driver 修复作废，等 B 用 driver `6BABE66F…` + config `A7E67B56…` 重出 freeze-inputs v2 后再由 D 重跑）。
- **交叉表 seconds 口径**（冻结前修复）：`analyze_chaingunner_frames.py` 按 `absolute = evidence.phase2StartSeconds + row.seconds` 且用 frame 号与主表对齐（差 >0.05s 不算 matched）。共享采样器把 `frame.seconds` 存为“采样时刻 - projectileCaseStarted”，因此驱动在写 `chaingunner-frames.tsv` 时统一减去 `phase2Start - caseStart`，使 phase1 行为负值、phase2/3 行相对 phase2 起点；否则 matchedFrames 会恒为 0、包装脚本必然判失败。

## 运行时落点核对（baseline 已给出 pre-fix 值；重跑后按此核对）

| 核查点 | evidence 字段 | 判 FAIL_HARNESS 的条件 |
| --- | --- | --- |
| 预制体身份 | `matchedEntry/matchedEntryGuid/prefabName/prefabGuid/guidMatchesHistorical` | 0 或多候选、无 bank/healthHaver/behaviorSpeculator |
| selector 解析 | `selectorSource/selectorMatches` | 0 或多于 1 个配置 selector 解析成 GunNutSpin1 |
| bank key | `bankKeys/hasLink/hasBall/hasBallTrail` | 缺 key 或 BulletObject 为空 |
| CanThrowBolas | `canThrowBolas/canThrowBolasReason/canThrowBolasInputs/bolasThrows/bolasCount` | 过去关/房间门槛为 false 且未构造（stats 门槛允许夹具内 +1 并还原） |
| 窗口/次数 | `attacksCompleted/attacks[]/windowSeconds/phase2StartSeconds` | 攻击未在窗口内完成、manifest 缺失、窗口数 != 10、帧表溢出 |
| 观察器 | `createObserverInstalled/createObserverPoints/createObserverFrameRows/createObserverEventRows` | 三个核心点未装（defer 缺失仅置 `createObserverDeferCountAvailable=false`，不判失败） |
| 夹具/场景 | `fixtureHealthMaximum/Adjusted/Restored/Observed/arena*` | 血量未抬到 20/未还原、arena 身份/入口未成立 |
| 产品行为异常 | `attacks[].spinCount/bolasCount/endTick`、`checks` | 脚本真跑了但计数/shape 不符 → `FAIL_NATIVE`，不是 harness |

## 未覆盖与边界（诚实记录）

- **本文件不是原生结果**：baseline/run4 的运行时数值见上；性能与关闭结论由包装脚本/分析器产出。run4 已通过 wrapper，但状态是 `NATIVE_OBSERVED_REVIEW_REQUIRED`、`issueClosureEligible=false`（观察完成待人工审查），不得写成“性能通过/票已关闭”；pre-fix baseline 也不得当作通过。
- **非自然触发**：不覆盖原版 AI 选招、走位、射程、目标切换对表现/同步的影响；这些属于自然 AI 观察，不在本夹具范围。
- **客机窗口是重建不是原版时钟**：客机不跑脚本，窗口由复制弹丸爆发按冻结规则重建；`clockJoinResidualMs` 发布主机→客机时钟残差。
- **子动画通道（#159）**：链锤 ChildAnimator 的无同步问题由 #159 负责；本夹具只记录主机/副本实际发生的事，不判该通道。
- **stats 门槛构造**只在本会话/夹具内，发布改动前后值并还原；不改存档、不改角色配置、不取消伤害/碰撞/权限。
- **性能结论**归包装脚本/分析器（primary `frame-times.tsv`）；驱动只发布绝对攻击窗口与交叉表 `chaingunner-frames.tsv`，两者不混算。
- **观察窗口 90s**：runner `-ProjectileSeconds` 上限，由 Lead 在首跑前固定、不按结果调整；驱动自身 cap=300s。Cooldown 约 >6.2s 时 N=10 仍会 shortfall，按 FAIL_HARNESS 记录，不跑后改窗口。
- **交叉表与主表对齐**：cross 行只用于攻击窗口/相位/世界弹丸数与帧边界抽查，不并入主表分位数；对齐失败（matchedFrames<1 或 framesOverTolerance>0）由包装脚本判失败，不用 cross 冒充主口径。

## 下一步

1. freeze v4 已跑通、wrapper 通过并进入人工审查（`issueClosureEligible=false`）；#238 关闭/性能问题拆分由 Lead/用户按 v4 证据决定，驱动/config 保持冻结。
2. 后续若 Lead/用户要求把双端周期性 GC 停顿（约每 2.4~2.5s 一次、100~127ms、post-load 无 >250ms 帧；票面 450+250+250 三连未复现）另立性能问题，本夹具与 v4 数据可复用；驱动/config 保持冻结，不再改动。
3. 原生跑后把 Q1–Q5 的运行时实际值与失败/未覆盖项回填到本文件与 #238，不把“编译通过”写成“实机通过”。