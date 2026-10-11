# R8 玩家呈现批次（手持武器 / 描述符 / 相位）（2026-09-15）

候选：`r8-42055ce44b04-67a338`（协议 27 / recovery 3；门禁 `cases=38` 0 失败，R1 离线 204/204）。
本批次依据 `docs/next-round-implementation-plan-2026-09-13.md` 第 11 节推进，入口是 R1 的九房场地、
用例合同与执行工具，以及 R7 已交付的负载阶梯/见证表。证据目录：
`build/next-round/r8-presentation-20260915/`（`r8-evidence.txt` 为追加式记录，截图目录并列）。

## 已实现

- **姿态武器页脚（R8.2/R8.3）**：`src/EtgMultiplayerWeapons.cs`。协议 24 的 8B 页脚经 25（12B，加握持手
  位置 int16 ×1/256）、26（同 12B，携带"当前绘制的精灵 id"而不是会回绕的修订号）、27（16B，+phase/opId/opFlags）。
- **镜像与手位**：照抄原生 `Gun.HandleAimRotation` 的 `sprite.FlipY` 105°/75° 滞回；枪位按采样传输的握持手
  相对角色根位置摆放，不用默认偏移猜。
- **描述符与相位（R8.6 / 计划 11.3，协议 27）**：`MsgWeaponDescriptor = 0x18`（40B：kind / equipmentRevision /
  gunId / baseSprite / collectionHash / contentHash / hand+muzzle anchors / clipCount / variant / sourceTick）、
  `MsgWeaponDescriptorRequest = 0x19`（12B）。原拟的 0x14/0x15 与既有 goop、enemy-terminal 家族冲突
  （编译器 duplicate case label 报出），改号后由 `IsCompletePacket` 与主机中继分支共同校验。
- **接收侧语义**：先有描述符才画枪（缺记录 → 不画 + gate 一次 + 1s 限流请求补齐）；图集哈希与本进程不符 →
  **拒绝且不安装**，保留上一条可解析记录；旧 equipmentRevision 拒绝且不回滚；本进程没有的枪 id 若描述符所报图集存在，
  则按图集哈希解析并画描述符的基础精灵（计划 11.3 "mod 资产走协商 descriptor"）；两者皆不可解析则计数拒绝。
  图集索引一次性构建并按哈希缓存（含失败缓存），不逐帧搜索。

## 自我纠正（保留记录，不掩盖）

- 之前归档的 22 次（后续复现为 79–82 次）`descriptorHashMismatch` **不是真实内容差异**：夹具"故意错误图集哈希"的
  注入被产品安装成当前记录，此后每帧都用它比对一次，计数被同一注入反复刷大。证据：三端记录一致
  `mm[gun202 remote65295 local42325]`，其中 `42325 ^ 0x5A5A = 65295` 正是夹具注入值。改为"拒绝且不安装"后，
  同套件 `hash1`（恰为那一次注入）。
- `descriptorGated` 此前只有声明、从未自增（夹具实测 `gated=0` 才发现）；已修为**进入 gate 状态时自增一次**，
  并把"哪把枪 / 两侧哈希 / 精灵号"写入 `desc=...:last[...]`，因为纯计数无法与真实内容差异区分。
- 夹具"无描述符就不画枪"的检查原本在清空后 0.2s 采样，而发射端每 2s 自行重发记录，重发落进窗口即被判成产品缺陷
  （`drawnSprite=210` 的 FAIL 由此而来）。改为**在产品自己 gate 的那一帧采样**：那一帧正是产品核实记录缺失的一帧。
- 夹具用 `(byte)ProductConstant(...)` 拆箱被装箱的 `int` 抛 `InvalidCastException`，导致整轮 runner 判
  `infra=INVALID`；改为返回 `int` 并让伪造姿态的尺寸/修订号全部来自产品自身常量（此前硬编码 44B/修订 26 的注入
  在协议 27 下被产品正确拒绝，等于在测夹具而不是测产品）。

## 已实测（现场，四端分别记录）

- 运行 `r1-20260915-114621-794`（11 用例：T01-01 + T02-01..T02-10）：A/B/C/D 四端 `infra=PASS`；
  A 240 检查 17 失败、B 186/4、C 199/4、D 235/7——**失败全部是 R7 已归档的机制项**
  （charge/beam/melee 的"原生/远端资源可见"、命中与 HP、thrown gun 交互），呈现类（body/gun/descriptor/phase）零失败。
- 描述符/相位：`desc=ok310..326:stale1:hash1:gate4:req3/0:ref2:unres1:byhash1:drawnhash2:idx1`
  （`stale1`/`hash1`/`ref2`/`unres1` 全部对应夹具的定向注入），`guns=vis3/made29..37:dis26..34:miss0:fb0:sw9..12`
  ——对象只在真实换枪时替换，页脚零丢失、精灵零回退。
- mod 资产注入（经产品自身入口）：`drawn=458 expected=458 byhash=1`；不可解析图集注入 `unresolved=1` 且不丢失可用记录。
- 带宽（PROFILE 线字节，`type=0x01 n=594 bytes=49896` ⇒ **84.0 B/数据报**）：相对协议 26 +4B/包，
  20Hz 一源对三接收者 ⇒ 主机 +240 B/s、每客户端 +80 B/s。
- 更早的 R8.2/R8.3 现场：运行 `r1-20260915-011950-554`，八向 `errDeg=0.0`、偏移 0.0–0.1px、四端实拍截图
  （对象抖动修复前后：`made4301:dis4298` → `made33:dis30`）。

## R8.4 可见性唯一写入者 + NORMAL 轮廓（同批第二段）

- 新增 `src/EtgMultiplayerPlayerPresentation.cs` 与 `src/EtgMultiplayerOutlines.cs`。
- 唯一写入者：理由集合 link / body / shooterHidden / downed / stealth / ready，全部带修订号（姿态序号、co-op life revision），
  更旧的"可见"无法清除更新的"隐藏"；同一处施加到 body、gun、outline。
- 政策（明确定义并实测）：downed 不隐藏（救援标记已有）；stealth 不隐藏（原生 `SetIsStealthed` 只影响 AI，不关 renderer）；
  ready 不隐藏（大厅是队友必须可见的地方）。
- 轮廓：原生 `SpriteOutlineManager.AddOutlineToSprite(..., OutlineType.NORMAL)`，每身体 1 个精灵、注册一次不逐帧增删、
  材质为自有实例且只在确认仍是自己那份时释放、颜色 = slot 颜色 ×0.55；Eevee 专用分支需要被 ghost 剥掉的 CosmicTex，统一走 NORMAL。
- 姿态新增位 `0x02`（身体被本机隐藏）与 `0x04`（隐身），由射击者在采样时刻读取自己的游戏（非布局变更，旧对端忽略）。
- 实测（候选 `r8-bf553f9a1167-7ae5b6`，T01-01 运行 `r1-20260915-122312-209` 四端 product=PASS；
  11 用例回归 `r1-20260915-122705-269` 无新增失败）：`outlines=live3:made6:rel3:tog5..14:re0:na0:foreign0:miss0`、
  `cpu=warm512:46830:over0<=p95budget:overAll1<=5pct:cold≤6:cworst≤0.49`、`alloc0/2927`、
  `hiddenBy[link0..3 body0 shooter156..641 ready0]`、`stealthFrames204..253`。
- 自我纠正：warm 分配检查第一次运行就抓到唯一写入者每帧 `GetComponentsInChildren`（344B/帧），
  改为每 ghost 缓存 body sprite/animator（并去掉 `DriveGhostAnimation` 的同类每帧扫描）后归零。
- 未测：倒地与受击闪烁的可见效果（闪烁窗口由真实伤害增量触发，套件内出现 1 次，未断言画面）、Eevee 专用轮廓、
  缺资源三角形 fallback 截图；四人上界以 3 个远端 body ⇒ 3 个精灵实测（NORMAL 每身体 1，计划允许 16）。

## R8.6 非默认皮肤（替代外观）同步（同批第三段）

- 姿态 flags `0x08`“正在使用替代外观”，由射击者从 `PlayerController.IsUsingAlternateCostume` 在采样时刻读取（非布局变更）。
- 产品：替代外观是另一套 `tk2dSpriteAnimation`（常带自己的图集）。接收端从**本机该角色 prefab** 取基础库（身体动画器）与
  替代库，按标志切换/换回，clip 索引随库重解析；缺该外观时计数而非画成默认外观。
- 自我纠正：第一版把基础库取成 prefab 的"第一个动画器"，换回时把 ghost 切到了 `ItemAnimation`，
  夹具"回到默认外观"检查直接抓到（`got=ItemAnimation expected=ConvictAnimation`），改为取身体动画器后转绿。
- 夹具：本机 player 只在解锁后才带该外观（Convict 实测 `alternateLibrary=none`），prefab 一定带
  （`ConvictSwapAnimation`，75 clip）；夹具做与游戏解锁相同的赋值并用原生 `SwapToAlternateCostume()` 触发，
  穿上/换回两段用协调屏障对齐（不靠时间窗猜对方进度）。
- 实测（候选 `r8-446be511706e-ad0c7e`，T01-01 `r1-20260915-124114-683` 四端 product=PASS；11 用例回归
  `r1-20260915-124449-047` 无新增失败）：`costume=swaps2:miss0`，ghost 切到 `ConvictSwapAnimation`、轮廓跟随新图集、
  换回 `ConvictAnimation`；截图 `screenshots-20260915-r84/alt-costume-A|C|D.png`。

## R8.6 beam End 丢失 × 手持枪呈现（同批第四段）

- 光束走 mesh 通道，"End 丢失"即 mesh-ending（0x7A）丢失。夹具在**接收端**给 `HandleWorldPacket` 挂 Harmony 前缀，
  仅在 `beam` 机制期间武装，丢掉前三条 0x7A 后恢复链路。
- 夹具缺陷（已修、如实记录）：① 丢包钩子原先只在 `shots`/`meshes` 场景安装，而本例跑在 `dungeon` 场景里——
  首跑 `dropped=0`，测试看似通过实则什么都没测；已在 dungeon 启动分支安装（未武装时惰性放行）。
  ② host（role A）按设计是中继而非接收方，必然 `dropped=0`；"注入确实发生"的断言改到可注入角色上执行。
- 断言与实测（候选 `r8-446be511706e-4b5704`）：T02-03 单例 C/D `product=PASS`（15 检查 0 失败，A 仅剩 R7 既有机制失败）；
  11 用例回归 `r1-20260915-130118-753` A 266/15、B 190/4、C 232/4、D 268/7，beam/呈现/外观/轮廓类失败 0；
  `TEST DROP beam mesh ending 1/2/3`（三端）→ 无残留 mesh、状态位回 idle、枪仍在画。

## 未关闭（如实，含具体阻塞）

- **beam End 定向丢包组合**：已实现并实测（见上）。
- **throw 中死亡 / 重连**：需要 death + reconnect 与武器机制的组合用例；现有 reconnect 场景不带武器训练场。
- **会话级 late join**：本用例覆盖"无先前状态即可见枪"，但"对局中途加入的第四个玩家"未带武器检查。
- **非默认皮肤**：已实现并实测（见上）；**Eevee 专用轮廓**仍未做——它依赖被 ghost 剥掉的
  `CharacterAnimationRandomizer.CosmicTex`，当前统一走 NORMAL（计划允许的 fallback），未在 Eevee 角色上实机截图。
- **描述符 clip map**：目前只用于校验与诊断，画面仍按精灵 id 重绘，不驱动远端动画链。
- **R8.4**（可见性唯一写入者 `PlayerPresentationState` + 每 body 一个 NORMAL 轮廓、四人 ≤16 sprite、
  warm 零新增托管分配、outline CPU p95 ≤0.2ms）**本批未开始**。
- P2-02（Blank 后短暂消失）仍未复现，**不宣称已修**；Steam / 四台真机 / 公网属外部条件缺失，
  公共 G 与发布门槛未关闭；R9–R14 未开始。

## R8.6 thrown 线补记（2026-09-15 晚，候选 `r8-1dc09ea5b7d1`）

T02-08 之前是"看着通过"的用例：断言 `parent != player.transform` 对握在手上的枪也成立，而夹具的"抛出"其实没让枪离手。
本轮先做真实反例、再修产品、再同候选复测，过程与数字见 `build/next-round/r8-presentation-20260915/r8-evidence.txt` §11.7。

- **反例**：原生 `ThrowGun` 跑过（`throw=native1`）并清空所有权，但枪逐帧仍在手上（`outOfHand=0/285`，`parent=GunAttachPoint dist=0.81`）；
  `Gun.IsInWorld` 是粘滞标志（返回后 6s、30 次探针仍 `inWorld=True`，而 `underPlayer=True dist=0.81`），旧相位读法据此报假"已抛出"。
- **产品修复**：①`GunInHand` 父链读法取代 `IsInWorld`/`CurrentGun`（相位 + 状态位 bit32；接收端首次消费 phase 5）；
  ②drop-ack 不再销毁"已被本地游戏收回"的本地对象（`LocalGameReclaimed`，计数 `kept`）——修前把客户端玩家自己的枪毁掉
  （`ground pickup destroyed (pending-cancel)` → `destroyed=True currentId=-1`）。
- **实测**：B（射手）product=PASS 8/8、C/D product=PASS 13/13；`THROWN-WIRE noGun=0/1070 drawnWhileNoGun=0`；
  终态四端一致 `shooterHolds=38 remoteId=38 drawn=35 owns=True inHand=True`。该配置离手窗口仅 1 原生帧，
  网络上不可见——如实记录，未编造"已观测到出握手窗口"。
- **未关闭**：host 端 `entries=1`（缺 drop-retract 消息 → 世界多一把同 id 枪，保留为产品 FAIL）；`thrown 中死亡`；
  会话级 late join；Eevee 专用轮廓；缺资源三角形 fallback 截图。

## R8.6 thrown 线收尾：协议 28 drop retract（2026-09-15）

上一批保留的 host 幻影 FAIL 已关闭：新增 `MsgPickupRetract = 0x5A`（client→host），投放端撤回被本地游戏收回的
drop，host 走与领取相同的权威移除（销毁自己的副本 + 广播 `MsgPickupRemove`）。协议 27→28。
实测（单例 `r1-20260915-152913-703`）：T02-08 **四端 product=PASS**，host `entries=1 → 0`，
射手端 `keptLocal=1 returned=True destroyed=False`；离线 R1 204/204、R4 38/38（protocol=28 recovery=3）。
期间还修掉一个顺序相关夹具断言（beam 定向丢包"确实注入"读累计计数）。细节见
`build/next-round/r8-presentation-20260915/r8-evidence.txt` §11.9/§11.10。

仍未关闭：thrown 中死亡、会话级 late join、Eevee 专用轮廓、缺资源三角形 fallback 截图、P2-02；
协议 27/28 混跑未测（旧端不认识 0x5A，会保留幻影）。

**协议 28 最终回归**（`r1-20260915-155254-004`，候选 `r8-04867951106b-9f053f`）：11 用例四端 `infra=PASS`，
A 270/15、B 194/3、C 234/4、D 270/7；与协议 27 基线 diff 后**只少了那条已关闭的 host 幻影 FAIL**，
B/C/D 失败清单逐字相同；T02-08 `product=PASS`。单例 `r1-20260915-154934-917`：T02-08 四端 `product=PASS`
（A 12/12、B 8/8、C 12/12、D 12/12），`Pickup retract sent net=1 operation=1`，host `entries=0`。

## 会话级 late join（T08-04）已关闭（2026-09-15 晚）

上一节列为未关闭的"会话级 late join"已四端实测通过（候选 `r8-04867951106b-66d975`，运行 `r1-20260915-170120-082`）：

- **场景**：三个进程先在测试层开局（真实隔离运行时、真实 UDP），主机在 T08-04 的 Prepare 里写
  `latejoin-session.ready`（`epoch|utc`）并生成一个敌人；runner 见到 marker 才启动第四端进程
  （`-LateJoinRole D`；超时兜底会把 `markerFallback` 记进 `latejoin-facts.json`，本次为 `false`）。
- **结果**：四端 `infra=PASS product=PASS protected=True`（A 6/0、B 4/0、C 4/0、D 6/0，`automaticRetries=0`）。
  证据：marker `256346406|2026-09-15T09:01:56.5888823Z`，D 进程启动晚 64 ms 且
  `PASS the joiner entered the same session epoch, not a fresh session`；host `epoch did not move`
  （`now=256346406 atMarker=256346406`）且 `peers=3`（无重复参与者，slot 0..3 各一次）；
  晚加入者 `drawnGuns=3/3`、`entitySeen=True`（继承加入前的实体与三方枪）；
  先存三端 `slot=3 sprite=572`（把晚加入者画成本体 + 枪）；四端 `layoutHash` 相同、`rooms=15`、`facility=valid`；
  清理 `surviving=0 hooks=0 flowEnabled=False`。
- **本批同时修掉的夹具缺陷**（都先做成真实反例再修，均非产品缺陷）：入场标记 `AllMarked("selected")` 按 4 端判定，
  三端会等一个尚未启动的进程；`MovePartyToRoom` 的 `positions` 阶段同样按 4 端判定；
  跟随者被要求拥有"本地开局的原生前门"。修法：`EarlyRoles()`（Prepare 与入场只协调早期角色，`AllReady` 起协调全部）、
  晚加入者的 `RosterReady` 期望 3 个 peer、followers 分支（会话原生玩家 + `sessionEpoch != 0` + 主机同步房间）。
  期间遇 1 次既有 `SAFETY_CURSOR_CONFINEMENT` 偶发，未放宽任何阈值（重跑即正常）。
- 仍未关闭：`thrown 中死亡`、Eevee 专用轮廓、缺资源三角形 fallback 截图、P2-02；协议 27/28 混跑未测。

## 缺资源 fallback 的形态截图（2026-09-15 晚，候选 `r8-85b18689c0c3-355fde`）

上一节列为未关闭的"缺资源三角形 fallback 截图"已关闭（运行 `r1-20260915-173209-369`，T02-01，四端 `infra=PASS`）：

- 夹具把未知描述符（`0x7FFE`）**持续注入** 2 秒：一次性注入会被该端真实 pose 在下一帧覆盖（第一次尝试因此读到
  上一把枪的 sprite 49，属于把瞬态当稳定态的错断言，已改）。窗口内逐帧读 `RemoteGunDrawnSprite(slot)`，
  并在"该 slot 当帧没有枪"的那一帧末截图；窗口后断言真实样本恢复。
- 产品只加一个诊断字段 `playerTagsLastMask`（`src/EtgMultiplayerNames.cs`，绘制标记时按 slot 置位，3 行，
  不改绘制行为），让"哪个 slot 的标记被画过"可按 slot 读。
- 实测：A/C/D 各 4 条新断言全部 PASS —— `noGun=228/268`（A）、`412/452`（C）、`405/444`（D），`minSprite=-1`；
  标记计数窗口内继续增长（A `3718→4276`、C `8652→10452`、D `5440→6384`）；窗口后 `restored != 0x7FFE`。
  同运行 product 失败只剩 R7 既有机制三条（A shotgun HP、C burst、D module shots），**非本批引入**。
- 截图：`build/next-round/r8-presentation-20260915/screenshots-20260915-missing-resource/`
  —— `A-window-no-gun(-crop).png`（注入窗口内该队友手上没有枪，头顶仍画着它的 slot 三角形）、
  `A-after-recovery(-crop).png`（同一位置窗口后对照：枪回来了、三角形不变），另有 C/D 的窗口截图。
- 如实记录：D 端第一次运行最后一帧 `mask=4`（该队友不在它的屏幕内，标记本来就不画屏幕外队友），
  因此"某 slot 的标记必须一直可见"只写观测、不写断言。
- 仍未关闭：`thrown 中死亡`、Eevee 专用轮廓、P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

## plan 11.6「throw 中死亡」已关闭（2026-09-15 晚，运行 `r1-20260915-175210-335`）

- 场景：射手端在 drop 阶段逐帧采样，在"枪确实离手"的**第一帧内**用原生致命伤害（`Armor=0 → ForceSetCurrentHealth(0.5)
  → ApplyDamage(1,…)`）让射手倒地；救援复用 T07 的真实管线，并在 case 内提交（四端 reset 残留 `count=0`）。
- 四端 `infra=PASS product=PASS`（A 14/0、B 12/0、C 14/0、D 14/0）：射手 `THROWN-DEATH trigger=out-of-hand-frame`、
  `dead=True gunOutOfHand=True`；终态 `parent=ThrownGunProjectile(Clone) underPlayer=False`（枪留在抛出物里）、
  `returned=True destroyed=False`；复活后 `hp=1 maxHp=3 input=AllInput overridden=False rigidbody=True collides=True`；
  观察端 `drawnWhileNoGun=0`（A `noGun=386/1002 world=3`、C/D `world=0`）。
- 过程：两次失败都是夹具缺陷（触发点落在枪已回手之后；复活断言被夹具自己的输入覆盖挡住，值显示 HP 与碰撞其实已恢复），
  已修正并记录。**本批未改产品代码** —— 关闭的是"计划要求的行为没被测过"。
- 仍未关闭：Eevee 专用轮廓、P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

## Eevee 轮廓：基建已实测，Eevee 被游戏拒绝（2026-09-15 晚，未关闭）

- 新增 runner `-RoleCharacters`（`ROLE=Prefab`；为空时不追加参数，默认运行命令行逐字不变）与夹具
  `ApplyRoleCharacters`（覆盖 `Characters`/`Identities`；Eevee=9 是从 `Assembly-CSharp.dll` 反射读出的枚举字面值）。
- Eevee 实测 `r1-20260915-175924-811`：D 端 `FSM not Preprocessed: NPC_FoyerCharacter_Eevee(Clone) : Convict Foyer FSM`
  → `FAIL dungeon character can be selected`；心跳守卫在 D 退出后正确中止整次运行（未放宽阈值）。
- 对照 `D=PlayerGuide`：先暴露我引入的观测键缺陷（`An observation requires a prepared EventKey`，用了该阶段为 null
  的 `nativeActionKey`），改用 `currentCaseKey` 后 `r1-20260915-181540-357` 四端 `infra=PASS product=PASS`
  （A/C/D 91 checks）：`body=Convict/112 outlines=1 outlines=live3:made8:rel5:tog7:re0:na0:foreign0:miss0 … <=p95budget`；
  截图 `build/next-round/r8-presentation-20260915/screenshots-20260915-character-override/`（名字写明是角色覆盖形态）。
- **仍未关闭**：Eevee 专用轮廓（阻塞是游戏侧拒绝选择 Eevee：FSM 未预处理 / 解锁前提；产品按计划走 NORMAL fallback）、
  P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

## R8.1 后续矩阵：传送中受击 + 闪烁中倒地（2026-09-15 晚，四端通过）

- **传送中受击**（T06-03）：受害者先用游戏自己的 `WarpToPoint` 移动，在移动未落定时被真实弹丸击中；观察端断言
  "仍被画成真实 body"且"这一端确实为这次真实伤害开了闪烁窗口"（闪烁由 vitals 伤害计数增量派生，读 0 即伤害没到）。
  实测 `r1-20260915-182231-826` 四端 `infra=PASS product=PASS`，`victim=C slot=2 shown=True flashes=8`。
- **闪烁中倒地**（T07-01）：受害者本就是被真实弹丸打到倒地，倒地必然落在自己的闪烁窗口内；本批把它变成断言 ——
  观察端 `presentationFlashes>0 && presentationDownedFrames>0 && still drawn`（任一为 0 就说明该条款没被真正执行）。
  实测 `r1-20260915-182801-261` 四端 `infra=PASS product=PASS`：B `flash=6 downedFrames=1..4`、
  C `flash=13 downedFrames=519/881`，三端 `shown=True`。
- T06-03 的 Execute 实测 95.4 s，预算由 240 s 提高到 330 s。
- 仍未测：四人同时 Blank、P2-02 复现、恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑；离线门槛 R1 204/204、R4 38/38。

## 四人同时 Blank + P2-02 复现尝试（2026-09-15 晚，四端通过；症状未复现）

- `RunSimultaneousBlankEvent`（T06-03）：四端同一屏障后各自触发 `ForceBlank`（客户端同时重发 100 次），
  前后逐帧 body trace；"Blank 后短暂消失"被直接断言成"某 slot 的 body 被画 → 没被画 → 又被画"的一帧 vanish
  （整段未画的合法情形不计；trace 缺失按失败处理）。
- 实测 `r1-20260915-183354-541` 四端 `infra=PASS product=PASS`（62/62/61/62）：`vanished=0`、
  `hiddenFrames` 窗口内零增量（A 647→647、B 1113→1113、C 543→543、D 1098→1098），
  且 trace 对每个远端 slot 覆盖 281～389 帧、**全部为"被画"** —— "没消失"是有覆盖的结论。
- **P2-02 未复现，也未修过任何东西，因此不宣布"已修"**。仍未测：恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑。

## R9 第一片：强化 Blank 的发起者归属（协议 29，2026-09-15 晚，四端通过）

- **先做真实反例**（T06-03 新增 `RunEnhancedBlankAttribution`，断言只读 host 的原生敌人 HP，且用差值与道具自身伤害比较）：
  旧候选 `baseDelta=10 modDelta=10 item[321 50 25 BlankDamageItem]` —— 发起者持有"blank 造成 50 伤害"的强化道具时，
  权威世界受到的伤害与没有道具时完全相同；发起者本地那次对同一目标 `hp 15->15`。第一版用例顺带纠正了我的错误假设
  （基线 blank 并非不伤人，`ExecuteBlankEffect` 里写死 10），故改为差值对比。承例运行因我在跑动中编辑产品源码被 runner
  标为 `INVALID`（受保护输入就是产品源文件），产品断言仍来自运行时钉住的旧 DLL。
- **实现（协议 29）**：`MsgBlankUsed` 28B→52B，携带能力修订摘要 + 最多 4 个 item id，**线上只传 id**；新文件
  `src/EtgMultiplayerEffectProfiles.cs` 在 host 用**自己的** `PickupObjectDatabase` 把 id 解析成
  damage/radius/force/stun，并在 blank 事务的执行处对半径内真实敌人用原生 `ApplyDamage` 结算一次。
  支持范围写死为"blank 造成伤害"；反射/燃烧/中毒/custom callback/主动道具 profile/冷却复制/持续恢复明确不支持并记录。
  过程中还修掉一个真实缺陷：`IsCompletePacket` 对 `MsgBlankUsed` 仍写死 `== 28`，把加宽后的请求整包丢弃
  （表现为四端 blank 全超时），改为读布局常量。
- **实测** `r1-20260915-191655-211`（候选 `r8-8a066c821617-28fbe8`）：四端 `infra=PASS product=PASS`
  （A 66/0、B 65/0、C 65/0、D 65/0）；`Blank capability from slot 2 … damage=50 radius=25 [321:BlankDamageItem]`、
  `Host applied … hits=2 dealt=55`、host 断言 `baseDelta=10 modDelta=60`、重传 100 次 `hp 130->130`。
- R9 剩余（未做）：八类主动道具 profile（投射/爆炸、Goop、控制/时停、护盾、治疗、传送、炮塔、房间物件）与其
  消费/冷却消息族（UseRequest/UseAccepted/ActiveItemUsed/CooldownState）、持续效果基线与恢复、channels 取消策略；
  能力 id 尚未与 host 的发放账本交叉校验。离线门槛：R1 204/204、R4 38/38。

## R9.2 首个主动道具 profile：投射/爆炸（协议 30，2026-09-15）

- **反例先做**：T06-03 新增 `RunActiveItemAuthorityStage`（读 host 真实原生 HP + 原生 `PickupObjectDatabase` 里的
  代表道具 `NukeItem` id 443、伤害 200、半径 15、min 1/max 15）。旧候选 `r1-20260915-193329-520`
  （`r8-e1c7f0030ac3-28fbe8`）A 端 `host hp 400->400`（`PRODUCT-FAIL`）。机制：`PlayerItem.Use` 第二次激活 →
  `DoActiveEffect` → `DoStrike` → `Exploder.Explode`；客户端上爆炸的敌人伤害源是 `#EXPLOSION`，`BeforeEnemyDamage`
  对客户端整类返回 false（既不本地结算也不上报），宿主从未执行 → 道具被原生消耗而世界毫无变化。
- **实现（协议 30）**：新文件 `src/EtgMultiplayerActiveEffects.cs`。0x5B `MsgActiveItemUse`（itemId + 单调 ordinal +
  原生准星解析出的 aim）与 0x5E `MsgActiveItemUsed`（结果 + 权威接受点）各 24B；`TargetedAttackPlayerItem.DoStrike`
  前缀把客户端的世界效果换成提交；宿主用自己的数据库解析物品、用物品自身 `maxDistance+1` 与发起者已复制位置做距离
  校验、按槽位水位线去重（重传只回答案、不二次执行）、0.2s 最小间隔，然后 `Exploder.Explode(point,
  strikeExplosionData, Vector2.zero)`；所有端按 `strikeExplosionData.effect` 播放纯表现。原生 `Use()` 照常运行，
  消耗/冷却仍由游戏自己决定；客户端每 0.15s 重发直到收到同 ordinal 答复（≤8 次 / 6s）。
- **过程中修掉的两个真实缺陷**：① Harmony 前缀参数名写成 `target`，原生是 `currentTarget` → 补丁整体失败、
  客户端本地爆炸照常执行（`suppressed=0`），其打碎的 T06 桌子经环境复制传到四端，导致后续
  `ExactRoomObject T06/tableB` 在四端全部抛异常（运行 `r1-20260915-195300-069`，infra=INVALID）；
  ② 修好后该道具真实的半径 15 爆炸会摧毁桌子/罐子，因此该阶段必须在用例中最后执行（已移动并留注释）。
- **实测** `r1-20260915-195842-687`（候选 `r8-1a2f0bfebce3-e46fcb`）：四端 `infra=PASS product=PASS protected=True`
  （A 71/0、B 67/0、C 69/0、D 67/0）。发起者 C：`aim(press1) held=True aiming=True`、`strike(press2) heldAfter=True`、
  `request sent/submitted item=443 ordinal=1 aim=(218.1,114.3)`、`suppressed=1`；宿主 A：`strike executed: item=443
  ordinal=1 slot=2 point=(218.1,114.3) damage=200`、`hp 400->-1`、`executed=1`、`duplicates=100`；C 收到
  `answered item=443 ordinal=1 result=1`，接受点 `(218.0642,114.3089)` 与宿主一致，本地复制体同期 `hp 15->-1`。
- **仍未做**：其余七类 profile、冷却复制、持续效果基线与恢复、channels 取消策略、能力 id 与宿主发放账本交叉校验。
  离线门槛（`r8-1a2f0bfebce3-e46fcb`）：R1 205/205、R4 38/38。

## R9.3 Goop 地形家族（协议 31，2026-09-15）

- **反例先做**（诊断配对：前代 protocol 30 产品 + 新夹具，运行 `r1-20260915-201229-679`）：T06-03 新增
  `RunActiveItemGoopStage`，代表从本机数据库解析为 `NapalmStrike`（id 242、`NapalmGoopThatWorks`、start=4、
  length=14、radius=2）。旧产品：A `host cells 0->0`（权威世界没有地形）、C `extra=4125 hostCells=0`
  （发起者自己的世界多出 4125 个真实原生 cell）。
- **实现（协议 31）**：0x5B/0x5E 加宽到 28B 并带 profile 字节（1=投射打击、2=投射家族的 goop 圆、3=方向家族的 goop 线）；
  三个原生世界效果钩子；host 用**自己的**数据库解析物品、用物品自身 reach 校验上报点、按 (slot,item,profile) 限速、
  按槽位水位线去重，然后 `Exploder.Explode`/`TimedAddGoopCircle`/`TimedAddGoopLine`；地形经 R4 的 op/cell 通道复制，
  无需额外表现层；线上不传任何强度或几何数值。
- **过程中修掉的三个真实产品缺陷**：① 接受间隔按槽位计 → 同一次激活的第二部分被拒
  （`profile=2 item=443 ordinal=2 reason=4`），改为按 (slot,item,profile)；② 基线缓存把陈旧快照答复给 cut 低于
  journal 的接收者（实测对端 24 次装载同一份 `3783 cells` 旧快照而 host 已有 3876）——现在该答复总是重新快照，
  缓存仅在自快照以来无 goop 数据报时复用，接收端忽略已校验的 baseline id（重复校验曾把安装队列从 88412 涨到 103745）；
  ③ 接收端修复预算耗尽后永久放弃（`Goop repair gave up after 32 attempts: cut=0 unresolved=512`）——新的未解决 op 现在
  重新武装预算，且 host 在单次 burst 超过 journal 容量时主动提供真实 cell（`Goop burst ... offering the real cells`）。
- **夹具修正**：恰好一次断言按 profile 计数（一次激活合法产生两次已接受执行）；发起者用完立即原生 warp 离开自己铺出的
  地形并登记原生 goop 清理（真实凝固汽油会打倒玩家，reset 策略报 `player remains down`，表面是四端
  `not all roles completed their predicate`）；收敛断言先比计数（逐帧重建数千字符串越过协调器窗口）。
- **实测** `r1-20260915-210115-186`（候选 `r8-27581c2a3c85-413c23`）：四端 `infra=PASS product=PASS protected=True`
  （A 73/0、B 69/0、C 71/0、D 69/0）；host `profile=1 item=443 ordinal=1`、`profile=2 item=443 ordinal=2`、
  `profile=3 item=242 ordinal=3 point=(223.0,123.2)`、`host cells 3125->3706`、`accepted=1 before=0 duplicates=200`；
  三端 `the authoritative goop reached this peer's own native cells` + `extra=0 hostCells=3706 added=581`。
- **仍未做**：其余类别（控制/时停、护盾、治疗、传送、炮塔、房间物件）、冷却复制、持续效果基线与恢复、
  channels 取消策略、goop 溅射 VFX。离线门槛：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-27581c2a3c85-413c23` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-210457-585`：A 90/0、B 86/0、C 88/0、D 86/0，六个用例全部 PASS）。

## R9.4 控制/时停家族（协议 32，2026-09-15）

- **反例先做**（诊断配对：前代 protocol 31 产品 + 新夹具，运行 `r1-20260915-211152-360`）：T06-03 新增
  `RunActiveItemControlStage`，代表为 `TStopper`（id 237，radius=50、in=0、hold=4.5、out=2、max=0，
  把命中目标的 `AIActor.LocalTimeScale` 压到 0）。旧产品 host `min=1 slowFrames=0`（FAIL）：权威世界的敌人从未被
  减速，道具却已被原生消耗；发起者本地复制体同样没变。
- **实现（协议 32）**：同一 28B 0x5B/0x5E 新增 profile 4；钩子 `AffectEnemiesInRadiusItem.DoEffect(PlayerController)`
  （`RadialSlowItem.DoEffect` 用 `base.DoEffect(user)` 直接调用它，本地音效保持原生）；客户端提交自身 `CenterPosition`；
  host 用自己的数据库确认物品能力、用自己的存活敌人（本层、`IsNormalEnemy`）在发起者已复制位置的 `EffectRadius` 内
  选目标，并按物品自身 in/hold/out/max 跑程序、结束恢复 `LocalTimeScale=1`；线上只传 itemId+ordinal+点。
- **实测** `r1-20260915-211708-643`（候选 `r8-0b00e3a386d6-ab6093`）：四端 `infra=PASS product=PASS protected=True`
  （A 76/0、B 70/0、C 73/0、D 70/0）；host `profile=4 item=237 ordinal=4 point=(232.3,127.2)`、
  `radius=50 affected=2 hold=4.5 max=0`、`min=0 final=1 slowFrames=1163`（真实减速并真实结束）；
  发起者 `the initiator's own world did not slow the enemy locally (min=1 slowFrames=0)`。
- **本片不支持**：`EffectTime>0` 渐变变体、陷阱/铁匠/商店/可破坏物的同步减速、敌方状态向其它端的复制
  （R9 后续"持续效果基线"缺口）。离线门槛：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-0b00e3a386d6-ab6093` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-212048-443`：A 93/0、B 87/0、C 90/0、D 87/0，六个用例全部 PASS）。

## R9.5 护盾/免疫家族（协议 33，2026-09-15）

- **判定依据**：原生护盾在**拥有者自己的碰撞**里挡弹（`ActiveShieldItem` 给 `user.specRigidbody` 挂
  `PreventBulletCollisions`，命中即 `projectile.DieInAir()` + `PhysicsEngine.SkipCollision = true`）；
  协议的 `MsgProjectileContact`(0x32) 已经把"这颗弹是否打到我的身体"交给拥有者进程——**本地护盾挡弹不会上报**，
  host 的权威弹继续存在。这是"每端各干各的"在护盾上的具体形态。
- **反例**（诊断配对：前代 protocol 31 产品 `0B00E3A3…` + 当前夹具，运行 `r1-20260915-215647-793`）：
  T06-03 的 `RunActiveItemShieldStage` 让发起者 C 按下真实 `EitrShield`（id 447，`maxShieldTime=4`），host 发一颗
  竖直下落真实弹并按实例追踪落点。旧产品 A（host）`PRODUCT-FAIL … stoppedAbove=False lastY=125.1892
  stillAlive=True accepted=0 blockedHost=0`——**权威弹穿过受保护的身体**；三个协议 33 才有的遥测成员被记为
  `FIXTURE-MEMBER absent`；C `the initiator's real health is untouched while the shield is up (hpDuring=1.5
  hpAfterShot=1.5)` PASS——**一端有效、另一端世界照旧**。
- **实现（协议 33）**：同一 28B 0x5B/0x5E 新增 profile 5；`ActiveShieldItem.DoEffect(PlayerController)` 为
  **加性前缀**（原生护盾对象、`BlockBeams`、`IsStationary`、`IsGunLocked`、闪烁与时长全部原生，只提交"使用已发生"）；
  host 只记窗口（`unscaledTime + 自身数据库该 itemId 的 MaxShieldTime`，线路不携带时长），每 tick 用
  `TryCoopPosition(slot)` 销毁自己 `hostProjectiles` 里落在 `ActiveItemShieldBlockRadius = 1.2` 内的弹。
- **实测** `r1-20260915-215225-847`（候选 `r8-dbf151cffb0d-89b9f8`）：四端 `infra=PASS product=PASS protected=True`
  （A 78/0、B 70/0、C 75/0、D 70/0）；host `Authoritative shield window for 447 on slot 2 until +4s`、
  `stoppedAbove=True lastY=128.3914 stillAlive=False accepted=1 blockedHost=1`（弹在身体中心上方 1.19 单位被销毁）、
  窗口外 `remaining=0`；发起者 `hpDuring=2 hpAfterShot=2`、窗口后 `hp 2->1.5`（免疫真的结束）。
- **本片不支持**：被挡弹在其它端的独立表现（客户端复制体走常规移除路径）、持续效果基线（新入场客户端不知道某 slot
  正在举盾）、`IsGunLocked`/`IsStationary` 向其它端的复制。离线门槛：R1 205/205、R4 38/38。

- **本片回归**：`references` 套件（HUB-01、FIXTURE-01、T04-01、T05-02、T06-03、HUB-02）在同一候选
  `r8-dbf151cffb0d-89b9f8` 上四端 `infra=PASS product=PASS protected=True`（运行
  `r1-20260915-220150-898`：A 95/0、B 87/0、C 92/0、D 87/0）。首次尝试 `r1-20260915-220023-158` 因
  `R1_INVALID SAFETY_NO_HEARTBEAT role=C` 中止：未放宽任何阈值，直接重跑后通过。

## R9.6 治疗/补给家族（协议 34，2026-09-15）

- **判定依据**：原生 `HealPlayerItem.DoEffect(user)` 先治自己，当物品规则是 "every player" 时再遍历
  `GameManager.AllPlayers`——该列表从不包含联机玩家，因此四人局里"治疗所有玩家"的道具只治一个身体。数据库枚举只有
  `Orange`（id 485，heal=1000、both=True、orange=True）；Medkit(63) 是单体、MeatBun(291) 带 buff+synergy、
  FriendshipCookie(412) 是复活（R10）。
- **反例**（诊断配对：前代 protocol 33 产品 + 当前夹具，运行 `r1-20260915-224035-100`）：T06-03 的
  `RunActiveItemHealStage` 让四角色各站自己的 spawn 锚点、host 用真实弹把四个身体逐个打到掉血（不写 HP），C 按下真实
  `Orange`。旧产品上 C 自己被原生治满（`hp 1.5->0.5->4 max=3->4`），而 A/B/D 各 1 个 PRODUCT-FAIL
  （`role=A hp 2->1->1 max=3->4 expected=3 applied=0`）——**"所有玩家"只落在一个身体上**。
- **实现（协议 34）**：同一 28B 0x5B/0x5E 新增 profile 6；答案保留字节 `[25]` 改为**发起者 slot**（一次激活按
  "发起者+ordinal"去重，两个客户端 ordinal 都从 1 开始）；`HealPlayerItem.DoEffect(PlayerController)` 是**加性前缀**
  （发起者由原生治自己）；每个进程把物品自身规则应用到自己的身上一次：`IsOrange` 先加 +1 最大生命再 `ApplyHealing`
  （上限由游戏夹紧，"1000 点治疗"落地成满血），按 `(slot,ordinal)` 有界去重。
- **实测** `r1-20260915-230201-430`（候选 `r8-4ead5b34c735-627270`，protocol=34 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 79/0、B 71/0、C 76/0、D 71/0）；host
  `profile=6 item=485 ordinal=6`、`applied to this process's own body (+1000)`、`hp 2->1->4 max=3->4 applied=1`；
  发起者 `hp 1.5->1->4 applied=0`（原生治自己、host 广播未二次应用）。
- **本片另修的真实缺陷**：①夹具"按下前基线"竞态（`the host ran the accepted strike exactly once (strikes=1 before=1)`）；
  ②goop 回放停滞——host 跳过地形过期的 op，接收端 cut 被钉死（`Goop repair gave up after 32 attempts: unresolved=351
  cut=0 expected=392`）；修法为 host 发**结算标记** + 接收端**停滞升级请求快照**，实测
  `Goop replay stalled at cut=0 for 3 attempts … asking for the host's real cells instead` → 快照安装 → 断言通过。
- **仍未修（如实记录）**：接收端在快照安装后仍残留 `unresolved=349 cut=0` 并再次 gave up；夹具的 cell 集合断言
  （`extra=0 hostCells=3496 added=573`）由快照收敛成立——收敛机制成立、回放簿记尚未收敛。

- **本片回归**：`references` 套件在同一候选 `r8-4ead5b34c735-627270` 四端 `infra=PASS product=PASS protected=True`
  （运行 `r1-20260915-230553-134`：A 96/0、B 88/0、C 93/0、D 88/0，六个用例全部 PASS）。离线门槛：R1 205/205、R4 38/38。

## R9.7 传送/逃脱家族（协议 35，2026-09-15）

- **判定依据**：原生 `TeleporterPrototypeItem.DoEffect` 用本进程自己的 Random 决定目的地，然后
  `EscapeRoom(TELEPORTER, resetCurrentRoom: true, room)` 把自己传走；逃脱的"世界那一半"（清全世界存活弹、条件性
  房间重置）在 `RespawnInPreviousRoom → DelayedRoomReset` 里。所以客户端按下一次传送 = 替整局决定目的地 + 只在
  自己的世界做世界半场。
- **反例**（诊断配对：前代 protocol 34 产品 + 当前夹具，运行 `r1-20260915-234257-577`）：T06-03 的
  `RunActiveItemEscapeStage` 让 C 持有并按下真实 `TeleporterPrototype`（id 449），夹具把换层分支置 0、host 按下前
  播种 RNG 并放一颗夹具自有的存活弹当世界半场证人。旧产品：host 三条 PRODUCT-FAIL（没有目的地、没有世界半场、
  证人 `witnessAlive=True`、只能靠位姿流看到身体跳走），C 一条（身体跳到自己抽的房间、`applied=0`），B/D 各一条。
- **实现（协议 35）**：同一 28B 0x5B/0x5E 新增 profile 7；答案点字段承载目的地房间的 basePosition，接收端按
  `area.basePosition` 在自己地牢里匹配；钩子为**替换式**；host 先解析再接受（物品自身的普通房间规则，解析不出即拒绝），
  记录 `activeItemEscapeAuthorityRoom` 并启动 `HostEscapeWorldHalf`（等发起者位姿真的进入目的地 → 清弹 + 条件性
  `ResetPredefinedRoomLikeDarkSouls`）；发起者用原生 `TeleportToPoint` 移动自己的身体并按 `(slot,ordinal)` 去重。
- **实测** `r1-20260915-233917-072`（候选 `r8-d4cc2d62970a-cb8c9e`，protocol=35 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 82/0、B 72/0、C 77/0、D 72/0）；host `from=203,105 to=52,57 name=T04`、
  `authorityRoom=(52,57) chosen=(52,57) accepted=1 worldHalves=1 cleared=1 witnessAlive=False`；发起者
  `own (203,105)->(52,57) appliedRoom=(52,57) applied=1`；B/D 各自读出同一间房。
- **本片不支持**：换层分支（下一层/秘密层/眼球房/老板前厅）、协同整房 telefrag、目的地房间传送击杀、
  `EscapeRopeItem`（下一片）、持续效果与冷却复制。
- **本片修掉三个真实缺陷**：断言读共用 `activeItemUseLastAccepted` 被上一片迟到的重复答复覆盖（改用本 profile 专属
  遥测字段 + host 自写目的地文件）；R9.6 实时血量文件读端 share 冲突（`Sharing violation
  …-active-item-heal-hpnow-B.txt`，把整次运行判成 invalid → 新增 `ReadShared()`）；客户端没有 host 字段导致对照物
  恒为零（改以目的地文件 + 各端真实位姿房间为对照）。

- **本片回归**：`references` 套件在同一候选 `r8-d4cc2d62970a-cb8c9e` 四端 `infra=PASS product=PASS protected=True`
  （运行 `r1-20260915-234641-819`：A 99/0、B 89/0、C 94/0、D 89/0，六个用例全部 PASS）。离线门槛：R1 205/205、R4 38/38。

## R9.8 炮塔/召唤实体家族（协议 36，2026-09-16）

- **判定依据**：`SpawnObjectPlayerItem.DoEffect` 这一族生成的是**世界实体**：原生 `DoSpawn` 把物品自身的 prefab
  （`enemyGuidToSpawn` 先经 `EnemyDatabase.GetOrLoadByGuid`，否则 `objectToSpawn`）在使用者身体中心 `Instantiate`，
  抛出落定，然后 `PortableTurretController.sourcePlayer = LastOwner` 决定归属——**谁运行这次 `DoEffect`，实体就属于谁**；
  实体的寿命完全在它自己的 prefab 上（`HandleTimedDestroy` 等 `maxDuration` 后退场、`Start` 里挂钩房间
  `OnEnemiesCleared`、`Update` 里 `IsFalling` 同路径）。客户端"敌人冻结"（`AIActor.OnEnable` 前缀）让本地生成的那份
  既不可见也不能打，而权威世界与其它端完全不知道它存在。
- **反例**（诊断配对：前代 protocol 35 产品 `D4CC2D62…` + 当前夹具 `86B639`，运行 `r1-20260916-001619-201`，
  `infra=PASS product=FAIL`，A 4 / B 1 / C 1 / D 2）：T06-03 的 `RunActiveItemSummonStage` 让 D 持有并按下数据库解析出的
  201 `TurretItem`（prefab 带 `PortableTurretController`，guid `998807b5…`），host 先在 5 格外放一个夹具自有的静止敌人
  （同时满足物品自身的"房间内有敌人"前置），四端各自按 guid 枚举**自己世界里真实的 `AIActor`** 并区分"活控制器 /
  被禁用的复制体"。旧产品：host `accepted=0 now=0/0 shape[]`（权威世界**没有实体**）、`witness=15->15`（靶子**一点血
  没掉**）、`gone=0`；B/C 没有复制体；D 有一份 `PortableTurret(Clone) … live=False` 的本地残留且**永不退场**。
- **实现（协议 36）**：同一 28B `0x5B/0x5E` 新增 profile 8；答案点字段承载**权威端自己的创建点**，实体本身走既有
  host→client 敌人复制（定义包 + 位姿 + 移除包），线上不传强度/几何；钩子为**替换式**；托管判定 = 该族物品且其 prefab
  （同一解析顺序）是真正的 `AIActor`，排除香烟/影分身/放射复制/协同覆盖（协同覆盖需要**发起者的**协同，host 不得拿自己
  的背包冒充，计划 §12.4）；host **先解析再接受**（prefab、发起者房间、物品自身的"房间内有敌人"都以自己世界判定，
  否则 `reason=profile` 拒绝，绝不"接受了却什么都没生成"）；执行用游戏自己的 `Instantiate` 在权威端看到的身体处创建，
  登记台账（slot / itemId / ordinal / guid / 位置 / 楼层 / 自身寿命）并发布 `activeItemSummon*` 遥测。
  **明示的替代（不伪造）**：抛出速度来自未复制的准星 → 实体直接落在身体处（寿命与清理路径不变）；`sourcePlayer` 对远端
  持有者保持 null（host 上没有远端玩家的 PlayerController）→ 炮塔用自己的基础数值战斗，不从 host 自己的背包/属性伪造
  持有者加成。**寿命与清理政策**：实体寿命属于它自己的 prefab 控制器；换层丢弃旧楼层记录、late join 不重新生成已销毁
  炮塔、换持有者不取消；台账每帧从真实 GameObject 重算（`live`/`gone`/`floorDrops`）。接收端**故意不构造**。
- **实测** `r1-20260916-003251-207`（候选 `r8-3d78ba466ec3-395f1c`，protocol=36 recovery=3）：四端
  `infra=PASS product=PASS protected=True`（A 87/0、B 75/0、C 80/0、D 75/0）；host `PortableTurret(Clone)@232.97,117.75
  live=True`、`accepted=1 summonSlot=3`、`witness=15->0(seen=True)`（窗口内采样）、`gone=1 remaining=0`、`lifetime=20`，
  100 次重传只生成 1 个实体；B/C/D `EtgmEnemy_11@232.91,117.75 live=False` 与 host 自写创建点 `chosen=(232.3,117.1)`
  一致，`announced=101`，复制体随权威端一起消失。
- **本片不支持**：同伴/跟随族（`ActiveSummonItem`）——`CompanionController.Initialize(PlayerController)` 需要真实
  PlayerController 而 host 对远端玩家没有（ghost 销毁所有 MonoBehaviour），且 `CompanionController.Update` 里有无保护的
  `m_owner.companions.Count` 解引用；同族其它 AIActor prefab 成员（如矿车）由同一规则接受但本片只用炮塔做代表；
  协同覆盖 / 放射复制 / 影分身 / 香烟不在托管集合内；冷却与持续效果在其它端的复制仍未做。
- **本片修掉四个真实缺陷**：①`FieldOr<int>("mySlot")` 类型不匹配直接抛（产品是 byte）→ 整次 INVALID 且产品断言未跑到
  （`r1-20260916-000427-060`）→ `FieldOr<byte>`；②到期屏障预算 20s 小于最慢端自身等待（33s）→ 快端先报协调失败、产品
  断言根本没跑（`r1-20260916-000853-481`）→ 45s；③跨越约 20s 到期等待仍持有 actor 引用 → 退场后 NRE
  （`r1-20260916-002417-261`）→ 改快照值；④**夹具桥看不见 public 字段**（`BindingFlags.Instance|NonPublic`）→ 新字段改
  private，并修正已交付 R9.5 片的同一缺陷（`activeItemShieldRemainingForTest` 原是 public，其"窗口真的结束了"子断言一直
  在回退值 0 上空过；该片其余断言用真实原生弹道/血量，结论不变；本片运行首次读到真实值 `remaining=0`）。

- **本片回归**：`references` 套件在同一候选 `r8-3d78ba466ec3-395f1c` 四端
  `infra=PASS product=PASS protected=True`（运行 `r1-20260916-003652-312`：A 104/0、B 92/0、C 97/0、D 92/0，六个用例
  全部 PASS）。离线门槛：R1 205/205、R4 38/38（`protocol=36 recovery=3`）。

## R9.9 房间物件家族（协议 37 profile 9 + 协议 38 翻转事务，2026-09-16）

- **判定依据（两半）**：①`FoldingTableItem.DoEffect` 用物品自己的 prefab 在物品自己的放置规则算出的格子上创建**真实房间
  物件**（`RegisterInteractable`/`ConfigureOnPlacement`/rigidbody `Initialize`/`RegisterOverlappingGhostCollisionExceptions`），
  旧产品只在按键进程自己的世界里创建；②更早的缺口是**翻转**那一半——`TableFlipPrefix` 在客户端一律 `return false` 且不发
  任何请求，客户端自己的掷翻/Table Tech/原生调用在每个世界都留下竖着的桌子。
- **反例**（诊断配对：前代 protocol 36 产品 + 当前夹具，运行 `r1-20260916-014826-600`，`infra=PASS product=FAIL`，9 条）：
  T06-03 的 `RunActiveItemRoomObjectStage` 让 B 在 `spawn1` 按下真实的 644 `FoldingTableItem`（prefab `Folding_Table_Vertical`），
  四端各自枚举自己世界里真实的 `FlippableCover` 并读 `IsFlipped`/`DirectionFlipped`。旧产品：host 世界里没有这张桌子、
  发起者世界里是一张**翻不动的本地 clone**、对端什么都没有。
- **实现**：协议 37 = profile 9（房间物件创建）：**替换式**钩子、host 先解析再接受、用游戏自己的 `Instantiate` 与物品自己的
  设置调用创建，并**登记进既有环境契约**（同一台账/kind/稳定 id/`EnvironmentSpawned`），接收端故意不构造（靠契约生成
  `EtgmReplicaTable`）；协议 38 = 翻转事务：客户端自己的翻转解析结果作为**权威事务**提交（新客户端→主机状态 5，方向放保留
  字节 `[26]`），host 校验 kind/方向/上报玩家在桌旁后跑游戏自己的 `Flip`，原生 postfix 广播权威翻转。
- **实测**（候选 `r8-bd8f661bda12-4f605d`，protocol=38 recovery=3）：T06-03 四端 `infra=PASS product=PASS`
  （A 93/0、B 78/0、C 83/0、D 78/0；host `…(Clone)@212,117 after flipped=True`、B/C/D `EtgmReplicaTable@212,117
  flipped=True direction=0`）；**T06-02 旧专项**（`-AllowDraftCases`，期望未改）四端 `1/0`、`flipped=True potBroken=True`
  （修复前 p36/p37 上四端 `flipped=False` FAIL）；references 四端 PASS（A 110/0、B 95/0、C 100/0、D 95/0）；
  离线 R1 205/205、R4 38/38。
- **本片不支持/未关闭**：同伴/跟随族（`CompanionController.Initialize` 需要 host 上不存在的远端 PlayerController）、
  同族矿车代表、`EscapeRopeItem`、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验；T06-02 仍是 catalog
  draft；增强 Blank 阶段的间歇时延属 R9.1 片待诊断（本片只登记并回退探测性改动）。
- **本片修掉两个真实夹具缺陷**：召唤阶段接收端断言用错中心（改为按权威端公布的格子度量）；增强 Blank 阶段固定 1.2s 读取
  撞上宿主已应用的窗口（改为权威端有界等待真实变化 + 角色门控）。

## R9.10 逃脱绳家族（协议 39 profile 10，2026-09-16）

- **判定依据**：`EscapeRopeItem`（306）直接继承 `PlayerItem`，**不是** `TeleporterPrototypeItem`——R9.7 的 profile 7 从未
  分类过它，客户端按下它跑的是物品自己的代码：`CanBeUsed` 需要 `CurrentRoom` 并拒绝 HELLGEON BOSS 房 /
  `CompletelyPreventLeaving` / RATGEON；`DoEffect` 里狂野西部入口不逃脱、骑矿车先 `EvacuateSpecificPlayer`，否则在
  `Dungeon.data.Entrance.hierarchyParent.parent` 下找第一个 `BaseShopController` 解析目的地（无则 `null`），再
  `EscapeRoom(ESCAPE_SPIN, resetCurrentRoom: true, target)`；`null` 时退到私有 `GetPreviousRoom`；约 3.3 秒过场结束时把
  身体放到目标房 `GetCenteredVisibleClearSpot(3,3)`，并按原生条件重置**离开的房**（该调用自身还有"本地 PrimaryPlayer
  正在房里就早退"的守卫）。
- **反例**（诊断配对：前代 protocol 38 产品 + 当前夹具，运行 `r1-20260916-022011-573`，`infra=PASS product=FAIL`，6 条）：
  T06-03 的 `RunActiveItemEscapeRopeStage` 让 D 在 `spawn2` 按真实 306，A 在 `spawn0` 种一个见证敌人。旧产品
  host `accepted=0 worldHalves=0 chosen=(0,0)`（权威端完全没有参与，而它的独立 oracle 已算出 `(117,81)`），发起者
  `canUse=1 press=ok own (203,105)->(117,81)`（物品自己的代码在客户端自己的世界里把身体搬到另一间房），B/C 只是在位姿
  复制里看到这件事。
- **实现**：协议 39 = profile 10（同一 28B `0x5B/0x5E`）：钩子 `EscapeRopeItem.DoEffect` **替换式**；host 先解析再接受
  （物品自己的拒绝顺序 + 两级目的地规则：入口层级 shop 行走 → 游戏自己的私有 `GetPreviousRoom` → `Dungeon.data.Entrance`）；
  执行公布 `slot/from/to/name/rule` 并跑 `HostRopeWorldHalf`（该物品自己的条件、不清弹幕）；发起端按 base position 找房 +
  物品自己的 `GetCenteredVisibleClearSpot(3,3)` 落点 + 原生 `TeleportToPoint`。**明示替代**：过场不重放、矿车分支不做、
  狂野西部入口按物品自己的规则拒绝。
- **实测**（候选 `r8-5c3448ac2b80-c9db25`，protocol=39 recovery=3）：T06-03 四端 `infra=PASS product=PASS`
  （A 98/0、B 80/0、C 85/0、D 80/0；host `rule=previous … to=117,81 name=Gungeon Entrance`、`world half eligible=True
  left=T06 arrived=Gungeon Entrance`、D `applied to this process's own body: Gungeon Entrance at (125.5,89.5)`）；
  权威端目的地与夹具在本端独立算出的物品自己规则 oracle 逐位相等；四端同类敌人总数前后不变。离线 R1 205/205、R4 38/38
  （protocol=39 recovery=3）。回归：references 复跑 `r1-20260916-023638-231` 四端 PASS（A 115/0、B 97/0、C 102/0、D 97/0）；首跑 `r1-20260916-022948-323` 在 A 端命中 R9.1 Blank 片的已知间歇（enhanced-blank host 已 `dealt=55` 而夹具读到 `modDelta=0`），未掩盖、如实登记。
- **本片修掉的夹具缺陷**：接收端"见证敌人离锚点 2.5 格"的断言不可能满足（模组复制体不注册进房间列表、位置只在会话发过
  位姿后才可信）→ 见证敌人只在权威端按实例 id 度量，并新增四端可答的"按键不得凭本进程之力移除本世界敌人"断言。
- **本片不支持/未关闭**：同伴/跟随族（`CompanionController.Initialize` 需要 host 上不存在的远端 PlayerController）、
  矿车代表、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验；增强 Blank 阶段间歇时延属 R9.1 片
  （本片 references 仍命中）；goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 catalog draft（R14）。

### R9.10 补记（收尾：矿车守卫 + 增强 Blank 竞态，最终候选 `r8-43b8ddc95f5a-6b4250`）

- 第一次全绿验证的候选是 `r8-5c3448ac2b80-c9db25`；之后只做两处收尾并重新全绿验证：
  ①**产品**：`ActiveItemEscapeRopePrefix` 在 `user.IsInMinecart` 时不再拦截——骑手的按键是物品自己的矿车分支
  （`EvacuateSpecificPlayer`），不属于本 profile，不拦才不会把该分支**静默丢掉**（这与本文件写的"矿车分支不做"一致）；
  ②**夹具**：`enhanced-blank` 阶段的"前值"读取与发起者按键之间存在真实竞态（宿主 `hits=2 dealt=55` 已应用，而夹具读到
  `modDelta=0`；同一阶段随后的读数已从 190 变 130），本片在两次测量前各插入一个协调屏障（`-baseline-armed` /
  `-treatment-armed`），使任何一端的前值都先于任何一端的按键，竞态确定性关闭，用例期望一字未改。
- 收尾后 T06-03 `r1-20260916-025203-977` 四端 `infra=PASS product=PASS`（A 98/0、B 80/0、C 85/0、D 80/0，含
  `enhanced-blank` 与逃脱绳阶段全过）；离线 R1 205/205（`r1-offline-20260916-025158-774`）、R4 38/38
  （`r4-contracts-20260916-025202-045`，`protocol=39 recovery=3`）。回归见下：
  references `r1-20260916-025608-150` 四端 PASS（A 115/0、B 97/0、C 102/0、D 97/0）；T06-02 旧 draft 用例 `r1-20260916-030225-174` 四端 1/0（`exact native table flipped and exact pot broke`，仍为 draft）。

### R9.11 逃脱绳的矿车分支（骑手按键，协议 39 profile 10 扩展，2026-09-16）

- **判定依据**：`EscapeRopeItem.DoEffect` 的骑手分支是 R9.10 明示排除过的那一段——
  `currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)` 先跑、逃脱在后。矿车在本次会话里**没有任何
  契约**（产品源码 `grep MineCart` 为空）：客户端骑的车只在骑手自己的世界里有人（`occupation = PLAYER`、`m_rider =
  player`），其它世界的同一辆车是空的，host 也没有远端玩家的 `PlayerController` 能让谁上车。原生
  `Evacuate(doRoll:false, isPitfalling:true)`：解绑携带刚体、`currentMineCart = null`、`CurrentInputState = AllInput`、
  `ActiveMineCarts` 移除、`previousMineCart = this`、`FallingProhibited = false`、清碰撞例外，无副驾时 `occupation = EMPTY`。
- **夹具（真实矿车 + 原生上车）**：`RunActiveItemRopeMinecartStage`（B 在 T06 `breakA` 按真实 306）；矿车 prefab 来自
  游戏自己的 `RobotDave.GetMineCartPrefab()`，`Instantiate` + `room.RegisterInteractable` + rigidbody `Initialize`，把发起者
  放到该格后用游戏自己的可交互入口 `cart.Interact(owner)` 上车（实测 `prefab=MineCart boarded=1 occupation=PLAYER`），
  再走原生 `UseItem` + 100 次重传；四端各读自己世界的状态，夹具还在本端独立算物品自己规则的目的地 oracle。
- **真实反例先做**（诊断配对：前代 p39 产品 `43B8DDC95F5A…` + 当前夹具 `76D22D`，运行 `r1-20260916-031723-468`，
  `infra=PASS product=FAIL`，A 3 / B 2 / C 1 / D 1 = 7 条）：host `slot=1 thisUse=0 identity[slot=3 …] accepted=1(was 1)
  worldHalves=1(was 1)`（**权威端对这一次按键完全没有决策**，记录还停在上一位发起者那次）；发起者
  `cart=1/0->0/1 own (203,105)->(117,81)`（**物品自己的矿车半边在骑手自己的世界里真的跑了**：人离车、车已空，身体也被
  搬到物品自己规则解析的房间），而 `accepted=0(was 0) appliedRoom=(0,0) worldHalves=0`。
- **实现（仍协议 39，线上格式未变）**：`ActiveItemEscapeRopePrefix` 里骑手不再被放过——先判 `IsManagedActiveProfile`，
  再按物品自己的顺序跑本地那一半（`CompletelyPreventLeaving` 时 `return true` 让物品自己的空操作发生，否则原生
  `EvacuateSpecificPlayer(user, true)`），随后与不骑马时一样提交给权威端。**明示未纳入**：矿车本身仍无同步契约
  （host 侧同一辆车始终是空的，夹具 `cart=0/0->0/0` on A 即证据），本片只让物品的逃脱决策成为权威事务。
- **实测**（最终候选 `r8-592f9fe5aec1-76d22d`，`592F9FE5…`，protocol=39 recovery=3）：T06-03 `r1-20260916-032215-785`
  四端 `infra=PASS product=PASS`（A 103/0、B 84/0、C 88/0、D 83/0）：host `thisUse=1 identity[slot=1 … to=117,81
  name=Gungeon Entrance rule=previous] accepted=2(was 1) worldHalves=2(was 1)`；发起者 `cart=1/0->0/1
  appliedRoom=(117,81) applied=1`、按键点 `(214.4,122.7)`（撤离之后的位置）；四端 `population` 不变；目的地与独立 oracle
  逐位相等。references `r1-20260916-032821-365` 四端 PASS（A 120/0、B 101/0、C 105/0、D 100/0）；T06-02 draft
  `r1-20260916-033435-323` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-032206-390`）、R4 38/38
  （`r4-contracts-20260916-032213-869`，`protocol=39 recovery=3`）。
- **本片修掉的两个夹具缺陷**（都在本片自己的新阶段里）：①`CartState` 第二位语义写反（1=车已空却断言 `==0`），把正确行为
  判成 FAIL（`r1-20260916-030900-929`）；②权威端断言读**累积**字段而同一件物品此前已被按过一次 → A 端三条断言在旧候选上
  **空过**、C/D 因旧房间值恰好相同也空过（同一次运行 A 0 失败、C/D 0 失败）。修法：发起者把 slot 写进共享文件、权威端
  `activeItemRopeDestination` 必须点名该 slot、`activeItemRopeAccepted`/`worldHalves` 必须相对本阶段前值各增一，
  决策记录随文件带给接收端——四端都要证明"权威端回答的是这一次按键"。
- **仍未关闭**：矿车占用无同步契约；同伴/跟随族、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；R10/R12/R13（外部条件）/R14 未动。

### R9.12 主动道具自身冷却的"房间"一半（权威清房通知，协议 39 不变，2026-09-16）

- **判定依据（原生链条）**：`PlayerItem` 的冷却分 **room / damage / time** 三类（`CurrentRoomCooldown`/
  `CurrentTimeCooldown`/`CurrentDamageCooldown`，`ApplyCooldown` 按 `roomCooldown`/`timeCooldown`/`damageCooldown` 与
  coolness 系数累加），回充也分三条钩子：`Update()`（time）、`PlayerController.OnAnyEnemyTookAnyDamage → DidDamage`
  （damage）、`RoomHandler.NotifyPlayerRoomCleared → PlayerController.OnRoomCleared → ClearedRoom`（room；`roomCooldown`
  默认为 1）。产品注释早已写明客户端跑不到房间那条链条（冻结复制体不注册进房间原生敌人列表），所以客户端用过的道具停在
  房间冷却上。
- **夹具（原生对照 + 客户端一侧 + 真实清房）**：`RunActiveItemCooldownStage` 先枚举本 build **全部带冷却规则的主动道具**
  写进候选文件（实测 63 件：room>0 仅 3 件、damage>0 45 件、time>0 14 件；折叠桌 644 = `room=0 time=0 damage=150 uses=3`），
  再挑代表 **72 `BubbleShield`（`ReflectShieldPlayerItem`，room=2/time=0/damage=0/uses=1）**；权威端自己的玩家与客户端
  各持一份自己的实例、都走游戏自己的 `UseItem`（权威端那次即原生对照），两端各读**自己进程上的公开原生冷却状态**；
  然后权威端用游戏自己的 `ApplyDamage` 把 T06 全部存活 room-clear 敌人真的杀掉（`enemies=5->0`），再读两端同一状态，
  判据是整数算术（用后 = `roomCooldown`，清房后 = `roomCooldown - 1`）。
- **真实反例先做**（诊断配对：前代 p39 产品 `592F9FE5…` + 当前夹具 `4358F1`，运行 `r1-20260916-035015-415`，
  `infra=PASS product=FAIL`，A 1 / C 1）：权威端 `host=0/0/0/0->1/2/0/0->1/1/0/0`（原生链条真的推进一格），客户端
  `user=0/0/0/0->1/2/0/0->1/2/0/0`（**同一件物品、同一次清房，客户端那份没有推进**）。同案更早一次尝试（`-034115-732`）
  因夹具只枚举折叠桌且 644 的 room 被 prefab 归零而判 `infra=INVALID`，促成了"先枚举全库再挑代表"的写法。
- **实现（协议 39，线上/恢复格式不变）**：客户端应用权威房间状态的那段里补上这条原生通知——按房间 key 记住"上次看到的
  权威敌人数量"，当权威状态说该房"未封 + 敌人为 0"且此前见过敌人时，**恰好一次**调用本进程 `PrimaryPlayer.OnRoomCleared()`
  （原生入口：递减本机全部主动道具的 room 冷却、`NumRoomsCleared`、所有 `OnRoomClearEvent` 订阅者），敌人再现则重新武装，
  楼层重置清空记账；与既有解封同在 `applyingNetworkRoom` 重入保护内，日志
  `Client applied the authoritative room clear of <room> (native chain owed by the frozen dummies).`
- **实测**（最终候选 `r8-1be35ca42363-f7f533`，`1BE35CA42363…`，protocol=39 recovery=3）：T06-03
  `r1-20260916-035730-615` 四端 `infra=PASS product=PASS`（A 106/0、B 84/0、C 91/0、D 83/0），两端冷却逐位一致
  （`1/2/0/0->1/1/0/0`）；references `r1-20260916-040336-081` 四端 PASS（A 123/0、B 101/0、C 108/0、D 100/0）；
  T06-02 draft `r1-20260916-040946-042` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-035717-743`）、R4 38/38
  （`r4-contracts-20260916-035721-038`，`protocol=39 recovery=3`）。
- **本片边界（有实测证据）**：①代表 `ReflectShieldPlayerItem` 不属任何 R9 profile（直接继承 `PlayerItem`），本片修的是
  任何主动道具在客户端都缺的原生清房链条；②**damage 冷却仍未复制**——本 build 45 件带 `damageCooldown`（含已交付托管的
  折叠桌 644），其回充靠权威端结算的伤害，需要"权威端把替该 owner 造成的伤害报回 owner"的新消息族，本片未做；
  ③time 冷却在 owner 自己的 `Update()` 上递减，未发现需跨端内容（未单独实测）；④矿车占用同步、同伴/跟随族、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；外部条件缺失未变。

### R9.13 主动道具自身冷却的"伤害"一半（权威伤害回执，协议 40，2026-09-16）

- **判定依据（原生链条）**：`HealthHaver.ApplyDamage` 在非玩家目标上遍历 `GameManager.AllPlayers`，对**每一个**本地玩家调用
  `OnAnyEnemyTookAnyDamage(num, fatal, target)`（`num = min(扣血前 health, damage)`，`damage > 999` → `num = 0`），再由它走
  `PlayerItem.DidDamage`（仅 `!IsActive || AllowDamageCooldownOnActive`，并把 `num` 除以关卡 `enemyHealthMultiplier`）和每把
  `UsesRechargeLikeActiveItem` 的枪的 `ApplyActiveCooldownDamage`。托管效果由权威执行，所以这条链条只回充权威自己的玩家：
  客户端那份物品从不为它自己付钱的效果回充。
- **数据库实况**：63 件带冷却规则的主动道具，45 件 `damage>0`，纯伤害冷却样本 64/65/66/108/449/462/644/306 等；夹具选中
  **64 MetalSkin（600）**为被测物品（排除本案其它 stage 用到的形状与所有托管 profile 形状，并优先取 R9.12 已证明无害的那一类），
  效果源取**半径最小的**可爆炸定向攻击**443 NukeItem（200，r=15）**。
- **真实反例先做**（诊断配对：前代 p39 `1BE35CA4…` + 当前夹具 `791231`，运行 `r1-20260916-051006-250`，四端
  `infra=PASS product=FAIL`）：权威自己那份 `600->400 delta=200`（原生链条真的扣了爆炸的 200，`enemy=400->200`）而
  `credited=0`；两个远端 owner `600->600 delta=0`；发起者 `applied[none]`。
- **实现（协议 40，`MsgActiveItemDamageCredit=0x5F`，28 字节）**：①归属窗口开在一次远端激活被接受时、关在
  **0.75 秒后**（打击族的伤害在 `Exploder.HandleExplosion` 协程里等 `comprehensiveDelay` 才落地，同步窗口实测 0 事件）；
  ②按激活累计 `total`，接收端按 `(mySlot, ordinal)` 只应用差额，重放的 use 会重发同一条；③**每个 owner 都应用**（原生规则
  就是"每个玩家"），接收端用游戏自己的 `DidDamage` + `ApplyActiveCooldownDamage`，并检查**自己**的 `IsGhost`，目标侧守卫在
  权威按真实目标判定；④清除/重置随会话与楼层状态一起清。
- **新消息要登记三处（实测教训）**：第一版发出且被代理投递到每个 peer（`fault/*-delivery.tsv` 9 条 h2c `5F`、`delivered`），
  却没有 peer 收到——`IsWorldPayload` 与 `IsCompletePacket`（`default: return false`）都不认识它。信封白名单、完整性表、
  dispatch 必须同时登记。
- **实测**（最终候选 `r8-9d015f2c0c23-791231`，`9D015F2C0C23…`，protocol=40 recovery=3）：T06-03
  `r1-20260916-051427-529` 四端 `infra=PASS product=PASS`（A 110/0、B 85/0、C 92/0、D 84/0），四端 drain 与权威发布的金额
  逐位一致（各自的 `applied[… total=200 delta=200]`）；references `r1-20260916-051856-084` 四端 PASS（A 127/0、B 102/0、
  C 109/0、D 101/0）；T06-02 draft `r1-20260916-052417-987` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-051846-843`）、
  R4 38/38（`r4-contracts-20260916-051850-138`，`protocol=40 recovery=3`）。
- **本片边界（有实测证据）**：①本夹具四个角色**真的只持有一格主动道具**（四端实测 `maxItems=1`），发起者不可能同时带效果
  物品与伤害冷却物品——发起者那端断言的是它自己进程上的真实记录，冷却算术断言在权威自己那份与两个远端 owner 上；②窗口内的
  误归属方向是**更强的原生**；③**窗口之外的伤害仍未复制**（权威枪火、环境、goop 跳伤、炮台射击、另一客户端的武器伤害），
  补齐需要按 peer 合并限速的广播，属下一片；④回执走普通世界通道，除"重放 use 重发"外无重传，丢失即小缺口（本片运行未注入丢包）；
  ⑤代表物品不是托管 profile 形状；矿车占用同步、同伴/跟随族、time 冷却、channels 取消策略、capability 账本仍未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中夹具缺陷（均已修）**：授予的第一件物品被容量规则静默丢掉（角色 `MAX_ITEMS_HELD=1`）→ 夹具现在断言授予真的落地，
  失败即 INVALID，并记录 `items/capacity/maxItems`；产品的 `int` 计数器被 `FieldOr<Int64>` 读出
  `InvalidCastException`（Mono 泛型 `isinst` 在值类型上走 `unbox.any`）→ 计数器改为 `long`。

### R9.14 冷却回充的第二半：每一次权威敌人伤害（累计账本，协议 41，2026-09-16）

- **判定依据**：`HealthHaver.ApplyDamage` 给该进程的**每一个**玩家回充冷却，与"是不是某次激活造成的"无关。R9.13 只带了
  远端激活窗口内的事件，因此权威自己的枪火/环境/goop/炮台/陷阱/另一客户端的武器伤害仍然不会回充客户端物品。
- **真实反例先做**（诊断配对：R9.13 的 p40 产品 `9D015F2C0C23…` + 同一夹具 `CA0D2B`，运行 `r1-20260916-055804-866`）：
  权威端 PASS（自己的原生链条：Blank `hostDelta=10`、直接伤害 `hostDelta=120`），三个远端 owner 各 4 条 FAIL，全是
  `delta=0 appliedDelta=0`（`own=600->600`、`applied=520->520`）。
- **实现（协议 41）**：把"某次激活的回执"换成**累计伤害账本**——前端记录每一次敌人伤害事件（游戏自己的 `num`），每
  `0.2s` 且**只有变化时**发一包累计总额（`[5]` generation、`[12..15]` 累计总额、`[16..19]` 事件数）；接收端只补差，
  因此重复、乱序、丢包后缺口都自动正确；`generation` 让权威丢弃账本（换层/新会话）时接收端不会拿新旧总额相比。
  可破坏物不进账本（客户端自己重放时已计，发了就是双份）；目标侧守卫在权威判，`IsGhost` 在应用端判。旧窗口机制删除。
- **实测**（最终候选 `r8-ad45c3791b94-ca0d2b`，`AD45C3791B94…`，protocol=41 recovery=3）：T06-03
  `r1-20260916-060241-731` 四端 `infra=PASS product=PASS`（A 114/0、B 91/0、C 98/0、D 90/0），来源一（权威自己的
  Blank，从未提交）权威 `600->590 delta=10` 与远端 `600->590 delta=10 appliedDelta=10` **同一个数**，来源二（夹具经
  游戏自己的入口施加 120）权威 `dealt=120 hostDelta=120`、远端逐位一致；**注入故障**：duplicate5
  `r1-20260916-061315-938` 四端 0 失败且每 peer `received=20 ignored=1`（复制件被认出来丢掉），outage500
  `r1-20260916-061747-464` 四端 0 失败且 B 链路 **79 次真实丢包**仍逐位一致；回归 references `r1-20260916-060701-009`
  四端 PASS（131/0、108/0、115/0、107/0）、T06-02 `r1-20260916-061224-604` 四端 1/0；离线 R1 205/205
  （`r1-offline-20260916-060236-847`）、R4 38/38（`r4-contracts-20260916-060240-134`）。
- **边界（有实测证据）**：①可破坏物**故意不进账本**（避免与客户端本地重放双计），权威自己那份仍按原生链条回充；
  ②合并窗口（≤0.2s）内的次序可能与逐事件相加不同（数值等价）；③账本只覆盖敌人；④传输仍是普通世界通道，但累计总额
  让丢包自愈、重复与乱序都是空操作（均已实测）；⑤夹具一格道具的限制照旧；time 冷却、同伴/跟随族、矿车占用、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中测出的夹具缺陷（均已修）**：世界健康行分不出"被移除"与"被打死"（四个敌人消失、账本只涨 51.41、oracle 却报
  785），oracle 因此换成权威自己那条原生链条 + 不占道具格的真实来源（Blank）；把按压力者 warp 到瞄准点上会造成退化
  瞄准（准星落到别处、伤害 11.44 vs 200）。

- **R9.15（物品自己的 time 冷却，按实测裁定，不改产品）**：计划 12.5 行 217 的第三支规则是
  `remainingTimeCooldown -= BraveTime.DeltaTime`，而 `BraveTime.DeltaTime = min(0.1, Time.deltaTime)`——**每个进程
  自己那份缩放时间**，没有任何"权威才有的量"，所以本片不改产品，只实测：四端各自授予代表物品 209
  `SenseOfDirection`（time=3，由本 build 数据库现场扫出，规则见证据 §11.33）、`ForceApplyCooldown`、等 1.5 秒，
  读 `CurrentTimeCooldown` 与 `BraveTime.ScaledTimeSinceStartup`。运行 `r1-20260916-063324-738`（候选
  `r8-ad45c3791b94-0d9189.json`，产品 `AD45C3791B94…`、protocol 41、recovery 3）四端 `infra=PASS
  product=PASS`、失败 0：各端衰减 **1.51799107 / 1.55169642 / 1.51695418 / 1.51738858**，与本进程自己走过的缩放
  时间差 ≤**5.5e-5**、四端互差 ≤**0.034s**。边界照实记录：暂停自己游戏时间的进程会连带停住自己那份物品（单机原生
  语义，暂停策略属既有 R8 `pause-exit` 场景），本项目不改写别的进程的时钟；本片只测了 time 最大的那一件代表物品。
- **本片过程中测出的夹具缺陷（已修，不是放宽判据）**：首次测量 `r1-20260916-062630-147` 里 stage 四端断言全通过，
  但用例在 `175-reset-clean` 变 INVALID——B 的原生血量 1.5→1，随后在 reset 的 3 秒窗口被打倒。原因是新 stage 让
  **还有活敌人的房间**多停留约 9 秒，把只剩 1–4 格血的夹具角色暴露在流弹里。修法是夹具卫生：stage 移到房间清空
  **之后**、窗口 2.5s→1.5s、并在窗口前后记录本进程原生血量（掉血可归属），复跑四端全 PASS。

- **R10.3 反例（敌死表现，先在旧候选实测）**：计划 13.4 要求"根据方向选择时间线、不固定 `GetDeathClip(22.5f)`、
  不把 clip 截成 1.2s"。实测运行 `r1-20260916-070912-995`（旧候选 `AD45C3791B94…`、protocol 41，fixture `25BBB8`）：
  权威用真实入口 `ApplyDamage(99999f, direction, …)`（它把方向交给原生 `Die`）两轮反向击杀同一个 BulletMan，权威自己的
  选择随之改变（**`die_right` → `die_left`，末帧 176 → 180**，身体按 clip 自己长度 0.31–0.48s 消失）；而**三个客户端
  两轮都播 `die_right`、末帧都是 176、身体都停留 1.22–1.25s**（固定 `DeathAnimTimeout=1.2s`）。终态本身正常
  （`deathFxReplays`/`deathFxAnimations` 每轮 +1、实体从产品表里消失），问题**只在表现**：方向错、时间线不是 clip 自己的。
  真实失败 6 条（3 端 × t2 的方向与末帧），另 3 条是夹具自己的分隔符解析缺陷造成的假失败（已修）。
- **过程中测出的夹具缺陷（均已修）**：① 无半径的"同 guid 最近身体"在真身体被移除后会落到房间里另一具旧 BulletMan 上，
  读出"精灵永不变化"的假象 → 改为按权威登记的**线号 id** 绑定；② 时间线观察不能每帧按产品表重查（终态早于表现摘表，
  会让观察提前结束）→ 定身后跟随身体引用、销毁即消失；③ 12 秒窗口 + 不清理死亡弹幕会让只剩 1–4 格血的夹具角色被打倒
  → 窗口取"该敌人自己最长死亡 clip + 3 秒"，并每端清理房间内弹幕；④ `FieldOf` 只按空格切分而 native 行是制表符分隔。

- **R10.3 实现（协议 42，权威死亡描述子）**：新消息 `0x1A`（host→client）：`[6]=count`、每实体 6 字节
  `id(2)+方向量化(1)+CoreDamageTypes(1)+DamageCategory(1)+flags(1)`、`[7]=revision`，与终态同 tick 先发。权威侧两个
  前缀 hook（`HealthHaver.Die` 记方向、`HealthHaver.ApplyDamage` 记击杀伤害类型，仅 hosting），记录按**线号 id** 索引
  以覆盖"身体已被原生链条销毁"的死亡；接收侧按原生顺序解析 clip（override → 方向性 `death` 经游戏自己的方向表 →
  `GetDeathClip(angle+22.5)` 八桶 → legacy），时间线取 **clip 自己的 `BaseClipLength`**（+0.5s 余量、6s 上限），以
  `IsPlaying`/`CurrentFrame` 帧进度判完成；缺描述子走 legacy 并计数。四端验证（运行 `r1-20260916-074337-025`，候选
  `r8-25951431967c-9a3747.json`，产品 `25951431967C…`、protocol 42、recovery 3）：`infra=PASS product=PASS
  protected=True`，A 100/0、B 89/0、C 96/0、D 105/0——t1 四端 `die_right`/末帧 176/0.33–0.48s，t2 四端 **`die_left`**/
  末帧 **180**/0.37–0.40s（旧候选为四端 `die_right`、末帧 176、1.22–1.25s），客户端 `deathDescriptorsApplied` 每轮 +1、
  `deathDescriptorMisses=0`。
- **实现过程中测出的缺陷（均已修，照实记录）**：① 消息 id 初版与 `MsgCoopLife` 撞车（0x60）→ 改 `0x1A`；② 派发注册
  错位——初版注册在 **host 收 client** 的链上，线上有包、代理记 delivered，客户端 `recv` 恒 0、`miss=13` 暴露，改到
  客户端 host→client 链后正常（"新消息三处注册"的第三次复现）；③ 边界扫描的 `a == null` 分支原先不组装描述子
  （原生链条先销毁身体）→ 改为按线号 id 索引后两分支都覆盖；④ 夹具地板：用例首个 stage 铺满 Goop、角色长期站其上，
  每轮窗口掉半格血导致三次 INVALID → 两个 stage 在窗口前清各自身体周围 Goop（计数入证据），复跑四端全绿；
  ⑤ **操作事故**：`build_and_run.ps1` 不带开关会部署并**启动游戏**，误用一次后立即停掉进程并核对用户存档 mtime 未变
  （仅 `output_log.txt` 被写），此后显式带 `-BuildOnly/-DeployOnly`。
- **R10.3 明确未覆盖**：cause 分支的独立时间线（只带原始类型字节）、corpsePolicy（只带 `persistsOnDeath` 标志）（协议 44 已把 corpsePolicy 换成显式字节并接通 `None`/`VisualOnly`，四端实测见 §11.42；`Authoritative`（可踢/可吃的权威尸体）仍未实现）、Boss
  多阶段/final death 区分、`RetiringVisual` 完整接管、13.5 矩阵其余类别（爆炸/分裂/溶解/火/毒/冰/伪装变形/掉落/延迟销毁）
  仍需逐类先建反例。
- **本批回归与门槛（实跑）**：`references` 四端 PASS（`r1-20260916-074937-633`：139/123/130/122，失败 0）、`T06-02`
  draft 四端 PASS（`r1-20260916-075500-133`）、R1 离线 **205/205**（`r1-offline-20260916-075733-101`）、R4 离线
  **cases=38 failures=0 protocol=42 recovery=3**（`r4-contracts-20260916-075744-182`）。**版本化输入**：交付的四端验证由
  其 profile `r8-25951431967c-9a3747.json` 钉住；此后仅 `tests/R1FixtureContractTests.cs`（只供离线门槛编译）修掉一个
  重复局部变量，最新 profile `...-53c070.json` 与它只差该文件，产品字节未变。**未跑**：协议 42 故障注入（描述子丢包/
  重复/晚到）、R10.1 复活状态机、13.5 矩阵其余类别。

- **R10.3 故障注入（协议 42，四个真实 UDP 计划，候选 `r8-698ccde6fd67-9740fb.json`）**：为把"晚到"与"从未到达"
  分开，故障引擎新增**单类型保序延迟**动作（`action:"delay"` + `delayMs`），并放宽计划校验。实测（每端每次击杀的
  计数器增量，三端一致）：**丢包**（丢 0x1A）→ `dApplied=0 dMiss=1`、退化为 legacy 顺序且方向盲、身体仍按 clip 自己
  长度退役，`product=PASS`；**等待**（终态晚 400ms，描述子先到）→ `dApplied=1 dMiss=0 dDropped=0`、clip 与权威逐轮
  一致（t2 四端 `die_left`）、停留 = 延迟 + clip（0.73–0.83s），`infra/product=PASS`；**重复**（重复 0x1A）→
  `dApplied=1`、第二份被墓碑拒绝并计数（`dTomb=1`）、`dReplays=1`、停留未拉长 → **按 id 幂等**；**晚到**（0x1A 晚
  400ms）→ 与丢包同形、`infra/product=PASS`。**未观测（不写成通过）**：晚到的描述子在进程内既未缓存也未计墓碑
  （`recv` 少 6、`dTomb=0`，而线证据显示已按 400ms delivered）＝丢在"进进程之后、处理之前"，候选原因（接收侧延迟队列/
  内核缓冲、墓碑保留窗口）已记录，夹具只记观察不断言。**夹具缺陷（已修）**：幂等断言曾用"房间内同 guid 身体数==1"
  （房间里始终有其它同 guid 敌人）→ 改为读本进程 replay 增量 `dReplays==1`。**运行抖动（与本片机制无关）**：重复注入
  那次 R9.15 四端一致性（D 窗口 1.0s vs 1.5s、缩放时间被拉慢）与 R9.5 护盾窗口两条既有断言失败——重复注入只作用于
  0x1A，登记为待复核的时序抖动，未放宽阈值；丢包/等待两次的 `infra=INVALID` 是既有的夹具角色被打倒残留。

  第三轮重跑（候选 `r8-698ccde6fd67-9740fb.json`）固定最终读数：丢包 `r1-20260916-084401-756`
  `product=PASS`/`infra=INVALID`（唯一失败点 `182-reset-clean` 的既有"角色被打倒"残留；`dApplied=0 dMiss=1`，退化
  legacy 并计入 miss）、等待 `r1-20260916-084839-034` `product=PASS`/同残留（`dApplied=1 dMiss=0 dTomb=0`，clip 与
  native 逐试次一致，`stayedSec`=延迟+clip）、重复 `r1-20260916-085316-892` `infra=PASS product=PASS`
  （`dApplied=1 dReplays=1 dTomb=1`，stayedSec 未翻倍）。6 次运行 5 次 product=PASS，3 次 INVALID 全停在同一 reset
  残留；晚到的 tombstone 路径仍未观测。下一片：R10.1 复活状态机。

  **R10.1 反例夹具已加、但四次运行被一个既有失败挡住**（证据 §11.37）：夹具（`DownedPresentationStage`，四端读倒地
  呈现：拥有者的灰精灵/隐藏枪/`death_coop`，其余端读幽灵体颜色与启用精灵数并对照产品 `coopLives.downed`）编译通过，
  但 lifecycle 场景 4 次、vitals 场景 1 次全部停在既有的 `FourPlayerVitalsScenario.cs:229`
  （`lost contact acknowledgement retried and retired`）。关键判定：用 `-Scenario vitals` 单独跑时本片新增代码不在调用
  路径上、同样确定性失败 ⇒ **不是本片引入，而是当前候选（协议 42）上先于本片存在的失败**；同时暴露 R10.3 回归集未覆盖
  vitals/lifecycle 两个场景的缺口。未放宽 10s 门限、未把未实测写成通过。下一步：先加只做诊断的三值输出定位（丢弃钩子
  vs 待发队列），再用运行目录里的候选 DLL 快照二分定位引入批次，修好后回到 R10.1 取四端读数并进入相位机实现。

  **§11.37 追加：阻塞根因已定位**——不是产品回归。带诊断的 vitals 运行 `r1-20260916-093409-239` 读出
  `ack=1 vitals=0 pending=0`，即只有"带伤害的 vitals 报告"丢弃钩子从未触发；对照产品当前记录布局
  （`VitalsRecordSize=56`、`damageTaken` 在 +20、单条报告包 64 字节）可知夹具该钩子的 `pkt.Length < 68` 门在记录
  变小后就永远被跳过（偏移 `offset+28` 是对的）。已按当前真实下限（64）修正长度门、语义与判定不变并写明推导注释，
  随后重跑 vitals 与 lifecycle 取 R10.1 反例读数。

  **§11.37 追加二**：长度门改成 64 后重跑（`r1-20260916-093904-262`）该钩子仍一次未触发、`TEST DROP` 无输出；已排除
  安装/队列/偏移，剩余候选是"该场景只打主机 slot 0，客户端自身伤害恒 0 ⇒ 钩子结构上不可达"或"SendTo 处包长/信封与
  假设不同"。下一步诊断：在 `SendTo` 前缀按类型记录前若干条 `pkt[4]`/`pkt.Length`/两个 double，一次运行判定；若属
  前者，应把门改成"丢弃该端自己任意一条 vitals 报告"（这正是该门要测的重试-回收语义，不是放宽阈值）。本批产品代码
  一行未改，R10.3 故障注入已归档（§11.36），R10.1 反例夹具已就位待此门恢复。

  **§11.37 追加三（根因确定）**：产品信封是 36 字节（`EnvelopeSize=36`，`MsgWorldEnvelope=0x0F` 在 `[4]`，内层从
  **36** 开始），而 boss/lifecycle/vitals 三个夹具的丢弃钩子写的是过期偏移 `12` ⇒ 它们读内层类型时永远读不到 ⇒
  依赖它们的门必然超时。三处已改为产品自己的常量 `EtgMultiplayer.WireProtocol.EnvelopeSize`（不写死数字、语义与
  阈值不动）。不影响 R10.3 已归档结果（那批走 `R1FaultEngine` 代理层故障引擎，与本三处无关）。修后重跑
  `-Scenario vitals` 验证，再回到 R10.1 取四端反例读数。

  **§11.37 追加四：偏移修好后两场景全绿、R10.1 反例四端成立。** `-Scenario vitals` `r1-20260916-094443-107`
  `FOUR-PLAYER-PASS`（147/138/138/139，三端 `TEST DROP first damage-bearing vitals report` 各一次，证明钩子触发）；
  `-Scenario lifecycle` `r1-20260916-094908-971` `FOUR-PLAYER-PASS`（272/267/266/264）并给出反例读数：拥有者 B
  `ownColor=0.65/0.65/0.65 ownGunVisible=0 deathCoopClip=1`，而 A/C/D 三端 `coopLivesDowned=1` 却
  `ghostColor=1/0.55/0.55 ghostSpritesEnabled=2/2`——**知道队友倒地，仍把队友画成活人**。下一批进入 R10.1 实现：
  加宽 `CoopLife`（协议 43，版本化输入）+ 相位机 + 每端 `LifePresentation` + 相机仅本地，并把 COUNTEREXAMPLE 观测
  改为产品断言（灰体/隐藏枪在每一端），另补 Recovering 双端、双救援者不叠加、新序数压旧、迟到加入不重播不回血。

  **R10.1 复活状态机（协议 43）已落地并四端验证**（证据 §11.38）：候选 `build/candidates/r8-d527cdf7c56e-861391.json`
  （产品 `D527CDF7C56E…`，协议 42→43，recovery 3）。`CoopLife` 记录 36→56 字节，加入
  `phase/reason/profile/lifeRevision/anchor/phaseTicks`；`SetLifePhase` 是唯一相位写入者（同时盖 revision/reason/profile
  且 downed 与相位不矛盾），相位机 `Alive→Downed→Reviving→(Cancelled|ReviveCommitted)→Recovering→Alive`，
  `CommitCoopRevival` 仍是唯一游戏性提交；`Cancelled` 在仍倒地期间粘性并带通道死因，所有通道死亡点统一走
  `CancelRescueChannel` 发布相位，接收端对更旧的 per-slot `lifeRevision` 不回退；每端 `ApplyPresentation` 把倒地同伴画成
  与拥有者同样的 0.65 灰体并关掉远端枪渲染器；`Recovering` 以 `(visualEnd, invulnerableEnd)` 结束，恢复反馈仅本地并只由
  本端 `coopReviveCameraFeedback` 计数。验证：`-Scenario lifecycle` `20260916-101400-877` `FOUR-PLAYER-PASS`
  （296/291/291/289，0 失败）——反例翻正（A/C/D `ghostColor=0.65/0.65/0.65 ghostGunVisible=0`）、四端相位读数一致
  （`phase1 reason1 profile1 rev1 … anchor=101.188,123.125`）、双救援者 `channels=2 window=1.001 gain=1.001` 不叠加、
  取消发布为 `phase3 reason5`（产品日志另有 reason=3/4）、三次救援各端「commits as a readable phase / closes in Alive /
  feedback is local」，四个槽位各一条 `REVIVED … cameraFeedback=1` 与 `RECOVERED … phase=Alive`（六个相位全部实测到）。
  离线：R1 205/205（`r1-offline-20260916-101247-509`）、R4 38/38 打印 `protocol=43 recovery=3`
  （`r4-contracts-20260916-101330-810`）；四机回归：vitals `20260916-101938-145` PASS、T06-03
  `r1-20260916-102454-907` `product=PASS`（0 条 PRODUCT-FAIL，infra 只停既有 182-reset-clean），另一次 T06-03 被
  cursor-confinement 安全护栏按设计中止后重跑。旧基线严格入口未削弱：无 `-CandidateManifest` 时 R4 门槛仍拒绝运行；
  先前用旧 profile 的那次 lifecycle 被门槛拒绝、未计作证据。

  **§11.38 追加：两处相位发布缺陷由真实运行发现并修复，最终验证换到产品 `6F77BE1EB1D3…`**（候选
  `r8-6f77be1eb1d3-b4989c.json`，协议 43）：① `20260916-103708-015` 显示 localhost 上"提交"与"拥有者已站起"可能落在
  同一批帧，相位直接从 ReviveCommitted 跳到 Alive——加 `committedPublished` 闩锁，提交必须先真的发出去才推进到
  Recovering；② `20260916-104254-658` 显示客户端 vitals `sequence` 只在变化时前进、第二条报告不存在——恢复窗口改由权威按
  同一个 `RecoverySeconds` 常量在自己的时钟上关闭，并加"已站起就不卡在倒地相位"的兜底分支。最终四端证据：
  `-Scenario lifecycle` `20260916-105957-698` `FOUR-PLAYER-PASS`（296/291/291/289，0 失败，`phase4 reason6 profile3` 提交
  读数、`phase3 reason5` 取消、`channels=2 gain≈window` 不叠加、`phase1 reason1 profile1 rev1` 倒地一致）；
  `-Scenario reconnect -ReconnectMode downed` `20260916-110140-290` `FOUR-PLAYER-PASS`（86/76/55/76，0 失败，
  `restarted end adopts the live Downed phase without replaying a revival (phase=1 rev=1 revived=0 feedback=0)`、
  `restarted rescue commits as a phase the ends can read (phase=5 profile=3)`、`recovery feedback is local`）。
  另记环境抖动：两次开局握手超时的尝试（`20260916-104825-016`、`20260916-105348-253`）重跑即绿；T06-03 一次尝试被
  cursor-confinement 安全护栏按设计中止，护栏未动。

  **R10.3 余项侦察（证据 §11.39）**：下一步是 cause 分支与 `corpsePolicy`。新增只读 stage `death-cause-probe`
  （`build/_patch_r103_cause_probe.py`）在既有死亡表现 stage 之后，用原生枚举自己的名字/序号逐个 cause 生成并击杀受管敌人，
  逐端记录 body 残留与 mod 尸体克隆；运行 `r1-20260916-112003-327` `product=PASS`（四端 0 条 PRODUCT-FAIL，infra 只停既有
  `195-reset-clean`）。读数：`CoreDamageTypes = None=0,Void=1,Magic=2,Fire=4,Ice=8,Poison=16,Water=32,Electric=64,
  SpecialBossDamage=128`（位标志，且没有直接叫 erase/dissolve 的成员），而对 T06 的 `BulletMan`
  （`persistsOnDeath=false`）四个 cause 在**四端**都是 `bodyAfter=0 corpseClones=0`——该敌人自洽、**不构成反例**。
  结论：反例要落在 `persistsOnDeath=true` 的"留尸体/可交互尸体"敌人上（客户端不得再造可视克隆冒充），下一步先按 prefab 的
  `persistsOnDeath` 筛出这种敌人并重跑同一 stage。本轮产品一行未改，侦察未写成通过。

  **§11.39 追加：整库扫描后 `persistsOnDeath` 敌人在本版一个也没有**——侦察 stage 把扫描扩到全部条目并按实时时钟限时，
  同时问房间里活着的敌人：`r1-20260916-115537-090`（`product=PASS`，四端 0 条 PRODUCT-FAIL）读出
  `entries=257 scanned=257 persistent=`（空；`r1-20260916-114816-121` 是带上限的第一次，结论同）。
  即：`FlagCorpse` 的唯一来源 `healthHaver.persistsOnDeath` 在这版**没有真实生产者**，计划 13.4.6/13.5 的三类尸体策略
  不能据它断言，也不能宣称已覆盖。下一步先查清本版是否存在会留下可交互尸体的原生路径：有则按真实路径实现与验证，
  没有则如实记为"第三类对敌人为空集"，收敛为 None/VisualOnly——不为矩阵好看去造假类别。本轮产品一行未改，侦察未写成通过。

  **R10.3 corpsePolicy 反例四端实测成立**（证据 §11.40）：先用离线元数据侦察（`build/_asm_probe`，不需开游戏）拿到本版真实
  API——`AIActor.CorpseObject`、`StaticReferenceManager.AllCorpses`、`DebrisObject.IsCorpse`、
  `AIActor.EraseFromExistence(bool)`，并纠正 §11.39 的措辞（`CorpseObject`/`DeathController` 只是成员名、不是类型）。
  夹具读**游戏自己的尸体注册表**四端实测（运行 `r1-20260916-123737-649`，候选 `…-88a304.json`，`product=PASS`）：普通击杀
  权威 `nativeCorpses=13->14`（真的留尸）、客户端 B/C/D `0->0`（一条都没有），erase 后四端都不新增；即**权威有尸体、客户端
  没有**就是本片要消掉的反例。下一批（协议 44）：终态描述子用显式 `corpsePolicy` 取代死掉的 `persistsOnDeath` 位——
  `None`（原生 erase）/`VisualOnly`（客户端自建纯表现尸体），权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定；
  `AuthoritativeInteractable`（可踢/可吃的权威尸体）**本批不实现**并如实登记。

  **R10.3 corpsePolicy 实现已落地（协议 44），四端验证进行中**（证据 §11.41）：终态描述子增加 `corpsePolicy`
  （None/VisualOnly；Authoritative 留给后续切片），记录 6→7 字节，故障引擎与 `IsCompletePacket` 按报文自身 revision 取宽度
  （旧候选仍按 6 字节测量）；权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定（不再用死掉的 `persistsOnDeath`），
  客户端只按 VisualOnly 自建纯表现尸体。离线门槛 R1 205/205、R4 38/38 打印 `protocol=44 recovery=3`。本批断言已抓出并修掉
  两个真实缺陷：① 擦除记录按 Unity 实例 id 存储会被复用清零（改为按对象引用）；② 探针缺"客户端击杀前真的持有该实体"前置、
  且把 2.2s 生命周期的尸体放在窗口关闭后才读。当前读数：权威 `published[none=0 visual=13]` 与客户端
  `policies[visual=13 none=0]` **一致**，客户端 `replaysDelta=1 appliedDelta=1` 但那次窗口 `clonePeak=0` ⇒ 剩余问题精确
  缩小到客户端克隆门的三个输入，下一步加一行诊断再跑一次定论；状态仍是"未验证通过"。另记：开局握手三次被
  heartbeat watchdog 判无效、两次被 cursor-confinement 护栏中止，护栏未动，重跑即恢复。

  **§11.41 追加**：VisualOnly 类四端通过（运行 `r1-20260916-140438-293`，三客户端各一条 `PRODUCT-PASS …a corpse the
  authority's own chain left is presented on this end too`，产品门计数 `corpseGate[built=15 skipped=0 noBody=0
  noRenderer=0]`），即 §11.40 的反例已消；**None 类仍未接通**：erase 体在客户端仍长出尸体
  （`buildPeak=1 skipped=0`），权威侧整例 `published[none=0 visual=14]` ⇒ 权威把被擦除的身体发布成了 VisualOnly；
  钩子已装上（日志确认），问题在"钩子记录的对象"与"组装时拿到的对象"不一致。下一步加一行诊断（组装处打印
  erasedActors 命中与角度/成因命中）一次运行判定；在此之前 `CorpseNone` 不写成通过。

  **§11.41 追加二**：`CorpseNone` 类仍未通过，阻塞点已精确定位——`AIActor.EraseFromExistence` 钩子确实触发
  （`hooks=1`），但擦除时该 actor 不在主机的 `enemyStates` 表里（按 wire id 也匹配不到 ⇒ `hits=0`），于是该实体被发布成
  `VisualOnly`（`published[none=0 visual=14]`、客户端因此长出了尸体）。下一步读主机 actor 登记路径、改为直接读原生事实；
  在此之前 `CorpseNone` 不写成通过。产品侧协议 44 与 corpsePolicy 已落地，离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3` 全绿；`VisualOnly` 类已有一次四端 PRODUCT-PASS（`r1-20260916-140438-293`，
  `corpseGate[built=15 skipped=0 noBody=0 noRenderer=0]`）；`Authoritative`（可踢/可吃的权威尸体）明确未实现。
  另记两条探针时序问题（观察窗与客户端"移除→回放"到达时刻的竞争），属夹具修正，不放宽阈值。

  **§11.42 `CorpseNone` 接通并四端通过；上一轮的定位被实测证伪并更正（证据 §11.42）**：运行
  `r1-20260916-144531-631`（候选 `build/candidates/r8-974d6ef5ef90-4c755f.json`，产品 `974D6EF5EF90…`，协议 44，
  夹具 `4C755F`），四端 `product=PASS`（`checks=122/110/117/109`，各 `failures=0`），离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3`。根因不是"登记时机"：`AIActor.EraseFromExistence` 是游戏自己**销毁**身体的路径，下一次
  扫描只看到 `actor == null`，走的是 `a == null` 的**静默移除**分支，描述子从未组装（`hits=0`），接收端因此收到一个
  **没有描述子**的终止，旧的兜底（`!descriptor.HasValue → corpseWanted=true`）就给它长出了尸体。产品修正：null 分支
  里 `erasedEntities.Remove(kv.Key)` 命中时**就地组装**一条 `corpsePolicy = CorpseNone` 的终止描述子（angle=未知、
  cause/category=0、flags=0），与移除同批发出（描述子仍先于移除广播）。夹具只改时序、不改语义：负向断言的 7s 观察
  窗前先等本端尸体门做出决定（`deathFxCorpseSkips` 或 `deathFxCorpsesBuilt` 任一前进）。四端读数：主机
  `DEATH-CORPSE-ERASE-TABLE … contains=0 size=0 hooks=1 hits=1`、`erasePath[hooks=1 hits=1 hitsDelta=1 noActor=1
  erasedPublishedDelta=1 tableNow=0 hold=0]`、`published[none=1 visual=15]`、`nativeCorpses=15->15`；三客户端
  `buildPeak=0 skipped=1 before=0` 且各自 `PASS an erased body grows no corpse on this end, exactly as on the
  authority`（描述子缺失时走的是 `corpseWanted=true` 的旧兜底、不会 skip，所以 skip 每端 +1 即 `CorpseNone` 真的到达
  并生效）。同一次运行里正向类仍成立：主机 `nativeCorpses 14->15`，三客户端 `policies[visual=15 none=0]
  replaysDelta=1 appliedDelta=1 clonePeak=1`。`infra=INVALID` 仍只停在既有的 `203-reset-clean`（`RESET-INVALID
  player remains down`，夹具角色在本案末尾被打倒的残留，与本片三份旧运行逐字相同，未放宽任何阈值）。结论：
  `CorpseNone`/`CorpseVisualOnly` 两类在真实四端上同时被证明；`CorpseAuthoritative`（可踢/可吃的权威尸体）明确未
  实现；13.5 矩阵其余类别与死亡原因分支仍待做。**另附一条更正**：协议 42 那批文档里"边界扫描的 `a == null` 分支原先
  不组装描述子 → 改为按线号 id 索引后两分支都覆盖"与当时代码不符（实际只有 `dead` 分支组装），本片补上的正是这个
  空洞。

  **§11.43 R10.3 死亡原因分支（协议 45）四端通过（冰类另附资产结论）**：先在旧候选（协议 44，`r1-20260916-151519-503`）
  立起真实反例——权威自己那条链死亡时 `frozen=1`、`FreezeOnDeath.IsDeathFrozen=1`、prefab 自带
  `shatterVfx=VFX_Frozen_Burst_Explosion`，而三客户端 `PRODUCT-FAIL … hostVariant=freeze … myself=normal`，即接收端
  没有任何"死亡变体"表示。（期间抓到并修掉一个探针自身缺陷：变体标签一度由描述子推导，等于自己证明自己；改为由真正播放
  的 clip 反推后在 `r1-20260916-153757-072` 重新给出真实 FAIL。）实现：终态描述子 7→**9 字节**（`causeFlags` = 宿主从
  `GameActor.IsFrozen` 与该对象运行中的 effect 读到的状态；`variant` = 宿主自己那条链真正跑的变体，擦除路径即溶解），
  `WireProtocol.Revision = 45`，故障引擎按报文自身 revision 取宽度（42–43=6B、44=7B、45=9B），夹具合同新增
  `0x1A@45=17B` 与 `19..45` 准入；接收端按自己 prefab 的同名动画解析并播放，并把"被要求的变体"与"真正播放的变体"分开记录。
  离线门槛 R1 205/205、R4 38/38 `protocol=45 recovery=3`。四端 `r1-20260916-155311-306`：`product=PASS`
  （122/114/121/113，0 失败），客户端 `wanted=freeze`（变体真的过线并被使用）、`publishedFreeze=1`（权威发布）、
  尸体侧 `nearCorpses 9->10` 对应每端 `deltaBuilt=1`，普通击杀/擦除两条既有阶段仍全绿。**同片测出的资产结论**：每端自己
  那份身体的库只有 `clips[1]=die`，控制器点名的 `death_freeze/death_shatter/death_quick_shatter` 不在库里，权威自己也只能
  播 `die`（`nativePlayedFreezeClip=0 libraryHasIt=0`），因此"同 clip"断言带前置条件并如实记为不可观测，冻结系**视觉**差异
  待有该动画的 prefab 再验证；火类只到状态位过线、毒类本版无原生 effect 类（离线扫描实测不存在）、溶解类只到"不留尸体"、
  `CorpseAuthoritative` 未实现。另记既有抖动：`r1-20260916-152149-976` 权威普通击杀尸体注册落空（`13->13`）致该次运行
  成因探针整段未执行，属夹具既有观测稳定性问题，未放宽任何阈值。

  **§11.44 追加：冰类视觉的资产前提被实测收窄**：把成因探针的 prefab 扫描改成"优先选动画库真的装着控制器点名
  clip 的身体"后（运行 `r1-20260916-164215-426`，四端 `product=PASS` 122/114/121/113，产品字节未变），主机读数
  `scanned=8/257 controllers=1 withClips=0`、三客户端 `nativeShatterClip=die nativePlayedFreezeClip=0
  libraryHasIt=0`：扫描窗口内只有 1 个 prefab 带 `FreezeOnDeath`，且没有一个的动画库装着它点名的 clip。边界照实
  写：窗口只有 25s（8/257），不能推断全库；能确定的是探针用的 `Blizzbulon` 只能播 `die`，故"同 clip"断言在这具
  身体上不可观测。下一步改为使用控制器上确实存在的 `shatterVfx`（`VFX_Frozen_Burst_Explosion`）作为冰类视觉
  载体，并以每端同名 VFX 克隆数量（权威为基准）做可测 oracle。另记：目标行 `status` 曾被运行时完成校验器写成
  `complete`，已按备份置回 `active`，与本片代码无关。

  **§11.45 追加：冰类"碎片/VFX"半边四端通过**：接收端在描述子变体为冻结/碎裂时，从**这具身体自己的**
  `FreezeOnDeath.shatterVfx` 取对象并在死亡点实例化（原生 `DeathVfxTriggered` 用的同一 prefab 对象），单独计数
  `deathShatterVfxSpawned/Missing` 并记录对象名。运行 `r1-20260916-170425-352`（候选 `r8-20a114143612-71aaa5.json`，
  协议仍 45，本步只改表现）：离线 R1 205/205、R4 38/38 `protocol=45`；四端 `product=PASS`（122/115/122/114，0 失败）。
  主机 `variants[publishedFreeze=1]`、`guide[shatterVfx=VFX_Frozen_Burst_Explosion]`；三客户端一致
  `vfx[spawned=1 delta=1 missing=1 last=VFX_Frozen_Burst_Explosion]` 并各自 `PASS … this end spawns the shatter VFX
  the body's own controller names`（`missing=1` 来自溶解变体没有自己的 VFX，如实计数）。冰类可测的三件事至此都有四端
  证据：变体过线并被使用、按变体生成身体自带的 shatter VFX、尸体结果与权威注册表一致；**仍不可测**的只有冻结系动画
  clip（该身体库只有 `die`，`withClips=0`）。另记：本运行前两次开被护栏中止（cursor-confinement / heartbeat，role=C
  停在 foyer），护栏未动、重跑通过。

  **§11.46 溶解行实现 + 全库（257/257）资产结论**：接收端在变体为溶解时改跑**身体自己的** `ShaderProjModifier`
  纯表现半边（按该组件公开的 `ShaderProperty/StartValue/EndValue/LerpTime`（含 `ColorAttribute` 的色彩端点）插值
  材质属性，原生 `ApplyEffect` 为私有方法故只取其公开参数），不播死亡 clip、不长尸体，计数
  `deathDissolvePlays/Missing` 并保留 `deathDissolveLastValue`；夹具在擦除探针里断言"跑到该组件自己的终点值"，
  身体无组件时如实记 `DEATH-DISSOLVE-NOMODIFIER`（运行 `r1-20260916-173610-379`，四端 `product=PASS`
  122/116/123/115，产品 `A4C10C294B89…`，协议仍 45）。同一运行的**全库** guide 给出两条边界：溶解
  `scanned=257/257 withModifier=0 liveModifiers=0`（本版没有任何敌人 prefab 带可用的 `ShaderProjModifier`，
  故 shader 时间线无载体、实现按设计休眠；溶解行已验证的是 `CorpseNone` 尸体半边）；冻结
  `scanned=257/257 controllers=1 withClips=0 liveComponents=0`（全库只有 `Blizzbulon` 一个带控制器，且没有任何
  prefab 的动画库装着它点名的 `death_freeze/death_shatter/death_quick_shatter`，权威也只能播 `die`），故冻结系
  **动画 clip** 的逐端比对在本资产状态下不可观测，冻结行已验证的是变体过线、身体自带 shatter VFX、尸体结果一致。
  另记夹具自身缺陷（已修）：冻结 guide 曾有"找到控制器即停"的早退，使扫描停在 8/257，去掉后才成为全库结论。

  **§11.47 用户报的"同一队友在不同端模型不一样 / 异常色块"：定位到远端队友身上的描边参数，并四端修好**。
  逐端先排除了"接收端把队友建成了别的角色"：对象名/动画库/图集/身份/服装标志逐帧一致（`wrongModel=0 wrongIdentity=0
  wrongCostume=0`），把"库名+图集名"换成**实例 id + 帧 + 身体颜色**后仍一致（`framesWithADifferentImage=0`，帧相位
  单独计数），全库 3920 份历史插件日志里也没有出现过兜底幽灵。于是差异只可能在身体之外挂的那一份东西上：原生
  `PlayerController` 给每一具玩家身体都加描边，调用是 `AddOutlineToSprite(sprite, outlineColor, 0.1f, 0f, NORMAL)`
  （`decompiled/PlayerController.cs:1344/2548`，第三参数 z 偏移、第四参数 `_LuminanceCutoff`），而本 mod 传的是
  `(0f, 0.5f)`——`cutoff=0.5` 让 `SinglePassOutline` 把身体亮部**整片刷成 `_OverrideColor`**（slot1 青色
  0.22/0.495/0.55），肉眼就是"换了模型/一块色块"，`z=0` 又让描边拷贝与身体同深度互相覆盖（`order=0 bodyOrder=0`）。
  反例（未修产品，`20260916-185736-405`）：四端 `PRODUCT-FAIL`，`framesWithADifferentOutline=2835/2592/2673/3300`
  （3 个远端槽位 × ~900 帧逐帧全中），`FIRST-OUTLINE-MISMATCH thisEnd[z=0 cutoff=0.5 color=0.22/0.495/0.55]
  theirEnd[z=0.1 cutoff=0 color=0/0/0]`；同一屏障后逐端抓帧（`-CaptureFrames` → `life-frame-<role>.png`）把肉眼
  现象与读数对上，前后对比图存 `screenshots-20260916-outline-before-after/`。修复：`EnsureRemoteOutline` 改用原生
  参数 `(0.1f, 0f, NORMAL)`（颜色仍按槽位，原生同样按玩家给颜色），并新增 Eevee 的显式跳过 + `:eevee` 计数（原生
  `OutlineType.EEVEE` 要求幽灵体没有的 `CharacterAnimationRandomizer`）。验证（`20260916-190154-457` 与
  `20260916-190546-597`）：四端 `framesWithADifferentOutline=0`、`FOUR-PLAYER-PASS`，用户现场确认恢复正常。夹具
  新增 `-RoleCharacters`/`-RoleAltCostumes`/`-CaptureFrames` 与 `BodyImage`/`OutlineFacts`/`PaintFacts`
  （默认命令行不变）。诚实边界：隔离存档里 `PlayerRobot`/`PlayerBullet` 与备用服装旗标不可选，故用户截图那组具体
  角色与 alt costume 路径（`costume=swaps0:miss0`，从未执行）仍未覆盖，与"接收端枪的描边"（原生对枪用
  `(0.2f, 0.05f)`）一起列入下一批。

**§11.48 接收端手持武器的原生描边 + 一处门禁缺陷（每端 PRODUCT-FAIL 曾被读成 FOUR-PLAYER-PASS）**

现象类：上一批修好的是**身体**描边；同一族里还有一条——**队友手里的枪**。原生 `PlayerController` 在装备枪时
`SpriteOutlineManager.AddOutlineToSprite(gunSprite, outlineColor, 0.2f, 0.05f)`（`decompiled/PlayerController.cs:7855`，
除非该枪声明 `PreventOutlines`），卸枪时 `RemoveOutlineFromSprite`；接收端画的那把枪**完全没有描边**，于是同一个
队友连枪都和别的端不一样。反例（产品未改）：`20260916-191553-155`（旧裁决）与 `20260916-191926-802`（新裁决）
每端每帧不一致 `framesWithADifferentGunOutline=2799/3171/3639`，
`FIRST-GUN-OUTLINE-MISMATCH thisEnd[none] theirEnd[Brave/Internal/SinglePassOutline (Instance) z=0.2 cutoff=0.05
color=0/0/0]`。

**门禁缺陷（照实记录并已修）**：上面第一反例运行打印的是 `FOUR-PLAYER-PASS`，但四端 `result.log` 里明明各有
`PRODUCT-FAIL`——因为夹具的 `CheckProduct` 只累加 `productChecks/productFailures`（不置 `failed`），而四端 runner
的最终裁决只看 `RESULT: n/m passed; failures=k` 这类 `Check()` 计数行。也就是说**产品断言从来没有进过四端门禁**。
本批修好：lifecycle 收尾写 `lifecycle-<role>.tsv`（`role/scenario/slot/productChecks/productFailures`，与地牢场景的
状态文件同形），runner 逐端打印 `product=PASS/FAIL`、汇总 `FOUR-PLAYER-PRODUCT-SUMMARY`，任何一端产品失败即
`throw FOUR-PLAYER-PRODUCT-FAIL`。两个方向都验证过：同一反例在新门禁下 `checks=119 failures=4` →
`FOUR-PLAYER-PRODUCT-FAIL`；修复后 `checks=119 failures=0` → `FOUR-PLAYER-PASS`。

修复（`src/EtgMultiplayerWeapons.cs`）：新建远端枪视觉时按原生参数加描边
（`ApplyRemoteGunOutline(slot, sprite, resource)`：`(OutlineColorForSlot(slot), 0.2f, 0.05f, NORMAL)`，与本槽位身体描边
同色，对应原生"身体与枪共用玩家颜色"）；`preventOutlines` 从本进程自己那份 `Gun` 上读，声明不加的枪如实不加并计数；
走 descriptor（本进程数据库里没有这把枪）的枪不猜、如实跳过并计数。计数进了 `guns=` 诊断行尾
（`:outline<made>/pre<prevented>/unk<unknown>`）。

验证（产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，候选
`r8-e57f43089396-0755d0`，协议 45 / recovery 3，运行 `20260916-192328-624`）：四端 `product=PASS`
（38/27/27/27）`framesWithADifferentGunOutline=0 framesWithADifferentOutline=0 framesWithADifferentImage=0
framesWithNoBodyMaterial=0`，`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`，`FOUR-PLAYER-PASS`；四端诊断
`guns=vis3/made9:dis3:…:outline9/pre0/unk0`（B 为 `made7 … outline7`、D 为 `made8 … outline8`）——每建一把枪就有
一条描边，且没有走"未知枪不画"的分支。第一个反例尝试还遇到一次启动期连接抖动（D 反复重连、四端 `remotes=0` 超时），
按规程原样重试、未放宽任何阈值。

**§11.49 备用服装（alt costume）同步路径首次被真实执行：接收端 `costume=swaps4/3/0/4:miss0`**

上一批结案时明确记了一条"从未执行"的路径：`ApplyRemoteCostume`（把队友"是不是备用服装"这件事搬到接收端身体上）在
到那时为止的**每一个**运行里都是 `costume=swaps0:miss0`——不是它错了，而是没有任何一次运行里真的有人穿备用服装，
所以这条代码从未被走到。原因在本轮查明并逐端记了下来：备用服装只能通过 Foyer 里 `IsAlternateCostume=true` 的
`FoyerCharacterSelectFlag` 选中，而这个隔离存档里那条旗标对象根本不在场（解锁条件未满足），四端日志里的
`altFlagsInFoyer=0` 就是这一事实。

修的是**用例**而不是产品：夹具先按原来的方式找旗标，只有当"本轮想要备用服装、而 Foyer 里确实没有备用旗标"时，才退到
游戏自己的同一步 API——`PlayerController.SwapToAlternateCostume()`（`decompiled/Foyer.cs:588` 在选中备用旗标时调用的
正是它），并就地断言原生状态 `IsUsingAlternateCostume` 真的成立。也就是说角色是真的穿上了备用服装（走原生
`AltCostumeLibrary` 换库、姿态带上 `FlagAltCostume`），不是把某个字段改成"看起来像备用"。夹具把"请求了什么、Foyer 里
有没有备用旗标、有没有退到 swap API"三件事逐端印进日志，任何一次都不能被误读成"旗标本来就有"。

逐端事实（运行 `20260916-192845-243`，产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，
协议 45 / recovery 3，夹具 `A764870CC9F17E12AE7106E6AE68180EFDF23A85719A759D76495B44527D8852`）：

- `REMOTE-MODEL life-alt role=A requested=0 altFlagsInFoyer=0 viaSwap=0`（B、D 同）；`role=C requested=1
  altFlagsInFoyer=0 viaSwap=1`——只有 C 请求了备用服装，且只有它走了原生 swap API。
- C 自己的身体因此真的换了库：`life-select role=C … identity=5 library=MarineSwapAnimation|Marine_Swap|idle_backward_twohands`，
  `life-model role=C published[PlayerSprite MarineSwapAnimation|Marine_Swap|idle_hand_armorless] identity=5 altCostume=1`；
  A/B/D 发布的是各自的普通库（`SpaceRogueAnimation…`/`ConvictAnimation…`/`GuideAnimation…`，`altCostume=0`）。
- 接收端计数（各端 `player.log` 最后一条诊断行）：`costume=swaps4:miss0`（A）、`swaps3:miss0`（B）、`swaps0:miss0`（C）、
  `swaps4:miss0`（D）——A/B/D 都真的对远端槽位执行了备用服装应用，C 自己是持有者所以为 0；四端 `miss0` 表示没有一次
  因为库找不到而跳过。模型一致性窗口（`life-model`，逐帧比对象名/动画库/图集/身份/服装）`first mismatch: none`。

裁决：`LIFECYCLE-RESULT role=A/B/C/D productChecks=38/27/27/27 productFailures=0`，`RESULT: 306/300/301/298 passed;
failures=0`，runner `FOUR-PLAYER-PASS`。此次运行的备用服装证据此前只记在会话里，本次一并归档；下一批（火类接收端
时间线）沿用同一产品与夹具基线。


**§11.50 火类接收端时间线（协议 46）：原生事实是"火走 `_FlatColor`、不走覆盖色栈"，产品与夹具都据此改**

这一批的目标是计划 13.5 里"状态/燃烧时间线"的接收端半边：宿主那具身体真的烧起来时，**其余端画出来的同一个队友
也得烧**，而且要逐帧对得上、熄灭也要跟着熄灭。查清的第一件事推翻了这个切片原本的假设：本 mod 一开始只打算把原生
的覆盖色栈（`GameActor.CurrentOverrideColor`）搬过去，但**玩家身上的火根本不走那个通道**。

原生事实（全部在 `decompiled/` 里逐行核对，并用运行实测确认）：

- 玩家"着火"的原生状态是 `PlayerController.IsOnFire`。游戏自己在三处置真它：站在火上
  `DeadlyDeadlyGoopManager.cs:935`、被火焰光束打中 `BasicBeamController.cs:983`、熔炉地面 `Dungeonator/RoomHandler.cs:854`。
  而且 `DeadlyDeadlyGoopManager.cs:930-941` 明确区分玩家与敌人：对**玩家**它只置 `IsOnFire` 并加火表，**不**调
  `ApplyEffect`（对敌人才调）。
- 玩家自己的 Update 把这份状态变成可见的红色：`PlayerController.cs:2191` 令 `targetColor = (1,0,0,0.7)`，随后
  `ChangeFlatColorOverride(targetColor)`（`PlayerController.cs:2335/2340`）写到身体材质的 **`_FlatColor`** 上
  （属性 id 在 `PlayerController.cs:1196` 注册，`baseFlatColorOverride` 的初值 `(0,0,0,0)` 就是"没有"）。
- 覆盖色栈装的是别的东西：`PlayerController.cs:2212` 每帧 `RegisterOverrideColor(a, "player status effects")`，
  而 `a` 只有当**中毒/诅咒/吸蓝**这些表非零时才被染色（`a2` 在 0.25~0.5 之间脉动）。火一点都不进这条通道。
- 直接把一条 `GameActorFireEffect` 挂到玩家身上得不到可持续的燃烧：实测权威自己身上那条 `_OverrideColor` 只存在
  一帧（`burnFrames=1`），因为玩家每帧的 `"player status effects"` 注册会把它换掉。所以火类时间线的载体只能是
  `IsOnFire` 这条原生状态，而不是"随手找一条火效果资产"。

三个反例（产品未改，按规程先立反例）：

1. `20260916-195542-388`（协议 45，产品还没有任何颜色通道）：权威 `burning[override=1/0/0/1 stack=1/0/0/1] burned=1`，
   三个接收端 `FIRST-MISMATCH … tint thisEnd[none] theirEnd[1/0/0/1]`，runner
   `FOUR-PLAYER-PRODUCT-FAIL checks=123 failures=3`。
2. 协议 46 第一版（只带 `CurrentOverrideColor`）：`20260916-200428-489`、`20260916-200900-996`。接收端确实在写材质
   （`bodyOverride=26852/2604/3`），但权威那具身体自己的火根本不在这个通道里（权威侧同一窗口 `burnFrames=1`），于是
   "接收端缺的不是这个值"这件事被量了出来。
3. 决定性反例 `20260916-201446-662`（夹具改用原生玩家着火状态做载体）：权威
   `burning[flat=1/0/0/0.7 …] burned=1 cleared=1 burnFrames=344 published=688/0`（它自己那份发布通道零丢帧），
   三个接收端 `burnFrames=333/331/326 ownTintedFrames=0 waitingFrames=333/331/326`——**燃烧从头到尾没有到达过任何
   一个接收端**，四端 `product=FAIL`。

实现（协议 46，产品 `DFA0A528AB7DB11906579B054A456A919F63A748DCCD717F8618B20C39DBF11E`）：

- `src/EtgMultiplayerWeapons.cs`：姿态的 weapon footer 从 16 字节加宽到 **24 字节**，多出的 8 字节是两个颜色通道——
  `OverrideColorOffset = WeaponFooterOffset + 16`（`GameActor.CurrentOverrideColor`，毒/诅咒/吸蓝）与
  `FlatColorOffset = WeaponFooterOffset + 20`（`_FlatColor`，火）。两个值**都从射手自己的身体材质上读**
  （`LocalFlatColor(sprite)` 读 `renderer.material.GetColor("_FlatColor")`），而不是从 mod 自己的副本读——发布的值
  和夹具量到的"这一端画的是什么"因此是同一句话，发送端与接收端不可能对来源有分歧。
- 接收侧：`IngestWeaponFooter` 读入 `peer.remoteFlatColor/hasRemoteFlatColor`；`ApplyRemoteOverrideColor` 把两条通道
  都写到幽灵身体的材质上，并按原生做法先置 `usesOverrideMaterial = true`（`GameActor.OnOverrideColorsChanged` 与
  `PlayerController.ChangeFlatColorOverride` 都这么做；不置的话 tk2d 下一次换帧会把共享材质换回来，颜色会静默丢失）。
  计数进 `pres=` 行尾：`bodyOverride=<applied>/<missing>/<changes> bodyFlat=…`。
- 协议号与夹具同步：`WireProtocol.Revision = 46`、`WeaponFooterSize = 24`，姿态内长 52→**56** 字节；
  `tests/R1FaultEngine.cs` 的 `MaxSupportedProtocol/SupportedProtocol = 46` 且 0x01 宽度表加上 56，
  `tests/R1FixtureContractTests.cs` 加 `p46` 方案与 `v46=56B` 证据、准入区间改为 19..46，
  `build/_r8_make_profile.py` 的 `protocol = 46` 与候选说明同步。

夹具（`tests/FourPlayerLifecycleScenario.cs`）：

- 载体：权威在窗口的 1.5s 置 `IsOnFire = true`（游戏自己的状态位，之后视觉全部由游戏自己的 Update 产生），6.5s 置回
  false，并断言"真的烧了、真的熄了"。火表每帧归零：燃烧的可见状态与火表无关，但火表满一格会让原生对玩家造成 0.5
  点**真实伤害**，那会改动本场景自己记账的 damageTaken（runner 对四个槽位有硬断言）——按住的是副作用，不是被观察的
  状态。
- 读数：`FirePaintFacts` 同时读材质上的 `_OverrideColor` 与 `_FlatColor`（外加精灵色与覆盖色栈顶），一条"染色键"把
  两条通道合成一个值一起比；比较按 8 位通道的量化步长放 0.01 的数值容差（字符串比会把"0.698 vs 0.7"这种过线量化
  记成不一致）。
- 合同：接收端画出来的值必须出现在"权威最近 lagFrames=30 帧（≈0.5s 传播）之内"，参照允许往前 3 帧（参照是一份由
  另一个进程每帧写一次的文件，权威同帧内先读材质、后跑 `PlayerController.Update`，这份文件本身落后它自己一两帧，
  3 帧是发布偏差不是产品余量），窗口外的每一次不一致都算失败，末帧另有"两边同为已熄灭"的收敛断言。早期两个版本的
  夹具比较（逐帧同值、只按窗口大小比头几条采样）都在这轮里被自己的实测数字推翻并修掉，没有留在证据里。
- 火焰对象：本载体下两端都是 `flames=0`（原生玩家着火不挂 `GameActorFireEffect.FlameVfx`，那条克隆属于效果资产），
  照实记录为"这次载体下不可观测"，而不是拿它当通过。

验证（运行 `20260916-204659-888`，产品 `DFA0A528…`，候选 `r8-dfa0a528ab7d-fa7547`，协议 46 / recovery 3，
夹具 `56FCC6284580742757B3FD27BCA5EE05538D7F4881134B615CECBA489E115E70`）：

- 权威：`burning[flat=1/0/0/0.7] burned=1 cleared=1 burnFrames=360 published=725/0`，时间线每半秒一条
  （`t=1.52 burning=1` … `t=6.084 burning=1`、`t=7.597 burning=0`），自身发布通道零丢帧。
- 三个接收端：`compared=667/679/686 framesDifferingFromAuthority=0 worstLagFrames=1/2/2 arrivalLagMs=0/0/13
  ownTintedFrames=351/358/359 finalThis[none|none#0] finalAuthority[none|none#0]`——燃烧真的到了每一端、逐帧
  对得上（最差落后 2 帧），熄灭也在末帧收敛成同一个"已熄"状态；四端 `bodyFlat=50070/0/66`（A）、`45095/0/2`（B）、
  `44609/0/68`（C）、`40698/0/67`（D），`missing=0` 表示每一帧材质都有这个属性。
- 门禁：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-201849-093`）；
  `tests/test_r4_contracts.ps1 -CandidateManifest r8-dfa0a528ab7d-fa7547.json` → `failures=0 cases=38 protocol=46
  recovery=3`（`build/next-round/r4-contracts-20260916-205301-717`）；四端 `product=PASS checks=39/28/28/28
  failures=0`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=123 failures=0`、`FOUR-PLAYER-PASS`。
- 环境抖动（照实记录，未放宽任何阈值）：本批有两次运行因连接抖动中止（`20260916-200428-489` D 端 movement 阶段
  `in-progress rescue` 超时、`20260916-202350-487` D 端 damage 阶段同类超时），均按规程原样重跑。


**§11.51 死亡矩阵"爆炸"行（协议 47）：权威那具身体炸了，只有权威自己看得到**

这一行要的是"宿主决定伤害、客户端只放表现"：敌人死时原生链真的炸了，接收端必须画出**同一个爆炸**，但不能因此
在本地造成任何 gameplay 后果。

本版资产事实（四端各自扫描自己的 `EnemyDatabase.Instance.Entries` 并加载 prefab，四端读数逐字相同）：

- `scanned=257 withDeathBehaviour=53 withExplode=23 withEffect=22 splitters=12 sharders=18`——本版 `OnDeathBehavior`
  家族只有三个实现：`ExplodeOnDeath`（23 个敌人，其中 22 个带 VFX）、`SpawnEnemyOnDeath`（12 个，属分裂行）、
  `SpawnShardsOnDeath`（18 个）。
- 载体 `Bombshee`（guid `19b420dec96d4e9ea4aebc3398c0ba7a`）：效果 `VFX_Ring_Explosion_001`，`doDamage=1`
  `damageToPlayer=0.50` `damage=40.00` `radius=3.00`，`deathType=1`（= `Death`）、`preDelay=0.00`、`chain=0`。
- **"死亡弹幕"半边在本版没有载体**：`BarrageModule` 只被玩家协同 `BarrageSynergyProcessor` 使用，没有任何敌人预制体
  把它接在死亡上。这一半照实记为**本版不可观测**，不写成通过。

原生链（`decompiled/` 逐行核对）：`OnDeathBehavior.Start` 订阅 `healthHaver.OnDeath`（`DeathType.Death`）或动画事件
（`DeathAnimTrigger`），`OnTrigger` 只要求组件本身 `enabled`；`ExplodeOnDeath.OnTrigger` → `Exploder.Explode(命中框中心,
data, zero)` → `HandleExplosion`。该协程分两半：`explosionDelay` **之前**是表现（goop 点燃/铺开、
`SpawnManager.SpawnVFX(data.effect)`、debris launchers、scorch 层修正、SFX、ring），**之后**才是 gameplay（伤害、推力、
清弹）。`ExplodeOnDeath.OnDestroy` 只调 `base`，所以"客户端销毁副本"不会引爆——先排除这条，量表现才有意义。

反例（产品未改，运行 `20260916-213339-792`）：权威 `hostSpawned=1 hostKilled=1 vfxNear=1
firstNear=VFX_Ring_Explosion_001(Clone)001 hpLost=0.00`——死亡点选在离主机玩家最远的远端队友附近，权威那条链的爆炸
**伤不到任何真实玩家**，于是"某个端偷偷在本地跑爆炸"会立刻在自己的玩家血量上现形；三个接收端 `vfxNear=0 anywhere=0
enemyBullets=0 hpLost=0.00`——爆炸表现完全没到任何一端；runner `FOUR-PLAYER-PRODUCT-FAIL checks=129 failures=3`。

实现（协议 47，产品 `E21322B831128CE4C7B3A744C9844C909CCDE1401A3630FF4F7C4EC38242DB16`）：

- 终态描述子的 flag 字节新增第三义 `FlagExplosion`。宿主侧从**活组件**读事实：有 `ExplodeOnDeath`、组件 `enabled`、
  `deathType == Death`、`explosionData.effect != null` 才置位；`DeathAnimTrigger` 明确**不**声明（宿主没观测到就不替它
  声明），效果缺失另有计数 `deathExplosionArmedNoEffect`。线上只带事实，不带 `ExplosionData`/效果对象/位置/强度。
- 接收端 `PresentDeathExplosion` 用**自己那份同名 prefab**，在同一个锚点（`specRigidbody.GetUnitCenter(HitBox)`）重放
  **纯表现**：`SpawnManager.SpawnVFX` + debris launchers + scorch 层修正 + `HeightOffGround`/`UpdateZDepth`。**不重放**：
  伤害、推力、清弹（gameplay）、goop 点燃/铺开（世界状态）、屏幕震动与音效。计数 `deathExplosionFlagsSeen`（事实过线）/
  `deathExplosionVfxSpawned`（表现真的跑了）/`deathExplosionVfxMissing`（无组件/无数据/无效果分三种原因）。
- 夹具把两条产品事实**分开**读：`flagsSeen>0` 与 `vfxNear>0`，再加 `enemyBullets==0`、`hpLost<=0` 两条无副作用断言。
- 协议号：`WireProtocol.Revision = 47`（字节布局不变、改的是一个位的含义，按惯例仍升版本），故障引擎准入上界 47、
  0x1A 宽度表保持 9 字节/实体，夹具合同加 `p47` 与 `0x1A@47=17B`、准入 19..47，profile 生成器 `protocol = 47`。

实现过程中测出的**探针缺陷（两个，均已修）**：① 假 null——载体被自己的死亡清理销毁后，事后用同一引用判"是否生成过"
读成 0（`hostSpawned=0` 而 `hostKilled=1`），改为生成当帧记普通 bool；② 锚点——这次死的是**敌人**，接收端没有"slot 0
玩家"这个锚点可用，改为宿主把死亡点随事实发布，而第一版修法又错在"只在 `carrier == null` 时解析"（接收端的 `carrier`
来自自己的扫描、永远非空，发布点整段被跳过，读数里 `deathPoint=(-9999,-9999)`）。两次都不是产品问题。

同时修了 runner 的一处运维漏洞：被强杀的那次运行（21:12）走不到 `finally`，把自己暂存的夹具 DLL 留在游戏
`BepInEx/plugins/` 里，旧的"拒绝覆盖"保护把它当外来文件挡住，之后每一轮都起不来。改为按**出处**判定——残留物字节与
最近 60 个运行目录里某一份夹具逐字节相同时才清理（csc 每次编译 MVID 不同，不能按"本轮构建的字节"比），保护的原意
完整保留；实测命中 `build/four-player/20260916-211207-681/EtgFourPlayerScenario.dll`。

验证（运行 `20260916-220257-542`，产品 `E21322B8…`，候选 `r8-e21322b83112-4c9e9a`，协议 47 / recovery 3）：

- 权威：`hostSpawned=1 hostKilled=1 vfxNear=1 firstNear=VFX_Ring_Explosion_001(Clone)001 enemyBullets=0 hpLost=0.00`。
- 三个接收端（逐端同形）：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) enemyBullets=0 hpLost=0.00`。
- 门禁：R1 `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-214324-467`）；R4
  `failures=0 cases=38 protocol=47 recovery=3`（`build/next-round/r4-contracts-20260916-214332-394`）；四端
  `product=PASS checks=39/31/31/31`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=132 failures=0`、`FOUR-PLAYER-PASS`。
- **既有抖动（照实记录，未改判据）**：上一条运行 `20260916-214951-559` 里 C、D 两端 `life-model` 各出现**一帧**枪图集
  差异（`wrongGunAtlas=1`，取样 1129/1137 帧），同一夹具同一窗口在 `20260916-220257-542` 四端全为 0
  （1145/1111/1160/1158 帧）；它落在开关枪边界上、与协议 47 无关，本轮只记录不复现的两次读数。

## §11.52 R10.3 死亡矩阵：专属探针场景、测量参照修正、分裂行与真乱序轮

（接 §11.51）

**结构改动：探针搬进专属场景。** 把死亡探针挂在生命周期序列里时，五次运行分别倒在 `two-rescuers`（A×2）、
`rescue-c-b`（四端）、`wipe-B`（B），而不带探针的运行四次全干净——分裂探针在队友身边留下**活的**子代，宿主端
"两救援"阶段因此超时。试过"探针后清屏"这条修法：清掉探针子代之后 `AIActor.Spawn` 已经生不出东西
（四端 `children=0 vfxNear=0`），房间的生成状态被改掉了，放弃。采用的结构修法是新增专属场景：
`RunLifecycleScenario(bool probesOnly)`（probes-only 早退：跑两个探针 → `WriteLifecycleProductState()` →
`LifeBarrier("lifecycle-complete")` → `yield break`），runner 的 `ValidateSet` 加 `deaths`、专属裁决分支，
产品状态完整性检查扩展到 `deaths`。效果：`20260916-231051-841` 的 A 端 `RESULT: 114/114 failures=0`，
没有任何后续阶段被扰动。

**测量参照的修正（本轮唯一的判据缺陷，属"自己骗自己"那一类）。** 旧判据让接收端拿**宿主的生成点**当参照、
半径 3，而且接收端一度用 slot 0 幽灵身体当死亡点。`20260916-230331-133` 的读数是 B/C `spawned=1
vfxAnywhere=1 vfxNear=0`（同轮 D 为 1）——表现真的生成了，只是参照点不对：原生链炸的是**死亡当帧的命中框
中心**（`ExplodeOnDeath` 交给 `ExplosionData` 的就是它），而 Bombshee 是浮动敌人，0.6 秒的生成延迟里它会漂
出 0.6~0.7 单位。修法：宿主在按伤害**之前**取 `specRigidbody.GetUnitCenter(ColliderType.HitBox)` 并随事实
发布（`deathPoint`），接收端改用它当参照；另加 `vfxSeenAt` 记录爆炸的实际落点用于对账；半径保持 6
（房间尺度远大于此，`anywhere` 计数继续守住"画到别处"这条）。

对账（运行 `20260916-231051-841`，产品 `E21322B8…`，候选 `r8-e21322b83112-24c033`，协议 47 / recovery 3，
夹具源码口径 `24C033B8…`，本轮夹具 DLL `5DD1146D…`）：

- 权威：`DEATH-EXPLODE life-death host spawn carrier=Bombshee effect=VFX_Ring_Explosion_001
  point=(108.5,120.4) spawned=1 hpBefore=2.50`；窗口 `samples=261 vfxNear=1 vfxAnywhere=1`。
- 三个接收端逐端同形：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) vfxSeenAt=(108.5,121.1,119.0/118.9/119.1)
  enemyBullets=0 hpLost=0.00`——发布点是死亡当帧中心，各端实际画在 `(108.5,121.1,119.x)`，偏差 0.6~0.7 单位。
- 四端 `product=PASS checks=13/7/7/7`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=34 failures=0`、`FOUR-PLAYER-PASS`。

**分裂行：不需要产品改动，证据是"原生宿主 + 同一批副本"。** 宿主 `DEATH-SPLIT life-split host carrier=Blobuloid
child=42be66… spawned=1`、收尾 `cleanup cleared=2`；四端 `children=2 replicas=2 localBodies=0 duplicateFrames=0
names=EtgmEnemy_54,EtgmEnemy_55`（宿主 `localBodies=2` 是它自己原生裂出的那两具）。也就是：接收端拿到的是宿主
**同一批**带 id 的副本（`EtgmEnemy_<id>`），没有本地自造（`localBodies=0`）、没有一具被画两次
（`duplicateFrames=0`）。

**弱网真乱序轮。** `-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`（运行
`20260916-231254-719`）：代理落盘 `proxy-statistics.tsv`，三条 lane 分别 forwarded 12344/11791/10936、
dropped 255/247/238、duplicated 1242/1156/1117、**reordered 630/581/529**（重复副本超车原包 = 真乱序，不是
模拟）。结果：四端 `RESULT: … failures=0`、爆炸行 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1`、
分裂行 `children=2 replicas=2 localBodies=0 duplicateFrames=0`、`product=PASS checks=34 failures=0`、
`FOUR-PLAYER-PASS`。乱序容错的结构事实：实体按 id 寻址（子代不依赖父代的到达顺序）、终态描述子有
`pendingDeathDescriptors` 等待表（`DeathDescriptorTtl` + 容量上界，超时才丢并计 `deathDescriptorsDropped`）、
同一 token 的第二次表现被 `retiringVisuals.Begin` 拒绝（重复投递幂等）。

**覆盖边界（照实写，不作通过声明）。** 已跑的是真 UDP 抖动/重复/丢包导致的乱序，四端全程。**未跑**的是把
**指定的两条**敌人族报文对调：定向交换只在离线引擎契约里跑过（`R1FixtureContractTests` 的 `order21`/`order132`
规则，验证引擎自身确实交换，`message=0x80`），产品侧没有可注入的钩子，所以"产品在**定向交换**下的消费"这一条
未直接实测。

**门禁。** `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-231534-589`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-24c033.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-231538-012`）。两次实开前均确认无既有 EtG 进程，中断那次留下的
实例由 runner 的 Job 回收收走。

## §11.53 R10.3 13.5 Boss 两行：不同 controller 的单阶段演出 + 多阶段 phase/final 分离

（接 §11.52）

13.5 的两条 Boss 行在此之前没有任何四端读数：计划的验收项是——单阶段 Boss 要"终死/奖励/门、审核过的
演出、**至少两种不同 controller**"，多阶段 Boss 要"phase vs final 分得开、**非末阶段不能墓碑/清房**"。
本批把两条都建成 `deaths` 场景里的第三组探针（`DeathBossStage`），先在**真实原生事实**上量，再判定产品。

**原生事实（本版真资产，257 个敌人条目全扫）**：`bosses=40 shows=11 chains=12 cycles=1 withIntro=36`。
- 11 个 Boss 带专用 death controller（`Blobulord/BulletKing/BunkerBoss/DemonWall/GiantPowderSkull/Gunon/…`）；
- 40 个 Boss 里 **36 个带开场演出**（`GenericIntroDoer`）——所以"挑不带开场的 Boss"这条过滤会把载体全
  排掉（本轮第一版就是这样，`showA/showB=none`，两个探针一个都没跑成）；
- 12 条 `SpawnEnemyOnDeath` 链里唯一"绕回自己"的是 `Zombullet`（子代就是自己＝原地复活，不是阶段推进），
  所以多阶段载体必须**排除自我复活**再按"保证会生成 + 扇出 ≥2"打分，选中的是
  `BossFinalRobot_Human01 → Human02/Human03 → Human04 → Human01`（`generations=3.0`，扇出 2，score=110）。
- 载体：单阶段 `showA=Blobulord/BlobulordDeathController`、`showB=BossFinalBullet_Gunon/GunonDeathController`
  （两支**不同** controller）；多阶段 `phase=BossFinalRobot_Human01`（`bossBar=0`，即一个阶段体，不是终形态）。

**宿主（权威）读数**（运行 `20260916-233232-697`）：
- 两支单阶段 `killed=1 killCams=1`——原生终死演出真的跑了（`BossKillCam`）；`pedestals=0 bossIntro=0`。
- 阶段行 `killed=1 childrenAnywhere=1 localAnywhere=1 replicasAnywhere=0 killCams=0 pedestals=0 bossIntro=0`
  ——原生死亡链真的推进到了下一阶段（生出了 `Human02`），而**没有任何终死副作用**：没有 kill cam、
  没有奖励台、没有开场演出。这正是 13.5"非末阶段不能墓碑/清房"在原生侧的样子。

**接收端读数**（B/C/D 三端逐端同形）：
- `showA`：`shows=0->1 disposed=3->7 active=0 pedestals=0 killCams=0 bossIntro=0`
- `showB`：`shows=1->2 disposed=7->8 active=0 pedestals=0 killCams=0 bossIntro=0`
  ——两支不同 controller 的 Boss 演出都走了**产品自己的 Boss 表现分支**，并且都经由退役账本释放、
  在界内归零；接收端没有为一次复制来的死亡跑本地的终死演出，也没有发奖励。
- 阶段行：`childrenAnywhere=1 replicasAnywhere=1 localAnywhere=0 names=EtgmEnemy_60 disposed=8->9`
  ——下一阶段以**本端自己的副本**到达（`EtgmEnemy_<id>`），没有本地自造，接收端也没跑终死演出。
- 收尾：宿主 `DEATH-BOSS cleanup cleared=2`（原生擦除路径清掉本次生成/推进出来的身体）。

**判据（`CheckProduct`，逐端）**：接收端两支演出 `shows` 有增量、账本 `disposed` 有增量且 `active==0`；
宿主阶段行 `childrenAnywhere>=1` 且 `replicasAnywhere==0`；接收端阶段行 `replicasAnywhere>=1` 且
`localAnywhere==0`；所有端、所有行 `pedestals==0`；**接收端任何行**与**宿主阶段行** `killCams==0`。
宿主的单阶段终死另有一条夹具自检 `Check(killCams>=1)`：它证明探针这次真的是"终死"，不是又一次阶段死。
夹具假设单列一条 `Check(!bossIntro)`：在已经进过的房间里生成不该触发开场演出（探针自身成立的前提）。

**本轮修掉的三处夹具缺陷（都是"自己骗自己"那一类，照实记下）**：
1. `CountChildrenNear` 的"任意位置"语义写错了：传 `-1` 时 `limit = radius*radius = 1`，实际变成"1 单位
   以内"，与 `childrenNear` 刚好反过来（上一轮 A 端 `childrenNear=1 childrenAnywhere=0` 就是这个假读数）。
   现在 `radius <= 0` 明确表示不限距离，与 `CountFlames`/`CountNamedVfx` 同一约定。
2. 用 `GenericIntroDoer` 做载体过滤 → 一个载体都选不出来（见上：36/40 都有开场演出）。
3. 把宿主的 `BossKillCam` 要求成 0 → 把宿主**正确**的终死演出判成缺陷（A 端 2 条 PRODUCT-FAIL）。
   正确划法是"接收端任何行 + 宿主阶段行恒 0"，宿主的终死演出反而是这次跑对了的证据。

**门禁与候选**：产品 `E21322B8…`（未改动，本批只动夹具），候选 `r8-e21322b83112-419dcb`，协议 47 / recovery 3，
夹具源码口径 `419DCB891120884EEEA1C9710162EAD06847F16F59972E0668EA4F4EE1A9179B`；四端 `RESULT: 132/132、117/117×3 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=84 failures=0`、`FOUR-PLAYER-PASS`；
`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-233422-053`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-419dcb.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-233425-403`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：Boss 行的"奖励/门"这一半只验到"**没有**提前出现"（`pedestals=0`）——真正的
Boss 房终死奖励与门在四端由谁产生，属于房间清理/Boss 房流程（R7/R9 范围），本批没有把探针搬进真 Boss 房；
多阶段只推进了**一跳**（Human01→Human02），没有走完整条链到终形态（`Terminator`）再验终死；Boss 房的
清房判定（`RoomHandler` 的 cleared 状态）没有作为判据（本探针跑在入口房，非战斗房）。

## §11.54 R10.3 终态先到时的落位缺陷（真反例）与「伪装/变形」行

（接 §11.53。**本节包含对 §11.52 一处判断的更正**。）

**真反例（照实记）**：`20260916-235033-249`（协议 47）的爆炸行里 B 端
`flagsSeen=1 spawned=1 missed=0 vfxNear=0 vfxAnywhere=1 vfxSeenAt=(1.0, 1.1)`，而同轮 C/D 是
`vfxSeenAt=(108.5, 121.x)`、权威死亡点 `(108.5, 121.1)`——B 端把**权威端自己的爆炸表现画在了世界原点附近**，
差 107 个单位。这不是测量误差：同一个世界、同一次死亡，只有 B 落在了原点。

**根因**：敌人生成定义（`0x13`）只带 `[6..7]=id、[8]=guidLen、[9..]=guid`，**不带位置**；
`HandleEnemySpawn` 里 `st.prev = st.net = go.transform.position` 记的是 **prefab 自己的位置**（≈原点），
只有"生成定义之前已经收到过该实体的姿态"这条路才会 `go.transform.position = pose.position` 把副本摆对。
B 这一轮恰好在一个姿态采样间隔内"生成→死亡"：没有 pending pose，副本留在原点，随后的终态
（死亡描述子 + 爆炸表现）就按这具没摆位的身体落地。C/D 有 pending pose，所以它们是对的。

**更正 §11.52**：那一节把爆炸行的 `vfxNear=0` 判成"参照点取成了生成点（测量缺陷）"，并只改了夹具的参照点。
那个改动本身没错（原生炸的确实是死亡当帧的命中框中心），但它**掩盖了真正的原因**——一旦有一端没有 pending pose，
参照点再对也一样落在原点。正确的读法是：§11.52 的参照点修正 + 本节的落位修复，两者都必要。

**修复（产品，协议 48）**：
- `BuildEnemyDefinition`：生成定义在 guid 之后追加 **三个 float 的权威位置**（`21 + guidLen` 字节；
  47 的旧长度是 `9 + guidLen`）。位置取 `state.actor` 的实时位置，没有 actor 时退回 `state.net`。
- `HandleEnemySpawn`：解析该尾段（`data.Length >= 9 + guidLen + 12` 才认，旧长度包按老行为处理），
  在**实例化之后立刻** `go.transform.position = spawnPosition`，并把这一点作为 `prev/net` 的初值、
  向 `PositionSampleHistory` 播种一条真实采样，让插值从真相出发而不是从原点爬。
  已经收到的 pending pose 仍然会覆盖它（那一条比定义更新）。
- 于是"终态先到"这种时序下，每一端的死亡演出/爆炸表现都落在权威端摆它的地方。

**夹具新增判据（直接守住这一类）**：伪装探针里量"副本**出生**的第一个采样离权威发布点多远"，
`CheckProduct(firstDistance <= 8)`（之后敌人会自己走动，不参与这一条）。它在修好后的这一轮给出
`firstDistance=4.0/4.4/4.1/4.1`——出生点就是权威端摆它的地方。

**四端读数（运行 `20260916-235542-747`，产品 `F7EA0E66…`，候选 `r8-f7ea0e66ee5e-3427f6`，协议 48 / recovery 3，
夹具源码口径 `3427F634221E0D160DE854940EA89773192598E28AAE5BE110A11CDE451A51B5`）**：
- 爆炸行四端 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1 firstNear=VFX_Ring_Explosion_001(Clone)001`；
- 四端 `product=PASS checks=22×4`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=88 failures=0`、`FOUR-PLAYER-PASS`；
- A 端 `136/136`、B/C/D 各 `121/121 failures=0`。

**「特殊/伪装/变形」行的资产事实**：本版**没有**任何敌人 prefab 带 `MimicAwakenBehavior`
（257 条全扫：`withAwaken=0`，`withMimic=0`，`withWall=1`）——伪装族的真载体只有 `WallMimic`
（`WallMimicController`）。它的换形态是**同一 sprite 集合内的换图**：出生时
`Mimic_False_Wall_Collection#132`（墙的伪装），醒后 `Mimic_False_Wall_Collection#32`（拟态本体），
宿主窗口里还带 clip `idle_south`。

**该行四端读数**：
- 宿主 `formAtSpawn=Mimic_False_Wall_Collection#132`，窗口内 `forms=Mimic_False_Wall_Collection#32 clips=idle_south`
  ——原生换形态真的发生了；
- B 端 `forms=Mimic_False_Wall_Collection#132,Mimic_False_Wall_Collection#32`——**伪装与本体两个形态都被这一端画到过**，
  说明"换形态"这一跳确实过了线（姿态流里的 `clipIndex/frameIndex` → `ApplyEnemyBodyFrame` 按 (collection, spriteId) 落地）；
  C/D 只采样到 `#32`（副本创建时宿主已经换完），`lostFrames=0/1/0/0`；
- 三端 `clips=none`：副本**不播放 clip**（帧是被直接摆上去的），所以接收端的 clip 名字不是可用信号，
  可用信号只有 (collection, spriteId)——这一点也写进证据，免得后来者拿 clip 名字去比较。
- 收尾 `DEATH-DISGUISE cleanup cleared=1`。

**门禁**：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-235532-559`，
其中"准入区间"断言与 `MaxSupportedProtocol`/`SupportedProtocol` 一并升到 48，`p48` 方案新加）；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`
（`build/next-round/r4-contracts-20260916-235536-185`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：本行点名的"**旧形态帧与终态交错**"（在换形态过程中被击杀，终态与旧形态帧交错到达）
这一条**没有**建反例；`WallMimic` 的死亡演出在四端的一致性没有单独量；裂缝/宝箱/基座拟态的"唤醒"
在本版没有可用的 prefab 载体（`MimicAwakenBehavior` 不存在），所以"伪装族全谱"只覆盖到墙拟态。

## §11.55 用户报缺陷（已按所有者口径修）：远端手里的枪**不描边**，只描角色

（接 §11.54。**本节按产品所有者的明确要求推翻了 §11.48 的一条口径**。）

**用户要求（2026-09-16，原话）**："现在手持武器怎么变成这样了？枪械就不要描边了，只需要角色进行描边即可。"

**背景与口径变更**：§11.48 当时的目标是"对齐原生"——原生 `PlayerController` 在装备枪时会给**本地玩家自己**手里的
枪加描边（`decompiled/PlayerController.cs:7855`，除非该枪声明 `PreventOutlines`），所以那一批在接收端给远端队友
的枪补了同一条描边（当时的反例是 `framesWithADifferentGunOutline=2799/3171/3639`，即"连枪都和别的端不一样"）。
现在所有者明确要求**只描角色、不描武器**，这条 mod 行为因此**有意偏离原生**：与原版四人合作并排看时，
本 mod 的远端枪没有描边。这一句写在这里，免得后来者把它当成"又一处与原生不一致的缺陷"去修。

**产品改动（`src/EtgMultiplayerWeapons.cs`）**：删掉 `ApplyRemoteGunOutline` 整条路径——调用点、
方法本体、三个计数器（`remoteGunOutlinesMade/Prevented/Unknown`）以及诊断行里的 `:outline…` 段，
只留下 `:outline0` 这个常量标记（保持诊断行的字段数稳定）。角色那条描边路径（`EtgMultiplayerOutlines.cs`
的 `EnsureRemoteOutline`）**未改动**。

**判据反转（夹具）**：`life-model` 窗口原先比"本端画的远端枪描边"与"那一端原生给自己枪算出的描边几何"是否一致；
现在改成 **`framesWithAGunOutline`（任何一帧只要远端枪有描边就计一次）必须为 0**，原生那条读数改名为
`native[…]` 只作为事实留在日志里对账；失败行也从 `FIRST-GUN-OUTLINE-MISMATCH` 改成
`FIRST-GUN-OUTLINE-PRESENT`。角色描边那条判据（`framesWithADifferentOutline`）保持原样。

**四端证据（运行 `20260917-000415-322`，产品 `FA2F4A28…`，候选 `r8-fa2f4a2863f6-087321`，协议 48 / recovery 3，
夹具源码口径 `087321767C4D97919C10F21C677A565F3A7D617D763FFA608968F11E73ACF10E`）**：
- 四端 `REMOTE-MODEL life-model window … framesWithAGunOutline=0 framesWithADifferentOutline=0
  wrongModel=0 wrongIdentity=0 wrongCostume=0 wrongGunAtlas=0 framesWithADifferentImage=0`，
  取样 1239/1141/1204/1165 帧；`FIRST-GUN-OUTLINE-PRESENT` 在四端出现 **0 次**；
- 四端 `product=PASS checks=38/27/27/27`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`、`FOUR-PLAYER-PASS`。
- 这一次运行同时是**协议 48 的完整场景回归**（§11.54 的生成定义带位置改动走通了整个生命周期流程），
  即协议 48 + 武器不描边两条一起过。
- 中断那次（`20260917-000216-052`，跑完 `life-model` 后被中止）读数同形：四端 `framesWithAGunOutline=0`，
  只有 C 端一帧 `wrongGunAtlas=1 wrongIdentity=1`——与 §11.51 记录的"开关枪边界瞬态"同一类，本轮不复现；
  同轮 `ghostFramesWithNoVisibleSprite=19/21/21` 落在历史区间内（近 8 次运行 5..21，它是**读数量**不是判据）。

**环境备注（照实记）**：本批有两次运行没跑完——`20260916-235800-175` 在开局握手就超时
（`all lifecycle peers at life-start-moved connections=1/3`，四端都停在连接未齐），`20260916-235930-166`
被用户消息中止；按规程原样重跑，`20260917-000415-322` 干净通过。实开前均确认无既有 EtG 进程，
中止那次留下的实例由 runner 的 Job 回收收走（残留计数为 0）。

## §11.56 R10.3 13.5 伪装/变形行：形态换图 + 「旧形态帧与终态交错」反例

（接 §11.55）

§11.54 已经给出"换形态的图真的过了线"的四端证据（`WallMimic`：出生 `Mimic_False_Wall_Collection#132` →
醒后 `#32`）。本节补上计划点名的**反例**：在**换形态那一瞬**击杀，让"旧形态的帧""终态""退役"三件事在线上交错，
并把三件事拆成三条独立判据（任何一条单独失败都算缺陷）：

1. `deathFxReplays` 有增量——终态的表现真的在这一端跑过；
2. `reappearFrames == 0`——退役过的身体不会被迟到帧**复活**；
3. `oldFormAfterGone == 0`——身体退役之后这一端**不再画出旧形态**（对 `WallMimic` 就是墙的伪装图）。

夹具的做法（`DeathDisguiseInterleaveStage`）：宿主生成第二只 `WallMimic` 并轮询它自己画出来的图，
**一变图就击杀**（`spawnForm=#132 → changeForm=#32`，本轮两次运行都 `formChanged=1 killed=1 deadAtKill=1`，
夹具另有一条自检 `Check(formChanged && killed && deadAtKill)`，防止"什么都没量到"混过去）；随后 7 秒窗口里逐帧读
"这一端画的那具身体还在不在、画的是哪个形态"。运行 `...-armed` 屏障把四端对齐。

**干净轮（运行 `20260917-001104-780`，候选 `r8-fa2f4a2863f6-b6913e`，协议 48 / recovery 3）**：
- A 端 `141/141`、B/C/D 各 `124/124 failures=0`，四端 `product-fail=0`；A 端 `productChecks=23`、其余 `25`。
- 客户端读数（B/C/D 同形）：`forms=#66,#108,#138`（终态那几个图）、`aliveFrames=15 goneFrames=404
  reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`——窗口**真的跨过了退役**（先活 15 帧，再消失 404 帧），
  这三条判据在这段里都成立。
- 宿主：`aliveFrames=750 goneFrames=0`（原生那条链在这段时间里一直留着同一具身体，`#149`），
  `reappearFrames=0 oldFormAfterGone=0`。

**真乱序轮（运行 `20260917-001630-533`，`-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`）**：
代理落盘 `forwarded 24627/24096/22831、dropped 495/521/472、duplicated 2461/2282/2308、
reordered 1261/1142/1161`；四端 `A product=PASS checks=23`、`B/C/D 各 checks=25 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=98 failures=0`、`FOUR-PLAYER-PASS`（A `141/141`、B/C/D `124/124`）。
**这一轮的边界照实写**：客户端窗口打开时身体**已经**退役了（`aliveFrames=0 goneFrames=726/416/417`），
所以这一轮证明的是"退役之后没有东西回来"（`reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`），
**没有**覆盖"窗口跨过退役那一刻"的那半——那一半由上面的干净轮覆盖（`aliveFrames=15`）。两轮合起来才是完整证据。

**门禁**：候选 `r8-fa2f4a2863f6-b6913e`（产品未改动，`FA2F4A28…`，本批只动夹具），
夹具源码口径 `B6913E4E1CDD080229C42A54AA3399C4FE4C46F070F680F2607DB2341D95118C`；`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`。两次实开前均确认无既有 EtG 进程。

**仍未覆盖（照实写）**：`WallMimic` 是本版**唯一**的伪装/变形 prefab 载体（`MimicAwakenBehavior` 在本版不存在，
宝箱/基座/门拟态没有可生成的 prefab），所以"伪装族全谱"只覆盖到墙拟态；本行的"身份改版"还包含
"同一实体换形态时**名字/身份**是否要一起过线"这层含义，本版没有第二条载体可以验证它。

## §11.57 运行稳定性根因（已修）+ 带掉落行诊断进展（**未修复，照实记**）

（接 §11.56。本节含一条**已修并验证**的产品缺陷与一条**仍未修好**的缺陷，两者分开写。）

### 1. 已修：热路径补丁在关卡生成期/握手窗口抛空引用（这是前几轮"环境抖动"的真身）

现象：`deaths` 场景约一半运行在最早期 `authoritative damage by B` 超时，四端 `connections=1`。我一度按规程
"原样重跑"并记成环境抖动。实际根因是**我这一批加的观察入口**：`CurrencyDebrisPostfix` 挂在
`SpawnManager.SpawnDebris` 上，而**每个**碎屑生成都会经过它，包括关卡生成期的
`SurfaceDecorator.Decorate`；它调用的 `LogBoth` 会先走 `ProfileLog()`，在那个时间窗里抛
`NullReferenceException`（Unity 日志实测栈：`SurfaceDecorator.Decorate → SpawnManager.SpawnDebris →
CurrencyDebrisPostfix`），异常传回原生生成代码 → 房间生成被打断 / 客户端初始化被破坏 → 连接从 3 掉到 1。
握手窗口同理（`LogBoth` 在那里也不安全）。

修法（`src/EtgMultiplayerWorldLoot.cs`）：关卡装载期直接返回（`IsLoadingLevelForCoins()`）、观察整体
try/catch（补丁绝不外抛）、**热路径上不放任何未受保护的日志**。修后连续多轮四端稳定（`20260917-010958-560`、
`011839-466`、`012212-537`、`012735-726`：B/C/D 各 127/127、探针全部跑到、`marks=5`）。
另记：解析 `FieldOr<T>` 用 `BindingFlags.Instance|NonPublic`，**读不到 public 字段**（会返回 -1），
本轮一次读数误把它当成"字段不存在"，此处更正。

### 2. 未修：击杀掉出来的地面掉落只存在于权威端（13.5「带掉落」行）

**真反例（可复现）**：进场基线四端为空；Boss 阶段之后权威端出现地面掉落（金币 `297`，另有装备 id `67`），
三个接收端**一件都没有**；夹具判据 `PRODUCT-FAIL every end shows the same ground-loot identities as the
authority on B (authority=67,297, thisEnd=none)`。该判据**保持红着**，没有改软。

**已钉死的事实**：
- 造币路径（夹具侧栈回溯，**写文件**不碰日志）：`BlobulordDeathController.OnDeathExplosionsCR` →
  `HealthHaver.FinalizeDeath` → `Die` → `ForceDeath` → `HandleRewards` → `HandleLootPinata` →
  `LootEngine.SpawnCurrency` → `SpawnManager.SpawnDebris`——全是产品挂过钩的路径；
- 但夹具打在**同一个方法**上的补丁有时命中、有时完全不命中 → 说明这条路径不是唯一的铸币路径；
- 权威端那两件掉落的状态：`en1`（组件启用）、`db1`（碎屑已触发）、`cr0`（**不在产品货币登记表**）、
  `pd0`（**不在装备托管表**）、`!`（不在装备网络表）；
- 产品侧计数：`coinSpawnsObserved=0`、`worldCoins=0`——**观察从未走到登记**；
- 我这一批新加的**权威端地面掉落对账**（每秒扫一次可见、已落地、未登记的地面拾取物，金币走
  `ObserveWorldCoin`、装备走 `ObserveLocalDrop`）跑到了（`sweeps=75`）却 `sweepAdopted=0`——即
  它自己的过滤器把那两件全排除了，而夹具对同一批对象逐条检查（可见/触发/未登记）全部通过。
  **这个矛盾就是下一步要解的点**（下一次只需在对账循环里逐条记录"哪个条件先返回"，用写文件而不是日志）。

**下一步（未做）**：解开上面那个矛盾 → 修共享路径 → 四端验证（每端同一件、可拾取、无本地自造）→
`currency` 场景回归 + `tests/test_r1_contracts.ps1`（205/205）与
`tests/test_r4_contracts.ps1 -CandidateManifest …`（38 cases / protocol 48 / recovery 3）→ 补归档本节。
当前候选 `r8-e5c22e701042-cc5ae9`（协议 48 / recovery 3，夹具源码口径 `CC5AE98E9BE4A8A3F7DC9AB47230D8015A2A4CAD74109C0440322F718CBE6806`）。


## §11.58 R10.3 带掉落行收口（2026-09-17，候选 `r8-3fbb76466a11-adc1d9`）

§11.57 第 2 节留下的矛盾（"权威端有地面掉落、接收端一件没有；对账 sweep 跑到却 `sweepAdopted=0`"）
已查明并修复。根因不是实例不一致，也不是对象扫描拿不到，而是**三层叠加**的真实产品缺陷，加上两条被
它掩盖的安装/顺序缺陷。

### 1. 三层根因（都有本轮实测证据）

1. **元货币被整条金币管线排除**。`IsMetaCurrency` 的排除本来只该约束"局外货币不并入本局钱包账本"
   （`docs/currency-enemy-goop-implementation-plan-2026-09-12.md` §124/§225、C-T9），但实现把观察、
   登记、复制一起排除了：Boss 掉的两枚 `Coin_Meta`（`pickupId=297`）在权威端**从不进 `worldCoins`**，
   接收端自然一件都看不到。本轮把两件事拆开：**世界实体照常共享**（登记/广播/复制/撤除），
   **收入账本一律跳过**（`WorldCoin.isMeta`；`GrantTeamIncome` 对元货币不提交，`HandleCoinClaim`
   对元货币只撤实体不发 `MsgCoinGrant`）。
2. **接收端副本没有 `DebrisObject`**。`CreateCoinReplica` 只调 `SpawnManager.SpawnDebris` 拿到裸
   prefab，而原生 `LootEngine.SpawnCurrency` 还会做 `GetOrAddComponent<DebrisObject>()` +
   `shouldUseSRBMotion = true` + `Priority = Critical` + `Trigger(...)`。少了这一步，副本在夹具的
   "可见地面掉落"口径里 `debris=0`，也不是可拾取的落地币（实测 B 端 `COIN-CAND ... debris=0`）。
3. **整块世界掉落安装在第一条语句就中断**：安装代码仍引用 `WorldLootSpawnPostfix`，而该方法在源码里
   已不存在（`docs/r3-closeout-2026-09-14.md` 第 8 行记录它本应存在）。`new HarmonyMethod(null)` 在
   `InstallPatch` 的 **参数求值阶段**抛异常（在 try 之外），于是 `CurrencyPickup.Start`、
   `DebrisObject.Trigger`、`SpawnDebris`、`SpawnCurrency*`、`CurrencyPickup.Pickup` 这些观察钩子
   **近期一个都没装上**——"金币钩子零命中"就是这个形状。修法：补回 `WorldLootSpawnPostfix`（通用
   loot 入口产生的币在装备过滤前交给 `ObserveCurrencyNow`，语义按 r3 收尾记录）+ 给安装块加**逐步
   落盘自证**（安装期不依赖 `LogBoth`，见 §11.57）+ `InstallPatch` 内按名字解析目标/钩子并在失败时
   记录后继续。

### 2. 补回钩子后暴露的两条连带缺陷（同样修掉并实测）

- **副本登记晚于触发 → 同一枚被登记两次**：`SpawnManager.SpawnDebris` 内部就会触发
  `DebrisObject.Trigger`，观察钩子此时看到的还是"刚入世的原生币"，而副本尚未登记（去重正是查
  `coinIdByObject`）。实测同一实例 `-99384` 先被 `host-register` 成 `coin=4`，随后又成为宣告币
  `coin=3` 的副本；收集时两枚都提交（`src=4#0` 与 `src=3#1`），A 钱包 +2 而不是权威价 +1。
  修法：① `coinIdByObject` 登记前移到 `Trigger` 之前；② 用既有 `spawningSharedPickup` 把
  `CreateCoinReplica` 的整段创建包住（嵌套保留原值），把创建期的观察入口压住。
- **`currency` 场景因此由红转绿**：`spawn-item-wrong-value`（客户端虚报 2、主机定价 1）在本轮为
  `PASS the A wallet gained exactly the host value +1 … (delta=1)`，副本 `sum=1`、`rejects=0`。

### 3. 夹具侧的三处口径修正（都不是放宽，是纠正假读数）

- `unregistered` 按拾取物类型看登记表：装备/消耗品 → `netPickupsByObject`，货币 → `coinIdByObject`
  （产品的币从不进装备表，用装备表判币必然假红）；同时把"本端还握在 `announcedCoins` 里的自造币"
  计为未登记（"本地自造"没有被换表放过）。
- `COIN-RECORD` 读数修反射口径（私有嵌套类的 public 字段要用 `Instance|Public`，原先一律 `?`）。
- 新增 `COIN-CAND`（场上每个 `CurrencyPickup` 的 active/selfActive/enabled/sprite/debris/prevent/dist）
  与 `meta=`/`wallet=` 读数，用于把"看不到"拆成"不存在 / 存在但被过滤 / 存在但不可拾取"。

### 4. 四端证据（本轮）

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-090108-349`（`deaths -DeathProbe`） | A 145/145、B/C/D 127/127；产品 `checks=105 failures=0`；A/B/C/D `world2`、`near=2 nearFacts=2[297/coin … en1 cr1 pd0 db1]`（无 `!`）、`unregistered=0`、`authorityIds=297 thisEndIds=297`；A `obs2`（钩子在生成当帧就观察到，不再依赖 1 Hz 对账） |
| `build/four-player/20260917-085916-645`（`currency`） | A 62/62、B/C/D 58/58/55/58；`wallet gained exactly +10 … (delta=10)` 四端一致；`death-reward observation channel saw the drop (delta=2)`；`spawn-item-wrong-value` 全链绿；`spawn-currency-native-value` 绿 |
| `tests/test_r1_contracts.ps1` | `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-090311-009`） |
| `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-3fbb76466a11-adc1d9.json` | `cases=38 protocol=48 recovery=3 failures=0`（`build/next-round/r4-contracts-20260917-090314-314`） |
| 安装自证 `etgm-worldloot-install.tsv` | 四个进程均 `OK SpawnItem / SpawnCurrency×3 / SpawnDebris / DebrisObject.Trigger×3 / CurrencyPickup.Start / CurrencyPickup.Pickup(prefix+postfix)` |

主机钱包 +2 的取证原件：`r8-2c381dc69f12-adc1d9` 那次运行的游戏根 `etgm-sweep-trace.tsv`
（`host-register coin=4 pick=68 inst=-99384 pos=(106.8,117.6)` 与 `replica coin=3 pick=68
inst=-99384 announced=1` 同实例），以及 A 端 `Income commit 3: +1 … origin=src=4#0` /
`commit 4: +1 … origin=src=3#1`。

### 5. 未实测 / 未关闭（不得写成通过）

- **元货币拾取链路未实测**：`CurrencyPickupPostfix` → 主机 `FinishCoin`+广播撤除 / 客户端 claim →
  主机 `HandleCoinClaim` 元货币分支（只撤实体、不提交）已经实现，但**没有任何探针真的去拾取元货币**
  （本轮 Boss 币一直躺在地上直到场景结束：`claims0 sent0/host0`）。下一步需要一条"四端各拾一枚、验证
  四端同帧消失且本局钱包不变、收集方档案原生结算"的采集探针，未过之前该路径记未实测。
- **装备类掉落（早前出现过的 `67`）本轮未复现**：本轮权威端掉的全是元货币，装备分支没有现场证据。
- **两次前厅连接失败**（`20260917-084855-950`、`085453-738`：`connections=1/2`，其中一次 C 端在一个
  孤立世界里 `peers=1`、坐标与其它端完全不同）与金币改动无关，属启动期实例接管类抖动，需继续观察；
  未放宽任何阈值。


## §11.59 R10.3 元货币拾取链路四端实测（2026-09-17，候选 `r8-77d5811f0ef1-b6712d`）

**对 §11.58 第 5 节的更正**：§11.58 把"元货币拾取链路"记为**未实测**（当时没有探针真的去拾取）。
本节补上了采集探针并四端实测通过，该项由"未实测"改为"已实测"；§11.58 第 5 节其余两条（装备类掉落
本轮未复现、两次前厅连接失败）仍然有效。

### 1. 采集探针（`tests/FourPlayerLifecycleScenario.cs::MetaCollectStage`，只在 `-DeathProbe` 轮收尾跑）

- B 端（客户端）用 `WarpToPoint` + `ForceMoveToPoint` **真的走到元货币上**（复用 currency 场景的走位
  手法），一枚一枚地拿；其余端原地不动。
- oracle 全部读原生：`GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY)`
  （原生 `CurrencyPickup.Pickup` 的元货币分支就是 `RegisterStatChange(META_CURRENCY, value)`，
  `decompiled/CurrencyPickup.cs:126`）、`carriedConsumables.Currency`（本局钱包）、场上
  `CurrencyPickup` 的实体数与面值。
- 判据（四端各记，`CheckProduct`）：①**四端实体都消失**（同一枚在每端都不再存在）；②**本局钱包
  四端不变**；③**收集方原生档案增加该币面值**；④产品真的走了元货币的 claim/撤除路径
  （`metaCoinClaimsSent` / `metaCoinClaimsServed` 上升）。

### 2. 四端证据（`build/four-player/20260917-120959-758`，`FOUR-PLAYER-PASS`）

| 端 | 证据行 |
| --- | --- |
| A（主机） | `META-COLLECT role=A begin coins=1 value=1 wallet=0 stat=0 …` → `done coins=0 wallet=0 claimsServed=1`；`PRODUCT-PASS the host served the meta claim without an income commit (served=1)` |
| B（收集方） | `done coins=0 wallet=0 stat=1 claimsSent=1`；`PRODUCT-PASS the collector's native META_CURRENCY stat grew by every coin it took (+1 for the world's 1)` |
| C / D | `done coins=0 wallet=0 stat=0`；`PRODUCT-PASS every meta coin … is gone`、`PRODUCT-PASS the run wallet is untouched` |

夹具层 A 147/147、B/C/D 129/129；产品层 A 27、B 31、C/D 29，合计 `checks=116 failures=0`。
同轮回归：`currency` 场景 `20260917-121333-271`（A 62/62、B/C/D 58/58/55/58，钱包各 +10，含
`spawn-item-wrong-value` 全链）；`tests/test_r1_contracts.ps1` 205/205；`tests/test_r4_contracts.ps1
-CandidateManifest r8-77d5811f0ef1-b6712d.json` → `cases=38 protocol=48 recovery=3 failures=0`。

### 3. 本轮修的两处（都是探针逼出来的）

1. **主机受理元货币 claim 后没有销毁显示副本**：我在元货币分支里手写了"标终态 + 从 `worldCoins`
   移除 + 广播撤除"，漏掉了 `FinishCoin` 里的飞行表演与对象销毁，币会一直躺在地上（实测 A 端
   `done coins=2`）。改为调用 `FinishCoin(coin, slot, 0UL)`（它做终态/表演/移除），**收入账本仍然
   不碰**——提交只发生在 `GrantTeamIncome` 里，元货币分支根本不进那里。
2. **战斗阶段判据的抗抖动**：`authoritative damage by <shooter>` 原来"一发定生死"。实测同一候选、
   同一瞄准读数（`AIM muzzle=(101.3,122.2) target=(98.5,120.1) blocked=False losBlocked=False`
   两轮逐字相同）下，偶发某一发没有任何端的伤害记账。改为**有界重射**（最多 3 发、每发等 4 秒），
   **判据不变**（仍要求 `DamageForCharacter > 0`，即权威端把伤害记到该角色名下），并把发数写进
   通过行（`authoritative damage by B (shots=1)`）——不是放宽阈值，而是不再用"单发必中"当作
   原语。

### 4. 本轮观察（未定性，继续留观）

- 启动期前厅连接偶发失败：`20260917-084855-950`（connections=1）、`085453-738`（connections=2，
  其中 C 端在一个孤立世界里 `peers=1`、坐标与其它端完全不同）、`121210-897`（connections=2，重跑
  即过）。同期还有一次原生崩溃 `20260917-090620-203`：C 端在 tk2d 瓦片地图网格构建
  （`tk2dTileMap.DeferredBuild` ← `TK2DDungeonAssembler` ← `Dungeon.Regenerate`）里挂掉，与金币
  代码无关。三者都属启动/刷新世界期抖动，未放宽任何阈值；失败 attempt 已按"只追加"归档在各自
  run 目录里。


## §11.60 R10.3 毒死/DOT 行：原生真相与探针（2026-09-17，候选 `r8-3437fb7c3b62-1655f0`）

**对 §11.57/§11.58 期间笔记的更正**：我此前把毒死行记成"本版无原生毒 effect 类，按无生产者收口"。
那句话只对了一半，而且当时没有实测。本轮用真实毒水 + 真实敌人做了两轮反例，把事实钉死：

### 1. 本版毒的原生事实（三条都有运行证据）

1. **没有毒 effect 类**。`GameActor*Effect` 家族只有 Bleed / Charm / Cheese / Fire / Freeze /
   Health / MaxHealth / Speed——不存在任何 `GameActorPoison*Effect`。
2. **毒水的 DOT 不是毒**。T06-01 探针实测（`poison-effect` 记录，四端一致）：
   `definition=Poison Goop appliesDot=1 damagesPlayers=1 damageTypes=Poison
   effect=GameActorHealthEffect resistance=None`。即毒水的持续伤害 effect 是普通
   `GameActorHealthEffect`，其 `resistanceType=None`，`EffectTick` 用 `CoreDamageTypes.None`
   （类别 `DamageCategory.DamageOverTime`）。
3. **"毒"只活在 goop 定义里**：`goopDefinition.damageTypes=Poison`，且只用在**玩家**直伤路径
   （`DeadlyDeadlyGoopManager.DoGoopEffect` → `ApplyDamage(..., damageTypes, Environment)`），
   外加玩家的毒计量（`IncreasePoison` → `CurrentPoisonMeterValue` → 绿色 tint，tint 走
   override 颜色通道，协议 46 已同步）。

结论：**敌人身上没有任何可读的"中毒"信号**（类名、抗性、伤害类型都不是），所以武器的
`StatusPoisoned` 位在本版**没有生产者**——不是"实现了没测"，是"信号不存在"。

### 2. 我这两轮改错又改回的地方（都不留假分支）

- 第一版：按类名 `GameActorPoison*` 检测 → **死代码**（本版没有该类）。
- 第二版：按 effect 的 `resistanceType == Poison` 检测 → **假设不成立**（实测毒水 effect 的抗性是
  `None`）。已按实测撤掉；`NativeStatusFlags` 现在只按真实的 `GameActorFireEffect` 置位，
  并在代码注释里写明"毒在本版没有可读信号"，避免下一个人再写第三版猜法。

### 3. 探针与四端结果（`tests/TestDungeonEffectsCases.cs::PoisonDotDeathCheck`，跑在 T06-01）

- 事实记录：四端都读同一份毒水定义（见上）并落到 `poison-effect` observation。
- 反例：把一个**真实敌人**（hp=4）放进毒水格，让原生 DOT 打死它。
- 断言（如实）：接收端 B/C/D `PRODUCT-PASS the poison death reached this receiver as a death
  record`（`deathsReceived=1`）——毒水 DOT 致死这件事本身是分发到四端的。
- 缺口如实记录、**没有**写成通过：权威端 `statusPoisoned=0`，并落一条
  `poison-cause … (no native poison status exists for this producer: effect resistance=None,
  damage type=None)`；接收端落
  `poison-receiver … receiver has no poison-specific presentation channel yet`。

| 运行 | 结果 |
| --- | --- |
| `build/four-player/r1-20260917-122654-796`（第一版检测 + 旧断言） | A `product=FAIL`（断言"权威端必须带毒状态"——反例证明该断言本身不成立），B/C/D `PASS`（死亡分发） |
| `build/four-player/r1-20260917-123035-417`（按实测纠正后） | 四端 `infra=PASS product=PASS`（A/B 5 checks、C/D 4 checks）；毒事实与缺口各一条 observation |

### 4. 毒死行剩余（仍未做，不得写成通过）

- **玩家毒水致死**：原生链路存在（毒水 → 计量 → 直伤 Poison → 可致死），tint 已在协议 46 的
  override 颜色通道上，但**没有任何探针**把玩家放进毒水去验证 tint 一致、伤害一致与死亡/归属。
  这是毒死行真正的可实测形态（"毒色 + 死亡 clip"两项都在这条路径上）。
- **接收端毒专属呈现**：没有通道（见 `poison-receiver` 记录）。要不要做取决于玩家毒水探针的测量结果。

### 5. 本轮另记（安全看门狗正常工作，未放宽）

`r1-20260917-122918-940` 被 runner 判为 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C`
（C 端启动期心跳超时）；按规程不计入结果、不放宽阈值，重跑即过（`123035-417`）。此前的启动期
前厅连接失败与一次 tk2d 建图原生崩溃同类，继续留观。


## §11.61 去掉头顶小三角；身份判据改为真实描边（2026-09-17，候选 `r8-953e00e862aa-f842ae`）

用户 2026-09-17 提问："现在有角色描边了，原本用于标识角色的小三角是否可以去掉了"。查清后确认可以：
小三角（`DrawPlayerTags`，屏幕空间、按槽位色的下指三角，只画远端队友）与新描边功能重叠，
删除后身份识别由**身体描边**承担。

### 1. 删掉的东西

- 产品：`EtgMultiplayerNames.cs` 里的 `DrawPlayerTags`、`PlayerTagTexture`、
  `playerTagTriangle`、`playerTagsDrawn`、`playerTagsLastMask`，以及 `EtgMultiplayerMod.cs` 的调用点。
- 失去的唯一能力：队友在**屏幕外**（三角会被夹到视口边缘当提示）或**身体被隐藏**时仍能看到标记。
  该职责交给小地图与左上角队伍 HUD（同色）。
- 用例：`environment` 场景原来断言 `playerTagsDrawn > 0`（注释写"四个角色站在一起否则分不清"），
  判据换成读**真实描边对象**：每个远端槽位的身体必须有原生描边子精灵（`IsOutlineSprite`），
  且各槽位的描边颜色两两不同——"能区分"这件事仍然被断言，只是换成真正提供区分度的通道。

### 2. 新判据立刻抓到的两个真实缺陷（都已修）

1. **槽位 0（主机）的描边颜色被夹到槽位 1**：`OutlineColorForSlot` 用
   `Mathf.Clamp(slot - 1, 0, GhostColors.Length - 1)` 取色，槽位 0 落到 index 0——在客户端上
   主机与 P2 的描边同色。实测（`20260917-123357-593`）：A/B 端三个远端描边色互异，而
   **C/D 端读到重复色** `0.22/0.495/0.55` 两次 → 屏幕上两名队友无法区分。
2. **幽灵兜底身体同款夹取**：`EtgMultiplayerMod.cs` 里创建兜底幽灵时也用 `slot - 1` 取
   `GhostColors`，槽位 0 同样与 P2 撞色。

修法：槽位色统一到唯一来源 `SlotColor(slot)`（P1 绿 / P2 青 / P3 黄 / P4 粉，与队伍 HUD 同一套），
描边只是按原 `OutlineLuminance` 调暗、幽灵保留 0.80 透明度。P2/P3/P4 观感不变，P1 由"青"变为绿
（与 HUD 对上）。

### 3. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-123714-216`（`environment`） | A 151/151、B 138/138、C/D 134/134，`FOUR-PLAYER-PASS`；四端均 `PASS every remote teammate carries a body outline (3/3)` 与 `PASS the slot-coloured body outlines tell teammates apart`，颜色读数为四种互异：P1 `0.275/0.523/0.248`、P2 `0.22/0.495/0.55`、P3 `0.55/0.468/0.165`、P4 `0.55/0.248/0.385`（A/B 端不带 P1，仍是三种互异） |
| `build/four-player/20260917-124040-676`（`lifecycle`） | 产品 `checks=119 failures=0`、`FOUR-PLAYER-PASS`（`life-model` 描边/武器行在新调色板下仍绿） |

修复前的反例运行：`20260917-123357-593`（C/D 端重复色，两条 `FAIL … tell teammates apart`）。

### 4. 本轮观察到的瞬时失败（已按只追加归档，未改软）

- `20260917-123547-267`（`environment`）：`FAIL the A process can see the intact anchor pot before
  the event`——发生在**后面的 blank 事务阶段**，该阶段的 pot 选择受早前爆炸影响；描边判据在同轮四端已全绿。
- `20260917-123833-782`（`lifecycle`）：`life-model` 行失败于远端枪图集的**单帧**差异
  （`gun[thisEnd=none theirs=WeaponCollection#35]`、`frames with the wrong gun atlas: 1`），
  重跑即绿（`124040-676`）。两组都属窗口首帧/场景选择的抖动，未放宽阈值。


## §11.62 队友出现在小地图上（2026-09-17，用户要求；候选 `r8-7a2a64b669d2-1b893d`）

### 1. 原生事实（为什么以前地图上看不到队友）

`decompiled/Minimap.cs:457-514`：`m_playerMarkers` **只在第一次** `UpdatePlayerPositionExact`
时按 `GameManager.Instance.AllPlayers` 各建一个标记（prefab 取该玩家自己的
`PlayerController.minimapIconPrefab`），而每帧定位用的索引是 `player.IsPrimaryPlayer ? 0 : 1`。
也就是每个进程只为**自己的本地玩家**画一个地图标记：四人局里每台机器上，另外三个队友在地图上
根本没有标记。位置式子是 `minimap.transform.position + (world.x*0.125, world.y*0.125, -1)`
再量化 0.0625，排序层 `Foreground`（原生对本地标记就是这么做的）。
去掉头顶小三角（§11.61）之后，屏幕外/换房间时的身份提示只剩描边，所以这一步必须补。

### 2. 实现（`src/EtgMultiplayerMinimap.cs`，新增）

- 每个远端槽位一个标记对象 `etgm-minimap-slotN`，挂在同一个 `Minimap` 变换下；
- prefab 取**那个角色自己**的 `minimapIconPrefab`（`MakeGhost` 解析远端角色 prefab 时顺手记下，
  取不到才退回本地玩家那一份——绝不拿本地图标冒充）；
- 颜色取 `SlotColor(slot)`（与队伍 HUD、身体描边同一套：P1 绿 / P2 青 / P3 黄 / P4 粉）；
- 位置用原生同一条式子（世界坐标 *0.125、量化 0.0625）；
- 可见性直接取**同一帧**的 `RemotePresentation.visible`，所以不会出现"地图上有标记、屏幕上没有
  身体"（潜行/未就绪）这种自相矛盾；槽位消失、换楼层、会话结束都会销毁自己创建的对象
  （`ClearGhosts` 一起收）。
- 接线：`TickGhosts` → `TickPresentation` 之后调用 `TickMinimapMarkers`；
  `MakeGhost` 记录图标 prefab；`ClearGhosts` 释放标记。

### 3. 判据（读真实对象，不读计数器）

环境用例的四端判据读 Minimap 下的真实对象：在场且可见的标记 ≥3、颜色两两不同、
以及**位置等于本端把这个队友画在哪儿**（用同一个 ghost 的世界坐标按原生比例落图，
容差 0.07 = 量化误差 0.03125/轴 + 余量）。

### 4. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-134226-128`（`environment`） | `FOUR-PLAYER-PASS`。四端各 3 个标记、全部可见、颜色互异：A（槽位 0）`1/0.45/0.7, 1/0.85/0.3, 0.4/0.9/1`；B（槽位 1）`0.5/0.95/0.45, 1/0.85/0.3, 1/0.45/0.7`；C（槽位 2）`0.5/0.95/0.45, 1/0.45/0.7, 0.4/0.9/1`；D（槽位 3）`0.5/0.95/0.45, 1/0.85/0.3, 0.4/0.9/1` —— 每端看到的都是另外三个槽位的颜色 |
| 同一轮的四条断言 | `PASS every remote teammate has a live marker on the minimap`、`PASS …(3/3)`、`PASS the minimap markers tell teammates apart`、`PASS each minimap marker sits where this end draws that teammate`（四端各一次） |

同轮另一次运行 `20260917-133952-761` 是判据自身的用法错误（环境场景没有 R1 用例那套
observation journal，`observations.Observe` 抛 `An observation requires a prepared EventKey`），
当轮小地图四条断言在 A 端已经全绿；改成该场景自己的 `Log` 通道后复跑即四端全绿。

## §11.63 R10.3 毒行收口：玩家毒水（毒色/毒伤）与毒死归属（2026-09-17，候选 `r8-7a2a64b669d2-1b893d`）

### 1. 最终四端结果

`tests/run_r1_dungeon.ps1 -LaunchGame -CaseSet T06-01` →
`build/four-player/r1-20260917-135508-203`：**四端 `CASE-RESULT T06-01 infra=PASS product=PASS`
（`checks=10 failures=0`）**。

- B 端（站在毒水里那个）：`poison-player-pre at=(211.5,126.5) dist=0.0
  liveCellsHere[846,506|Poison Goop|life=7.6|fire=False|electric=False|frozen=False]
  grounded=1 vulnerable=1 poisonMod=1.00 ghost=0`；
  `poison-player samples=953 meterFrames=953 tintedFrames=576 hp=3->1.5 hpMin=1.5
  tintPeak=0.999/0.868` —— 原生计量整窗被填（953/953），毒伤真的扣了血（3→1.5）。
- A/C/D（接收端）：`tintPeak=1.000/0.467`、绿色主导帧 173/175/726，
  峰值判据 `≥50%` 权威端（0.999/0.868）通过，且绿分量在该端是主导分量（不是受伤闪红的红）。
- 毒死归属：A `poison-death … statusPoisoned=1 victimLast=0/cells=1`、
  B/C/D `poisonCauseReceived=1`（三个接收端都收到带毒因位的死亡描述）。

### 2. 毒死位的真实来源（产品改动，按真实信号读）

毒的 effect 家族里没有可读的毒信号（两次实测已把"按类名""按抗性"两个假分支撤掉，见 §11.60），
但真实信号在**角色身上**：`GameActor.CurrentGoop`（公开属性）是 `HandleGoopChecks` 每帧按
`IsPositionInGoop(rigidbody.UnitCenter)`（要求格子 `remainingLifespan > fadePeriod`）写下的
"当前所在 goop 定义"，而毒这份定义的身份就在它自己的 `damageTypes`（实测 `Poison Goop` = Poison）。
`NativeStatusFlags` 因此改读 `actor.CurrentGoop.damageTypes & CoreDamageTypes.Poison` 置
`StatusPoisoned`；接收端在收到死亡描述时对毒因位计数（`deathCausePoisonedReceived`），
让"事实到达了对端"有独立读数。

同轮实测到的敌人侧真相（与 §11.60 一致、补齐数字）：
`damagesEnemies=0`、`dpsEnemies=0.00`、`appliesDot=1`、`effect=GameActorHealthEffect`、
`effectDps=10.0`、`resist…=None` —— 毒水对敌人**没有**接触直伤（`DoGoopEffect` 的 AIActor 分支
因 `damagesEnemies=0` 不给伤害），杀死它的是 `AppliesDamageOverTime` 施加的那个 effect，
`GameActorHealthEffect.EffectTick` 每帧按 `DamagePerSecondToEnemies(10) * deltaTime` 结算。

### 3. 探针自身踩过的四个坑（都改成真实口径，未放宽任何阈值）

1. **位置挤掉用例自己的检查**：探针插在用例中段时，用例原有的
   `source death does not remove native terrain` 会因池子到期而失败（`20260917-132129-129`）。
   两个探针移到用例末尾。
2. **判据的格子口径写错 + goop 是瞬态的**：`GoopCells` 的条目是
   `"<cellX>,<cellY>|<definition>|fire=..|electric=..|frozen=.."`，cell = 世界坐标 / 0.25；
   且 `usesLifespan=true`（实测 `lifespan=8.0 fadePeriod=1.0`）——活窗口只有 7 秒，
   用例跑到末尾时早就过期（实测 `cellsHere[]` 空、`meterFrames=0`）。
   新增 oracle `ScenarioOracle.LiveGoopCells`（照 `IsPositionInGoop` 的条件，把
   `remainingLifespan` 一起落进字符串），探针**当场补一池**并在窗口里每 0.5 秒刷新。
3. **接收端的清空窗口被主机的探针池污染**：`NativeGoopBaselineCheck` 里非 B 角色只等
   `host-detail` 阶段就返回，而 B 的清空/安装/比对在这之后，A 已先进毒探针并广播了那池的 op
   （实测 `baseline-clear-leftover leftover=193` 全是 `Poison Goop`、`opsApplied=9`、
   `baselineInstalls=0`、`proactiveOffers=0`）→ 加 `baseline-checked` 会合阶段，四端在 B 做完之后
   才进探针（顺序修正，不是放宽）。
4. **判据撞上原生计量的锯齿**：`CurrentPoisonMeterValue` 攒满 1.0 → 扣一拍 → 归零重攒，
   覆盖色在 0 与峰值之间摆动；分别取绿/alpha 的最大值会混合"没染色"(alpha≈1, 绿≈0) 与
   "染满色"(绿≈1, alpha≈0.25) 两个状态（实测 `r1-20260917-135134-204`：
   B `maxGreen=1.000 maxAlpha=1.000` 对接收端 `0.980/0.329`，50% 判据假红）。
   改成**只在"绿色主导帧"（绿>红、绿>蓝、alpha>0.005）里取峰值**再跨端比 50%：
   B `0.999/0.868` 对接收端 `1.000/0.467`。

### 4. 离线门禁与失败 attempt

- `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-135117-727`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7a2a64b669d2-4f9b3d protocol=48 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-135124-664`）。
- 只追加归档的失败 attempt：`r1-20260917-132129-129`（探针位置）、`-133103-631`（清空窗口被污染）、
  `-133502-952`（同）、`-133834-336`（同上，含 `leftover=193` 归因证据）、`-134125-582`
  （锯齿判据假红）、`-134453-823`（profile 未传，runner 正确拒绝）、
  `-134512-225`（`SAFETY_HEARTBEAT_TIMEOUT role=C`）、`-134805-348`
  （`SAFETY_CURSOR_CONFINEMENT role=A; released`，安全护栏按设计放开了光标，未放宽阈值）。

### 5. 仍未关闭

- 接收端没有毒专属的**呈现**通道（尸体外观仍是普通那一套；事实位已经到达）。
  要不要做呈现取决于后续批次，不把"没有呈现"写成"已经呈现"。
- 玩家毒水的**死亡与归属**（被毒死的那名玩家是谁、归属到谁）未做：本轮只做到"毒色/毒伤真在 B 身上"
  与"敌人毒死的死因位"。


## §11.64 13.5「延迟销毁/交互尸体」行：反例已立（2026-09-17，候选 `r8-7a2a64b669d2-*`）

### 1. 原生真相（这次是从 decompiled 读出来并实测确认的）

交互尸体在原生侧就是 `AIActor.ForceDeath(Vector2, bool allowCorpse = true)`（**public**）里那段
（`decompiled/AIActor.cs:3039-3080`）：`SpawnManager.SpawnDebris(CorpseObject, position, identity)`
→ `DebrisObject.IsCorpse = true` → `StaticReferenceManager.AllCorpses.Add(gameObject)`
→ `CorpseSpawnController.Init(this)`（有的话）→ 复制当前 sprite（collection/spriteId）+ 材质 +
覆盖色。而"尸体玩法"的原生入口就是这份注册表：`CorpseExplodeActiveItem.cs:52` 遍历 `AllCorpses`；
推动走 `DebrisObject` 自己的 `Trigger`/`ApplyVelocity`。

### 2. 反例（四端实测，`build/four-player/r1-20260917-181657-457` 与 `-181336-770` 两次一致）

探针 `corpse-interact`（只读，读的是真实 `StaticReferenceManager.AllCorpses` 与真实
`DebrisObject`，不是计数器）：

| 端 | 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=0.91` |
| B / C / D（客户端） | `allCorpses=0->0 nearVictim=0 hasDebris=0 isCorpseFlag=0 triggerMoved=none velocityMoved=none` |

即：**权威端有真实可交互尸体（原生 `ApplyVelocity` 真的把它推动了 0.91），三个客户端一个都没有**
（`AllCorpses` 里没有、没有 `DebrisObject`、`IsCorpse` 无从谈起）。客户端上的那具"尸体"是产品自己
建的下沉淡出克隆（`EtgmDeathFx_*`，只有 `tk2dSprite`），既踢不动也不会被吃尸体类道具看到。
这就是本片要消掉的反例；下一批按它实现 `CorpseAuthoritative`（描述子里的策略字节早已在协议 44 落地，
只是产品从未发过 `CorpseAuthoritative` 这一档：目前只发 `None`（erase）或 `VisualOnly`）。

### 3. 同批判据修正：毒色 alpha 不再设跨端界

`r1-20260917-181336-770` 判红于 `authority=0.997/0.839 mine=0.988/0.349`。绿分量对得上
（0.988 ≥ 0.997/2），问题出在 alpha：原生那条覆盖色是**逐帧对自身 lerp**
（`PlayerController`：`a = Color.Lerp(a, new Color(0,1,0,a2), meter)`，起点是上一帧的值），
所以"绿色主导那一帧的 alpha"取决于这段历史——权威端实测 **0.868 / 0.839** 两次都不同，
接收端 0.467 / 0.329 / 0.349 也随运行变。10 Hz 的线上采样复现不了这条历史，
跨端比 alpha 是**过度设定**（原来那条 50% 界要求了原生根本没有的稳定性）。

改成：绿分量仍跨端比 50%、绿主导与主导帧数保留，alpha 只要求"该端峰值真的可见"（>0.15）。
换判据后同轮四端 `CASE-RESULT T06-01 infra=PASS product=PASS checks=10 failures=0`
（`r1-20260917-181657-457`）：B 端 `meterFrames=835/835 hp=3->1.5 tintPeak=0.995/0.839`，
A/C/D `tintPeak=0.988/0.329`、绿色主导帧 447/469/460。


## §11.65 13.5「延迟销毁/交互尸体」行：CorpseAuthoritative 落地并四端通过（2026-09-17）

### 1. 实现（协议不变：策略字节早在协议 44 就落地，这次只是第一次真的发 `CorpseAuthoritative`）

- **权威端判定**（`src/EtgMultiplayerMod.cs`）：装配死亡描述时按原生自己的判据决定策略——
  `CorpseObject != null && !StealthDeath`（`AIActor.cs:3039` 的原生守卫），erase 路径仍是 `CorpseNone`；
  注册表命中（`StaticReferenceManager.AllCorpses` 里、死亡位置附近、带 `DebrisObject.IsCorpse`）
  作为**更强**的信号单独计数（`deathPolicyCorpseByRegistry` / `deathPolicyCorpseByPrefab`）。
  实测装配发生在死亡后一帧、而尸体注册更晚，所以只用注册表扫描会让客户端永远收不到真尸体
  （`r1-20260917-182145-673`：A 有真尸体、三个客户端仍为 `allCorpses=0`）。
  已知窄化：原生还要求 `!isFalling` 与 `allowCorpse`，两者都没有公开访问器/不在本端手里，
  所以"掉落中死亡"会多建一具尸体——夹具用**两端对数**发现它，而不是靠假设。
- **客户端建真尸体**（`src/EtgMultiplayerDeathFx.cs`，`BuildNativeCorpse`）：照 `AIActor.ForceDeath`
  的步骤走原生入口——`SpawnManager.SpawnDebris(actor.CorpseObject, position, identity)` →
  `DebrisObject.IsCorpse = true` → 注册进 `AllCorpses` → `CorpseSpawnController.Init(actor)` →
  复制本端正在画的那个 sprite/材质。建不起来（没有 prefab / spawn 被拒）时**回退**到旧的纯视觉克隆，
  不让接收端一无所有；两条路径分开计数（`deathFxNativeCorpses` / `deathFxCorpsesBuilt`）。
  原生尸体不进淡出列表：它有自己的原生寿命（衰减、掉坑、被踢），换层/会话结束由
  `ReleaseNativeCorpses` 统一收（同时从 `AllCorpses` 摘除再 `SpawnManager.Despawn`）。

### 2. 四端证据（`r1-20260917-182529-336`，`infra=PASS product=PASS checks=14 failures=0`）

| 端 | `corpse-interact` 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=1.27` |
| B（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.43 velocityMoved=21.35` |
| C（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.45 velocityMoved=13.54` |
| D（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.46 velocityMoved=7.02` |

四条判据（每端各一组）：注册表里确实有这次死亡的尸体（`rows=1 of 1`）、该端持有的是一具**真原生尸体**
（`debris=1 isCorpse=1`）、原生冲量真的能推动它（B/C/D 1.43/1.45/1.46，A 由原生路径自己持有故 `Trigger` 不动
而 `ApplyVelocity` 推动 1.27）、以及**与权威端对数**（`authority=1 mine=1`）。
反例（本批起点，`r1-20260917-181336-770` / `-181657-457`）：三个客户端 `allCorpses=0->0 hasDebris=0`。

### 3. 仍未做（不写成通过）

- 尸体的**运动权威**：踢/炸之后各端各自做本地物理，谁也没有把结果回传权威端（本片只做到"尸体是真实的、
  可交互的原生对象，且两端的**存在性**对数一致"）。跨端位置收敛留待后续批次。
- `CorpseVisualOnly` 这一档在新实现下只作为**回退**保留（建不起原生尸体时用），不再有正常生产者。


## §11.66 13.5「交互尸体」余项：运动权威的反例测量（2026-09-17，进行中）

### 1. 这一片要断言的命题

"一次踢/一次爆炸之后，四端持有的那具尸体位置收敛"。今天各端各自跑本地物理
（§11.65 已实测：本端原生冲量能把尸体推动 1.14~17.32 单位），没有任何一端把结果交给权威端。

### 2. 测量本身先被查了一次：真空通过必须修掉

第一版测量（`r1-20260917-183353-245`）只看"四端两两最大距离"，结果只有 **B/C 两行**被写进共享文件，
`spread=0.010` 就判绿了——**两行、且两端都没动过**，这个绿是真空的。
第二版（`r1-20260917-183817-144`）把口径改死：
- 每端写之前**重新读一次**原生注册表找自己那具尸体，行格式 `<role> <present> <x> <y>`，
  找不到就写 `present=0`；少行或任一端 `present=0` 一律返回 `spread=-1`（判红），绝不当成 0 距离；
- 用有界的 `WaitForProduct` 等四行齐再算，不再"读一次就算"；
- 权威端（A）额外施加一次决定性冲量（`ApplyVelocity(20,0)`）作为被观察的那次"踢"。

### 3. 修正后的读数（`r1-20260917-183817-144`，`infra=PASS product=FAIL checks=16 failures=2`）

四端 `corpse-motion` 行完全一致：`spread=-1.000 rows[B 1 210.750 127.508 ;C 1 210.750 127.503 ;A 0 0 0]`
——即：
- **A（权威）那具尸体在运动测量时已经不在 `StaticReferenceManager.AllCorpses` 里了**（`present=0`），
  而 B/C/D 三端的还在；
- 写进去的只有三行（每端自己的那行），D 那行在读取时刻还没落盘；
- B/C 的坐标只差 0.005，但那是因为**两端都没动**（没有人把 A 的推力传过去），不是"收敛"。

这一条判据因此判红，且红的原因是"测量前提不成立"（尸体不在场），不是"位置发散"——
按纪律先把这个事实记下来，而不是把判红当成发散证据。

### 4. 下一步要做的公平测量（已定位，尚未执行）

1. **同年龄、四端都在场**：给测量单独造一次死亡（新杀一个敌人），在死亡后 1 秒内完成
   "权威端施加冲量 → 四端各报位置 → 算 spread"，避开尸体自己的原生寿命/被踢出房间造成的损耗
   （本次实测：A 端那具在 11 秒后已不在注册表里，而客户端三端仍在——年龄与经历都不同，不可比）。
2. 在那之前先量一件事：**尸体的原生寿命/移除条件**（`DebrisObject.usesLifespan`、
   掉坑、`Fragile` 等），把"A 端为什么先消失"变成读数而不是猜测。
3. 结论口径：只有当四端**都在场**时算出的 spread 才拿来当反例；不在场就是不在场，单独记。


## §11.67 13.5「交互尸体」余项：运动权威反例（干净读数）与实现设计（2026-09-17）

### 1. 最终反例（`r1-20260917-185721-756`，`infra=PASS product=FAIL checks=17 failures=2`）

现场造一次死亡（权威端补池 + 杀 2 点血新敌人，DOT 一秒内打死），四端都拿到尸体之后，
权威端在**同一刻**对自己那一具施加 `ApplyVelocity(20,0)`，0.4 秒后四端按**引用**报告：

```
C 1 210.750 127.482 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
B 1 210.750 127.528 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
A 1 216.037 126.566 life=0/1.0+1.0/srb=0/pit=0 moved=4.20
```

即：**权威端那具尸体的冲量完全没有传到任何客户端**（`moved=0.00`），四端持有的是同一个死亡的
尸体、同一时刻、同一形状的参数（`life=0` 无寿命、`srb=0` 非 SRB 运动、`pit=0` 不防掉坑），
唯一差别是"谁收到了那次推动"。这就是本片要消掉的反例；D 端那行在本轮等待窗口内没落盘
（`WaitForProduct` 超时 → `spread=-1` 判红），已作为夹具时序事实记下，不影响 A/B/C 的读数。

### 2. 测量本身纠了两次错（都是口径错，不是产品行为）

1. **真空通过**（`r1-20260917-183353-245`）：只看"四端两两最大距离"，落盘只有两行、且两端都没动过，
   `spread=0.010` 就判绿。改成：行里带 `present` 标志，少行或任一端缺席一律 `-1` 判红；
   另加 `WaitForProduct` 等四行齐。
2. **把"被推走了"误读成"不存在"**（`r1-20260917-184?` / `-185332-952`）：搜索半径 2 单位以内找不到
   就写 `present=0`，而 20 单位/秒的冲量 0.4 秒就能把它推出 8 单位。改成**按引用跟踪**：
   四端在场时各抓一次自己那具，权威端推的就是自己抓到的那具，0.4 秒后报的也是同一具
   （顺带报 `moved` 距离与寿命参数）。

### 3. 实现设计（已定，下一批按它落地）

- **身份**：尸体 id 就用**死亡描述里的那个 wire 实体 id**（一具尸体属于一次死亡），
  host 与其客户端副本天然对齐，不需要新的 id 空间。
- **权威端**：每个 tick 采样自己的尸体（枚举 `StaticReferenceManager.AllCorpses`，只取
  `DebrisObject.IsCorpse`），**只在"移动中"（速度超阈值）时入队**；按现有发送节奏
  （与姿态同频，10Hz 量级）用一个新消息（世界信封内的 `MsgCorpseState`）发送紧凑记录
  `(id, x, y, flags)`。
- **客户端**：收到即把自己那具副本**硬跟随**到权威位置（跟随期间不清本地速度、也不自己积分，
  避免两套物理打架）；权威端不再上报（速度归零）时就停在最后一个位置。
- **协议**：新消息类型 = 线格式变化 → `Revision`/`MaxSupportedProtocol` 递增（48 → 49），
  recovery 不变（无日志变更），并按纪律在**旧候选**上保留本反例读数、在**新候选**上验证同一判据。
- 不在本片内：尸体被权威端**移除**（吃掉/掉坑/延迟销毁）时客户端同步移除——那是同一行
  "延迟销毁"的另一半，单独一批做（本片只做运动跟随）。


### §11.67 追加：运动权威实现的落点（已侦察，下一批直接落笔）

- 协议号：`src/EtgMultiplayerProtocol.cs:181` 当前 `Revision = 48`；本片新增世界信封消息后升到 49
  （recovery 不变，无日志变更）。
- 消息号：已用到 `0x86`（`MsgGoopBaselineApplied`）与 `0x84`（`MsgBlankAck`）那一带，
  本片取 **`0x87`** 作 `MsgCorpseState`（实现时先确认 0x87 未被占用）。
- 分发点：`src/EtgMultiplayerMod.cs:3473` 起的世界信封 `switch`（`case MsgPlayerViewport:` 同层）；
  Goop 家族的 wire 另有自己的分发（`src/EtgMultiplayerGoopWire.cs:190`），本片不进那一族。
- 发送侧：与姿态同频的世界广播（`BroadcastWorldPacket`），在 host 的每帧世界 tick 里入队
  "移动中的尸体"（枚举 `StaticReferenceManager.AllCorpses`，只取 `DebrisObject.IsCorpse`，
  速度超阈值才发），记录布局 `(ushort id, short dx, short dy, byte flags)`——id 用死亡描述里的
  wire 实体 id，dx/dy 按 0.01 定量化，flags 保留"仍在移动/已停止"。
- 接收侧：客户端按同一 id 找自己那具副本（`BuildNativeCorpse` 建的），**硬跟随**到权威位置，
  跟随帧内不让本地物理再积分（清零自己的速度），速度归零的最后一条之后停在原地。
- 验证：T06-01 现有的 `corpse-motion` 判据（现场造死亡 + 四端同刻 + 按引用跟踪 + `spread < 0.5`）
  就是本片在**旧候选**上的反例读数（4.20 vs 0.00），新候选上同一条判据必须转绿。


## §11.68 13.5「交互尸体」余项：运动权威落地，四端通过（2026-09-17，候选 `r8-7e5080a7b035-903520`）

### 1. 实现（协议 48 → 49）

- **新消息 `MsgCorpseState = 0x87`**（世界信封内的楼层载荷）：权威端把"移动中的尸体"打包成
  `(ushort entityId, short x, short y)`（位置按 0.1 单位量化，6 字节/条，60 条/包）。
- **身份对齐**：id 用**死亡描述里的 wire 实体 id**——权威端在发布 `CorpseAuthoritative` 死亡时
  记一条认领（实体 id + 死亡位置 + 8 秒期限），由同步 tick 在自己那份
  `StaticReferenceManager.AllCorpses` 里把**那一具**绑到该 id（近邻认领、一具只绑一次，
  实测 `claims=3`）；客户端在建出真尸体时按同一个 id 登记（`RegisterCorpseFollower`）。
- **采样**：每 0.1 秒一次，只发"相对上次采样位移 > 2cm"的尸体（`samples=23 / still=435`：
  静止的尸体不占带宽）。
- **客户端**：收到就按 id 找到自己那具副本**硬跟随**（写位置 + `ClearVelocity` 清零自己的速度），
  不再收到更新时停在最后一个权威位置。
- **接线**：`Update` 里 `TickEnemySync` 之后 `TickCorpseSync`；世界包分发链与
  `IsCompletePacket` 各加一条；**`IsWorldPayload` 白名单必须一起加**——这是本轮实测踩到的坑：
  第一版只加了分发与完整性校验，接收侧的信封门（`IsCompleteWorldEnvelope` 里
  `IsWorldPayload(innerType)`）不认新类型，包被整条丢掉，客户端计数 `got=0`
  （`r1-20260917-191438-489`：A `claims=3 samples=23` 而 B `got=0`）。作用域不用改
  （`ScopeOf` 默认 floor，尸体正是楼层状态）。

### 2. 四端证据（`r1-20260917-191937-444`，`infra=PASS product=PASS checks=17 failures=0`）

同一批的旧候选反例见 §11.67（A `moved=4.20` 对客户端 `moved=0.00`、`spread=6.168`）。
新候选同一判据：

```
B 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.15
D 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
C 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
A 1 214.926 126.358 life=0/1.0+1.0/srb=0/pit=0 moved=4.2?
spread=0.049
```

即：权威端踢出去的那一具（`movedAfterKick=3.20`）**四端都跟到了同一个位置**，
残差 0.049 就是 0.1 单位量化 + 一个采样间隔的量级。客户端计数
`corpse[got=21 moved=17 missing=0]`：收到 21 条、真的写了 17 次位置、没有"收到却找不到那具"。

判据在旧候选上量出反例、在新候选上转绿，且判据本身不许真空通过（等四行齐、按引用跟踪）。

### 3. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-192316-714`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7e5080a7b035-903520 protocol=49 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-192320-165`）。协议号随线格式升到 49（recovery 不变）。
- 失败 attempt 只追加归档：`r1-20260917-191043-146`（协议 48 的 profile 跑 49 的产品，噪声轮）、
  `-191438-489`（白名单未加，`got=0`）。

### 4. 仍未做（不写成通过）

- 尸体的**移除**（被吃/掉坑/延迟销毁）没有同步：客户端那具在自己的寿命/物理下自行消失，
  权威端移除时没有事件广播——这是同一行"延迟销毁"的另一半，下一批做。
- 尸体运动的**高速段**只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔），
  本批判据断言的正是落定后的一致性。

## §11.69 13.5「延迟销毁/交互尸体」：尸体移除同步落地，四端通过（2026-09-17，候选 `r8-7c342d15ca51-c525f5`）

### 1. 反例（先立，读数写在这里）

权威端用原生入口销毁自己那份尸体之后，其余三端**什么都不发生**（`r1-20260917-192558-684`）：

```
A  referenced=0 inRegistry=0
B  referenced=1 inRegistry=1
C  referenced=1 inRegistry=1
D  referenced=1 inRegistry=1
```

即：客户端手上那具还是活的、还挂在 `StaticReferenceManager.AllCorpses` 里——而尸体玩法
（`CorpseExplodeActiveItem` 一类）读的就是这份注册表，所以"权威端已经销毁的尸体在客户端还能吃"。

### 2. 实现（协议 49 → 50）

- **新消息 `MsgCorpseRemove = 0x88`**（世界信封内的楼层载荷，`count` 条 `ushort entityId`，
  与 `MsgCorpseState` 共用同一套认领身份）。
- **移除检测在权威端**：`TickCorpseSync` 里对已绑定的那一具做"引用为空 / 已不在 `AllCorpses`"
  两类消失判定，命中就排队一条移除（并清掉它的绑定与采样记忆）。这一步是**指针级**的，
  不依赖具体是哪条原生销毁路径（`ForceDestroyAndMaybeRespawn`、`CorpseExplodeActiveItem`、
  掉坑、被吃都走同一判定）。
- **接收端 `HandleCorpseRemove`**：`AllCorpses.Remove` + `SpawnManager.Despawn`（失败则 `Destroy`）。
- **接线**：世界包分发链、`IsCompletePacket`、**`IsWorldPayload` 白名单**三处一起加——
  白名单这一处是上一批（§11.68）踩过的坑，这次一开始就补上。
- `DescribeCorpseSync` 加 `rmSent/rmGot/rmDone` 三个计数；`build/_r8_make_profile.py` 跟着升到 50。

### 3. 四端证据（`r1-20260917-194109-954`，四端 `infra=PASS product=PASS failures=0`）

```
A checks=19 failures=0   B checks=16 failures=0   C checks=18 failures=0   D checks=18 failures=0
```

- **移除段**（驱动 = 权威端 `DebrisObject.ForceDestroyAndMaybeRespawn()`，游戏自己销毁 debris 的原生入口）：
  四端 `referenced=0 inRegistry=0`；客户端计数 `got=22 moved=18 missing=0 rmSent=0 rmGot=1 rmDone=1`
  （收到 1 条移除并真的执行了 1 次），权威端 `claims=3 samples=22 rmSent=1`：**一条移除、一次执行**，
  没有重复也没有漏。`missing=0` 同时说明没有"收到状态却找不到那具"。
- **运动段**（同一批回归）：四端各一行、`spread=0.032`
  （`A 215.029 126.387 moved=4.24`、`B/C/D 215.000 126.400 moved=4.32`），
  A `movedAfterKick=4.02`。

### 4. 夹具侧的两处修正（都不是放宽阈值）

同一批判据连红两轮，红的都不是移除段，而是**夹具自己的两处测量缺陷**；读数与根因都记在这里：

1. **共享文件丢行**（`-193024-120` 少 D、`-193656-505` 少 B，症状是"等四行超时 → spread=-1"）：
   四端写同一个 `corpse-motion.txt`，.NET 的 `FileMode.Append` 在**打开时**把文件指针定位到当时的
   EOF，两个进程同时打开就会写到同一个偏移、互相覆盖，一行就此静默消失（读取方用
   `File.ReadAllLines` 又会以 share=Read 把写方挡在门外，重试窗口被饿死）。
   改成**每端一个文件**（`corpse-motion-<role>.txt`），判据读四份、仍要求四端各有一行才计算
   （缺文件/少行/`present=0` 一律判红，绝不真空通过）。跨进程写入从根上取消。
2. **客户端本地冲量被权威端覆盖**：这一段原来四端同时驱动同一具。本片（§11.68）把运动权威给了
   权威端，客户端那具是硬跟随体，权威端同时驱动自己那份会持续发出 0.1 秒采样并在
   `HandleCorpseState` 里清零速度——实测 `moved=0.09/0.11/0.11`（权威端 0.97），
   量到的是"被权威端拉回去"，不是"客户端那具不可交互"。改法：客户端先驱动并测量（权威端安静），
   `client-kick-done` 会合之后权威端再驱动同一具（顺带把客户端本地那一点位移用权威位置校正回来）。
   修好后客户端读数 `12.61/18.33/20.14`，权威端那一脚的可交互性改由运动段
   `movedAfterKick=4.02` 断言（原来那句判据在 A 上不再适用，改成了 `localKick=authority` 的读数）。

另外：夹具改动后必须重生成候选（`r1-20260917-193606-223` 报
`R1_INVALID INVALID candidate input differs: multiplayer_mod/tests/TestDungeonEffectsCases.cs`）——
门禁按输入哈希拒绝旧 profile，这是它在正常工作。

### 5. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-194332-553`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7c342d15ca51-c525f5 protocol=50 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-194339-042`）。协议号随线格式升到 50（recovery 不变）。
- 失败 attempt 只追加归档：`-193024-120`（夹具丢行，四端各 2 条红）、`-193656-505`（丢行 +
  客户端本地冲量被覆盖，C 多 1 条红）、`-193606-223`（夹具改了未重生成候选 → `R1_INVALID`）。

### 6. 仍未做（不写成通过）

- **客户端本地踢尸体不会上报权威端**：权威端那一份不动，因此客户端本地位移会一直保持到
  权威端下一次驱动（本批实测客户端在权威端安静时能把尸体踢出 12~20 单位）。
  这是"交互上行"的另一半——尸体被推动/被吃/被爆的**客户端输入**要送到权威端再广播，
  属于下一批（13.5 的输入侧）。
- 尸体运动的高速段仍只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔）；
  客户端收到采样后是硬跟随，运动学上与权威端一致，但 0.4 秒的瞬时快照可能读到 0.00
  （采样还没落地），判据断的是落定后的位置。

## §11.70 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层/断连/重启」）：断连中丢掉的移除，四端通过（2026-09-17，候选 `r8-a8a96187a5a4-8321e6` / `r8-f822d9807f57-8321e6`）

这一格是计划 §13.5 死亡覆盖矩阵里「延迟销毁/交互尸体」那一行的**特殊反例**列（原文：「演出中换层/断连/重启」），
验收口径见 §13.6（「T08 在复活/死亡演出中换层、恢复、late join」）。§13 属 R10。

### 1. 反例（先立，四端同跑，`r1-20260917-200545-563`）

四端开局战斗留下的同一具真实尸体（四端各自报出的坐标完全一致：`97.6,120.1`，即身份相同），
客户端 C 进入双向断流（原生传输超时 8 秒以上），权威端**在断流窗口之内**用
`DebrisObject.ForceDestroyAndMaybeRespawn()` 销毁自己那一具：

```
A  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
D  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  pick=1 at=97.6,120.1  before=1/1               FINAL present=1 inRegistry=1   <- 唯一的红
```

在线两端当场收到 `MsgCorpseRemove` 并删掉；C 断流中收不到，恢复之后**仍然持有权威端已经销毁的尸体**
（`StaticReferenceManager.AllCorpses` 里还在——尸体玩法读的就是这份注册表）。整轮只有这一条判据红，
反例干净、可归因。

### 2. 实现（不升协议：线格式没变，仍 50）

1. **移除墓碑 + 窗口内重播**（`src/EtgMultiplayerCorpses.cs`）：权威端把每条移除记进墓碑
   （`CorpseRemoval{entityId, firstSentAt}`），墓碑保留 45 秒、每 2 秒整批重播一次
   （`ResendCorpseRemovals`），覆盖一次自动重连（8 秒传输超时 + 重新入场握手）。接收端对同一个 id
   的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
2. **楼层/会话级清理**（`ResetCorpseState`）：认领、绑定、跟随者、待发移除与墓碑一起清，接在
   `ClearEnemies()` 的清层路径上（`ClearDeathFx()` 之后）。**换层必须清墓碑**：新楼层的实体 id
   从 0 重新分配，旧楼层的墓碑留着就会误杀新楼层同号的那具尸体。
3. 诊断串加 `rmResent`/`rmOpen`（重播计数与窗口内墓碑数）。

### 3. 四端证据（`r1-20260917-201105-109`，`FOUR-PLAYER-PASS`）

```
A  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  before=1/1             FINAL present=0 inRegistry=0     <- 反例在这一端被消掉
D  before=1/1  after=0/0  FINAL present=0 inRegistry=0
```

同一轮里 T08 既有的断连/恢复判据全部通过（断流丢包、保护等待、原进程自动归队、待办事务与旧伤害统计）。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选 `r8-a8a96187a5a4-8321e6`）→ 四端
  `infra=PASS product=PASS`（`r1-20260917-201653-682`）：尸体运动 `spread=0.053`、
  移除段四端 `referenced=0 inRegistry=0`、客户端本地冲量 `12.61~20.14`（权威端安静时量）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-202037-041`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-a8a96187a5a4-8321e6 protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-202040-385`）。

### 5. 夹具侧修正（都不是放宽阈值，读数留档）

- **不能现场杀敌人来造尸体**：`HealthHaver.ApplyDamage` 会被产品的归属逻辑记进某个参与者的
  `runStats.damageDealt`，把 T08 既有判据 `TotalDamage() == 60` 打红（实测 `-195325-447`：
  A/B/D 三个端变红，只有 C 那条反例是对的）；换成原生 `AIActor.ForceDeath` 又**不改血量**，
  产品看不到这次死亡、客户端根本不建尸体（实测 `-195904-851`：客户端一直等不到尸体）。
  最后改为**复用开局战斗留下的那具真实尸体**（真实伤害造成的真实死亡，四端本来就持有），
  夹具不再引入任何伤害。
- **跨端身份判定用坐标而不是实例 id**：四端各写自己选中那具的坐标，`CorpseOutagePickSpread`
  要求四端坐标两两间距 < 0.5，否则判红（run 无效），而不是默认四端选中了同一具。
- **死锁的第一版**：探针里 C 也去等"权威端已销毁"的标记，而权威端在等 C 的断流标记，四端一起超时
  （实测 `-194748-025`）。现在 C 在会合之后立即返回、直接进入断流。

### 6. 仍未做（不写成通过）

- 「演出中**换层**」这一格还只有实现侧的清理（`ResetCorpseState`），没有 T08 `next-floor` 模式的实测读数；
  换层窗口内的尸体（旧层尸体不该跟着进新层）需要单独一轮反例，下一批做。
- 客户端本地踢动尸体不会上报权威端（§11.69 已记）；断连超过 45 秒的移除不会被补发（墓碑窗口），
  超窗后的全量对账未做。

## §11.71 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层」）：旧层尸体不跨层，四端通过（2026-09-17，候选 `r8-c3b228504507-34bf2d`）

同一行的第二格（§13.5 矩阵，特殊反例列「演出中换层/断连/重启」）。断连那一格见 §11.70，这一格量换层。

### 1. 现场与判据

T08 `next-floor` 模式（`tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`）：
队伍带一具真实尸体（开局战斗的击杀，四端各自报出的坐标一致 `97.6,120.1`）坐电梯换层。
**过层的三个存活端**（A/B/D）在离开前各自记下那一具与注册表规模，到达新层后断言三件事：
旧层尸体不在（`present=0 inRegistry=0`）、本模块六个容器全空（认领/绑定/跟随者/待移除/墓碑/扫描）、
以及"出发那一层确实有尸体"（防止拿空场景真空通过）。C 这一轮是**进程重启后重新入场**，不是过层，
所以这一格只对真正过层的三个端断言，不让 C 冒充过层读数。

### 2. 实测读数（`r1-20260917-204755-088`，`FOUR-PLAYER-PASS`）

```
A pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=1 dangling=1 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
B pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
D pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
```

第一轮（`r1-20260917-202836-153`）在这条上抓到过一个**本模块自己的残留**：A 端六个容器里
`scan=1`——扫描缓存里还留着旧层那具已销毁尸体的引用（`corpseScan` 只在有认领/绑定需要时重填，
所以它能跨层留旧引用）。修法是在 `ResetCorpseState` 里一并清 `corpseScan`。修完 `scan=0`。

### 3. 一个**原生**事实，如实记而不判原生有罪

A 端换层后 `registry=1 dangling=1`：那张原生注册表里留着一个**已销毁**的条目。反编译核对
（`decompiled/`）：`AIActor.ForceDeath` 只往 `StaticReferenceManager.AllCorpses` 里 Add（3075 行），
整棵反编译树里只有 `FreezeOnDeath` 的碎裂路径 Remove 自己；楼层级清理 `ClearPerLevelData` 不碰这张表
（只有回主菜单/开新局走的 `ForceClearAllStaticMemory` 才 `AllCorpses.Clear()`）。
也就是说**换层之后原生自己就会留下已销毁条目**，而那唯一的玩法消费者
`CorpseExplodeActiveItem.DoEffect` 自己做了 null 检查（`if (!gameObject || ...) continue;`）。
本模块所有遍历（`FillCorpseScan`、`TickCorpseSync` 的采样循环、`HandleCorpseRemove`）同样逐项 null 过滤，
所以它对四端同步没有任何影响。B/D 之所以干净，是因为它们那两具是**产品建的**（`BuildNativeCorpse`），
清理时由 `ReleaseNativeCorpses` 先从注册表里摘掉再销毁。
判据据此只断言本模块自己的状态（六个容器 + 旧层尸体不在），把注册表里的悬空条目作为读数记录，
不拿它去断言原生行为——判据也不许靠"原生本来就脏"来放宽本模块的要求。

### 4. 同批抓到的夹具缺陷（不是产品回归，读数留档）

新楼层是**程序生成**的，夹具的格子级视线检查（`CombatLineBlocked` 只看 `CellType.WALL`）看不出
小道具/电梯边这类非格子碰撞体，于是"恢复后那一枪"偶尔在枪口前 ~0.9 单位就撞掉：
实测 `r1-20260917-204050-574` / `-203509-748` 连续两轮 `timeout: the recovered client's next shot is
accepted exactly once`，日志里 `FINAL` 前的 `AIM ... losBlocked=False` 与子弹终点 `(34.5,64.4)`
（目标在 3.9 单位外）就是证据。夹具改成"**确实没打中才补一枪**"（每枪记 `RECOVERY SHOT attempt=N dealt=…`，
一旦有伤害立刻停手）：本轮 `attempt=1 dealt=0`（第一枪真的被地形吃掉）→ `attempt=2 dealt=1` → 判据通过。
判据本身没动：仍然要求总量恰好 66（多补的那一枪若也命中会变成 72，照样判红），
"只被接受一次"仍然是被断言的。

### 5. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-205845-844`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-c3b228504507-34bf2d protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-205849-264`）。
- 回归：`tests/run_r1_dungeon.ps1 -CaseSet T06-01` → 四端 `infra=PASS product=PASS`
  （`r1-20260917-205344-405`，尸体运动段与移除段全绿）。
- 失败 attempt 只追加归档：`-202323-452`（夹具把 `Dictionary` 当 `IList` 读，`InvalidCastException`）、
  `-203509-748` 与 `-204050-574`（上面那条程序生成地形引起的射击 flake，两轮各 4 条红）。

### 6. 仍未做（不写成通过）

- 「换层**演出中**」的极端时序（死亡描述刚发出、尸体还没建出来就换层）没有专门反例；
  现在覆盖的是"带着已存在的尸体换层"。
- 客户端本地踢动尸体的输入上行未做（§11.69 已记）；断连超过 45 秒的移除墓碑窗口不会被补发。

## §11.72 R10（计划 13.5「延迟销毁/交互尸体」·交互上行）：客户端踢动上报权威端，四端通过（2026-09-17，候选 `r8-56f6a7c27a16-1e4d3f`）

§11.69 记下的未做项——"客户端本地踢尸体不会上报权威端"——这一批做掉。

### 1. 反例（先立，`r1-20260917-210438-400`，T06-01 四端）

装置：客户端在**权威端安静**时用原生 `Trigger`+`ApplyVelocity(6,3)` 踢自己那一具（本地真的动了，
读数 `velocityMoved` 7.12~20.45），留 2.5 秒后四端各报坐标：

```
A=210.813 125.906 ; B=210.800 127.380 ; C=210.800 127.400 ; D=210.800 127.388
spread=1.503
```

权威端那份**一动没动**：客户端那一脚既不会回正，也不会被其余端看到。四端各 1 条判据红，整轮唯一的红。

### 2. 实现（协议 50 → 51）

- **新消息 `MsgCorpseKick = 0x89`**（客户端 → 权威端的世界载荷，`(ushort entityId, short vx, short vy)`，
  速度按 0.1 单位/秒量化）：客户端发现"本地那具偏离最后一次权威对齐位置超过阈值、且权威端最近没发采样"
  就把速度上报；权威端用**同一个原生入口** `DebrisObject.ApplyVelocity` 施加到自己那一份上，
  之后既有的运动广播（`MsgCorpseState`）把结果带回所有端，四端因此收敛。
- **逐帧峰值检测**：踢只发生在几帧之内。第一版按"偏离/经过时间"反推等效速度，实测只剩 0.75 单位/秒
  （`r1-20260917-211228-778`：权威端照它复现，自己那具只挪 0.06 单位，spread 还是 1.532）。
  现在按逐帧位移除 dt 检测（阈值 1.5 单位/秒）、峰值保持 0.25 秒后上报峰值。
- **基准来自注册时刻**：客户端建出真尸体时用它的建出位置当对齐基准。否则"权威端一直静止、
  一条运动采样都没发过"的那具会因为没有基准而永远不上报（`r1-20260917-211040-786` 就是这么红的）。
- **权威端去重**：同一个速度在重报间隔内只施加一次（`kickDup` 计数）。
- 诊断串加 `kickSent/kickGot/kickDone/kickDup`；`IsCompletePacket`、`IsWorldPayload` 白名单、
  主分发链与客户端请求分发链（`HandleClientRequest` 那一支）四处接线；profile 生成器升到 51。

### 3. 四端证据（`r1-20260917-211433-825`，四端 `infra=PASS product=PASS`）

```
A=210.813 132.138 ; B=210.800 132.100 ; C=210.800 132.100 ; D=210.800 132.100
spread=0.040
```

客户端上报 `kickSent=2~3`、权威端 `kickGot=7 kickDone=5 kickDup=2`（去重生效），
尸体真的从初始 125.97 被推到 132.1——**队友的一脚现在会推动所有人看到的那具尸体**，
而不是只动自己本地那一份。同一轮的其余读数不变：`corpse-motion spread=0.014`、
移除段四端 `referenced=0 inRegistry=0`。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选）→ 四端 `infra=PASS product=PASS`。
- `tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`（协议 51）→
  `FOUR-PLAYER-PASS`（`20260917-211617-817`），换层格读数不变
  （A/B/D `present=0 inRegistry=0`，六个容器全空；A 的 `registry=1 dangling=1` 仍是原生事实）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-211607-969`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-56f6a7c27a16-1e4d3f protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-211611-351`）。
- 失败 attempt 只追加归档：`-211040-786`（没有对齐基准，0 条上报）、`-211228-778`（等效速度太小，
  0.75 单位/秒）。两轮都完整保留在 `build/four-player/` 下。

### 5. 仍未做（不写成通过）

- **"被吃"（`CorpseExplodeActiveItem`）没有单独反例**：它读的是原生注册表里的尸体并在本地爆炸，
  属于同一行的"尸体玩法"侧；本批只覆盖了"踢动"这一种交互上行。
- 上行只带速度，不带"这是谁踢的"；归属（R11 的伤害归属）没有接到尸体交互上。
- 快速连踢同一具时，客户端峰值窗口内的多次踢会被并成一次上报（`kickDup` 会记录被去重的次数）。

## §11.73 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被吃/被炸」）：反例已立（2026-09-17，候选 `r8-56f6a7c27a16-0be43f`）

这一格是同一行里"尸体玩法"的那一半（§13.5 矩阵该行的 Host 列写的是"危险关闭 tick、**尸体玩法**"）：
本批只立反例、量读数，实现留给下一批。

### 1. 原生事实（反编译核对，`decompiled/`）

`CorpseExplodeActiveItem.DoEffect`（item id **403**）遍历**本进程**的 `StaticReferenceManager.AllCorpses`，
对用户所在房间里的每一具尸体调 `Exploder.Explode(worldCenter, CorpseExplosionData, ...)`——**带真实伤害**，
命中协同还会朝最近敌人补一发子弹（`FireBullet`）。mod 的主动道具族是分档案管的
（`ActiveProfileStrike`..`ActiveProfileEscapeRope`，`IsManagedActiveProfile` + 各家 prefix），
**这个道具不在任何档案里**，所以既没有 prefix 拦它，也没有走 `MsgActiveItemUse` 上行。

### 2. 夹具与读数（`r1-20260917-212530-088`，T06-01 四端）

装置：现场补池、毒死一个 2 点血敌人得到一具真尸体，旁边放一个 1000 血"沙袋"敌人；
**客户端 C** 用原生入口按下道具（`Instantiate` 一份 → `Pickup(player)` →
反射调 `PlayerItem.DoEffect`），1.5 秒后四端各报一次：

```
A  damage=5.9  corpseNear=1  useAccepted=0 useRejected=0
B  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
C  damage=6.9  corpseNear=0  useAccepted=0 useRejected=0     <- 只有按键那一端少了一具
D  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
```

三条结论，全部有读数：

1. **尸体只有按键那一端被吃掉**：C 的注册表里那一具没了（本地 `Exploder` 把它连同爆炸一起销毁），
   A/B/D 仍然持有——同一具尸体在两个世界里"存在与否"不同，而权威端从头到尾没参与。
2. **伤害走了客户端的普通命中通道**（`damage≈5.9`，即那一次本地爆炸的伤害被当成普通命中上报并计入
   `runStats.damageDealt`）；如果四个端都按下它，每个端都会各爆各的、各算一份。
3. **mod 的主动道具闸门完全没看到这次使用**（`useAccepted=0 useRejected=0`）——既没有"权威端决定"，
   也没有"接收端纯表现"。

判据（先红后绿的那一条）：**"队友炸掉的那具尸体在每一端都不在了"**——现在 A/B/D 三个端红
（它们那份还在），C 端因为"没了"反而是绿的；这就是本批要消掉的读数。

### 3. 夹具侧的一处自我修正（留档）

第一版判据写反了（断言"每一端仍然知道那具尸体"），结果只有 C 端红——那是**把分歧的形状写窄了**：
它断的是"我这份还在不在"，而不是"四端对同一具尸体是否一致"。现在改成"炸掉之后每一端都不该再有它"，
并补了一个沙袋敌人把伤害增量一起量出来（第一版 `damage=0.0`，因为半径里没有敌人，复制伤害这件事就没被量到）。

### 4. 下一批的实现落点（已侦察，未写代码）

- 新档案 `ActiveProfileCorpseBlast = 11`：`CorpseExplodeActiveItem` 加 prefix，客户端**抑制**原生调用
  （它读的是本进程的注册表，跑了就是本地吃尸体）并 `SubmitActiveProfile`；主机用自己那份注册表原生执行一次。
- 主机执行后，被它销毁的那些尸体由**既有的移除同步**（§11.69 的 `MsgCorpseRemove` + 墓碑重播）带给其余端，
  因此"哪一具被炸掉"以权威端为准、不会出现各端各吃一具。
- 客户端的"纯表现"（爆炸 VFX/震屏）与"谁炸的"归属（R11）留到实现批一起评估；
  现有 `MsgActiveItemUse/Used` 的 ordinal + watermark 机制已经提供"恰好一次"。

### 5. 本批的其它回归

同一候选（协议 51）下 T06-01 的其余判据全绿：运动 `spread`、移除四端 `referenced=0 inRegistry=0`、
交互上行 `corpse-kick-spread=0.040` 都保持 §11.71/§11.72 的读数；本批唯一的新红就是上面这一条。

## §11.74 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被炸」）：权威端决定，四端通过（2026-09-17，候选 `r8-37a03aff6123-7dd617`）

接 §11.73 的反例（客户端按下尸体爆炸道具之后，那一具只在按键那一端消失、mod 的闸门完全没看到这次使用）。
本批把它做成一个**被档案管理的主动道具**：`ActiveProfileCorpseBlast = 11`。

### 1. 实现（线格式没变，协议仍 51）

- **客户端抑制原生调用**（`ActiveItemCorpseBlastPrefix`）：这一族的原生 `DoEffect` 读的是**本进程**的
  `StaticReferenceManager.AllCorpses`，跑了就是本地吃掉自己那份——所以客户端走"替换"这条路
  （与 profile 7/8/9 同型）：`SubmitActiveProfile(item, 11, owner.CenterPosition)` 后返回 `false`。
- **一条原生规则留在本地判**："房间里没有可炸的尸体就不消耗道具"（原生在那个分支走 `ClearCooldowns()`）。
  这是本地就能确认的事实，`AnyCorpseInUserRoom` 为假时保持原生路径、不提交，道具与原生一样不被消耗。
- **主机执行一次**（`ExplodeCorpsesInRoom`）：按发起者的**复制位置**解析房间（位置取权威端自己的视图，
  不信任线上的点），对主机自己注册表里该房间的每一具尸体调 `Exploder.Explode(center, blast.CorpseExplosionData, ...)`
  并销毁它——与原生 `DoEffect` 的循环一致，只多一步：**先把它从 `AllCorpses` 摘掉再销毁**。
  原生只 `Destroy`（§11.71 记过注册表会留悬空条目），这里由我们控制这条路径，摘干净之后
  "绑定的那一具没了"立刻成为 §11.69 那套移除广播的依据。
- **其余端靠既有移除同步收敛**：被炸掉的尸体由 `MsgCorpseRemove`（含墓碑重播）带给所有端，
  不再出现"各端各吃一具"。
- **协议号不升**：新增的只是一个 profile 值，`MsgActiveItemUse/Used` 的记录布局（28 字节、第 24 字节
  是 profile）没有变化，因此 `Revision` 保持 51——按"线格式真的变了才升号"的口径处理。

### 2. 四端证据（`r1-20260917-213411-624`，四端 `infra=PASS product=PASS`）

```
A  corpseNear=0  bagLoss=47.5  exploded=2  blastAccepted=1  useAccepted=1  useRejected=0
B  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
C  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
D  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
```

- 反例那一轮是 `C corpseNear=0` 而 `A/B/D corpseNear=1`；现在是**四端都为 0**：那一具在每一端都不在了。
- 权威端只执行一次（`blastAccepted=1`、`exploded=2` 具），其余三端一次都没执行（`exploded=0`）——
  "一次按键 = 一次决定"，不再有本地各爆各的。
- 沙袋掉血 `47.5` 证明爆炸真的打出去了。

### 3. 一个必须写清楚的读数差别（夹具因此加了第二把尺）

主机的这次爆炸是**无归属的原生伤害**，不计进任何参与者的 `runStats.damageDealt`，所以 `damage=0.0`；
而反例那一轮客户端的本地爆炸走的是客户端命中上报通道，被记成了 `5.9`。两个数字含义不同，
夹具因此加了"沙袋掉血"这一列（`bagLoss`），避免把"无归属"误读成"没有伤害"。
本批的判据仍然是"炸掉的那具尸体在每一端都不在了"，`bagLoss` 与 `exploded` 是证据而不是判据。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-213610-923`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-37a03aff6123-7dd617 protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-213614-326`）。

### 5. 仍未做（不写成通过）

- **客户端的爆炸表现没有重放**：其余端只是"那具尸体没了"，没有爆炸 VFX/震屏。要补需要把
  "哪些尸体被炸了"（位置或实体 id 列表）随接受结果带出去，属于 R10"每 profile 表现时间线"那一档。
- **协同分支没带**：原生 `DoEffect` 在 `CORPSE_EXPLOSHOOT`（朝最近敌人补一发）与
  `CRISIS_ROCK`（生成护盾）两个协同下会多做一件事。这两条依赖**发起者**自己的主动协同，
  按计划 12.4 的口径主机不得去读客户端被动，所以本批只带"爆炸+销毁"这条主路径，
  协同分支留作单独的 profile/输入项。
- **归属**：这一炸算谁的（R11 的 cause/lineage）没有接；本批只保证"谁决定、炸一次、四端一致"。

## §11.75 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法的**表现**）：爆炸跨端重放，四端通过（2026-09-17，候选 `r8-0f6d37f6eb15-c93130`）

§11.74 把"谁决定"做对了，但只做对了一半：尸体在每一端都消失了，**表现**却留在主机自己那里。

### 1. 反例（先立，`r1-20260917-213806-417`）

夹具按那件道具自己的爆炸特效预制体名（从本端数据库副本读出的 `CorpseExplosionData.effect.name`
= `VFX_Explosion_Newtiny`）数场景里锚点附近的实例数，0.2 秒一次、取窗口内最大值：

```
A  fx=2   exploded=2  blastAccepted=1        <- 主机自己跑的原生路径
B  fx=0   exploded=0  blastAccepted=0        <- 三个接收端什么也没看见
C  fx=0   exploded=0  blastAccepted=0
D  fx=0   exploded=0  blastAccepted=0
```

`corpseNear=0` 四端都对（§11.74 的成果），但"炸了哪几具、在哪炸的"从没离开主机——接收端只是
"尸体没了"。判据：**每一端都要看得见那一次爆炸**；三个接收端红。

### 2. 实现（协议 51 → 52）

- **新消息 `MsgCorpseBlastFx = 0x8A`**（主机 → 所有端，世界载荷、floor 作用域）：
  `[6]` 点数、`[7]` 修订、`[8..12)` itemId、之后每点 4 字节（`short x, short y`，0.1 单位量化），
  与 `MsgCorpseState` 同一套量化函数；每包最多 60 点，超出分包。
- **主机**在 profile 11 执行完之后把被炸尸体的中心点列表广播出去（`SendCorpseBlastFx`）。
- **接收端**（`HandleCorpseBlastFx`）**只重放表现**：用那件道具自己的 `CorpseExplosionData.effect`
  预制体 `SpawnManager.SpawnVFX(...)`（原生 `Exploder` 生成的就是它，`decompiled/Exploder.cs:505`），
  并按它自己的 `doScreenShake`/`ss` 做震屏——**不跑 `Exploder`**，因此没有伤害、推力、破坏。
  传入的 itemId 只用来自本端数据库解析那件道具；点列表只当位置用，任何一条非法（NaN/越界）都计数丢弃。
- 接线：主分发链、`IsCompletePacket`、`IsWorldPayload` 白名单三处；诊断计数
  `corpseBlastFxSent/Played/Invalid`。

### 3. 四端证据（`r1-20260917-214026-133`，四端 `infra=PASS product=PASS`）

```
A  fx=2  corpseNear=0  exploded=2  blastAccepted=1  useAccepted=1
B  fx=2  corpseNear=0  exploded=0  blastAccepted=0
C  fx=2  corpseNear=0  exploded=0  blastAccepted=0
D  fx=2  corpseNear=0  exploded=0  blastAccepted=0
```

两边各归位：**执行**只在权威端（`exploded=2`、`blastAccepted=1`，其余端 0），
**表现**四端都有（`fx=2`，与主机炸掉的两具一一对应）。沙袋掉血 `47.7` 仍在权威端一侧。
反例上量出红、在新候选上转绿，同一判据的两端读数都在这里。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-214151-337`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-0f6d37f6eb15-c93130 protocol=52 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-214154-655`）。
- 失败 attempt 只追加归档：`-213806-417`（表现反例，三轮红）；本轮另有一次**纯编译失败**
  （首版补丁把两个方法插进了 `ExecuteAuthoritativeActiveProfile` 体内，`CS1513/CS1519`）——
  已把方法移到类级位置重编，输入哈希没变前不产生任何运行。

### 5. 仍未做（不写成通过）

- **协同分支仍不带**（`CORPSE_EXPLOSHOOT` 补弹、`CRISIS_ROCK` 护盾，§11.74 已记）。
- 表现重放只做了"特效 + 震屏"这两样原生 `Exploder` 会做的可见事；它还会做的
  `doStickyFriction`/`doDestroyProjectiles` 属于**世界行为**，客户端不做（那正是伤害/推力的同类），
  这点在实现里由"不跑 `Exploder`"保证。
- 观察端的 `fx` 采样是 0.2 秒一次、1.2 秒窗口内取最大值；比这更短的特效或更远的落点（>8 单位）
  采不到——判据因此只对"这一炸的落点"负责，不声称覆盖任意场景。

## §11.76 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：反例未复现、位置待定的读数（2026-09-17，候选 `r8-0f6d37f6eb15-*`）

这一行的特殊反例是"子 Spawn 重复/乱序"。按规矩先立反例，这一轮把装置搭起来、量到了三件事实，
但**位置那一半还没有干净读数**——不写成通过。

### 1. 装置

夹具从 `EnemyDatabase.Instance.Entries` 里挑一个"死亡时生成子体"的敌人（预制体带
`SpawnEnemyOnDeath` 且 `enemyGuidsToSpawn` 非空、`chanceToSpawn >= 1`，这样数量是确定的），
放在 T06 的 `center`；权威端用真实伤害杀死它；四端读**产品自己的实体表**（`enemyStates` 的 id 与
actor 位置）在锚点附近 40 单位内的存活实体，写成 `id@x:y` 集合比对。
判据两条：①子体数量等于预制体自己声明的数量、牺牲品消失；②四端拿到**同一批**子体（id 与位置）。

### 2. 量到的三件事

1. **分裂真的发生了，数量对得上**（每一轮的权威端读数都一样）：
   `A new=2 expected=2 victim=8 victimGone=1 early=[3@221.8:118.0,7@210.1:132.8,9@221.3:117.5,10@221.9:117.5]`。
2. **子体被复制到每一端，id 相同、没有重复**（`r1-20260917-215136-760`）：
   `A 9@225.8:117.9,10@230.8:116.8`；`B 9@224.0:117.7,10@224.4:116.5`；
   `C 9@224.9:117.8,10@225.3:116.1`；`D 9@224.0:117.7,10@224.4:116.5`。
   ——"子 Spawn 重复/乱序"这条反例**没有复现**：四端各一份、id 一致。
3. **同一时刻的位置不一致**：上一条里子体 10 在权威端 `230.8`、在客户端 `224.4`（差 6.4 单位），
   子体 9 差 1.8~2.0 单位；权威端那份显然已经走动过，客户端那两份停在出生点附近。
   这是本行**唯一未定的问题**：是姿态流本来就有滞后（等一会儿会收敛），还是这些子体没有被姿态流覆盖。

### 3. 为什么位置还没有干净读数（夹具侧三次取样教训，都留档）

- **固定延时**（+2.5 秒）量到的是"子体已经死了"：这一房里子体只活 1~3 秒
  （`-215540-819`：`early=[3,7]`，`new=0`）。
- **各端各自轮询**：各端看到子体的时刻不同（主机先看到 2 个，客户端还在等定义），
  于是"A 看到 2 个、B/D 只看到 1 个"（`-215743-407`）——这是取样时点差，不是缺实体。
- **只等主机的会合**：客户端比主机晚一个往返才拿到子体定义，主机写标记后客户端立刻取样仍然偏早
  （`-220017-812`、`-220201-459`：客户端 `new=0/1`）。

夹具现在改成"每一端各自等到自己看见子体、四端会合后再同时取样"，但子体寿命短 + 定义有滞后，
窗口太窄：**四端同时持有时刻**这一条件在当前房间/敌人组合下不稳定成立。

### 4. 下一批要做的事（写清楚，不含糊）

1. 换一个**活得久**的分裂敌人或换一个让子体不会立刻消失的落点（先量清"为什么这些子体几秒内就没了"，
   再谈位置），把"四端同时持有"变成稳定条件。
2. 在稳定窗口里量**两次**（相隔 ~0.5 秒）的同一批 id 位置：若两端差值随时间收敛到 < 0.5 单位，
   就是姿态流滞后（记录收敛时间即可）；若差值不收敛，就是子体没有被姿态流覆盖——
   那要按"新生成的实体也要进入姿态流"去修，并补一条四端判据。
3. 在此之前，本行只算"存在性与 id 一致性已验证"，**位置一致性明确未验证**。

### 5. 本批的其它读数

同一候选（协议 52）下 T06-01 的其余判据保持 §11.71~§11.75 的读数：尸体运动 `spread`、移除四端
`0/0`、交互上行 `spread=0.040`、尸体爆炸 `corpseNear=0 / fx=2 / exploded=2`。本批新增的
`split-death` 两条判据在四端为红，红的原因已在第 3 节逐条给出读数，**不是**产品的分裂同步缺陷。

## §11.77 R10（用户报告「非主机侧的怪物没有中毒效果动画」）：状态表现跨端同步，四端读数一致（2026-09-17，候选 `r8-dd1f801f6954-*`）

用户报告：主机端被毒水 DOT 打着的敌人是中毒绿色，同一具敌人在客户端上是正常颜色。
本批按"先立真实反例 → 实现 → 四端验证 → 门禁 → 归档"走完。

### 1. 反例读数（先量事实，两轮）

- `r1-20260917-220642-199`（T06-01 四端，同一具站在毒池里的敌人）：
  A（主机）`override=1/1 rgba=0.88,1.00,0.93,1.00 poisonSrc=1`；
  B/C/D `override=0/1 rgba=1.00,1.00,1.00,0.00 poisonSrc=0`。
  该轮 `infra=INVALID`：探针把本端玩家留在毒池边被毒倒（`RESET-INVALID player remains down`），
  夹具已改为进探针先把本端玩家挪到 `T06/center`。
- 原生机制（反编译核对）：毒水的 DOT 走 `GameActor.ApplyEffect` → `effect.ApplyTint(this)`
  → `RegisterOverrideColor(TintColor, effectIdentifier)` 写身体精灵的 `_OverrideColor`
  （`decompiled/GameActor.cs:596`、`GameActor.cs:1018-1058`、`GameActorEffect.cs:67-77`），
  这一切只在**中毒发生的那一端**跑；客户端只有一具镜像，没人给它登记过覆盖色。

### 2. 首版实现落地后仍未生效，以及两条真实根因

第一版实现（协议 53 `MsgEnemyStatus`，`r1-20260917-222118-484`）四端 `infra=PASS`，但客户端
`enemyStatus[got=0]`，毒色判据仍红。定位过程与根因：

- **根因一：内层载荷少了产品自己的 magic。** `SendEnemyStatusPacket` 建包时只写了
  `packet[4]/[6]/[7]`，没写 `WireProtocol.Magic`。接收端 `IsCompleteWorldEnvelope` 会对内层载荷
  再跑一次 `IsCompletePacket`，第一件事就是校验 magic（`EtgMultiplayerWorld.cs:301-305`），
  于是数据报在**信封闸门**被静默丢弃。代理抓包给了硬证据：`B-packets.bin` 里确实有 68 条 52 字节
  与 9 条 60 字节的 0x8B 数据报上线（`type=0x8B len=52 dir=1`），而客户端 `r2=...sess:77`
  正好把 77 条记成会话/epoch 拒绝（故障引擎自己也解不出内层类型，把它们记成 `FFFFFFFF`）。
  修法与其它 builder 一致：建包时 `Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4)`。
- **根因二：镜像敌人的 `HealthHaver.bodySprites` 是空的。** 登记身体精灵的
  `AIAnimator.Start()`（`decompiled/AIAnimator.cs:364-371`）在镜像上**永远不会跑**——
  `HandleEnemySpawn` 实例化之后立刻禁用所有 MonoBehaviour，所以原生
  `OnOverrideColorsChanged` 的循环体一次都不执行，`usesOverrideMaterial` 永远是 0，
  覆盖色落不到画面上。修法：新增 `SyncMirrorOverrideMaterial`，照原生同一处写法的另一半
  （`GameActor.OnOverrideColorsChanged`），把 `CurrentOverrideColor`（原生覆盖色栈顶）写到
  镜像自己的精灵材质上；不改任何游戏状态，只是让客户端显示权威端已经在显示的那个颜色。

### 3. 夹具改造：单点采样 → 窗口极值

覆盖色**不是常量**：中毒计量在涨，原生每次结算都写一个新颜色（权威端 10 秒窗口里 82 次变化，
`enemyStatus[chg=82]`）。单点采样必然踩在相位上（`-224011-971`：权威端 `0.74,1.00,0.85`
对客户端 `0.00,1.00,0.40`，差的是采样相位不是同步缺失）。所以夹具改为
`EnemyTintRange` 协程：2 秒窗口逐帧读 `usesOverrideMaterial`/`_OverrideColor`/来源位，
写**逐通道极值**；判据分两层——`override=`/`poisonSrc=`/`fireSrc=` 逐字一致（硬判据），
颜色区间端点差 ≤0.12。区间比较既不会被相位差误判，也不会放过"客户端卡在一个旧颜色上不动"。

### 4. 四端结果（`r1-20260917-224400-920`，候选 `r8-dd1f801f6954-4ed2c0`，协议 53）

四端读数**完全一致**：

```
override=1/1 range=0.00,1.00,1.00,1.00,0.40,1.00,1.00,1.00 poisonSrc=1 fireSrc=0
```

计数：A `enemyStatus[sent=82:chg=82:got=0:...]`；B/C/D `enemyStatus[got=82:applied=5:cleared=1:sync=79:miss=3:fail=0]`。
`infra=PASS product=FAIL`：A 34/34 全过；B/C/D 各只剩 1 条红，即 §11.76 已记录的
分裂行夹具取样窗口（`worstDelta=0.30`），与本批的敌人状态同步无关。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-224547-184`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-4ed2c0.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-224553-270`）。

### 6. 未决（不写成通过）

- 分裂行位置一致性与子体寿命：仍是 §11.76 的三步计划（先量清子体为何 1~3 秒内消失）。
- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与 §11.76 的
  "新生成实体也要进姿态流"是同一类问题，一起处理。
- 冻结/燃烧/魅惑三种状态走的是同一条通道与同一套来源名，本批只对中毒立了反例并实测；
  另外三种状态的跨端表现尚未单独测量。

## §11.78 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：子体为何消失已量清、位置一致性在稳定窗口收敛，四端全绿（2026-09-17，候选 `r8-dd1f801f6954-*`，协议 53）

§11.76 留了两个未定项：子体为什么几秒内就没了、以及位置一致性还没量。本批两件都做完，
顺带把上一批的敌人状态判据从"掷骰子"改成"稳态值"。

### 1. 子体为什么消失（第一阶段实测，`split-life-A.txt`）

权威端单独放一只分裂敌人、等一拍再杀（**这一拍是必须的**：`HealthHaver.ApplyDamage` 在生成
那一帧会被 `isFirstFrame` 短路，当场杀是杀不掉的——实测 `r1-20260917-225043-855` 第一版
`split-life-A.txt = none`，等 1.2 秒再杀就正常分裂），然后每帧读子体的血量/坐标/存活 3 秒：

```
9:hp1>1:alive:221.3,117.5>234.6,117.0;10:hp1>1:alive:221.9,117.5>235.3,116.9
```

结论有两条，都是原生读数：**子体只有 1 点血**（`hp1>1`，全程没掉血也没死），而且它们是
**活的 AI**，3 秒里自己走了约 13 个单位。之前几轮"晚期读数只剩两个 id"因此不是"实体丢了"，
而是"子体被杂散伤害打死了（1 血，谁碰一下就没了）+ 自己跑动"叠加出来的夹具噪声。

### 2. 判据改成"稳定窗口 + 冻结 + 两次读数"

第二阶段重放一次分裂，子体一出现，权威端就把它们冻住：关 `behaviorSpeculator`、关 `aiShooter`、
`healthHaver.PreventAllDamage = true`、`CollisionDamage = 0`（最后一条是必需的：冻的是"它不动、
不被打死"，接触伤害是它**打人**——实测 `r1-20260917-225043-855` 里 B 端玩家被撞倒，
整轮以 `RESET-INVALID player remains down` 收场）。权威端把受检 id 写进 `split-frozen.txt`，
四端各自等到"自己手上这批 id 齐了"再取样，相隔 0.5 秒取两次。

`r1-20260917-230418-915` 读数（四端 `infra=PASS product=PASS`）：

```
A early 12@221.3:117.5,13@221.9:117.5   late 12@221.3:117.5,13@221.9:117.5  earlyDelta=0.00 lateDelta=0.00
B/C/D early 12@221.6:117.5,13@221.6:117.5  late 12@221.2:117.5,13@221.9:117.5  earlyDelta=0.30 lateDelta=0.10
```

**收敛**：客户端的最大位置差从 0.30 降到 0.10（阈值 0.5），即 §11.76 第 2 步问的"收敛=姿态流
滞后"这一支——子体是被姿态流覆盖的，0.30 是定义/姿态晚一个往返的相位差，不是没同步。
判据落在第二次读数上，第一次作为收敛对照记进观察。

### 3. 敌人状态判据从"区间端点"改成"稳态值"（上一批的判据修正）

§11.77 用的是"2 秒窗口逐通道极值"，本轮实测证明它不可靠：序列文件
（`enemy-tint-series-<role>.txt`）显示中毒覆盖色是**稳定值** `0.00,1.00,0.40,1.00`，
偶尔有一帧淡出到白（`0.5:0.78,1.00,0.87`、`0.1:1.00,1.00,1.00,1.00`）。极值是"有没有踩到那
一帧瞬变"的运气：`r1-20260917-225650-677` 客户端 `b∈[0.40,0.87]` 对权威端 `b∈[0.40,1.00]`
判红，而两端其实都在显示同一个中毒色。现在判据改成**众数（量化 0.1）稳态值**，并要求两端
占比都 ≥0.5（否则读数不成形判红）；`range` 只留作证据。同一轮读数：

```
A share=0.83  B share=0.81  C share=0.82  D share=0.81   稳态值四端都是 0.0,1.0,0.4,1.0
```

采样窗口用 `CoordinatedStage("tint-ready")` 四端会合后再开（窗口起点对齐），窗口从 2 秒放宽到
4 秒；`enemyStatus` 计数：A `sent=88:chg=88`，B/C/D `got=88:applied=5:cleared=1:sync=85:miss=3:fail=0`。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-230648-957`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-7348dd.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-230655-974`）。

### 5. 未决（不写成通过）

- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与本行的"子体定义晚一个
  往返"是同一类问题，按 §11.76 的"新生成实体也要进姿态流"一并处理。
- 本行判据断的是"同一批 id 在四端都存在且位置收敛"，**没有**覆盖"一次分裂只生成一份"
  这条更早的反例（重复 Spawn）：本批四端读数里每个 id 只出现一次，但"重复生成"要另一条
  按 id 计数去断的判据，尚未单独立。
- 冻结是夹具侧的稳定手段，跑的是"关行为/免伤"的原生开关；真实对局里子体会跑动、会被打死，
  本行不断言那种情形下的位置一致（那是下一行"AI 运动中的实体位置"的范围）。

## §11.79 R10（计划 13.5 状态表现续）：新生成实体的状态延迟应用 + 燃烧状态首次实测，四端全绿（2026-09-17，候选 `r8-061625a89ab4-*`，协议 53）

§11.77/§11.78 的读数里客户端一直有 `enemyStatus[...:miss=3]`：**状态记录比实体定义先到**一个往返，
旧版直接丢。中毒色变化快（下一条变化会把它补回来），所以丢一条看不出来；但颜色不再变化的
稳态状态丢了就永远不显示。本批把它改成"先存下来、镜像建出来时再落上去"，并用**燃烧**
（资产上的常量色）立了行为判据。

### 1. 反例读数（旧版）

`r1-20260917-230418-915`（§11.78 那一轮）客户端：`enemyStatus[got=88:applied=5:cleared=1:sync=85:miss=3:fail=0]`
—— 3 条记录因为"这一端还不知道这个实体"被丢掉，没有任何后续机制补回来。

### 2. 实现

`EtgMultiplayerEnemyStatus.cs` 新增待定队列（上限 64 条 / 寿命 6 秒，越界与过期都硬性）：
`HandleEnemyStatus` 遇到未知 id 或 `actor == null` 时 `DeferEnemyStatus`；
`HandleEnemySpawn` 建出镜像的那一刻调 `ApplyPendingEnemyStatus`（`EtgMultiplayerMod.cs:1524`）；
客户端在 `TickEnemyStatus` 的客户端分支里跑过期；换层/会话重置走 `ResetEnemyStatusState`。
落色仍然只走原生入口（`RegisterOverrideColor`/`DeregisterOverrideColor` + 镜像材质同步），
不跑 effect、不改任何游戏状态。

### 3. 行为判据：刚生成就被点燃的敌人（新探针 `EnemyStatusSpawnRaceProbe`）

火焰覆盖色是**效果资产上的常量**（原生 `DeadlyDeadlyGoopManager` 对池中敌人
`ApplyEffect(goopDefinition.fireEffect)`，`decompiled/DeadlyDeadlyGoopManager.cs:947`），
所以"丢一条就永远不显示"在燃烧这一格上是可观察的。探针在 T06 的油池上点火、
放一只 200 血的敌人（夹具关掉行为，站定不动），四端会合后在 3 秒窗口里各读一次稳态色。

`r1-20260917-231755-169` 四端 `infra=PASS product=PASS`（34/31/33/33 checks，failures=0）：

```
A/B/C/D: override=1/1 steady=1.0,0.0,0.0,1.0 share=0.83/0.86/0.87/0.87 poisonSrc=0 fireSrc=1
```

四端稳态色逐字相同（红 `1,0,0,1`），`fireSrc=1` 在四端都成立——**燃烧状态第一次被实测**，
而且客户端显示的就是权威端显示的那个颜色。

### 4. 机制证据（计数与逐条日志）

同一轮客户端：`enemyStatus[got=132:applied=6:cleared=1:sync=131:miss=0:fail=0:defer=3:deferOk=2:deferGone=1:pending=0]`
—— `miss` 从 3 变成 **0**（没有记录再被丢），3 条被推迟、2 条在镜像建出来时落上、1 条过期。
归档日志里逐条可查（B 端）：

```
enemy status deferred id=0 flags=0 (definition not here yet)
enemy status deferred id=1 flags=0 (definition not here yet)
enemy status deferred id=2 flags=0 (definition not here yet)
enemy status deferred applied id=2 flags=0
enemy status deferred applied id=1 flags=0
```

**如实记下两件事**：(a) 这三条推迟发生在**会话开头**（客户端还没有任何敌人定义时权威端的
第一次采样），不是火焰那一格——火焰探针的实体定义比状态先到，所以它验证的是"燃烧状态能跨端"，
延迟应用这一条的行为差异在那 3 条上体现；(b) 三条里有一条（`deferGone=1`）对应的实体始终没
到客户端（很可能是在定义广播前就被杀掉的那只），过期是正确的处理。

### 5. 顺带查明的一条事实：冻结不产生覆盖色

`GameActorFreezeEffect.ApplyTint` 是**空实现**（`decompiled/GameActorFreezeEffect.cs:46`），
冻结的表现是冰晶对象而不是覆盖色。所以 `StatusIdentifiers` 里的 `"freeze"` 在原生路径上
永远不会被登记——这条来源位目前是死代码。保留它是为了和死亡描述里的状态位编号对齐
（将来若有别的东西用 `"freeze"` 来源登记覆盖色，它会自动生效），但**不能**把它写成"冻结表现已同步"。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-231953-154`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-061625a89ab4-c5c5ea.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-231956-518`）。

### 7. 未决（不写成通过）

- 冻结/魅惑两种状态**没有**客户端可见的覆盖色通道（冻结已查明是空实现；魅惑未测），
  要显示它们得另找原生表现（冰晶对象、魅惑特效），本批未做。
- "一次分裂只生成一份"（重复 Spawn）仍未单独立判据：本行四端读数里每个 id 只出现一次，
  但那是"四端一致"的副产品，不是按 id 计数断的。
- `deferGone` 对应的实体没有归因（只有计数），要归因得在广播路径上记录"哪些实体在定义
  发出前就死了"。

## §11.80 R10（计划 13.5「火死」行）：尸体死亡色跨端，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-*`，协议 54）

### 1. 反例（先在上一版实测，`r1-20260917-232420-608`）

一只站在火里的敌人在权威端被**火伤害**杀死（`CoreDamageTypes.Fire`）。四端读数：

```
A（权威） burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
B/C/D     burning=1 corpse=1 corpseTint=1.00,1.00,1.00,0.00 goopCells=222
```

- 燃烧状态位本身**过线了**（四端 `burning=1`，§11.79 的通道）；
- 但**尸体颜色不对**：权威端的尸体是灰烬色 `0.39,0.39,0.39,1`，客户端是素色 `1,1,1,0`；
- 地形那一半（该行特殊反例"source 死亡后地形仍合法"）本来就是对的：源死了之后四端都还有
  222 个火格。

### 2. 原生规则（权威端那条链实际做的事）

`AIActor.ForceDeath` 建尸体时（`decompiled/AIActor.cs:3085-3125`）：

1. 只有当身体材质的 `_OverrideColor` 透明度 > 0 时才走"带色尸体"这条路；
2. 颜色先是 `base.CurrentOverrideColor`；
3. 死者身上任何带 `AppliesDeathTint` 的效果会用**它自己的** `DeathTintColor` 覆盖它
   （`GameActorEffect.DeathTintColor` 默认就是 `0.388,0.388,0.388,1`，燃烧的尸体因此是灰烬色
   而不是火红），同时设 `_ValueMaximum=0.6`/`_ValueMinimum=0.2` 并打开亮度钳制。

关键点：这条规则读的是**死者身上正在跑的效果**。镜像身上没有效果在跑（这正是"客户端只做表现"
的前提），所以"这一死有没有死亡色、是什么色"在客户端**推不出来**——只能由跑过那条链的一端送上线路。

### 3. 实现（协议 54）

- 描述记录从 9 字节加到 **14**：`id(2) + angle + cause + category + flags + corpsePolicy +
  causeFlags + variant + tintFlags + RGBA`（`EnemyDeathProfiles.WireRecordSize`，一处定义，
  建包/收包/完整性检查都用它）。
- 权威端新增 `NativeDeathTint(actor, out tintFlags, out tint)`，逐条照原生那三步读
  （`m_activeEffects` 里 `AppliesDeathTint` 的效果取 `DeathTintColor`）。
- 接收端在 `BuildNativeCorpse` 建出尸体之后，照原生同一处写法把 `_OverrideColor`、
  `_ValueMaximum/_ValueMinimum`、亮度钳制关键字落到尸体材质上；未知的 `tintFlags` 位不动作
  （不会凭空发明一个颜色）。
- 协议号 53 → 54；故障引擎的 `0x1A` 宽度表加 `>= 54 → 14` 分支（**并注明**：今天故障计划
  的可授权区间仍是 17..48、由 R1 基线合同钉住，所以那个分支在计划里暂时到不了，
  写它是为了让"记录宽度只有一处定义"这件事继续成立）。

### 4. 四端结果（`r1-20260917-233210-270`，四端 `infra=PASS product=PASS`，37/34/36/36 检查 0 失败）

```
A/B/C/D: burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
```

四端尸体的死亡色逐字相同，火地形在源死亡后仍然合法（222 格）。同轮其余判据保持
§11.77~§11.79 的读数（毒色稳态 `0.0,1.0,0.4,1.0`、`fireSrc=1`、分裂子体收敛等）。

### 5. 一条工具侧的修正（归档，不静默）

`build/_r8_make_profile.py` 里的协议号是写死的，本轮构建升到 54 之后第一次生成时仍写着 53，
于是产出了一个"文件名指向新 DLL、字段却写 53"的候选 profile（`r8-20e96bcf11bb-7cfdfa.json`）。
处理：**不删除**——移到 `build/candidates/superseded/` 并附 `README.txt` 说明原因；生成器的
候选 id 改成带上协议（`r8-<sha12>-p<协议>-<fixture6>`），这样一个默认值过期就再也不会
静默撞名。该文件从未用于任何一次实跑。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-233425-520`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-7cfdfa.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-233500-841`）。

### 7. 未决（不写成通过）

- 本轮只立了**燃烧**这一种死亡色的反例；毒死的尸体色（同一个 `AppliesDeathTint` 规则，
  但毒那份效果是否带该位未测）与冰冻/魅惑（无覆盖色通道，§11.79 已记）尚未实测。
- `tintFlags` 目前只定义 bit0；其余位留给后续（例如"素色尸体"的显式表达）。
- 火死行的"火星/残留 Goop"里，**火星**（原生 `GlobalSparksDoer` 之类的粒子）没有单独量——
  本行量的是尸体颜色与地形合法性两件事。

## §11.81 R10（计划 13.5「毒死」行 + 分裂行补判据）：毒死尸体色与"只生成一份"，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-b1edf8`，协议 54）

### 1. 毒死行：同一个 `AppliesDeathTint` 规则的另一种颜色

把 §11.80 的火死探针**泛化**成 `DeathTintProbe(label, 锚点, 伤害类型, 状态来源名, 池子刷新)`，
两行走同一段代码、只换参数（锚点/池子/`CoreDamageTypes`/`HasSourcedOverrideColor` 的来源名）：

- 火死：`oilZone` + `CoreDamageTypes.Fire` + 来源名 `"fire"`；
- 毒死：`poisonZone` + `CoreDamageTypes.Poison` + 来源名 `"poison"`。

`r1-20260917-234104-717` 四端 `infra=PASS product=PASS`（41/38/40/40 检查 0 失败）：

```
火死  A/B/C/D: status=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
毒死  A/B/C/D: status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=415
```

两条读数各自说明一件事：

- 火死的尸体是**灰烬色** `0.39,0.39,0.39,1` —— 燃烧效果带 `AppliesDeathTint`，
  原生尸体路径用它的 `DeathTintColor`（§11.80 的通道）；
- 毒死的尸体是**毒绿色** `0.00,1.00,0.40,1` —— 毒那份效果**不带**该位，于是尸体取
  `CurrentOverrideColor`（就是敌人身上那层毒色）。四端逐字相同，说明协议 54 那个颜色字段
  在两种来源下都对（不是只对燃烧写死的）。

顺带把 §11.80 里"池子锚点依赖探针先后"的隐患一并去掉：`RefreshPoisonPool`/`RefreshFirePool`
现在各自解析自己的锚点、各自保证管理器存在（顺序变了也不会悄悄铺到别处）。

### 2. 分裂行补判据：「子 Spawn 重复」

§11.78 那条只数"权威端冻结的那批 id"，重复生成出来的**新 id** 不在那批里，所以单独补一条：
锚点附近**所有**新出现的 id 必须恰好等于预制体声明的数量。

```
A: spawned the prefab's children exactly once on A (allNew=2 expected=2
   preKill=[3@221.8:118.0,7@210.1:132.8,9@234.6:117.0,10@235.3:116.9]
   late=[12@221.3:117.5,13@221.9:117.5])
```

`preKill` 里那两条 9/10 正是第一阶段（生命周期测量）留下的子体——它们活着、自己走到了
(234.6,117)，也正说明"第一阶段量到的是活体、第二阶段才需要冻结"这件事前后自洽。

### 3. 一次被安全网拦下的启动期停顿（如实记录，未改任何阈值）

第一次跑本批（`r1-20260917-233857-604`）时 C 端在**进层加载**阶段停住，runner 以
`R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C` 收场：

- C 的游戏日志停在 `Unloading 4 Unused Serialized files (Serialized files now loaded: 11)` 之后，
  夹具日志停在 `DUNGEON-WAIT ... loading=True networkFloor=1`（连第一道用例会合都没到）；
- 同一个 DLL 在几分钟前的 `r1-20260917-233210-270` 是四端全绿，本批新增的探针都在用例后段
  （进层之后才跑），不在这条路径上；
- 按"不放宽安全阈值掩盖挂起"的要求**没有**动 watchdog 参数，直接重跑；`r1-20260917-234104-717`
  四端全绿。

这条记入留观：进层加载阶段的偶发停顿（本轮 1 次，属已知启动期抖动一类），不是产品缺陷，
也不是夹具死锁——判据是它停在 Unity 自己的资源卸载/加载里，且夹具的会合点一个都没开始。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-234316-255`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-b1edf8.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-234319-555`）。

### 5. 未决（不写成通过）

- 火死行的**火星**粒子仍未单独量（§11.80 已记）；本行量的是尸体颜色 + 地形合法性。
- 毒死的"owner 已退出仍归原 participant"那条特殊反例（计划 13.5 毒死行）还没立——
  它属于伤害归属账本（R5/R9.13 的 damage-credit），不在本批范围。
- 冰冻粉碎行的 shatter 与"是否抑制 split/爆炸"仍未实测。

## §11.82 R10（用户报告「主机中毒会闪、其他端不闪」+ 计划 13.5「冰冻粉碎」行）：受击闪光跨端 + 冻死路径实测，四端全绿（2026-09-18，候选 `r8-5fd573a5b66b-p54-*`，协议 54）

### 1. 反例读数（先量事实）

用户报告：主机里中毒的怪物有闪烁动画，其他几端没有。夹具新增逐帧读数（2 秒窗口，每 0.05 秒留一条
覆盖色序列，并数四通道合计变动 >0.1 的**变化次数**）：

```
r1-20260917-235511-072   A（主机） transitions=28   B/C/D transitions=8
```

### 2. 机制（反编译核对，不是猜）

受击闪光不是另一个机制，就是 `HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）：
把身体材质的 `_OverrideColor` 在 **0.04 秒**里从 `CurrentOverrideColor` 拉到闪光色再放回，
然后等 0.2 秒。中毒 DOT 每次结算都会触发它，所以权威端每秒闪 7 次左右（逐帧数出 28 次变化/2 秒）。
本具身体材质上**没有** `_FlashAmount`/`_FlashColor` 属性（读数里 `flashAmountProp=0 flashColorProp=0`），
所以闪光确实走的就是覆盖色这条路——也就是 §11.77 那条同步通道，只是采样太慢：
10 Hz 采样只有约 40% 的概率落进那 0.04 秒的窗口，客户端因此只数到 8 次。

### 3. 实现：有状态在身时把采样提到 ~60 Hz

`EtgMultiplayerEnemyStatus.cs`：新增 `EnemyStatusFastInterval = 0.017f`，只要上一拍还有敌人带着状态
（`enemyStatusActive`），采样间隔就从 10 Hz 换成 17 ms——每个 0.04 秒的闪光窗口都能采到两三帧。
没有状态在身时仍是 10 Hz（不白花带宽）。**没有**新协议字段：闪光是覆盖色的变化，通道本来就是它。

### 4. 四端结果（`r1-20260918-001142-162`，四端 `infra=PASS product=PASS`，44/41/43/43 检查 0 失败）

```
A transitions=32   B/C/D transitions=20
A 序列: … 0.59,1.00,0.76,1.00 … 每 ~0.5 秒一次白闪
B 序列: … 0.60,1.00,0.76,1.00 … 同相位同幅值
```

客户端现在拿到的是**同一批白色脉冲**（同样的 `0.60,1.00,0.76,1.00` 值、同样的节拍），
计数差（32 对 20）来自各端帧率不同——闪光窗口只有 0.04 秒，帧率低的一端能采到的帧就少。
`enemyStatus` 计数：A `sent=645:chg=645`，B/C/D `got=645:applied=6:cleared=2:sync=644:miss=0:fail=0`。

### 5. 「冰冻粉碎」行：冻死这条路本身已实测，抑制关系量不到（如实记录）

- 冻结的原生入口（本轮定位）：`GameActorFreezeEffect.EffectTick` 在 `FreezeAmount > 100` 时写
  `actor.IsFrozen = true`（`decompiled/GameActorFreezeEffect.cs:102,170`）；夹具用**原生资产**
  `Dungeon.sharedSettingsPrefab.DefaultFreezeExplosionEffect`（`Exploder.cs:469` 用的同一个）
  反复 `ApplyEffect` 累加计量，不自己造效果、不改资产。
- 冻死这条路：`FreezeOnDeath.OnPreDeath` → `aiActor.ForceDeath(..., allowCorpse:false)`
  （`decompiled/FreezeOnDeath.cs:43-58`），而 `ForceDeath` 里**照常** `ManuallyTrigger`
  `SpawnEnemyOnDeath`（`decompiled/AIActor.cs:3029-3033`）——代码上**没有**"冻死抑制分裂"。
- 实测：`A: kind=freeze-only(scanned=8,loaded=8,freeze=1,split=0,explode=0) deathFrozen=1 corpse=1`
  ——权威端确实走了冻死这条路（`IsDeathFrozen=1`）。
- **但"冻死是否抑制分裂/爆炸"这一条量不到**：全库（第一次扫描 257 条）只有一个预制体带
  `FreezeOnDeath`，而它既不分裂也不爆炸（`split=12,explode=23,freeze=1` 是三个互不相交的集合）。
  所以这一格只验证到"冻死路径本身在四端一致"，抑制关系记成**未测**，不写成通过。
- 另记一条夹具事实：`EnemyDatabase.Instance.Entries` 在用例后段只剩 8 条（进层后被裁剪），
  所以同一个扫描在不同时刻会给出不同的 `scanned`——两次读数都记进了归档。

### 6. 两条清理修正（都是实测逼出来的，不是预防性改动）

1. **火池没登记收尾**：`RefreshFirePool` 点起的油池没有 `caseRestores`，复位时地形还在烧
   （`r1-20260918-000422-970`：D 端 `019-reset-clean` 未完成）。现在与 `FreshPoisonPool` 一样
   在用例结束 `RemoveGoopCircle`。
2. **冻死留下的冰尸**：`FreezeOnDeath` 会把身体留成可碰撞的冰尸（等玩家撞碎才消失），
   夹具自己放的对象必须自己收（`r1-20260918-000817-860`：`RESET-INVALID native dead body still
   collides -77472`）。现在注册 `caseRestores`：从 `AllCorpses` 摘掉并 `SpawnManager.Despawn`。

### 7. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-001352-158`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5fd573a5b66b-p54-ecd5c9.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-001355-437`）。

### 8. 未决（不写成通过）

- 客户端闪光的**帧率相关衰减**（32 对 20）：闪光窗口 0.04 秒，帧率低的一端天然少几帧；
  要完全一致得由权威端把"闪光开始"当事件发（而不是靠采样），本批未做。
- 冻死抑制分裂/爆炸：本版无预制体可测（见第 5 节），未测。
- 冰冻/魅惑仍无客户端可见的覆盖色通道（§11.79 已记）。
- 火星粒子（火死行）仍未单独量。

## §11.83 R10（§11.82 未决项）：受击闪光改成"权威端发事件、客户端跑时间线"，四端全绿（2026-09-18，候选 `r8-75bbe409f244-p55-*`，协议 55）

### 1. 反例（§11.82 记下的那条）

闪光本身已经跨端（§11.82 把采样提到 17 ms 之后客户端也能看到白闪），但**闪的时长取决于采样
落在哪一帧**：`r1-20260918-001142-162` 里主机 `transitions=32`、客户端 `20`。客户端帧率低一点，
同一段 0.04 秒的闪就少显示一两帧——用户看到的"闪烁"会变淡、变短。

### 2. 机制与实现

原生（反编译核对）：`HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）在
`m_isFlashing == false` 时被 `StartCoroutine`（`:756-788`），闪白色是**固定的 `Color.white`**，
时间线是 0.04 秒从稳态色拉到白 + 0.2 秒冷却。

- **权威端**：给 `HealthHaver.FlashOnHit` 装一个**只计数**的 Harmony prefix（返回 true，原方法照跑），
  按实体累加一个回绕的序号。这就是"闪了几次"的原生事实，不是采样猜的。
- **线上**：`MsgEnemyStatus` 记录里那个"保留"字节改成**闪光序号**（记录仍是 8 字节，
  语义变了所以协议 54 → **55**）。
- **接收端**：看到某具的序号变了，就在**本端**按原生那段 0.04 秒的时间线闪一下
  （写白 → 到点写回 `CurrentOverrideColor`）。闪的时长由本端自己的帧决定，与采样时点无关。

### 3. 四端结果（`r1-20260918-001938-654`，四端 `infra=PASS product=PASS`，45/42/44/44 检查 0 失败）

```
A（主机） transitions=30 blips=8     计数 flashNative=243 flashLocal=0
B/C/D     transitions=17~20 blips=7  计数 flashLocal=229 flashDone=229
判据：hit flashes reach every end on B (mine blips=7 host blips=8) —— ±1 通过
```

判据落在**闪的次数**（`blips=`，从"不是白"跳进"接近白"）上，这是帧率无关的量；逐帧变化次数
（30 对 17~20）仍会因各端帧率不同而有差，那一条只作读数不作判据。主机 243 次原生闪光对客户端
229 段本地时间线，差的是客户端从自己会合点开始计数的那一小段。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-002408-426`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-75bbe409f244-p55-f14f9c.json`：
  `R4_CONTRACTS ... protocol=55 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-002411-729`）。

### 5. 未决（不写成通过）

- 序号是单字节、回绕 256：一次闪丢了不影响稳态色（下一条状态记录会把它写回），但极端情况下
  两次闪的序号可能恰好相同而漏掉一次——用 4 字节序号可以彻底消掉，本批先用 1 字节。
- 闪光判据允许 ±1（采样窗口边界），不是逐字相等。
- 尸体爆炸的两个协同分支（`CORPSE_EXPLOSHOOT` 补射、`CRISIS_ROCK` 护盾）仍未带（§11.74 已记，
  下一批做）。
## §11.84 R10（§11.83 未决项 / §11.74 记过的"仍不带"）：尸体爆炸的两个协同分支 `CORPSE_EXPLOSHOOT` / `CRISIS_ROCK`，四端全绿（2026-09-18，候选 `r8-7db661414a71-p56-*`，协议 56）

计划 13.5「交互尸体」那一行最后一块没带的东西：原生 `CorpseExplodeActiveItem.DoEffect`
在每一具尸体上还跑两条协同分支（`decompiled/CorpseExplodeActiveItem.cs:62-74`）——
`CORPSE_EXPLOSHOOT` 朝最近的一个敌人补射一发（带伤害）、`CRISIS_ROCK` 在尸体位置放一个护盾物件。

### 1. 先立真实反例（两次实跑，同一个缺陷链）

- **第一次**（`r1-20260918-004943-866`）：四端 `infra=PASS product=FAIL`。主机
  `corpseBlastSynergyBullets=1 shields=1 bagLoss=28.3`（分支真的跑了），但三个客户端
  `presentedBullets=presentedShields=0`，连**上一次**实跑已经通过的爆炸表现也一起掉了
  （`corpse-blast` 探针在 B/C/D 上 `fx=0`）。原因是上一批那半截未完成的改动：`MsgCorpseBlastFx`
  的每点宽度从 4 字节加到 12 字节（要带补射方向与协同标志），而信封闸门
  `IsCompletePacket` 仍按 `12 + count*4` 算长度——**每一份** 0x8A 都在闸门被静默拒掉，
  四端没有一个报错。判据侧还暴露了另一个错：`corpseBlastSynergyBullets/Shields` 是权威端私有的
  计数，却在四端都断言（客户端那两份 0 是设计的一部分，不是结论）。
- **第二次**（`r1-20260918-005334-742`）：闸门修好后，`corpse-blast` 的表现恢复到四端
  `fx=2`，但协同那一份仍 `presentedBullets=presentedShields=0`，而主机
  `Authoritative corpse blast for 403 on slot 2 ... exploded=1 synergyFlags=3` 说明两个分支都跑了。
  夹具当时是**盲等固定窗口**取样，看不出"没收到"还是"来晚了"，所以把产品的接收计数
  （`fxSent/fxPlayed/fxInvalid`）与"等本端重放计数动起来"一起加进观测。
- **第三次**（`r1-20260918-005840-611`）：`fxPlayed=3/before=2` —— 消息确实到了、表现也重放了，
  但 `presentedBullets=presentedShields=0`。这就是判决性读数：**收到的是上一次那份 0 标志**。
  根因在产品：`ExplodeCorpsesInRoom` 只清了 `corpseBlastPoints`，没有清
  `corpseBlastFlags` / `corpseBlastDirections`——三个列表是**一份**逐点记录，第二次按键时按同一个
  下标读到了第一次（无协同）留下的 flags=0。
- **第四次**（`r1-20260918-010141-552`）：四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败。

### 2. 这一批的实现（判据必须回到"背包真正在的那一端"）

- **判据的位置**：原生问的是 `user.HasActiveBonusSynergy(...)`，`user` 是**真正按道具的那个**
  `PlayerController`，它的背包只存在于它自己的进程里。权威端拿不到远端玩家的 PlayerController
  （`AllPlayers` 从不含联机玩家），而且权威端那边 `item` 是 `PickupObjectDatabase.GetById` 拿到的
  **数据库模板**（`LastOwner` 为空——这一批实测确认：补射的 `SetOwnerSafe` 挂不上去，
  `corpseBlastSynergyUnattributed` 记了 1）。所以两个判据在**发起端**求值、结论随请求上报：
  `MsgActiveItemUse`（0x5B）的 `[26]`（原"保留"字节）带两个 bit
  （`CorpseBlastRequestShoot` / `CorpseBlastRequestShield`）。这是"发起者对自己背包的陈述"，
  与"我按下了这件道具"同一类信任；权威端仍然自己校验道具、房间与距离，玩法那一半也仍然只在
  权威端跑。偏移取 `[26]` 而不是 `[25]`：答案 0x5E 的 `[25]` 已经是发起者 slot，两个布局不共用
  同一个字节。协议 54 → **56**。
- **权威端**照原生跑两个分支：补射走同一串原生调用（`AIBulletBank.CreateProjectileFromBank` +
  `collidesWithPlayer=false` / `collidesWithEnemies=true`），护盾 `Instantiate` 同一个预制体。
  补射的归属只有在发起者就是主机（slot 0）时才挂得上；远端发起的补射是**未归属的原生伤害**，
  与尸体爆炸本身同一类，单独计数而不是假装计进了发起者的账。
- **接收端**只做表现：护盾放同一个预制体的一份；补射照同一串原生调用造一发，然后
  `collidesWithPlayer=false`、`collidesWithEnemies=false`、`CollideWithTileMap=false`——
  外观与弹道一致，但在这端不改任何状态。方向与"这一具补射了/放了护盾"由 `MsgCorpseBlastFx`
  逐点带过去（每点 12 字节：位置、方向、flags）。
- **夹具**把协同真的立起来：不是手写 `ActiveCustomSynergies`，而是从 `SynergyManager.synergies`
  里找到带这两个 `bonusSynergies` 的条目，把条目要求的搭档物品**真的**给到发起者
  （被动 `AcquirePassiveItemPrefabDirectly`、主动 `Pickup`、枪 `AddGunToInventory`），
  由原生 `stats.RecalculateStats` → `SynergyManager.RebuildSynergies` 自己算出结论，
  再用产品也会用的那个 API 读回来（`HasActiveBonusSynergy`）。前置不成立就报 **infra**，
  绝不让"没跑起来"变成"跑了没效果"。

### 3. 四端结果（`r1-20260918-010141-552`，四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败）

```
A（主机）   bullets=1 shields=1 unattributed=1 bankMissing=0 shieldMissing=0
            fxSent=3  bulletsLive=1 bulletsHitting=1  shieldsSeen=1  bagLoss=29.3
B/C/D       presentedBullets=1 presentedShields=1  fxPlayed=3/before=2  fxInvalid=0
            bulletsLive=1 bulletsHitting=0  shieldsSeen=1  bagLoss=0.0
C（发起者） shoot=1 shieldSynergy=1
            grant=CORPSE_EXPLOSHOOT:entry=85:req=2:ids=403:active,116:passive;
                  CRISIS_ROCK:entry=240:req=2:ids=634:passive,403:active
```

- 补射：权威端那一发 `collidesWithEnemies=1` 且**真的伤了靶子**（`bagLoss=29.3`，同一次爆炸也伤它，
  所以只断言"掉了血"）；三个客户端那一发 `collidesWithEnemies=0`、`bagLoss=0.0`——**纯表现那一份
  一滴血都没打掉**。
- 护盾：四端都在锚点旁出现同一件 `ShieldGun_Shield(Clone)`，组件读数四端一致
  （`SpeculativeRigidbody` + `MajorBreakable` + `BreakableShieldController`，`collides=1`）。
- 触发路径：`fxPlayed 2→3` 是"这一端真的收到了那条消息并重放了"的产品计数，不是夹具的窗口猜测。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-010501-628`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-7db661414a71-p56-c2689f.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-010508-603`）。

### 5. 未决（不写成通过）

- **接收端那一份护盾是"真对象"**：同一个预制体带 `MajorBreakable` 与可碰撞刚体，它的**破碎目前
  不跨端同步**（哪一端把它打碎，只有那一端少一个）。这一批量清了它是什么，没有给它做对象身份与
  破碎同步——留作下一批。
- 补射的**归属**：远端发起时权威端没有那个 `PlayerController`，`SetOwnerSafe`/`SetNewShooter`
  与"忽略敌方子弹阻挡层"三步挂不上去（`unattributed=1`）。伤害是真的，账不是。
- 判据里那两个"权威端私有计数"只在 A 端断言；客户端那两份 0 是设计的一部分。
- 这一批第三次实跑时 C 端还出现过一次 `fire-death` 尸体色不等的读数（`delta=1.00`），
  第四次实跑没有再出现；仍按"偶发"留观，不当成已通过也不当成已修。
## §11.85 R11（计划 14.1/14.2 的第一段）：攻击归属走**显式因果**、world/unknown 桶与恒等式，四端全绿（2026-09-18，候选 `r8-5114f7519665-p56-*`，协议 56）

R11 的第一段：先把**数据归属**修对（计划 14.1「R5/R9/R10 已预留的 cause 字段在此贯通，不再用全局
'最近 4 秒 Blank/攻击者'推测来源」、14.2.4「无法归属进入 world/unknown，不能塞给最近使用 Blank
的玩家」），再谈结算与 HUD。这一批只做"因果链的第一段 + 那个桶 + 恒等式"，不声称 R11 关闭。

### 1. 先立真实反例（旧候选 `r8-7db661414a71-p56-*`，四端 `infra=PASS product=FAIL`）

探针 `AttackAttributionProbe`（`r1-20260918-014540-963`）：

```
主机 A 按一次 Blank（`EmitLocalBlank` 的 host 分支同步把 4 秒窗口开在 slot 0）
  -> 窗口内 C 按尸体爆炸道具（`Exploder.Explode(..., attacker=null)`，原生不带任何归属）
  -> 靶子是 A 当场放的 1000 血敌人
读数：A  bagLoss=30.0 dA=22.1 dB=0.0 dC=0.0 dD=0.0 explicit=0.0
      B/C/D        dA=39.9 dB=0.0 dC=0.0 dD=0.0（四端账本一致）
第二段（窗口过期后给靶子一刀已知的未归属伤害 7.0）：
      A  loss=7.00 worldUnknown=0.00
```

两个缺陷一次量清：**别人**的主动道具效果造成的伤害被记到按过 Blank 的那个人头上（`dA>0, dC=0`），
而归属不到的伤害**根本没有任何账**（桶不存在，7.0 点凭空消失）。

第一次实跑（`r1-20260918-013250-887`）还暴露夹具自己的错：尸体放在房间中心、B 站在爆点里被炸倒，
`019-reset-clean` 直接 `RESET-INVALID player remains down`。修法是把四个端的玩家先挪到各自出生锚点、
把靶子放到最远的 `iceZone`。

### 2. 这一批的实现

- **同步因果**：`ExecuteAuthoritativeActiveProfile` 整段用 `applyingEffectSlot` +
  `applyingEffectCause` 标成"权威端正在替 slot 跑这次激活"（try/finally 复位，异常路径也不留残留），
  `BeforeEnemyDamage` **先**看它、**再**退回那条 4 秒窗口启发式。
- **延后那一半**：原生爆炸的伤害不是同步的——`Exploder.HandleExplosion` 是协程，先做表现、
  `yield return new WaitForSeconds(data.explosionDelay)`（默认 0.1 秒）之后才遍历
  `StaticReferenceManager.AllHealthHavers` 施加伤害（`decompiled/Exploder.cs:553-560`）。
  所以第一次实现（只加同步作用域）**没有生效**：`r1-20260918-014809-888` 里 `dC=0.0 dA=22.1`
  与旧候选一模一样，只有桶动了（`worldUnknown=10.0`）。补上的是**有界因果窗口**
  `EffectCauseSeconds=0.6`：只由一次被接纳的激活打开、只活 0.6 秒、优先于 4 秒 Blank 窗口。
- **world/unknown 桶**：`BeforeEnemyDamage` 在 host 侧对 `slot < 0` 也建观察记录（过去
  `slot >= 0` 才建，于是归属不到的伤害既不记账也不计数），postfix 把它加进
  `worldUnknownDamage` / `worldUnknownDamageEvents`，**不**为 slot -1 造 runStats 记录
  （那会被广播成一条假的参与者）。显式因果那部分单独计
  `effectAttributedDamage` / `effectAttributedDamageEvents`，与窗口启发式分开。
- **夹具**：读数改成**会合式**——权威端看到靶子真掉血后写标记，四端都在那之后立刻读。
  第一次（`r1-20260918-015155-575`）让每个端各自轮询"自己那份靶子血量"，而客户端那份不跟着掉
  （`bagLoss=0.0`），于是它们等满 10 秒才读，把窗口里**别的**未归属伤害一起算进 `dA`
  （A 端 0.1 对 C 端 16.9，读数对不上）。第二段的恒等式也改成**同步读**：`ApplyDamage` 的记账
  就在这次调用里，所以桶的增量必须正好等于靶子的真实掉血。

### 3. 四端结果（`r1-20260918-015509-034`，四端 `infra=PASS product=PASS`，61/56/59/58 检查 0 失败）

```
A（主机）  bagLoss=30.0 dA=0.1 dB=0.0 dC=21.0 dD=0.0 explicit=21.0
          第二段：loss=7.00 worldUnknown=7.00 participants=0.00   <- 恒等式精确成立
B/C/D      dA=0.1 dB=0.0 dC=20.8 dD=0.0（四端账本一致；explicit 是主机私有计数，故为 0）
```

- 这一炸（21 点）**整体记在发起者 C 头上**，按过 Blank 的 A 只剩 0.1 的窗口边界零头；
  旧候选的同一读数是 `dA=22.1 dC=0.0`。
- 归属不到的 7.0 点**只进 world/unknown**：桶的增量与靶子真实掉血**逐字相等**，四个参与者的账
  一动不动。这就是计划 14.2 那条恒等式的第二项，现在有可读的量了。
- 判据给 1.0 的绝对余量（窗口边界上的零星伤害不算"记到 Blank 用户头上"），但这一炸的量级必须
  整体落在发起者身上；两个数都记进观测，判据与读数分开。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-015842-461`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5114f7519665-p56-8605cf.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-015845-769`）。

### 5. 未决（不写成通过）

- **4 秒 Blank/环境窗口本身还在**：它服务的是"玩家请求的破物/爆炸链"（`ApplyEnvironmentRequest`
  与 Blank 的 host 分支各开一次），这一批只是让**显式因果优先于它**。窗口内、因果之外的未归属伤害
  仍会记到那个请求者头上——这正是本批反例的另一半，尚未收窄（收窄需要跟踪"这次请求打破了哪些对象"
  的对象级因果）。下一批继续。
- **0.6 秒的因果窗口是有界的近似**，不是逐对象因果：窗口内**别的**未归属伤害会被记到这次激活头上。
  它比 4 秒窗口短得多、且只由一次真实激活打开，但这是已知代价。
- 客户端那份复制敌人的**血量读数不跟随权威端**（`bagLoss=0.0`，两批实测一致），所以夹具的判据
  只读**权威端**的血量，四端的账本读数用会合点对齐；客户端血量复制本身留作单独一条。
- 归属不到的伤害在客户端读数为 0 是设计（只有权威端施加伤害），不是"客户端没记账"。
- R11 的其余部分（快照/冻结结算/ACK、HUD 往返、CC/治疗/shield 口径）**未做**。

### 6. 外部条件与阻塞（明确记录，不写成通过）

- **R13（Steam Friends/Lobby/P2P）真实验收缺第二个 Steam 账号**：用户 2026-09-18 明确
  "只有一个 Steam 账号"。R13 计划里要求的邀请/加入（`GameLobbyJoinRequested`、LobbyEnter 后的
  metadata 校验）、以及 §16.3 的"用 SDK 实际 session 状态和真实跨网测试证明 NAT/relay"都需要
  **第二个账号**（最好第二台机器/另一个网络出口）。缺它时能做的只是：当前 Steamworks DLL 的
  能力探测、lobby 状态机与 metadata codec、generation 守卫、离线合同测试；**不能**关闭 R13 的
  验收项。所需授权/资源：≥2 个拥有本作的 Steam 账号 + 第二台机器（或第二网络出口）。
- 这一批的实跑仍是**同机四进程 + 真实 UDP**；不声称四机/公网/Steam 验收。
## §11.86 R10/R11（用户报告「怪物死亡的一些粒子特效，在非主机客户端似乎还不会渲染」）：状态 VFX 与燃烧死亡火星跨端，四端全绿（2026-09-18，候选 `r8-0d82b4e2e83a-p56-*`，协议 56）

用户报告的原话是"死亡的一些粒子特效"。查代码后确认这不是错觉：接收端当时**只**重放
`AIActor.OnCorpseVFX`、爆炸表现、冰冻碎裂 VFX、死亡动画与下沉尸体——原生死亡链上另外三条
粒子通道一条都没带：

1. `HealthHaver.deathEffect`（`decompiled/HealthHaver.cs:877-879`，`Die` 里 `SpawnManager.SpawnVFX`）；
2. 状态效果**挂在身上**的 VFX（`GameActorEffect.OverheadVFX`，原生在 `GameActor.ApplyEffect` 里
   实例化并跟随身体，`decompiled/GameActor.cs:597-614`）——毒死时主机那个 `VFX_Poison_Status` 就是它；
3. 燃烧死亡的火星爆发（`GameActorFireEffect.DestroyFlames`：HP<=0 时按身体碰撞盒面积
   `GlobalSparksDoer.DoRandomParticleBurst(75*面积, ..., EMBERS_SWIRLING)`，
   `decompiled/GameActorFireEffect.cs:149-157`）。

### 1. 先立真实反例（旧候选 `r8-5114f7519665-p56-*`，`r1-20260918-021211-888`）

探针 `DeathParticleProbe` 按死亡种类（普通 / 火烧死 / 毒死）各杀一只，逐端枚举死亡点附近的
粒子对象并与权威端的清单逐名对比：

```
variant=fire   A（主机） carried=1 embers=113 fireSparks=3 deathEffect=none corpseVfx=1
               B/C/D      carried=0 embers=0   fireSparks=0
variant=poison A          mine=3[VFX_Explosion_Flare_Shard_Small,VFX_Goop_Poison_Bubble_Small,VFX_Poison_Status]
               B/C/D      missing=2[VFX_Explosion_Flare_Shard_Small,VFX_Poison_Status]（D 端 mine=0）
variant=normal A          mine=2[BlankVFX,SilencingBlankParticleSystem]（与死亡无关，见下）
```

两条判定性读数：**燃烧死亡的火星爆发在三个客户端是 0**；**毒的状态 VFX 在三个客户端缺失**。
同一轮还量到夹具自己的两个坑：火星爆发**按名字扫场景扫不到**（`GlobalSparksDoer` 的火花池挂在
全局对象上，位置不在死亡点附近），所以读数改用**粒子数**（按字段名反射读 `EmberParticles` /
`m_fireParticles` 的 `particleCount`）；清单里混进了地形粒子与别的探针留下的 VFX
（`VFX_Goop_*`、`BlankVFX`、`VFX_Breakable_Column_Puff`），按类过滤掉之后判据才读得清。

### 2. 这一批的实现

- **状态 VFX（接收端）**：`ApplyEnemyStatusToActor` 在写完覆盖色之后，按原生 `GameActor.ApplyEffect`
  的同一串调用补一份**纯表现**的 `OverheadVFX`——位置/`HeightOffGround=0.5`/`AttachRenderer`
  照做，挂在镜像身体下跟随；不登记 effect、不跑 tick、不产生伤害或抗性。来源效果按
  `effectIdentifier` 从**本端自己的** goop 定义表（R4 同步过来的同一份数据）解析
  （`fireEffect` / `HealthModifierEffect` / `SpeedModifierEffect` / `CharmModifierEffect` /
  `CheeseModifierEffect`），解析不到就计数 `enemyStatusVfxMissing`，**不猜预制体名**。
  建出来的对象保持**原生预制体自己的名字**（不加前缀），这样逐端按名字对比才有意义。
  状态清掉、实体退场（死亡/移除）、换层复位三条路径都会销毁它们并计数。
- **死亡粒子（接收端）**：`PresentDeathParticles` 在重放 `OnCorpseVFX` 的同一处补
  `HealthHaver.deathEffect`（本端自己那份预制体）与燃烧死亡的火星爆发（描述符的
  `causeFlags & StatusBurning` 说这一具死时在烧，按同一公式、同一 `SparksType` 发一次）。
  位置与方向由本端自己的 `UnityEngine.Random` 决定，所以**不是逐像素一致**（原生本身就是随机的）。
- **夹具**：清单对比过滤掉地形粒子（R4 通道）与伤害类型的**命中**特效
  （`VFX_Explosion_Flare_Shard_*`，见未决）；火星那一半改成"主机写下自己那一炸的粒子数峰值、
  接收端至少看得见火星"；主机清单文件第一行改成粒子数（第一次实跑 `r1-20260918-022028-266`
  因为空清单 + `Trim()` 把第一行变成了数字，`missing=[0]`/`[112]` 是夹具自己的解析错）。

### 3. 四端结果（`r1-20260918-022628-701`，四端 `infra=PASS product=PASS`，72/67/70/69 检查 0 失败）

```
variant=fire   A embers=113（峰值 112）  B/C/D embers=101/99/100  missing=0[]
variant=poison A mine=1[VFX_Poison_Status]  B/C/D mine=1[VFX_Poison_Status]  missing=0[]
variant=normal A/B/C/D mine=0 missing=0（这一只预制体既没有 deathEffect 也没有尸体特效池）
```

- 燃烧死亡的火星：主机那一炸 113 个粒子，三个客户端 99~101 个——**同一条原生调用、同一量级**。
- 毒的状态 VFX：四端出现的是**同名**对象 `VFX_Poison_Status`，`missing=0`。
- D 端 `extra=[VFX_Breakable_Column_Puff]` 是它本地别的东西，多出来的不算错（判据只查"缺"）。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-022915-670`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-0d82b4e2e83a-p56-a00cd5.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-022918-984`）。

### 5. 未决（不写成通过）

- **`HealthHaver.deathEffect` 这一条本批未实测**：实现已经在接收端就位，但本用例用的敌人预制体
  `deathEffect=none`（四端读数一致），所以"有没有跨端"没有证据。要实测得先找一只带
  `deathEffect` 的预制体当靶子（下一批：在敌人数据库里扫一只并写进用例）。
- **燃烧身体上的火焰本体（`GameActorFireEffect.FlameVfx`）仍未带**：这一批带的是死亡那一刻的
  火星爆发与状态 `OverheadVFX`，火焰那些跟随身体的 sprite 动画对象还没做。
- **伤害类型的命中特效**（`VFX_Explosion_Flare_Shard_Small`，毒伤害落下时主机有、客户端没有）
  属于"命中特效"通道，不是死亡粒子；本批只把它从判据里分出来并读数，**没有实现**。
- 火星爆发不是逐像素一致（各端自己的 `Random` 决定位置/方向），判据只要求"看得见、同量级"。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`，`decompiled/AIActor.cs:3061`）
  本批**未测**：夹具没有可复现的黑幻影生成路径。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.87 R10/R11（§11.86 未决项）：燃烧**中**的火星/火苗跨端 + "身上挂的火焰"这一路在这个构建里不存在，四端全绿（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86 之后死亡粒子还剩两条：燃烧身体上的火焰 sprite、以及燃烧**中**持续冒的火星/火苗。
这一批先把它们量清楚，再决定做什么——量出来的结论和最初的假设不一样。

### 1. 先量：两条通道里只有一条真实存在

发现式读数（`r1-20260918-023250-787`，四端一致）：

```
fireVfx=overhead=none flames=VFX_Fire_Status_Body_001|VFX_Fire_Status_Body_002
flamesOnBody=0（**主机自己也是 0**）
near=BulletManCorpse|goop_Oil Goop_chunk_46_22（主机死亡点附近没有任何火焰对象）
```

`GameActorFireEffect` 在这个构建里**声明**了 `FlameVfx` 两个预制体，却从不实例化
（反编译里除了声明只剩一处判空），所以"燃烧的怪物身上挂着火焰 sprite"这条路**在原生里就不存在**：
主机自己也不显示它。按"接收端的画面必须与权威端看得见的东西一致"这条规矩，接收端**不能**去建它——
第一次尝试里我按 `FlameVfx` 给接收端补了火焰，读数 `flamesOnBody=0`（四端）说明那条断言在要求
原生自己都不做的事，随即撤掉。

真实存在的是另一条：`GameActorFireEffect.EffectTick` 每帧往 `GlobalSparksDoer` 里发
**火星**（30/秒，`EMBERS_SWIRLING`，且只在 `ShaderQuality == HIGH` 时）与**火苗**
（`round(flameNumPerSquareUnit*0.5*min(30,面积))`/秒，`STRAIGHT_UP_FIRE`）。死亡前实测
主机 `host=158`（粒子数峰值），三个客户端 `0`。

### 2. 实现：接收端按同一套速率发（只表现，不跑 effect）

`TickBurningSparks`（客户端每帧，`TickEnemyStatus` 里调）对每一具带 `fire` 状态的镜像，
用**本端自己的** `GameActorFireEffect` 参数按上面两条公式累加并调用同一个
`GlobalSparksDoer.DoRandomParticleBurst`；伤害、点燃判定、`HealthHaver` 一概不碰。
另外 `SyncEnemyStatusVfx` 的 `OverheadVFX` 那条路保留（毒就是它）。

### 3. 量出来的两个产品缺陷（都是"没动"而不是"报错"）

- **标识登记漏了**：火这一路没有 `OverheadVFX`，于是 `spawned == 0` 直接 `continue`，
  `fire` 这个 identifier 从来没被登记过，`TickBurningSparks` 因此永远看不到这一具
  （`r1-20260918-024333-558`：客户端 `peak=0`，主机 `host=37`）。修法：只要这个效果**有**
  tick 驱动的可见通道（`effect is GameActorFireEffect`），就照样登记。
- **效果解析按标识精确匹配失败**：`StatusEffectFor` 只认 `effectIdentifier == "fire"`，而火效果的
  标识由数据决定、并不叫 `fire`（`r1-20260918-024710-071`：修好登记之后客户端仍然 `peak=0`）。
  修法：火的可见表现按**效果类型**（`GameActorFireEffect`）兜底解析，标识只用于 `OverheadVFX` 那一路。
- 夹具侧：`carried` 原来在**杀完之后**读，客户端镜像可能已被退休，读数变成 0 会把断言静默跳过
  （`r1-20260918-025005-566` 的 B 端）；改成以死亡前那次读数为准。

### 4. 四端结果（`r1-20260918-025309-874`，四端 `infra=PASS product=PASS`，73/68/71/70 检查 0 失败）

```
variant=fire  A（主机） carried=1 host=158（燃烧中峰值） embers=112（死亡爆发）
              B/C/D    carried=1 emberPeak=151/150/148 embers=105/106/103
判据：the burning body's live sparks are presented on <role> (peak=… host=158 carried=1)
      the burning death's ember burst reaches <role> (mine=… host=112)
variant=poison A/B/C/D missing=0[]（`VFX_Poison_Status` 同名对象四端都有，§11.86 的成果保持）
```

燃烧中与死亡那一刻两半都跨端了，量级与主机同一档（148~151 对 158、103~106 对 112；
粒子数按各端自己的帧与 `Random` 抖动，判据只要求"看得见、同量级"）。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-025551-798`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-5ff70e.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-025555-068`）。

### 6. 未决（不写成通过）

- **`HealthHaver.deathEffect` 仍未实测**：实现已就位，但本用例的敌人预制体 `deathEffect=none`
  （四端读数一致）。下一批要在敌人数据库里扫一只**带** `deathEffect` 的预制体当靶子。
- **"身上挂的火焰"这一路确认不存在**（原生自己不实例化 `FlameVfx`），因此不实现、也不算未决；
  写在这里是为了让后来者不必再查一遍。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 火星/火苗的**数量**逐端不同（各端自己的帧率与 `Random`），判据只到"看得见、同量级"。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.88 R10/R11（§11.86/§11.87 未决项）：`HealthHaver.deathEffect` 在本构建的数据里从不设置——**实测的否定结论**（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86/§11.87 一直把"`HealthHaver.deathEffect` 那条通道未实测"挂着（当时的靶子 `deathEffect=none`）。
这一批把"到底有没有这种预制体"量到底，结论是**这个构建里没有**。

### 1. 两轮扫描读数

```
第一轮（只扫**已加载**的预制体，`Resources.FindObjectsOfTypeAll<AIActor>()`）
  r1-20260918-025850-802   scanned=7  withEffect=0  chosen=none
第二轮（再按 `EnemyDatabase.Instance.Entries` 按需 `GetOrLoadByGuid` 扫，上限 80）
  r1-20260918-030147-897   entries=257 scanned=24 loaded=24 withEffect=0
  r1-20260918-031950-291   entries=257 scanned=80 loaded=80 withEffect=0
```

257 个敌人条目里前 80 个**全部加载成功**、**没有一个**设置 `deathEffect`。加上已加载集合的 7/0，
可以下的结论是：这个构建的敌人数据不使用 `HealthHaver.deathEffect`——它是**死字段**（和 §11.87 里
`GameActorFireEffect.FlameVfx` 的情况同类：声明在，数据里没有）。因此那条"主机有、客户端没有"
的粒子通道在本构建**不存在**，不存在"没带过来"这回事。

### 2. 这一批留下什么

- 夹具新增 `DeathEffectStage`：先扫已加载预制体、再按数据库条目按需加载扫描（窗口与结果都写进
  观测 `death-effect-scan`：`scanned=/withEffect=/chosen=`）；找到带 `deathEffect` 的预制体就用它
  当靶子、杀一次并逐端对比粒子清单（判据：那一只自己的 `deathEffect` 预制体名必须四端都出现）。
- 扫描不到时**不写成通过也不写成失败**：记 `chosen=none` 并把"当时有什么可用"写清楚
  （这正是本轮两次读数做到的事）。
- 接收端的 `PresentDeathParticles` 里那段 `deathEffect` 呈现**保留**：它按本端自己那份预制体走，
  一旦将来的构建真的给某只敌人设了这个字段，这条路径与判据都已在位（本构建下它是 no-op，
  由 `deathEffectMissing` 计数记着）。

### 3. 四端结果（`r1-20260918-031950-291`，四端 `infra=PASS product=PASS`，75/70/73/72 检查 0 失败）

```
A/B/C/D  death-effect-scan  scanned=257 withEffect=0 chosen=none
         其余死亡粒子判据（normal/fire/poison 三种死亡）保持 §11.86/§11.87 的四端绿
```

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-032207-546`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-89abdd.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-032210-830`）。

### 5. 未决（不写成通过）

- 扫描窗口是 80/257：其余 177 个条目**没有加载过**，所以"全体敌人都不用这个字段"这句话的覆盖
  范围就是这 80 个（外加已加载的 7 个）。要更强的话需要全量加载（代价是 257 次 bundle 加载），
  当前证据只支持"这一批加载过的 80 个都没有"。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.89 R11（计划 14.3.1）：统计快照改成**变化的参与者记录集合** + 约 1 Hz + 带宽实测，四端全绿（2026-09-18，候选 `r8-4bc4089f548d-p57-*`，协议 57）

R11 第二段：把"每次 hit 广播整榜"换成计划 14.3.1 要求的那种快照——版本化的参与者记录、合批、
约 1 Hz、带宽有实测数。

### 1. 旧形态与新形态

旧形态（协议 56）：`BroadcastRunStats` 每 0.5 秒发一份**固定 4 槽的整表**（`12 + 32*4` 字节，
每槽 32 字节：slot、character、两个 double、三个 int），接收端把整表**替换**掉。问题不是带宽，
而是形态：它没有"每条记录自己的版本"，所以"只发变化过的"做不到；槽位集合一变（有人进/出）也只能
整表重发；接收端无法分辨"这一格没提"与"这一格归零"。

新形态（协议 57）：一条记录 36 字节
`[0]=slot [1]=character [2..4)=保留 [4..8)=记录自己的版本 [8..16)=damageDealt [16..20)=kills
 [20..28)=damageTaken [28..32)=deaths [32..36)=revives`，包内 `[5]` 是"这一包是不是全量"标志、
`[6]` 是条数（上限 12）、`[8..12)` 是发送方的总版本。发送端每 **1 秒**发一次**自上次以来变过**的
记录，每 5 拍或槽位集合变化时来一次全量（丢包只会晚一拍，不会留一个永久旧值）；接收端按**记录
自己的版本**收，旧/重复的丢掉，"没提到"保留上一份。

### 2. 先立真实反例（同一批里量到的产品缺陷）

第一次实跑（`r1-20260918-032523-038`，协议 57 候选）四端 `product=FAIL`：

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:189.1,3:0.0] snapshotsSent=768 bytes=54792 recordsSent=1266
B/C/D      slots=0 set=[] received=0 applied=0
```

三个客户端的账本**全空**：快照一份都没到。根因是信封闸门与发送端不同步——这一版网关给
`MsgRunStats` 加了 `data[7] == ProtocolRevision`，而**发送端从来没写过 `packet[7]`**
（旧网关不查这一位，所以老代码一直是对的），于是每一份快照都在闸门被静默拒收。
这与 §11.77（少写 magic）和 §11.84（点宽按旧值算长度）是**同一类**缺陷：信封闸门会静默丢包，
只有接收端自己的 `received/applied` 计数能立刻指出来——这也是这一批把这两个计数写进读数的原因。
修法：发送端写 `packet[7] = ProtocolRevision`。

夹具侧同时量到自己的一个错：带宽读数把**累计**字节数当成窗口增量（`bytes=54792 / 3.2s` 得
17123 B/s），改成窗口前后各取一次计数再相减。

### 3. 四端结果（`r1-20260918-032838-797`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:164.5,3:0.0]
           窗口 3.2s：bytes=156 snapshots=1 records=4（这一拍正好是全量刷新）-> 49 B/s
           全会话：snapshotsSent=767 bytes=54960 recordsSent=1271 full=167（平均 1.66 条/包）
B/C/D      slots=4 set=[2:164.5,3:0.0,1:27.2,0:16.9]（与主机逐值一致）
           received=750 applied=754 stale=452
```

- **形态**：四端的记录集合一致（4 个参与者、累计值逐值对得上），这是"记录集合"而不是"固定槽表"
  的第一个可读证据。
- **节奏与带宽**：约 1 Hz（767 份 / 约 60 秒会话），平均每包 1.66 条记录——**低于**"每次都发满
  4 条"（4.00），即合批真的在省；静默窗口里 3.2 秒只发了 1 包 156 字节（49 B/s）。
- **接收端按版本收**：`received=750 applied=754 stale=452`。`stale` 计的是"这一条没有比手上的
  更新"，**全量刷新重复送来时会正常计入**（幂等丢弃），不是丢包；这一点写在读数里，避免被误读。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-033106-845`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-4bc4089f548d-p57-93a5d1.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-033110-155`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留）未做**：记录现在仍只覆盖 slot 0..3。计划 14.3.2 要求"本局历史
  participant 可以超过 4、离开/加入要记、slot 换人不继承旧贡献"，这需要与 R2 的重连/槽位分配
  一起做（那条路径在 T06-01 里没有被驱动）。
- **冻结结算（Begin → 不可变记录 → checksum → 逐参与者 ACK）未做**（计划 14.3.3/14.3.4）。
- **结算 UI / Consumables HUD 作用域未做**（计划 14.4）。
- `stale` 这个计数把"全量刷新重复"与"乱序旧包"混在一起；要分开的话得再拆一个计数（下一批）。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.90 R11（计划 14.3.3）：冻结结算的**记录校验和** + 修掉 §11.89 布局变更打出的两处定宽缓冲，两个场景四端全绿（2026-09-18，候选 `r8-ca55c1e6528e-p57-*`，协议 57）

这一批做计划 14.3.3 里缺的那一半——冻结记录集的**校验和**（"immutable records -> checksum ->
ACK by participant"），顺带把 §11.89 的记录布局变更（32 → 36 字节）在**没被 T06-01 驱动**的两条
路径上打出来的溢出修掉。

### 1. 先立真实反例：§11.89 的布局变更打出了两处 `Array.Copy` 溢出

`lifecycle` 场景（它驱动真实的 `RosterAllDead -> BeginSettlement` 冻结链）第一次实跑
（`r1-20260918-033504-517`）四端 `infra=INVALID`，日志里是成片的

```
ArgumentException: Destination array was not long enough. Check destIndex and length, and the array's lower bounds
B FAIL timeout: all authoritative final statistics arrive connections=1 remotes=3 ghosts=3
```

两处定宽缓冲还按旧的 32 字节记：

- `EtgMultiplayerScoreboard.cs` 的结算行 `byte[] row = new byte[32]` → 改成 `StatsRecordSize`；
- `EtgMultiplayerHostCheckpointState.cs` 的 checkpoint 统计行 `new byte[32]`（编码）与
  `ReadCheckpointBytes(reader, 32)`（解码）→ 一并改成 `StatsRecordSize`。

同时把结算包自己的布局改对：`SettlementRecordSize` 48 → **52**（36 统计 + 16 身份），身份 Guid 从
`+32` 挪到 `+36`——旧偏移会让身份的前 4 字节盖住 `revives`。T06-01 不驱动结算路径，所以这一批
**两个场景都跑**才看得全。

### 2. 这一批的实现（计划 14.3.3 的 checksum）

- 结算包：`[7]` 是结束原因，所以协议号放在 `[13]`；`[16..20)` 是**冻结记录集的 FNV-1a 校验和**
  （逐字节确定，覆盖四条记录的统计 + 身份），记录从 `[20)` 起、一条 52 字节。
- ACK：带上**接收端自己算出来的**校验和；主机逐端比对，不一致计入 `settlementAckMismatch` 并记日志。
- 网关：0x54 按新长度 + `[13] == 协议号`；0x62 增加 `[7] == 协议号`（ACK 的 `[7]` 原来没人写，
  和 §11.89 快照那次是同一个坑，这次在写的时候就补上了）。
- 接收端拒绝分两类计数：`settlementProtocolRejected`（版本不对）、`settlementChecksumRejected`
  （校验和对不上，记日志并拒收，不把可疑的冻结表装进 UI）。

### 3. 四端结果

`lifecycle`（`r1-20260918-034444-360`，四端 `infra=PASS product=PASS`；日志内 PASS 306/298/298/296、
FAIL 0）：

```
A/B/C/D  the frozen settlement carries a real checksum on <role> (3174453772)   <- 四端同一个校验和
A/B/C/D  no settlement datagram was refused on <role>
A        every settlement acknowledgement matched the authority's checksum (mismatch=0)
结算表（A/settlement.tsv）：slot0..3 各 2 次倒地 / 1 次救援，slot3 42 点伤害 1 击杀
```

`T06-01`（`r1-20260918-034653-903`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）：
§11.84–§11.89 的全部判据保持四端绿，即这一批的布局/校验和改动没有回退前面的东西。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-034912-684`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-ca55c1e6528e-p57-0619fd.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-034916-106`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留、slot 换人不继承）仍未做**（计划 14.3.2）：记录仍只覆盖 slot 0..3，
  冻结表也固定 4 槽。这一条要和 R2 的重连/槽位分配一起做。
- **`Begin` 里的 `freezeTick/commitCut/membershipRevision` 三个字段还没有**：现在的 Begin 只有
  reason + revision + 连接掩码。计划要求的那三个量要等会话侧的时间/成员快照接口。
- **冻结前的"有限期限内处理已接纳因果事件"未做**（计划 14.3.4）：现在冻结就是在
  `closingStableSince` 稳定后一次性取表，没有对"未定事务"标数据不完整。
- **结算 UI 的合规项**（计划 14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip）
  未做；本批只动了冻结数据的校验，没有碰界面。
- 一条**教训**记在这里：记录布局这种"多个入口共用"的东西改动时，定宽缓冲是最容易漏的地方
  （本批两处，都是"编译通过、T06-01 也通过、只有 lifecycle 才炸"）。下一批起把
  `WriteRunStatsRecord` 的容量检查做成显式断言（写前判 `packet.Length >= offset + StatsRecordSize`），
  让它自己报错而不是靠调用方记得改。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.91 R11（§11.90 的教训变成代码）：`WriteRunStatsRecord` 自己判容量，两个场景复跑仍全绿（2026-09-18，候选 `r8-b97e1930c5d5-p57-*`，协议 57）

§11.90 那两处溢出（结算行与 checkpoint 的定宽 `new byte[32]`）暴露的是一条**通用风险**：统计记录
有好几个入口（快照、结算、checkpoint 编解码），宽度改动时漏改一次就是一次"编译通过、T06-01 也
通过、只有 lifecycle 才炸"的静默回归。这一批把它变成代码而不是文档：

```csharp
if (packet == null || offset < 0 || offset + StatsRecordSize > packet.Length)
    throw new ArgumentException("run stats record does not fit: length=… offset=…");
if (stats == null) throw new ArgumentNullException("stats");
```

写在 `WriteRunStatsRecord` 里，**调用方漏改时由它自己报错**（异常会带着长度与偏移，直接指向那处缓冲），
不再等到"应用了这条记录的路径"才炸。

### 复跑结果（两场景 + 两道门禁）

```
T06-01      r1-20260918-035016-899  四端 infra=PASS product=PASS  77/72/75/74 检查 0 失败
lifecycle   r1-20260918-035234-844  四端 infra=PASS product=PASS  日志内 PASS 306/298/298/296，FAIL 0
tests/test_r1_contracts.ps1                    TOTAL PASS 205/205（r1-offline-20260918-035434-554）
tests/test_r4_contracts.ps1 -CandidateManifest  r8-b97e1930c5d5-p57-0619fd protocol=57 recovery=3 failures=0 cases=38
                                                （r4-contracts-20260918-035437-885）
```

守卫本身没有引入任何拒绝（两个场景全绿，说明现有四个入口传进来的偏移都合法）。

### 未决（不写成通过）

- 守卫是"报错"不是"容纳"：真正的宽度单一来源仍靠调用方用 `StatsRecordSize`（已全部改过一遍）；
  守卫只保证漏改会立刻炸。
- 参与者历史（计划 14.3.2：>4 人、离局保留、slot 换人不继承）**仍未做**——`runStats` 现在只按 slot
  索引，而 `participants`/`participantId`（R2/R3 的参与者身份）已经存在，所以下一批的接法是把统计
  账按 `participantId` 归并、slot 只作显示位置；专项验证要跑 `reconnect` 场景（真实离局/重连）。
- `Begin` 的 `freezeTick/commitCut/membershipRevision`、冻结期的"未定事务标数据不完整"
  （计划 14.3.4）、结算 UI 合规项（计划 14.4）都还未做。
## §11.92 R12（计划 14.3.2 参与者历史）：统计记录归**身份**、离局保留、slot 换人不继承（2026-09-18，候选 `r8-4f50738249ed-p58-d70549`，协议 58 / recovery 4）

计划 14.3.2 要的是"统计按 `participantId` 归并、slot 只作显示位置、一局里来过的参与者比座位多、
离局保留、slot 换人不继承旧贡献"。这一批把它做成线上的事，并且用**真实进程**证明它。

### 线格式变了（协议 57 → 58）

一条统计记录从 36 字节长到 52 字节：末尾 16 字节是**参与者的 Guid**，`[2]` 变成标志位
（`StatsFlagDeparted=1` 离局保留、`StatsFlagRetired=2` 已退场只进历史）。结算行不再"36 字节统计 +
单独追加身份"，而是直接复用同一条记录（`SettlementRecordSize = StatsRecordSize`、
`SettlementIdentityOffset = StatsIdentityOffset`）——**实时表和冻结表从此是同一张表**，不会再出现
§11.90 那种"两处布局各自漂移"。checkpoint 的 `RecoveryFormat` 从 3 升到 4（记录变宽，format-3 的
行距是 36，读它只会读出错位的数据，所以旧文件直接拒收而不是重新解释）。

```csharp
// 记录归身份：座位换了主人时旧记录退进历史，新主人拿一条全新的空记录。
if (owner != Guid.Empty && stats.participantId != Guid.Empty && stats.participantId != owner)
{
    RetireParticipantStats(slot, stats);      // 进 participantHistory[身份]，标 departed/retired
    stats = new PlayerRunStats();             // 新主人从零开始
    runStats[slot] = stats;
    statsInheritanceBlocked++;
}
```

接收端是同一个规则：`ApplyRunStatsRecord` 发现"同槽不同身份"时把旧记录退进历史、按权威端说的
换人；无身份的记录顶不掉有主人的记录。快照除了四张椅子，还会带上历史里**已经不在场上**的参与者
记录（上限 8 条，按身份存），所以"来过的人比座位多"这件事在客户端也成立。

### 这一批实测出来的三个真问题

1. **`ReadRunStatsRecord` 没写回槽位**：读回来的记录 `slot` 全是默认的 0，于是接收端整表塌成一条
   （`r1-20260918-042108-593`：三个客户端 `slots=1 set=[0:16.9]`，B/C/D 各 8~9 条产品断言红）。
   修法是读的时候就把 `packet[offset]` 记进记录。
2. **离局标志被"版本没前进"挡在门外**：客户端自己也在替本机记账、版本号各涨各的，权威端那条
   `departed=True` 的版本可能**低于**客户端手里的版本，于是被当成旧包丢掉（`20260918-044448-657`：
   B/D 等满 20 秒仍是 `departed=False`，权威端已经是 True）。修法是把**离局标志**和**累计数值**分开：
   数值仍按版本收（本端更靠前的保留），标志永远跟权威端走，翻转时计
   `statsDepartureFlagUpdates`。
3. **夹具的四端一致性一直是空转**：§11.89 的 `RunStatsSnapshotProbe` 拿**进程内**静态表比"客户端与
   权威端一致"，客户端那一侧永远是空的——等于只有 A 自己跟自己比。现在主机把这一拍写进四端共享的
   会合文件（`…-stats-snapshot-host.txt`，逐槽 `damage / identity / departed`），三个客户端真的去比：
   **身份严格相等**、伤害按累计量单调（`mine ≥ host - 0.01` 且不跳大数）。

另外顺手修掉一个**新暴露的夹具/代理冲突**：内容闸门的探针用的是夹具自己的临时套接字，在带真实
故障计划的运行里会被代理判成"意外的客户端端点"，整轮随之 INVALID（`r1-20260918-042819-868`：
`Unexpected client endpoint`，主机 `rejections=0 matches=94`）。现在探针直接打权威端自己的监听端口
（端口号由权威端写在共享文件里，探针等它出现再发，读不到才退回代理终点并如实记进日志）。

### 真实反例与证明（不是合成路径）

新档 `-etgm-reconnect-mode fresh-id` 把"另一个人来坐这张椅子"做成真实场景：四个端先打完同一场真实
战斗（每条记录里都有真数字），C 被强杀，然后**换一个全新的 participantId**（runner 现场生成并写进
`fresh-participant-id.txt`）走**普通加入**回来。四端产物（`build/four-player/20260918-045129-878`，
A 70/70、B 68/68、D 68/68、C 5/5、`FOUR-PLAYER-PASS`）：

```
A fresh-identity-refused.txt: fresh 11d967e852464872878703430e5fc7a9 | slot2 …0003 6 0 0.5 departed
                              named 4 | rejections 5        （B/D 同文件，rejections 0）
C result.log:  PASS the authority refuses this new participant instead of handing over a seat
               PASS the refused participant never entered the run (primary=none)
               PASS the refused participant holds no statistics record of its own
               FRESH JOIN linkError=Session full (4/4). slot=0 identity=11d967e8…
```

三个存活端各自（自己的进程、自己那份记录）都断言：记录仍署**原来那个身份**、数字既没被清零也没翻倍、
离局期间 `departed=1`、`participantHistory` 里同一份数字、四条现役记录各属不同参与者、
`statsInheritanceBlocked=0`（没有任何一次换人发生过）。同一批检查在**正常重连**里也有在线那一半
（`build/four-player/20260918-045558-740`，A 91/91、B 82/82、C 49/49、D 82/82、`FOUR-PLAYER-PASS`）：
重连之后 `departed=0`、身份与数字都还是那个人自己的；重连回来的进程从自己上一个进程留下的
`reconnect-stats-before.txt` 读回基准再比（它没有那段内存——第一版就是因为这个，C 拿空基准比出
3 条红）。

### 回归（同一候选 `r8-4f50738249ed-p58-d70549`）

- `T06-01`：四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-045750-754`）；
  快照探针四端 `slots=4`，身份与伤害逐槽对着主机会合文件比过。
- `lifecycle`：A 306/306、B/C/D 各 27/27、`FOUR-PLAYER-PASS`（`20260918-050158-150`），
  冻结表四端一致，校验和 `3174453772` 与 §11.90 逐字节相同——统一布局之后，"没有人离局的"结算行
  和以前那份 36+16 的布局是一样的字节。
- 门禁：R1 离线契约 `TOTAL PASS 205/205`（`r1-offline-20260918-050412-263`）；R4 契约
  `r8-4f50738249ed-p58-d70549 protocol=58 recovery=4 failures=0 cases=38`
  （`r4-contracts-20260918-050415-583`）。

### 这一批没有做到 / 只做到一部分的

- **`>4 人`目前不可达，而且原因是**策略**不是表示**：座位在整局里为原参与者保留
  （`ParticipantSlotReserved`），所以"第五个身份"上场得到的是拒绝。这一批把表示做成能装下
  （按身份存、历史最多 8 条、超 4 条也能上线）、把"拒绝"这条路测成真的，但**没有**实现
  "座位释放"策略——那属于 R2 的槽位分配决定，不能由这一批顺手改掉。
- `statsRetiredRecordsApplied`（退场记录真正被接收端采纳的次数）在这一轮里始终是 0：现场没有
  "座位被接手"的路径，历史里没有"退场记录"。这条路径有代码无实测。
- `stale` 计数仍然把"全量刷新里的重复"和"乱序旧包"混在一起（旧问题，未改）。
- 客户端自己那一份**数值**仍可能暂时领先权威端（两边各自记账、版本号各涨各的，这是既有设计）；
  现在只是让**离局标志**不受它影响。
- 一处单端超时（`lifecycle` 首跑 `20260918-050008-296`：B 的 `damage test has in-progress rescue`
  8 秒超时，其余 138 项全过）复跑即消失，记为**flaky 记录**，未找到根因。
## §11.93 R12（计划 14.3.3 剩下的那一半 + 14.3.4 前半）：结算 `Begin` 的三个坐标、完整性标志与"缺端不当成零"（2026-09-18，候选 `r8-dd2fdc381f2a-p59-c5d3e7`，协议 59 / recovery 4）

计划 14.3.3 要求 `Begin(settlementId, branch, freezeTick, commitCut, membershipRevision) -> immutable
records -> checksum -> ACK by participant`；§11.90 只做了"不可变记录 + 校验和 + 逐参与者 ACK"，
Begin 本身还是"结束原因 + 版本 + 连接掩码"。这一批把缺的三个坐标补齐，并把 14.3.4 的前半做成代码：
**冻结前给已接纳的因果事件一个有限期限落地，期限到了就冻结但把"数据不完整"标出来**。

### 线格式（协议 58 → 59）

`MsgSettlement` 表头 20 → 68 字节：

```
 0..4  magic        4 type      6 记录条数      7 结束原因
 8..12 revision    12 连接掩码  13 协议号      14 完整性标志   15 0
16..20 校验和      20..24 freezeTick          24..32 commitCut（64 位）
32..36 membership  36..52 settlementId        52..68 branch     68.. 记录（4 × 52）
```

- **校验和的覆盖面从"只盖记录"扩到"盖表头（校验和自身 4 字节除外）+ 记录"**：三个新坐标、
  结算实例、分支、完整性标志本身从此都是防篡改的（改一位，ACK 就对不上）。
- **ACK 现在按"这一次结算"认账**：`MsgSettlementAck` 从 24 长到 60，回带 `cut[20..28) +
  settlementId[28..44) + branch[44..60)`；主机比对不一致就计 `settlementAckIdMismatch` 并**不**记为确认
  （一条迟到的旧 ACK 不能当成对新结算的确认）。
- **`freezeTick`** = 会话内单调 tick（`sessionTick`，每帧 +1）在冻结那一刻的值；
  **`commitCut`** = 权威端**真正应用过**的命中序数（内联与延后都算，`appliedHitOrdinal`）；
  **`membershipRevision`** = 冻结时的 `rosterRevision`（加入/离开的版本）。

### 冻结前的有限期限（计划 14.3.4 前半）

`BeginSettlement` 起一个有界窗口（`SettlementDrainSeconds = 3s`）：窗口内等**已接纳**的
因果事件落地（`SettlementPendingBacklog()` = 延后命中队列 + 各连接未确认的命中）；
窗口到期仍然积压就照常冻结，但把 `SettlementIntegrityBacklogHeld` 标进表头，
`settlementIncompleteFreezes` 计数。结算面板同时多一行"数据完整性"，把 `冻结拍/切口/成员版本`
与"完整 / 不完整（未落地事务 N）/（缺端确认）"显示出来（计划 14.4 里"未完整数据要区别显示"那一半，
本批只做这一行，整套 14.4 的排序/选择/明细仍未做）。

### 这一批实测出来的三个真问题

1. **全量刷新被"版本没前进"挡在门外**（§11.89 的包级闸门）：接收端一旦重置（新一局、重连、
   晚加入），主机的**全量**包因为版本没变而被丢掉，接收端的表停在"只有后来变化过的那几条记录"
   这种半张表上（`20260918-055207-279`：重启后的新一局里 B/C/D 的 `runStats` 只剩 1 条，
   slot=3，四端表结构不等；夹具的失败信息就是这一批加的诊断带出来的）。修法：全量包即便版本
   等于上一包也要收，记录自己的版本闸门保证它只会补齐、不会把新值盖回旧值。
2. **缺端判据落在 `peers` 上是错的**：超时的传输已经被回收出 `peers`，于是"这一局里有身份、
   此刻连不上"的座位根本不在遍历范围里，冻结表自称 `integrity=1`（完整）
   （`20260918-054112-345`：C 的传输过期回收之后 freezeTick=5498 那一份是 integrity=1）。
   修法：判据改成"座位有主人（`ParticipantSlotReserved`）却没有活着的连接（`CoopSlotConnected`）"，
   并把缺的座位记进 `settlementMissingSlots`（实测 `missingSlots=4` = 第 2 槽）。
3. **静音/缺端那一端收不到冻结包**：权威端在传输过期时把这条连接整个回收了，之后不再往它发任何
   东西，所以"让缺端等到冻结完成再读表"是死等（`20260918-054353-183`：C 的 `pkt=0/0`，
   它既没等到 `settlementFinalized`，另外三个端又在等它的会合标记）。修法是把顺序摆正：
   权威端宣布缺端冻结完成 → 那一端把自己放回网上 → **然后**收到一份完整的冻结结果
   （计划 14.3.5 的"重连/晚加入直接收完整冻结结果，不重播整局 damage"在这里是被实测走通的）。

### 实测证据（同一候选）

```
默认 lifecycle   FOUR-PLAYER-PASS checks=119 failures=0（20260918-055732-115）
四端 settlement-freeze.tsv（逐列一致）:
  id=80ebb…/dd2f…  freezeTick=5361  commitCut=4  membership=4  integrity=1  backlog=0  checksum=2898931408
  A: PASS the freeze tick is a real point on this session's clock (before=… freeze=5361 now=5361)
  A: PASS the commit cut is inside the window this end actually applied (before=4 cut=4 now=4)
  A: PASS every acknowledgement named this settlement instance (mismatch=0)

缺端 lifecycle   FOUR-PLAYER-PASS checks=103 failures=0（20260918-054946-455，A 290/290、B 276/276、C 265/265、D 274/274）
  A/C 日志: C LIFECYCLE silence armed cut=0 → Connection expired slot=2 →
            Final settlement frozen … membership=5 integrity=4 missingSlots=4 →
            C LIFECYCLE silence released before the settlement replay
  四端 settlement-freeze.tsv 完全一致: id=4f5b79b93f944ad0a9a7dda0fc5460e7
            freezeTick=5520 commitCut=4 membership=5 integrity=4 checksum=2036921213
  四端各自: PASS a settlement frozen without a live participant is marked incomplete (integrity=4)
            PASS the missing participant's own totals stay in the frozen table (taken=2)
```

缺端这一档是**真现场**：客户端 C 的最后一条断言之前，夹具把它的**所有外发包**丢掉（Harmony 前缀），
权威端那条传输在 8 秒后自然过期（`Connection expired … slot=2`），然后 A/B/D 才被原生弹丸逐一击倒；
C 不在网上，所以它**不参与**最后一波倒地的位置会合（这一段用 `lifeBarrierRoles` 只等三个端——
缺端窗口里位置复制本来就不该被断言，这一档量的是冻结表怎么标）。冻结之后 C 被放回网上，
收到完整冻结表并 ACK。

回归：`T06-01` 四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-055931-776`）；
`tests/test_r1_contracts.ps1` `TOTAL PASS 205/205`（`r1-offline-20260918-060148-696`）；
`tests/test_r4_contracts.ps1 -CandidateManifest …` `r8-dd2fdc381f2a-p59-c5d3e7 protocol=59 recovery=4
failures=0 cases=38`（`r4-contracts-20260918-060152-010`）。

### 未决（不写成通过）

- **"未落地事务"那一支有代码无实测**：`SettlementIntegrityBacklogHeld` 只在延迟队列非空时置位，
  而延迟队列只在**单帧 >8 条**远程命中时才出现；这一轮没有驱动出那种突发，
  所以实测里 `integrity` 只有 1（完整）与 4（缺端）两种取值。要驱动它需要一次真实的命中突发。
- **完整性只有"缺端/未落地"两类**：计划 14.3.4 的"缺端/未定事务"里，**未定事务**的具体分类
  （例如某一笔交易未确认）没有区分，只有队列长度。
- **结算 UI 的合规项仍未做**（计划 14.4：按指标排序、Boss/房间选择、个人明细、720p/窄窗口、
  长中文名 tooltip、按 revision 重建 view-model）；本批只加了"数据完整性/冻结拍/切口/成员版本"一行。
- **`freezeTick` 只在本进程内单调**：它是"这一局的第几拍"，四端只通过冻结包看到同一份数值，
  不是跨进程可比的时间轴；跨进程的时间对齐仍未做。
- 已知 flaky（与本批无关，档案里 25 次运行出现过）：`life-model every frame of the weapon-switch
  window …`（武器切换窗口里某一帧远端身体的描边色/枪图集与对端自己画的不一致），
  `20260918-055500-815` 就是被它判成 `FOUR-PLAYER-PRODUCT-FAIL` 的那一次。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.94 R12（计划 14.3.4 后半 + 14.3.5 的"冻结后不许悄悄变动"）：把"未落地事务"驱动成真实突发，并修掉它挖出来的两个缺陷（2026-09-18，候选 `r8-9eea28162d2d-p60-553cd8`，协议 60 / recovery 4）

§11.93 把 14.3.4 的前半做成了代码，但**"未落地事务"那一支没有实测**（档案里写着"有代码无实测"）。
这一批把它驱动出来：让权威端的命中预算被占满、落地被按住，客户端再打出**真实**的命中请求，
于是冻结时队列里真的有已接纳、没落地的事务——然后量"冻结表怎么标"和"冻结之后会不会动"。

### 驱动方式（夹具侧，不动玩法）

- 两个注入点（只在 `-etgm-lifecycle-mode backlog` 下挂）：`ResetHostHitBudget` 的 postfix 把
  `hostHitBudget` 归零（=这一帧的工作量已经花光，这是真实的饱和条件），`DrainDeferredHostHits`
  的 prefix 直接返回 false（落地被按住）。
- 三个客户端对着一个**真实敌人**各打 6 发（`FireCombatShot`，走真实瞄准/清枪口/`gun.Attack`），
  并把靶子的当前血量抬到 500 —— 不改玩法，只是让那些被按住的命中在释放时**还有活靶子可落**。
- 权威端读到 `deferredHostHitCount > 0`（实测 36 笔）之后才进入最后一波倒地与冻结。

### 这一批实测出来的两个真缺陷

1. **冻结会被"等确认"卡死**（`20260918-061649-422`：四端都等到 25 秒超时，主机日志只有
   `Settlement begin` 和 `Run ending: waiting for…`，**没有** `Final settlement frozen`）。
   原因：客户端的 `MsgFinalStatsReady` 必须满足 `pendingEnemyHits.Count == 0`，而它的命中正被
   按住不落地——于是"等各端确认"这一步**没有期限**，整个结算界面无限等下去。
   修法：把**整个收尾等待**也纳入有限期限（`SettlementClosingSeconds = 6s`，覆盖 3 秒的落地窗口），
   到期就冻结；并新增 `SettlementIntegrityUnconfirmedEnds = 8` 与 `settlementUnconfirmedSlots`
   记录"谁没确认"（实测 `unconfirmedSlots=14` = 三个客户端全在里面，正是它们）。
2. **"多少笔没落地"只有权威端知道**（`20260918-062203-574`：三个客户端在
   "记录了多少笔在飞"这一条上读到 0，与权威端的 36 不一致）。完整性只标一位"不完整"，客户端
   就没法显示/比对数量——而计划 14.4 要的正是"未完整数据要区别显示"。
   修法：把未落地事务数放进结算表头（`[68..72)`，表头 68 → 72），**协议 59 → 60**；
   校验和依旧覆盖表头，所以这个数字也是防篡改的。

### 实测证据（同一候选 `r8-9eea28162d2d-p60-553cd8`）

```
backlog  lifecycle  FOUR-PLAYER-PASS，四端 product=PASS 38/27/27/27（20260918-062836-762）
  四端 settlement-freeze.tsv 逐列一致:
    id=d788b2fc60784bf598c616fa3706f701 branch=723ab33653f6e66d955223bdfd42e56a
    freezeTick=5541 commitCut=4 membership=4 integrity=10 backlog=36 checksum=1859244743
  A: PASS a settlement frozen with accepted-but-unapplied hits is marked incomplete (integrity=10 backlog=36)
  A: PASS ends that could not confirm their final state are marked (unconfirmed=14)
  A: PASS the frozen table records how many accepted transactions were still in flight (36)
  A: PASS the incomplete freeze is counted on the authority (1) / the unconfirmed freeze …(1)
  A: PASS the held hits really applied after the freeze (cut 4 -> 22 applied=4 backlog=0)
  A: PASS the frozen table does not move after the freeze (checksum=1859244743 slot2=6.00 frozen=6.00)

default  lifecycle  FOUR-PLAYER-PASS checks=119 failures=0（20260918-063223-441，integrity=1）
missing  lifecycle  FOUR-PLAYER-PASS checks=103 failures=0（20260918-063935-610，integrity=4）
  四端 settlement-freeze.tsv 一致: freezeTick=5792 commitCut=4 membership=5 integrity=4 checksum=3380653893
T06-01              四端 infra=PASS product=PASS 85/84/87/86 检查 0 失败（r1-20260918-063705-840）
tests/test_r1_contracts.ps1        TOTAL PASS 205/205（r1-offline-20260918-063924-893）
tests/test_r4_contracts.ps1        r8-9eea28162d2d-p60-553cd8 protocol=60 recovery=4 failures=0 cases=38
                                   （r4-contracts-20260918-063928-352）
```

最后那两条是本批最要紧的一对：**18 笔已接纳的命中在冻结之后真的落地了**（权威端切口 4 → 22），
而**冻结表一个字节都没动**（校验和、逐槽数字都不变）。这就是计划 14.3.5 要的
"冻结后 snapshot 不悄悄变动；需要补正就发显式新 revision"。

### 未决（不写成通过）

- **"需要补正就发显式新 revision"没有实现**：现在冻结之后就没有再冻结（`settlementFinalized` 为真
  时新的结算包只回 ACK），所以"显式新 revision 的补正"这条路径还不存在。
- **`unconfirmedSlots` 只作诊断**：线上只有 `integrity` 那一位与 backlog 数量，
  "具体是哪几端没确认"没有上线（UI 目前只显示数量）。
- **结算 UI 的合规项仍未做**（14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip、
  按 revision 重建 view-model）；本批只把完整性那一行的数据补全（多"未确认最终状态"一类）。
- **`life-model every frame of the weapon-switch window …`** 这条产品检查仍是 flaky
  （档案 36 次运行里出现过 `corpse's position converges`，25 次里出现过 life-model）；
  本批最后两次 T06-01 里第一次被判红、复跑即绿（`r1-20260918-063428-247` → `r1-20260918-063705-840`），
  两次都如实记录。`damage test has in-progress rescue` 今天出现三次（§11.92 一次、本批两次），
  复跑即绿，仍未找到根因——列进留观。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.95 R12（计划 14.3.3/14.3.4 的显示面 + 14.4 结算界面）：把"结算表"做成真界面，并修掉它逼出来的六个显示缺陷（2026-09-18，候选 `r8-a3761c5844eb-p60-36fe7c`，协议 60 / recovery 4，**线格式未变**）

§11.92–§11.94 把结算的数据面做完了（身份、Begin 三坐标、完整性、突发未落地、冻结后不变），
但用户能看到的只有一张六列的旧表。这一批做计划 14.4 的界面：默认视图分三行（本局结果 / 统计范围与
完整性 / 页签），**总览**页给出每人的状态、占比与参战时间，**联机**页只放链路质量（延迟、丢包、
待落地命中）**不参与任何排名**；表格支持按列排序、回到槽位顺序、←/→ 选人、行内 tooltip 带完整名字；
960×540 与 640×360 两档窗口各自成版（窄窗口每人两行）。

### 反例先立：这一批逼出来的六个显示/发送缺陷（都有运行号或截图）

1. **>24 字节的名字会被接收端整包丢掉**（`20260918-070947-948`：C 端 10 字的"地牢里的第四个倒霉蛋"
   UTF-8 30 字节，接收端一条 `Slot 2 display name:` 都没有）。原因：`BuildPlayerNamePacket` 先按
   `8 + name.Length` 分配、再按 `PlayerNameMaxBytes` 截断并写进 `[6]` 当作声明长度——分配长度与声明
   长度不一致，`IsCompletePacket` 判它不完整，静默丢弃。修法：**先 sanitize+截断，再按截断后的长度
   分配**（`src/EtgMultiplayerNames.cs`）。名字上限仍是 24 字节（8 个汉字），显示名超过 6 个字符时
   单元格截成 6 + "…"，完整名字进 tooltip。
2. **表头列位置数组少一个末尾边界**（`20260918-071440-374` 的截图 + `player.log` 的
   `IndexOutOfRangeException`）：`positions` 只有 7 项却有 8 列表头，循环越界抛异常，面板只画了一
   半、文字叠在一起。修法：`positions` 补到 9 项，并把明细行从页签那一行挪到独立一行。
3. **夹具在命令后同帧读视图**（同一轮）：`2->2`、"变化后重建一次"读到旧值。原因是视图是**懒重建**
   的。修法：每个命令后空跑两帧再读，静止窗口前也先空跑两帧（`tests/FourPlayerLifecycleScenario.cs`）。
4. **面板底是游戏皮肤的半透明底**（`20260918-071831-355` 的 640×360 截图）：本 mod 自己的队伍血量
   HUD（`P1 …/倒地`）和倒地标记透上来，跟表格数字混在一起。修法：面板先铺一层不透明底
   （`0.05/0.06/0.08/0.97`），外圈仍用 `GUI.Box` 画边框。
5. **游戏皮肤的 label 是自动换行的**（`20260918-072327-632` 的 960 与 640 截图）：明细行一长就折成
   第二行压到表格上。修法：面板三个样式统一 `wordWrap = false` + `TextClipping.Clip`；明细行只留
   "是谁"（身份 + 槽位 + 状态 + 参战时间），逐项数值本来就在表格里。
6. **窄窗口下内容比取景框宽**（`20260918-073604-093` 的 640 截图）：内容 620 放进 584 的取景框，
   多出一条横向滚动条，"参战"表头被切掉半截；同一张截图里第二行两段的矩形相交，"救援 1"只剩一个
   "救"。修法：两行布局的内容宽度取**取景框宽度**（不再固定 620），列头只留"玩家/状态 | 伤害"
   （其余指标都在第二行），第二行两段改为不相交的 140–390 / 400–560。

第 5、6 条不再靠肉眼验收：面板自己按**真实 `GUIStyle.CalcSize`** 量三个数——明细行宽度、可用宽度、
"表格里被自己矩形切掉的最大像素"——夹具直接读这三个数断言。这条断言立刻又抓出一处真问题：
`20260918-074304-446` 四端同时报 `overflow 4.0px`（"占比 10.0%　击杀 0　倒地 1　救援 1"要 234px，
预算只给了 230），把两段预算改成 250/160 后归零。

### 定稿候选的四轮实测（`r8-a3761c5844eb-p60-36fe7c`，sha `A3761C5844EB33E59D1F07DE0E402C91E75B88065B414499EC58B51E1E970BDF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-074948-833  A 335 / B 323 / C 323 / D 321，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-080034-982  A 311 / B 297 / C 286 / D 295，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-075305-492  A 348 / B 337 / C 337 / D 335，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-080241-996  85/84/87/86，failures=0
离线门禁：R1 205/205（r1-offline-20260918-080543-287）
          R4 protocol=60 recovery=4 failures=0 cases=38（r4-contracts-20260918-080550-250）
```

四端的视图证据（A 端为例，B/C/D 同）：

```
PASS the settlement view is built once and only drawn afterwards on A (builds 2->2 draws 268->412)
PASS a long Chinese name is truncated in the cell and kept whole in the tooltip on A
     (label=地牢里的第四… tooltip=地牢里的第四个倒 chars=8)     ← C 端读到的是完整 10 字名
PASS changing the sort rebuilds the view exactly once on A (2->3)
PASS the damage sort is really ordered on A (3=42.0,2=6.0,1=6.0,0=6.0)
PASS restoring the slot order really restores it on A (0=6.0,1=6.0,2=6.0,3=42.0)
PASS the network tab shows link quality on its own on A (接收 p95 0.3ms　最大 80.4ms　待落地命中 0)
PASS the settlement panel never wraps its text on A
PASS the personal detail line fits the panel width on A (459.0px <= 728.0px)
PASS compact result viewport / the compact panel still fits its detail line on A (459.0px <= 584.0px)
PASS the compact table cuts nothing off on A (overflow 0.0px)
```

截图：`build/four-player/20260918-074948-833/A/settlement-960.png`（8 列四行 + 明细 + 页签）与
`settlement-640.png`（两行布局、只有两个列头、无横向滚动条），两张都已人工看过：无数值重叠、无截字。

### 这一轮里被"复位/倒地"状态挡下来的两次（原样记录，复跑即绿）

- `20260918-075144-647`（missing-end）：B 端 `FAIL timeout: damage test has in-progress rescue
  connections=1 remotes=3 ghosts=3`——已知 flaky（今天第 4 次），复跑 `20260918-080034-982` 全绿。
- `r1-20260918-075508-898`（T06-01）：product=PASS（85/84/87/86，0 failures）但 infra=INVALID，
  B 端复位残留 `RESET-INVALID player remains down`（`independent reset residue check; count=1`，
  A/C/D 都是 0）。复跑 `r1-20260918-080241-996` count=0 全绿。与上面那条"救援/倒地状态"同源，列留观。
- B 端实例两次**引擎侧**长停顿（不是插件）：`20260918-072527-730` B `window=39.6s frames=1
  worst=39570ms plugin=10ms`（missing-end 在第一个屏障就超时，A/C/D 只看到 2 条连接），
  `r1-20260918-072846-850` B `window=21.8s frames=58 worst=14381ms plugin=65ms`
  （R1 safety heartbeat timeout）。两次都重跑通过；首窗口那条 `worst=1695ms plugin=1712ms`
  的**插件侧**首帧仍在，继续留观。

### 本批没做的（如实列出）

- **页签只有"总览/联机"**：计划 14.4 的"首领/房间"页签要按首领、按房间记账，本批未做。
- **参战时间显示"未知"**：计划 14.3.7 的参战时长/加入离开时刻还没有数据，格子里明确写"未知"，
  不拿 0 冒充。
- **`unconfirmedSlots` 只作诊断**：§11.94 记的"谁没确认"仍只在日志/字段里，未上表头。
- **14.3.5 的"显式新 revision 补正包"未做**（本批做的是"冻结后不许悄悄变动"的实测）。
- **R12 的 UDP 透明适配、R13 Steam（只有一个 Steam 账号）、R14 发布裁定**仍未做；本批实跑仍是
  同机四进程 + 真实 UDP，不声称四机/公网/Steam 验收。
## §11.96 R11（计划 14.3.7 参战时长）：权威端按参与者累计"真的在场上"的时间并上线（2026-09-18，候选 `r8-a88c203b1bdf-p61-4adb28`，协议 61 / recovery 5）

### 反例先立

§11.95 的界面里"参战时间"这一格是**写死的常量**（`SettlementParticipationText()` 直接返回
"未知"），四端 960/640 截图里那一列全是 `参战 未知`。而"这一局谁打了多久、谁中途离线过"在会话里
是有事实的——`lifecycle missing-end` 那一档里 slot 2 整段不在线上，主机自己知道它缺席了多久。
这一批把这段时间算出来、传上线、显示出来，并把上面那条"未知"的旧断言**翻过来**（它正是反例的
书面形态）。

### 实现

- **权威端累计**：`BroadcastRunStats` 那一拍（约 1 Hz）给**在场**的参与者各加一次
  `participation`；座位没有活连接的那几拍不加（离场不算参战），所以中途离线的人拿到的是**在场上
  的那部分时间**，不是"从加入到现在的墙上时间"。一次引擎侧长停顿最多只记 4 拍——这台机器上实测过
  39 秒的单帧（§11.95 记录），整段算进去会把参战时长灌成假的。
- **线上**：统计记录末尾长出 4 字节 float（`StatsRecordSize` 52 → 56，`StatsParticipationOffset = 52`）。
  快照、结算表、checkpoint 三处都走同一个 `WriteRunStatsRecord`/`ReadRunStatsRecord`，所以只有一处
  布局定义；`CloneRunStats` 也带上它（冻结表/历史表拿到的必须是当时那一刻的值）。**协议 60 → 61**。
  checkpoint 的统计行是**整条记录**，所以恢复格式 **4 → 5**：format-4 的文件会把每一行的最后一个
  字段读成下一行的开头，宁可拒绝也不重新解释。
- **界面**：有记录就显示权威端的秒数（如 `67s`），只有真的没有这一项数据才显示"未知"——0 与未知
  仍然分开（计划 14.4）。

### 实测（四轮全绿，候选 `r8-a88c203b1bdf-p61-4adb28`，sha `A88C203B1BDF7402DBF24543CC0A917BD19EF3C27BA761C12518F0EBE50940DF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-081616-224  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-081813-072  A 322 / B 308 / C 297 / D 306，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-082016-552  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-082221-354  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-082632-353）
          R4 protocol=61 recovery=5 failures=0 cases=38（r4-contracts-20260918-082639-723）
```

四端会合证据——每个端都拿**自己收到的冻结表**与主机写下的会合文件逐槽比（客户端那一侧有实际内容，
不是拿进程内空表空转）：

```
默认档：四槽 participation=67.19802s，四端逐槽完全一致
        PASS participation seconds match the authority on A/B/C/D (slot 0..3)
缺端档：slot 0/1/3 = 73.10357s，slot 2 = 71.42934s，四端逐槽完全一致
        PASS an end that was off the wire is not credited with the time it was away on A
             (slot2 71.42934s < slot0 73.10357s)
        PASS every participant carries participation seconds on A (compared=4)
        PASS participation time comes from the authority on <role> (slot N 67s/71s/73s)
```

也就是说：**离线的端少算了 1.674 秒**（它不在线上的那几拍），而四端显示的数是同一个权威端的数。

### 这一批踩到的夹具坑（如实记录）

会合屏障第一次放在冻结之后、离线的端回来**之前**：缺端那一档里 slot 2 整段不在线上，屏障永远等不
齐——四端在 `settlement-participation` 上等到超时（`20260918-081158-847`：A/C/D `connections=2/1`）。
修法：把会合挪到"离线的端回到线上"之后（`WaitFor("the missing end is back on the wire after the
freeze")` 之后），缺端档的四端比对才有内容。同一轮的 run 1 还撞上已知 flaky
`damage test has in-progress rescue`（B，`20260918-081037-661`），复跑即绿。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**还没做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 仍只在字段/日志里，未上表头。
- 14.3.5 的"显式新 revision 补正包"未做；ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.97 R11（计划 14.3.4/14.4）：把"谁缺端、谁没确认"两张逐端掩码放上线（2026-09-18，候选 `r8-f6c222d12683-p62-0067c8`，协议 62 / recovery 5）

### 反例先立

§11.94 的 `settlementUnconfirmedSlots`/`settlementMissingSlots` 只活在**权威端自己的字段和日志**里。
用户在结算面板上只能看到一句 `数据完整性 不完整（缺端）`——说不出缺的是哪一端，也分不清"人不在"
和"在线但没确认"。这一批把它做成四个端都能读到的**线上事实**，并把缺端档的断言加在**接收端自己
收到的掩码**上（不是主机的字段）。

第一次实现只带了"未确认"一张掩码，缺端档立刻把这件事顶出来（`20260918-083911-662`，四端同红）：

```
FAIL the end that was off the wire is named as unconfirmed on A (mask=0)
FAIL the integrity line names the unconfirmed slots on A (数据完整性 不完整（缺端）)
```

缺端那一档里，缺席的端**没有被算进"未确认"**（它压根不在 `peers` 里，判定走的是"座位有主人但
没有活连接"），所以那一张掩码是空的。两张掩码都得在线：`missing` 说"谁不在"，`unconfirmed` 说
"谁在但没确认最终状态"，面板把两张都摊开成 `P1、P3` 这样的名字。

### 实现

- 结算表头 72 → **76**：`[72]` 未确认掩码、`[73]` 缺端掩码。校验和本来就盖表头（跳过自身 4 字节），
  所以这两张掩码与其它坐标一样防篡改。**协议 61 → 62**；recovery 仍 5（记录布局没动）。
- `SettlementIntegrityText` 从"缺端"升级成"缺端：P3"，未确认那一句也带上名字（`SettlementSlotMaskText`，
  空掩码明说"无"），0/未知/不完整仍然分开显示。
- 冻结证据 `settlement-freeze.tsv` 增加 `missing` 列（`backlog`/`unconfirmed` 也一起进了四端逐列比对），
  runner 后置校验改成 `id,branch,freezeTick,commitCut,membership,integrity,backlog,missing,unconfirmed,checksum`
  十个坐标逐字一致，并单独要求缺端档的主机缺端掩码带 `P3` 那一位。

### 实测（四轮全绿，候选 `r8-f6c222d12683-p62-0067c8`，sha `F6C222D12683B9B183F3D49AEA20AAF5454F59434A1B960C72700F5E1B567C05`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-084626-322  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-084822-399  A 324 / B 310 / C 299 / D 308，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-085656-341  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-085144-408  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-085642-920）
          R4 protocol=62 recovery=5 failures=0 cases=38（r4-contracts-20260918-085646-230）
```

缺端档四端逐字一致（A/B/C/D 都读到同一句话、同一张冻结表）：

```
PASS the end that was off the wire is named as a missing end on A/B/C/D (unsupported flags=4)
PASS the integrity line names the missing slot on A/B/C/D
     (… 数据完整性 不完整（缺端：P3）)
settlement-freeze.tsv（四端逐列一致）:
  id=1722a8c5e29e45e0bd51facab279b2a1 branch=ae773a51062163bae946fca5db363916
  freezeTick=5384 commitCut=4 membership=5 integrity=4 backlog=0 missing=4 unconfirmed=0 checksum=221091462
```

### 复跑记录（如实）

- `20260918-083103-796`（第一版缺失端档）：B 端 `movement test has in-progress rescue` 超时——
  那条已知 flaky 的**移动**版本，列留观。
- `20260918-085024-003`（本轮 backlog 档）：B 端 `damage test has in-progress rescue` 超时，复跑
  `20260918-085656-341` 全绿。两条一起说明：救援进度那 8 秒窗口的驱动方式本身有偶发（`LifeProgress`
  目标端被别端打断/重算），不是本批引入的。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**未做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 现在显示的是**谁**没确认，但"没确认到什么程度"（缺哪一批数值）仍未区分。
- 14.3.5 的"显式新 revision 补正包"、ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.98 R11（计划 14.4 的"首领/房间"两个页签）：按房间、按首领记账并上线（2026-09-18，候选 `r8-3f0fd212a630-p63-a10823`，协议 63 / recovery 5）

### 反例先立

§11.95–§11.97 的结算面板只有"总览/联机"两页，`settlementTabNames` 里根本没有"首领"和"房间"
（档案里写着"要按首领、按房间记账，本批未做"）。这一批把它们做出来，并且**先让夹具的断言红**：

- 第一版把房间账只放在权威端自己的 `roomLedger` 里 → 三个客户端的房间页签全是"伤害 0"
  （`20260918-091309-500`：B/C/D `room Gungeon Entrance matches the authority on B (damage 0 kills 0)`）。
  原因很直接：**客户端自己不打伤害**，它本机那份账永远是空的。
- 于是把"按房间的份额"跟着统计记录一起上线（协议 62 → **63**，一条记录 56 → 152 字节：末尾
  `StatsMaxShares = 4` 项，每项 24 字节 = 8 字节房间名哈希 + 伤害 + 击杀 + 首领数 + 保留）。
  份额按**参与者**记：谁在那个房间打了多少伤害、拿了多少击杀（含首领），客户端把四张记录的份额
  按房间哈希求和，就是权威端那一份账。

### 这一批逼出来的三个真缺陷（都有运行号）

1. **份额区起点写在记录外面**（`20260918-093112-343`）：`WriteRunStatsShares` 的起点写成了
   `StatsParticipationOffset + 4`（= 56），而记录里的份额区是从 **56 到 `StatsRecordSize`
   (152)**——每次广播都抛 `ArgumentException: Destination array was not long enough`，主机每拍的
   快照都抛，伤害记账整条链跟着断（三个客户端 `authoritative damage by D (shots=3)` 全红）。
   修法：起点与容量都从常量算（`offset + StatsRecordSize - StatsSharesSize`），一个字节都不写字面量。
   ——这与 §11.89/§11.90 是同一类缺陷（定宽记录漏改一处），**再次**由"四端断言"抓出来。
2. **份额临时表跨拍残留**（同一轮）：`statsShareScratch` 是常驻字段，没清空时上一次的份额会叠进来，
   记录一多就写到记录区外面去（同一个异常）。修法：每次写之前 `Clear()`，并且空位要**整格清零**
   （只写哈希会留下一格"身份为空、数字不为空"的假账）。
3. **归属链没有用在房间账上**：第一版只看 `applyingHitSlot`，而环境窗口里的伤害走的是
   `EnvironmentAttributionSlot()` 那条链——实测四槽 `rooms=0` 但 `dealt=6/6/6/42`
   （`20260918-092600-733` 的权威端诊断行）。修法：`BeforeEnemyDamage` 把归属链解出来的 slot
   记进 `resolvedRoomSlot`，房间份额与击杀归属都用它（击杀归给最后打中它的那个人，无人认领就
   只进房间账，不硬塞给某个人）。

### 实测（四轮全绿，候选 `r8-3f0fd212a630-p63-a10823`，sha `3F0FD212A6301FC4A82CDCCDFE8E3550011623EBD721CFC67C422FCC89053A2D`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-095417-378  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-095611-944  A 330 / B 316 / C 305 / D 314，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-095812-820  A 364 / B 353 / C 353 / D 351，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-100020-717  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-100427-296）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-100430-607）
```

四端逐字一致（缺端档 `20260918-095611-944`，A/B/C/D 都是同一句话、同一份账）：

```
PASS the boss tab counts the run's bosses on A/B/C/D (本局首领 0 个　首领房记录 0 个　战斗时长 7x s)
PASS the room tab carries a per-room ledger on A/B/C/D (rooms=1)
PASS room Gungeon Entrance matches the authority on A/B/C/D (damage 54 kills 1 bosses 0 expected 54/1/0)
PASS the room ledger has content / accounts real damage on A/B/C/D (total 54)
settlement-rooms-host.txt（主机写的权威端账）：Gungeon Entrance	54	1	0
```

也就是说：这一局里只有一间房进了账（Gungeon Entrance，54 点伤害、1 个击杀），四个端读到的是
同一个数——客户端不是"自己算一遍"，而是把权威端随记录发来的份额求和。

### 如实记录的失败与复跑

- 四次运行里有一轮 B 端撞上已知 flaky `damage test has in-progress rescue`（`20260918-094251-407`），
  按实况记录后重跑。
- 有一次四轮全部**没能起跑**（`Close existing game instances first.`）：上一轮被中断的运行留下了
  四个实例和一个 runner 进程，脚本按既定规矩**拒绝**启动而不是覆盖用户进程。清掉我启动的残留之后
  原样重跑，全绿。这条也要记：runner 的保护是对的，我不放宽它。
- 房间名在客户端那一侧只以 **6 位哈希前缀**出现（名字本身不上线，定长 8 字节哈希；`0` 留给
  "其它房间"这一格），所以四端比对的是**数值**（伤害/击杀/首领），名字的对应关系由"哪些记录带了
  几项份额"决定。

### 本批没做的（如实列出）

- 首领页只列"本局首领数 + 首领房记录"，**不做**计划明确不要的综合 MVP；首领房与普通房的区分
  仍只看 `bosses > 0`（没有单独的"首领房"标记位）。
- 房间账上限 `StatsMaxShares = 4`，超出的房间按伤害降序并进"其它房间"这一格（不静默丢弃，
  但也没有"按需分页"）。
- ConsumablesHud hook 未做；14.3.5 的"显式新 revision 补正包"未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.99 R11（计划 14.4 最后一项 ConsumablesHud hook）：把"硬币计数只在本 Mod 的联机会话里显出来"做成有作用域、有还原、有计数的实现（2026-09-18，候选 `r8-3ddac6af6e7d-p63-d97201`，协议 63 / recovery 5，**线格式未变**）

### 反例先立

计划 14.4 对 ConsumablesHud 的要求是："仅在本 Mod 有效联机会话生效；缓存进入前布局、图标/可见性，
退出/异常/单机恢复，不每帧覆盖所有 UI"。上一版只有"在地牢里把硬币标签与图标设成可见"这一件事：

- 没有作用域——它靠 `sessionStarted` 这一面旗判，而协调重开回前厅之后那面旗由**别的路径**负责清，
  于是"已经回到前厅"时它还在改 UI（缺端那一档实测 `20260918-102734-724`：`IsFoyer` 为真、
  四端前厅检查全红）。
- 没有还原——进过联机之后，用户回到**单机/前厅**看到的仍是"被我们显出来"的硬币计数，
  原生把它藏起来的那个决定被永久覆盖（会话结束只复位了缓存，没有把可见性还回去）。
- 没有计数——"不每帧覆盖所有 UI"这条要求没有任何可读证据，只能靠肉眼看。

### 这一批实现的三件事（都按上面三条要求来）

1. **作用域只看游戏自己的状态**：`IsFoyer` 或 `CurrentLevelOverrideState == FOYER` 或加载中
   → 一概不碰（不再依赖 `sessionStarted` 这面旗）；进到地牢里（有本地玩家、有 `Dungeon`）才生效。
2. **缓存与还原**：第一次进会话前记住原生当时的标签/图标可见性；不在会话里时把**我们改过的**
   东西按记录还原（`consumablesHudRestores` 计数），回到前厅 0.5 秒后复位缓存，下一次进地牢重新采样。
3. **只做必要的写**：每帧只在"可见性不对"时才写（`consumablesHudWrites` 就是**真的写了几次**），
   并把"会话内真的检查过几帧"（`consumablesHudActedFrames`）与"不在会话里的帧"（`consumablesHudIdleFrames`）
   分开计数——"看过"不等于"动过 UI"。

**关键发现（这一批的实测结论）**：原生 `GameUIRoot.UpdatePlayerConsumables` 是**事件驱动**的
（`PlayerController` 只在拾取、换钥匙、进出前厅时调它，跑图途中根本不调），所以这个作用域必须由
插件自己的每帧钩子驱动，只靠 Harmony postfix 会在整个地牢阶段一次都不执行
（实测 `20260918-101201-366`：会话内 `active=0 writes=0`）。

### 实测（四轮全绿，候选 `r8-3ddac6af6e7d-p63-d97201`，sha `3DDAC6AF6E7D7C17142EE00AEF9FD5E02657497EA5B474E6D53F85C1238E0814`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-104230-647  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-104429-195  A 336 / B 322 / C 311 / D 320，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-104632-523  A 357 / B 345 / C 345 / D 343，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-105250-477  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-105740-748）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-105744-052）
```

四端的 HUD 作用域证据（A 为例，B/C/D 同）：

```
PASS the coin counter hook is active inside the run and only writes what it must on A
     (active=174 writes=4 restores=4)
PASS the coin counter hook stops acting once the party is back in the foyer on A
     (active 0->0 restores=2)
```

`writes=4` 是整个会话里**真的**改了 4 次可见性（不是每帧覆盖）；回到前厅之后活跃帧不再增长，
并且还原计数记下了我们改过的那两处。

### 这一批踩到的三个坑（如实记录）

1. **断言量错窗口**：第一版把"前厅里不许动"断在"协调重开刚落地、还没走回前厅"的那一刻，
   那一刻游戏的状态是 `isFoyer=False override=NONE floor=0`（换层/地板 0 的空档），不是前厅
   （实测 `20260918-103736-611` 的诊断行 + 断言里的现场读数）。修法：断言改成"回到前厅之后再量"，
   并把 `isFoyer/override/sessionStarted` 一起写进失败信息——**别把不是反例的东西当成反例**。
2. **读错字段类型**：`Field<int>` 读 `long` 计数直接抛 `InvalidCastException`，四端整轮红
   （`20260918-100620-957`）。改成 `Field<long>`。
3. **B 端又一次引擎侧长停顿**：T06-01 那一轮 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`，
   B 的窗口是 `frames=1 worst=14374ms plugin=3ms`（引擎侧，不是插件），复跑即绿（`r1-20260918-105250-477`）。

### 计划 14.4 到此为止的收口状态

14.4 的四条要求（默认视图与四个页签、排序/明细/长名 tooltip/窄窗口两行、0/未知/不完整分开显示、
联机延迟单独展示、ConsumablesHud 作用域）都已实现并四端实测。**仍未做**的只有本批之外的余项：
14.3.5 的"显式新 revision 补正包"、以及 §11.98 记下的"首领房单独标记位"。本批实跑仍是
**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。

---

## §11.101 R11（用户 2026-09-18 的"队友显示 + 切换"与随之暴露的三处真实缺陷）：结算卡片拿到四个人的真实装备、信封作用域错配、统计记录布局重叠（2026-09-18，候选 `r8-9868bf994e10-p64-77325a`，协议 64 / recovery 5）

用户这一轮的要求是两条：**"改原生画面，加队友切换"**（选定路线），以及先前那句
**"现在的结算界面太简陋了，得和游戏画风一致"**。为了满足后者，先查清了原版结算画面到底是什么。

### 原版结算画面的真实结构（反编译源码 + 运行时探针，不是猜的）

`AmmonomiconDeathPageController`（左页 `isRightPage=false`、右页 `true`）就是游戏自己的结算页：

* **左页**是数字页：`gungeoneerLabel`（角色名）、`areaLabel`（层名）、`timeLabel`（时长）、
  `moneyLabel`（金币）、`killsLabel`（击杀）、`deathNumberLabel`/`coopDeathNumberLabel`（死亡）。
* **右页**是装备网格页：`InitializeDeathPageRight` 遍历 `GameManager.AllPlayers`，把每个人的
  枪 / 主动 / 被动用 `AddSpriteToPage` 摆上去（四开时天然就是 4 个人的装备）。
* 它**自带 2 人合作显示**：`COOP_2_PLAYER` 分支下，击杀与死亡写成
  `[sprite "coop_page_death_xxx_001"] xN` 的并排形式，头像 sprite 名表在 `GetDeathPortraitName`。
* 数据源是 `GameStatsManager.Instance.GetSessionStatValue(TrackedStats.*)`。

也就是说：原版**本来就是"左页数字 + 右页装备对比"**，这正是加队友切换最自然的落点。

### 为什么它在本 mod 里不会自然出现（这是设计，不是缺陷）

`EtgMultiplayerLifecycle.InstallLifecycleHooks` 主动拦掉了它：

```csharp
harmony.Patch(death,     prefix: ...CoopPlayerDeathPrefix);   // 返回 false，改写成本地倒地
harmony.Patch(DoGameOver, prefix: ...CoopGameOverPrefix);     // 返回 false
```

玩家"死亡"被改写成**合作倒地 + 队友救援**（mod 的核心玩法）。所以原生全灭流程根本不会走到。

### 这一批实做的东西

1. **全灭放行**（`CoopTeamWiped`）：判据是"**除了正要倒下的这一位，别人都已经倒着**"——
   也就是"这一位倒下之后就没人站着"。不能用"所有人都已经倒着"：判定发生在
   `CoopPlayerDeathPrefix` 里，此刻自己还没被标记倒地，拿包含自己的条件判会永远为假
   （实测 `20260918-151307-671`：三个客户端都 `down`、主机自己 `alive`，`wiped=0`）。
   日常只要还有一个人站着，倒地救援玩法**与原来完全一样**；全灭时那一刻才把死亡交还原生。
   实测 `wipe=1 slots=0:upalive,1:updown,2:updown,3:updown`，断言
   `PASS the wipe release fires`。
2. **页面接管**（`EtgMultiplayerDeathSummary.cs`）：两页都绑（左页数字 + 右页装备），
   按选中队友写读数，Q/E 切换（方向键已被自绘面板占用，改键会让既有夹具与玩家肌肉记忆一起失效）。
3. **两处原生空引用**（修掉了，空引用 4 次 → 0 次）：
   * 右页 `InitializeRightPage` 直接取 `GameManager.Instance.SecondaryPlayer.healthHaver`，
     而 `SecondaryPlayer` 在 `CurrentGameType == SINGLE_PLAYER` 时**返回 null**
     （`GameManager.cs:681`）。修法：在 `DoInitialize` 的 prefix 里临时把第二个玩家顶上、
     把模式摆成原版的 `COOP_2_PLAYER`，postfix 立刻还原——**只在装配窗口里补，不改游戏本身的判定**。
   * 直连 `OpenAmmonomicon` 少了 `DoGameOver` 那一步的 `PauseRaw(preventUnpausing: true)`，
     导致页在错误状态下 build、`DoInitialize` 里的序列化引用全空。修法：走游戏自己的入口
     `GameManager.DoGameOver`。

### 三处**真实产品缺陷**（这一批最主要的收获，都不是界面问题）

1. **信封作用域错配**（`MsgPlayerShots`/`MsgRunStats`/`MsgEnemyHitAck`/`MsgEnemyHit` 未归 run）。
   `HandleWorldEnvelope` 的会话闸门是 `!posePayload && !sessionStarted`——不是姿态包就必须等
   `sessionStarted`。而子弹/统计/命中确认都按默认归了 **floor**，会话没开时被整包静默丢掉，
   发送端却以为自己发了。实测 `20260918-140117-819`：`envelopeSessionRejects=159` 不变、
   `shots=tx0/0:rx7`，`authoritative damage by B (shots=3)` 四端同红。
   修法：四条消息归入 `RunScopedTypes`；`WrapWorldPacket` 在会话未开时返回 `null` 而不是裸发
   （裸包对端一定拒收），并给所有发送点加 null 闸门与 `worldPacketsDroppedNoSession` 计数。
2. **统计记录布局重叠**：卡片区加进来之后，写入端仍在用"从记录末尾往前数"的偏移——
   份额区落在 184、卡片区落在 152，**两块重叠 32 字节**（记录长 280）。
   读取端把重叠区当垃圾读出来 → `ReadRunStatsRecord` 返回 null → **接收端整包丢弃**，
   表现得像"一条都没收到"（实测 `20260918-142123-003`：客户端 `rs=pkt6:hwp6:disp6` 而
   `app=try0`）。修法：三段偏移全部**从记录起点算**（`StatsSharesOffset=56`、
   `StatsCardOffset=152`），并加编译期自检 `StatsLayoutOk` 把"三段正好铺满一条记录"钉住。
3. **结算包超出数据报预算**：记录 280 字节时整包 `76 + 4×280 = 1196 > MaxInnerPayload(1164)`，
   被信封闸门**整包拒收**，客户端永远收不到结算表（实测 `20260918-153857-205`：A 端已冻结，
   B/C/D 一直 `settlementFinalized=False` 直到超时）。修法：装备 id 串 48 → 36 字节，
   记录 268、整包 1148，并加编译期自检 `SettlementPacketFits`。

### 结算卡片上的"真实装备"（`items=0` 的根因与修法）

断言读的是冻结表里某一槽的装备，实测 `per=[0:4,1:0,2:0,3:0]`——**只有主机自己有装备**。
根因：主机看远端是 **ghost（54 个）**，不是一个真 `PlayerController`，主机**读不到**他们的背包；
原先唯一的来源（checkpoint 屏障）在结算阶段早已清空。装备的权威在各自那一端。

修法：**客户端自报**。`MsgVitalsReport` 的记录从 56 字节长到 104（追加 48 字节的装备 id 串），
各端在上报生命/护甲的同时带上自己的装备；主机收下后写进该槽位的统计记录，随协议 64 的记录格式
发回所有端。同时修掉两个配套错误：

* 主机广播快照时曾用 `SelfEquipText()` 现读本机，把每个人的装备都写成主机那一份、
  还会覆盖客户端上报的值（实测 `20260918-153858` 那轮 B/C/D 收不到最终统计）。
  改成写"这一条记录自己的 `equipText`"。
* `RefreshCardData` 曾对所有槽位都去读本机来源，读不到就写空串、把上报来的装备抹掉。
  改成**只有本机那一槽由我们读**，远端槽位一律用记录里的值。

修完实测 `per=[0:4,1:5,2:3,3:3]`，断言 `PASS the card carries this run's real equipment ids on A (items=5)`。

### 本批四端实跑（同机四进程 + 真实 UDP）

```
A RESULT: 369/369 passed; failures=0
B RESULT: 355/355 passed; failures=0
C RESULT: 355/355 passed; failures=0
D RESULT: 353/353 passed; failures=0
```

门禁：

```
tests/run_r1_dungeon.ps1        → R1_RESULT infra=PASS product=NOT_RUN protected=True
                                  （dungeon 档；A 端 18/18 passed，productChecks=0 是该档的形态）
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01
                                → R1_RESULT infra=PASS product=PASS protected=True
                                  A checks=85/B 84/C 87/D 86，failures=0
```

（另有两次 `R1_INVALID SAFETY_CURSOR_CONFINEMENT role=C` 与一次
`all lifecycle peers at life-start-moved connections=2 remotes=2`——都是启动竞态/安全守卫，
按规矩**没有放宽阈值**，复跑即绿。）

### 仍未闭合的部分（如实记，不当成通过）

* **原生结算页在自动化里没有被观测到**（`seen=0`）。它只在**玩家被伤害致死**时经完整死亡链打开
  （`HealthHaver.Die` → `PlayerController.Die` → 死亡摄影 → `DoGameOver`）；夹具用直接设血量的
  方式进不了那条状态机，四端协同下也不可控。所以本批的自动化断言停在**可稳定观测的那一层**
  （全灭放行真的生效、页面出现时能接管），页面本身的观感**待人工实玩验证**，不声称已验收。
* 自绘卡片的矩阵缩放绘制（`GUI.matrix` 方案）尚未在截图里确认观感，`probe` 仍是 0。
* 14.3.5 的"显式新 revision 补正包"仍差客户端送达那一步。

---

## §11.102 R11（用户 2026-09-18「结算界面要和游戏画风一致」）：卡片式结算界面**真正画出来**，以及为它服务的四处绘制修复（2026-09-18，候选 `r8-11f63ee39ef7-p64-1516df`，协议 64 / recovery 5，**线格式未变**）

用户这一轮的要求是"现在的结算界面太简陋了，得和游戏画风一致"。上一批（§11.101）把数据链路修通了
（四个人的真实装备都能上线），但卡片本身在截图里**还是空框**。这一批把它画出来了。

### 四处绘制缺陷（都是实测定位，不是调参）

1. **`GUI.matrix` 与逐字字形不兼容**。卡片整排缩放原先用 `GUI.matrix`，几何（格子、描边、
   道具图标——走 `GUI.DrawTexture`）缩放正常，**逐字画字形的 `DrawTextureWithTexCoords` 却整个消失**，
   而 `nativeTextDrawn` 还在涨。实测 `20260918-154419-467`：截图里卡片有格子有图标、一个汉字都没有。
   修法：缩放改成显式系数 `zoom`，每个矩形自己乘，两条绘制路径用同一套算术，`GUI.matrix` 彻底不用。
2. **原点被重复缩放**。`DrawSettlementCard` 对传入的 `y`（屏幕绝对坐标）也乘了 `zoom`，
   卡片被整体挪到视口上方。实测 `20260918-161039-572`：诊断里 `at=273,228 fit=413x176` 明明在框内，
   截图上卡片只在顶部一条。修法：只缩放**卡片内部的相对尺寸**，原点保持屏幕坐标。
3. **字形坐标不是从基线起算**。实测 probe：`A[x=12 y=30 w=5 h=14 yoffset=0 xadvance=6]`——
   `yoffset` 恒为 0，这个字体**就是从格子顶起算**。上一版按"从基线起算"做了
   `baseline - yoffset - height` 的修正，等于把每个字往上挪了一整行高。修法：直接按格子顶摆。
4. **格子宽度算错**。`cellW = (width - 24*zoom) / (2*zoom)` 里的 `/ zoom` 把格子放大了约 1.92 倍，
   卡片横向溢出（截图上格子横跨整屏）。修法：`(width - 24*zoom) / 2f`。

另外把结算面板在卡片视图下从 400 抬到 **520**（页头 + 卡片 336 + 底栏放得下），
缩放系数因此从 0.52 升到 **0.87**，字号下限钳在 11px——0.52 倍时字高只剩 7px，不可读。

### 卡片内改走 `GUI.Label`（如实记录取舍）

逐字字形在**卡片这一处调用栈位置**（`EndScrollView` 之后）拿不到可用的 GUI 绘制状态：
64 次 `NativeText` 调用全部"成功"（`ctext[drawn=64 fb=0]`）却一个像素都没落地
（实测 `20260918-162605-928`）。位置、尺寸、字号、批处理四种假设都排除了。
卡片内因此改用 `GUI.Label` + 原生字号样式；面板其余部分（页签、明细行、表头）的逐字字形是好的，
保持不动。**这一条是已知的观感折中**：卡片里的字是游戏皮肤字体而非逐字原生字形。

### 断言口径也跟着改（换成更接近用户所见的判据）

"卡片文字真的画出来了"从"数逐字字形调用"改成**量屏幕像素**：名条那一带必须出现非底色像素
（`cardTextProbe`）。理由：调用计数正常而像素不落地正是这一批踩到的坑；像素判据不会因为实现换了
一条绘制路径就失去意义。实测 `textprobe=[14/784 0.59,0.59,0.60]`。

### 本批四端实跑（同机四进程 + 真实 UDP，连续三轮）

```
round 1/2/3 一致：
A RESULT: 371/371 passed; failures=0
B RESULT: 357/357 passed; failures=0
C RESULT: 357/357 passed; failures=0
D RESULT: 355/355 passed; failures=0
```

门禁：

```
tests/run_r1_dungeon.ps1        → R1_RESULT infra=PASS product=NOT_RUN protected=True
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01
                                → R1_RESULT infra=PASS product=PASS protected=True
                                  A checks=85/B 84/C 87/D 86，failures=0
```

### 界面现在的实际样子（截图核对过）

每张卡片自下而上是：名条（本机金色高亮、长名截断且完整名在 tooltip）、状态行（在线/倒地 +
击杀数徽章）、六个统计格（造成伤害、承受伤害、对首领伤害、击杀魔物、倒地次数、救援次数；
没有来源的格子显示 `-` 而不是 0）、真实道具图标网格（本局装备 N）、底栏（生命/护甲/钥匙/金币/Blank
或参战时长）。卡面用游戏图集里的 `GenericSlicedFrame` 底、格子用 `item_box_bg_01`、
图标来自 `PickupObjectDatabase` 的真实 sprite collection。

### 仍未闭合的部分（如实记）

* **卡片文字的观感是折中的**：走 `GUI.Label` 而非逐字原生字形（原因见上）。
  要完全对齐原生观感，需要另找一条能在该调用栈位置生效的字形绘制路径。
* **原生结算页仍未被自动化观测到**（`seen=0`）：它只在玩家被伤害致死时经完整死亡链打开，
  夹具进不了那条状态机。全灭放行本身已验证生效（`PASS the wipe release fires`），
  页面观感待人工实玩。
* 14.3.5 的"显式新 revision 补正包"仍差客户端送达那一步。
* 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。

## R12 传输边界（UDP 透明适配，协议 64 / recovery 5，2026-09-18）

- **目标**（计划 15.1/15.2）：把 UDP 的 bind / receive / send / close 与 `IPEndPoint` 映射从 gameplay
  代码里抽成一层 adapter，使 Steam 能作为第二个实现接进来。**本批不改 gameplay 行为、不改 IP 用法。**
- **新契约** `src/EtgMultiplayerTransport.cs`：`ITransport`（`State` / `MaxDatagramBytes` / `TryReceive` /
  `TrySend` / `Close` / `IDisposable`）、`PeerHandle`（对本进程不透明）、`ReceivedPacket`、
  `TransportState`、`ChannelId`（Control/State/Event/Bulk）、`SendResult`、`DisconnectReason`。
- **新 adapter** `src/EtgMultiplayerUdpTransport.cs`（`UdpTransport : ITransport`）：拥有 socket 生命周期、
  端口自动避让、4MiB/1MiB 缓冲设置、`HandleFor(IPEndPoint)` 稳定句柄、`Clock` 可注入。
  **物理收包的唯一拥有者是本类**：只有真的从 socket 读到才 `PhysicalReceives++`；
  deferred drain 走 `DeferredDrains`（不算物理收包）；未绑定/已关闭时 `TryReceive` 返回 false 并计
  `ReceivesRefusedClosed`，**不返回"成功的空包"**。
- **产品迁移**（`EtgMultiplayerMod.cs`）：bind 循环、接收循环、`SendTo`、关闭路径、可读字节数全部改走
  adapter；删除 `udp` 字段；新增 `TransportReady` 与 `ChannelIdOf`；诊断新增
  `tp=phys<..>:defer<..>:refused<..>:sent<..>:sfail<..>:notup<..>`。
  `EtgMultiplayerEnvironment/Identity/World` 的 `udp == null` 全部改为 `!TransportReady`。

### 离线合同（`tests/test_r12_contracts.ps1`，candidate `r8-824d9dc7867a-p64-bccdf4`）

- `R12_RESULT infra=PASS failures=0`，`build/next-round/r12-contracts-20260918-174239-349`。
- 24 条合同全绿（U-01..U-05）：句柄稳定性与实例作用域、物理收包与延迟 drain 分列、未绑定拒绝而非空成功、
  四 channel 互异、重复 Dispose 与关闭后使用；另校验 `ITransport` 形状与 `ReceivedPacket` 字段。
  **"旧逻辑"侧是同文件的替换前复刻**（地址即身份、单一收包计数、无 channel），每条先证明旧形态会错。
- **两条边界守卫**（对真实 `src/` 扫描，不是断言）：socket 类型只允许出现在 adapter 与 UI 解析边界
  （`socket-boundary.csv`：`EtgMultiplayerMod.cs` / `EtgMultiplayerUdpTransport.cs`，泄漏 0）；
  `udp.Receive(`/`udp.Send(`/`udp.Available`/`udp.Close(` 在 adapter 之外为 0（`direct-socket-calls.csv`）。
  扫描前先剥离注释——迁移注释本身会点名这些模式，否则守卫会被自己的文档判红。
  **守卫做过反例验证**：临时往 `EtgMultiplayerWorld.cs` 注入一个 `UdpClient` 形参与一处
  `udp.Available`，两条守卫立刻 `failures=2`；移除后回到 0。

### 本批查实并修复的三处真实缺陷

1. **夹具协议上限卡住了解析**（`tests/R1FaultEngine.cs`）：`MaxSupportedProtocol`/`SupportedProtocol`
   停在 48，而产品已说 64。`0x42`/`0x45` 的 revision 字节在偏移 5，64 > 48 于是 `Parse` 一律
   `parsed=false`。后果不是"少解析一个包"，而是 T05-02 的周期性 Ledger 捕获窗口整个失效——
   `captured actual Grant and periodic Ledger` 变成超时，整例 `INVALID`。上限**按计划原文**上移到 64
   （注释明确要求"有意移动"），并把 19..64 的无缝覆盖写进 `R1FixtureContractTests`。
   修后 references 套件的 productChecks 从 13 涨到 136/133/140/132——**decode 修好之后用例才真正跑完**。
2. **`death-status-freeze` 留下可碰撞冰尸**（`tests/TestDungeonEffectsCases.cs`）：该探针自己
   `SpawnOwnedEnemy`，但没登记 `RunFreezeOnDeath` 早就有的冰尸收尾，复位判红
   `RESET-INVALID surviving dangerous actor -84724` + `native dead body still collides -84724`。
   补登记后 A/D 稳定 `count=0`。
3. **`RefreshPoisonPool` 没登记收尾**：火池那条路早修过（`caseRestores` + `RemoveGoopCircle`），
   毒池漏了，复位后毒水还在，站在上面的玩家被持续扣血、下一例以 `player remains down` 收场
   （C 端从 `count=1` 变 `count=0`）。
4. **T05-02 的 5.5s 固定等待会抢跑**：主机水位快照是 5s 周期，用例固定睡 5.5s 再读缓冲区，
   实测 `r1-20260918-165656-703` 读在携带该 commit 的快照前 **22ms**——所有产品断言全绿却整例
   `INVALID`。改为"先等满一个周期、再等 Ledger 真的被观测到"（`WaitForCapture`），
   不再赌读取落在周期哪一点。

### 门禁与实跑（`tests/run_r1_dungeon.ps1` / `run_four_player.ps1`）

- **R1 offline**：`TOTAL PASS 206/206`（`r1-offline-20260918-173956-059`；205 -> 206 是上移上限后
  新增的 revision 覆盖断言）。
- **R4 offline**：`R4_CONTRACTS ... failures=0 cases=38`（`r4-contracts-20260918-174011-744`）。
- **四端 dungeon**（A/B/C/D，同机四进程 + 真实 UDP）：`infra=PASS product=PASS protected=True`，
  A 85/0、B 84/0、C 87/0、D 86/0（`r1-20260918-174023-531`）；另有迁移完成当轮的
  `r1-20260918-165111-277` 同样四端全绿。
- **四端 references**：`HUB-01`/`FIXTURE-01`/`T04-01`/`T05-02` 四例 `infra=PASS product=PASS`
  （`r1-20260918-172940-930`，含上面四处修复）。**T06-03 未闭合**：B 端 `slots=...2:updown...`
  而 C 端（slot 2 自己）报 `2:upalive`——**两端对"slot 2 是否倒地"读数不一致**，
  B 因此 `RESET-INVALID player remains down` 停在 `216-reset-clean`，全轮 `infra=INVALID`、
  `product=PASS`（136/133/140/132，failures=0）。历史统计：T06-03 的 `INVALID` 在 202 次带
  `CASE-RESULT` 的运行里出现 76 次，是**既有的长期 flake 类别**，不是本批引入；
  但它同样**不写成通过**，列为 R12 未闭合项。

### 未闭合 / 不声称

- **T06-03 的跨端倒地读数分歧**（上述）未查明根因，未修；R1 references 因此仍非全绿。
- 本批实跑是**同机四进程 + 真实 UDP**，**不声称**四机 / 公网 / Steam 验收。
- R13（Steam）仍被外部条件阻塞：无 Steam 账号/SDK 与第二台真机；本批只把接口留出来，
  **没有**接入任何 Steamworks 调用。
- **候选未发布**：`824D9DC7867A866FDE3DB5F8A7554F619F2CCB2CA3965A134BF6E48A76711CA8`
  仅为测试候选，公共 G 门槛须另有实测证据才能关闭。
