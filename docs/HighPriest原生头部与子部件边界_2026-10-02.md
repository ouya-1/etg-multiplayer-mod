# High Priest 原生头部与子部件边界：OMP交付的主助手复核

日期：2026-10-02。关联：`GOAL.md` 的 **VIS-10**。

## 结论与证据边界

OMP 已完成一次只读静态调查，交付在 `build/omp-high-priest-analysis-20261002/`。主助手独立重读原生 intro、复制体禁用逻辑、子部件收发／落地／清理、wire/assembler 后，接受其**头部由独立字段和动画事件驱动、通用本体帧不等于头部链覆盖**这一核心发现；**没有直接照抄建议扩白名单**。

原报告有多处行号不准和语义过强，下面给出修正。它是分析输入，不是运行时证据、可直接执行的测试预期或已完成的补丁。没有启动 Unity／Steam／VM，没有修改 Boss 产品源码；`SAFE-01` 和 `VIS-10` 均不关闭。当前连接测试仍为本机与用户 NAS Windows VM／AppID480，不再使用 Sandbox。

## 1. 已独立核对的原生链

| 项 | 实际代码依据 | 能证明什么 |
| --- | --- | --- |
| 显式头部引用 | `decompiled/HighPriestIntroDoer.cs:8`：`public AIAnimator head;` | Intro控制器有一个独立字段，不能据此推断它不可能与本体`ChildAnimator`引用同一实例 |
| 演出驱动 | `decompiled/HighPriestIntroDoer.cs:44-55` 的 `StartIntro(List<tk2dSpriteAnimator> animators)`：注册本体事件／本体和头完成回调，将`head.spriteAnimator`加入列表并设`enabled=false` | 头的tk2d动画不是靠普通Update独立推进；GenericIntro共享列表手动推进 |
| 头开始 | `decompiled/HighPriestIntroDoer.cs:90-97` 的 `BodyAnimationEventTriggered(...)`：`show_head` → `head.enabled=false`、`head.spriteAnimator.Play("gun_appear_intro")` | 禁用的是AIAnimator组件，**不是“把头藏起来”**；没有直接修改renderer／GameObject活动状态 |
| 回到本体 | `decompiled/HighPriestIntroDoer.cs:109-115` 的 `HeadAnimationComplete(...)`：`gun_appear_intro` → `base.aiAnimator.PlayUntilFinished("recloak")` | `recloak`发给本体AIAnimator，而不是再发给头的tk2d animator |
| intro完成／收尾 | `decompiled/HighPriestIntroDoer.cs:99-107`：本体`priest_recloak`结束 → `m_finished=true`、`head.enabled=true`、`priest_idle`；`decompiled/HighPriestIntroDoer.cs:62-65` 的`OnCleanup()`重新启用头tk2d animator | 不等于已经证明每一帧的视觉显隐、护符身份、任意异常终止路径 |
| GenericIntro连接 | `decompiled/GenericIntroDoer.cs:169-171,293-299,322`：`UpdateAnimation(realDeltaTime)`、添加本体／ChildAnimator、调用具体`StartIntro(m_animators)` | 再次说明不能仅凭`enabled=false`推断不推进／不显示 |
| 复制体禁用 | `src/EtgMultiplayerMod.cs:2283-2303`：除sprite、`PlayParticleSystemDuringBossIntro`、`AdditionalBraveLight`外禁用MonoBehaviour，并禁用Collider；`src/EtgMultiplayerMod.cs:3746-3801` 的`ApplyEnemyBodyFrame`直接贴本体帧 | 本体贴帧不重演`show_head`回调；禁用不销毁组件。不能由最终disabled状态证明Instantiate／OnEnable期间绝无事件副作用 |

原生`AIAnimator.ChildAnimator`是可赋值字段（`decompiled/AIAnimator.cs:125`），`OtherVFX`也是实例资源字段（`decompiled/AIAnimator.cs:180`）；源码里没有High Priest专用赋值，不能证明prefab里没有相应引用／命名池。

## 2. 现有通道的真实边界

- **准入：** `src/EtgMultiplayerBossChildren.cs:57-65` 的 `HasMirroredBossChildren(AIActor actor)` 包含BulletKing、Dragun、TankTreader、BossStatue组件及GUID `5729c8b5ffa7415bb3d01205663a33ef`，没有显式HighPriest组件分支。**在未核对实际EnemyGuid／组件组合前，只能说没有显式分支，不能说GUID一定不覆盖。**
- **接收≠落地：** `src/EtgMultiplayerBossChildren.cs:322-345` 的 `HandleBossChildren(byte[] packet)` 校验wire、tombstone、retirement和32条缓存上限，再装配缓存；这里不检查组件白名单。白名单在 `src/EtgMultiplayerBossChildren.cs:347-355` 的 `TickBossChildren()` 才跳过。因而OMP的“收到即丢弃”“可能报bad-map”不是同一条路径。
- **映射：** `src/EtgMultiplayerBossChildren.cs:148-187` 只自动扫描actor子层级sprite（含不活动节点），排除根本体（Dragun裂纹例外）、outline、ShadowObject等。上限64；按actor实例缓存映射。头是否属于此层级、是否晚创建，仍未知。
- **身份：** `src/EtgMultiplayerBossChildren.cs:123-136,164-171` 用同名兄弟序号路径＋sprite组件序号；`src/EtgMultiplayerBossChildrenWire.cs:15-24` 是**32位FNV**，逐个处理UTF-16 char的低／高字节，不是64位再截断。冲突使映射invalid。
- **本体排除≠冲突：** 根`actor.sprite`通常在循环最前面直接`continue`，并不必然触发duplicate-key／PathNotFound异常。重复源引用、根排除、实际哈希碰撞必须分开测试。
- **显隐采样：** `src/EtgMultiplayerBossChildren.cs:270-319` 广播实际`renderer.enabled && activeInHierarchy`、collection/spriteId、世界偏移／角度／lossyScale等。并不直接采样`AIAnimator.enabled`。P2“显式加入head.sprite”不能自动修复错误的显隐解释。
- **落地前检查：** `src/EtgMultiplayerBossChildren.cs:358-375` 先检查数量／每个part及材质；**可见记录**才必须解析collection和spriteId。未知collection的不可见记录不应被一概判为坏帧。合法预检后仍不等于Unity分配／材质应用异常也具备事务回滚。
- **纯视觉落地：** `src/EtgMultiplayerBossChildren.cs:377-423` 用纯sprite克隆、隐藏源renderer，显示条件为bit0与actor活动状态；位置是actor世界位置＋采样世界偏移，角度／scale也直接落值。没有1/16单位量化或“必定一帧内对齐”的合约。
- **结束和清理：** `src/EtgMultiplayerBossChildren.cs:66-70,322-345,429-489` 的死亡retirement只对具备Dragun死亡／裂纹组件的actor生效。10秒清理条件是 **`!enemyStates.ContainsKey(id) && age > 10`**，不是任何活actor断帧10秒都会被删除。正常部件的全体隐藏帧，与retirement的零部件结束帧不是同一个合约。
- **线格式与生命周期：** `src/EtgMultiplayerBossChildrenWire.cs:8-12,31-43,94-134`：0xAD、header16B、record72B、每包15／总64，按sequence装配；0xAD本身没有独立generation字段。actor替换时`DropBossChildren(id,false)`会保留帧缓存；不能只测重建映射就宣称旧generation隔离已证。

## 3. 对OMP交付的处理

保留原始交付，不替它改报告；独立哈希／快照位于 `build/omp-high-priest-analysis-20261002-main-review/`。

主要纠正：F1/直接回答1的“不是ChildAnimator”；F2/F20的“隐藏头”；F10与U4互相矛盾的GUID结论；F11接收／应用混淆；F13的FNV位宽；F14未限定可见记录；F19遗漏10秒清理前置条件；P2不保证解决显隐；T2错误的bad-map日志预期；T5凭空给出1/16容差；T6把Dragun终止规则扩给其它Boss；T9未证明generation；T11把根排除误当冲突。多个行号也已按当前源码重新定位。

JSON声称的时间与completion时间先后不一致，Markdown还有`15:0x`占位；不把这些字段用作真实开始／结束证据。

2026-10-02 23:44 主助手执行独立校验并保存原始快照：`build/omp-high-priest-analysis-20261002-main-review/handoff-verification.json`，结果 **`HANDOFF_MANIFEST_MISMATCH`**，脚本退出码1，错误为 **`HANDOFF_HASH_MISMATCH: progress.json`**。`findings.md`、`findings.json`、`started.json`三项交付与原清单相符；`progress.json`实测SHA256为`39e13bbb084e150313bf33857649073d7cddef75a2c19255ddbb85f94b57a03d`，清单声明为`d8e51b4874c697a71a236e4e2dcb4c1c72ef98a63a051687033bb587a20fd792`。不替换原清单，也不把部分匹配写成整份交付校验通过。

8项技术源码哈希全部匹配，Wiki主审计报告也匹配；只有治理输入`GOAL.md`因后续已知编辑不同。复核回执SHA256为`2178693fbf83be6c34451fd92e57c5e9bf98f14c7bdc05aba1e20134572d1a73`，其中主报告哈希对应追加本段之前的快照。源码结论经独立重读可作为分析证据，不能消除交付完整性警告或升级为运行时证明。

## 4. 改动决策与下一步

**本轮不改HighPriest白名单、资源扫描或协议。** 这不是取消覆盖目标，而是避免拿静态假设变成不可验证的视觉补丁。

最小候选仍可能复用0xAD，但需先证明：

1. 实际prefab的EnemyGuid、组件组合、`head`与`ChildAnimator`是否同一引用、head是否本体／同层级／晚创建。
2. 头的实际collection/clip/sprite、renderer／活动位／透明帧如何表达`show_head`及结束；护符的具体对象和创建者。
3. 既有映射是否已收录该sprite；若需显式合成part，必须两端确定性命名、拒绝跨actor／重复源／本体误收录，避免外部层级路径依赖。
4. 对同一帧可见／隐藏与终止分别定义正确快照。字节字段可能够用，但**不代表跨旧候选兼容不受影响**；至少需固定双端构建／资源基线。
5. 外层会话／楼层隔离、tombstone、actor实例替换与帧缓存的关系单独验证，不虚构0xAD已有generation。

### 修正后的验证矩阵（待执行）

| 触发 | 应检验的结果 | 证据边界 |
| --- | --- | --- |
| 合法头引用／头与ChildAnimator相同／不同 | 不重复映射；准入与显式引用身份正确 | 引用关系需prefab；集合逻辑可离线 |
| actor不满足白名单但wire合法 | 可进接收缓存，不产生克隆；不应要求bad-map日志 | 实际收发／Tick方法离线夹具 |
| 第二条可见记录collection未知／sprite越界 | 第一条也不落地 | 可离线抽取实际预检／落地方法 |
| 隐藏记录无collection | 按当前协议允许隐藏，不误报资源缺失 | 可离线，必须有正常对照 |
| `show_head`／`recloak`／中途加入 | 对照同一权威帧的实际sprite与显隐，不用enabled推断画面 | 原生prefab／同步日志／近同时刻画面 |
| 父级缩放旋转／本体移动 | 对照代码的世界偏移、世界角与lossyScale；容差由坐标链确定 | 离线数值＋原生深度／outline |
| actor存活断帧／actor移除／tombstone | 分别符合保留、缺actor超时、立即拒绝的现有条件 | 离线时间与字典边界 |
| 隐藏帧／零部件终止帧／乱序／重复／缺chunk | 不混用一般显示与Dragun retirement；不部分装配 | assembler与实际lifetime调用链 |
| floor切换／复用enemyId／旧包晚到 | 先证明真实外层隔离，再断言无旧帧落地；仅换actor不算通过 | 实际产品状态方法＋端到端 |
| 根sprite重复引用／真实key冲突／外部actor头 | 区分排除、去重、invalid与归属拒绝 | 离线归属及映射夹具 |
| 完整intro／异常终止／死亡 | 组件禁用面不松动，不启用原生AI、碰撞或伤害；关注Instantiate时的事件副作用 | 状态断言＋原生副作用观察 |

以上是测试设计，不是已通过的测试数量。实机部分仍受`SAFE-01`约束；不以“运行时阻断”作为停止P0离线修复的理由。
