# #84 蛇发女妖 Gorgun/Meduzi 定位与夹具设计（2026-10-24）

票：#84 [Boss表现待核] 蛇发女妖 Gorgun/Meduzi：水下爬行、石眼与石化碎裂
lane：hephaestus-84-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-84-a1（分支 wt/84-a1）
base：origin/main 6d5293b（#78 合并后）；src epoch=1；产品部署件未动。

## 1. 运行时身份

- 运行时 GUID：c367f00240a64d5d9f3c26484dc35833（Meduzi prefab；EnemyDatabase 可枚举）。
- 驱动不硬编码选择：枚举 EnemyDatabase.Instance.Entries，要求 prefab 的 AIActor 同时具备
  GenericIntroDoer + MeduziIntroDoer + MeduziDeathController，并且 actor 上能通过
  GetComponents<BehaviorBase> 找到 MeduziUnderwaterBehavior 与 MeduziStoneEyesBehavior；
  healthHaver.IsBoss 必须为真。多条命中按 entry 名字典序取最小，其余登记为拒绝。
- 0 命中 = FAIL_HARNESS（票保持 open），不记产品失败；GUID 不符 = binding.guidMatchesProduct=false
  并在 checks 中失败，不静默替换。

## 2. 原组件族与产品通道

组件（decompiled/）：
- GenericIntroDoer：入场相位 0..5、镜头、锁输入、Boss 卡片。
- MeduziIntroDoer：阴影 alpha 时间线 4s（先强制 0，再爬升，再回到原值）。
- MeduziUnderwaterBehavior：Disappear / Gone / Reappear 三态；crawlSprite 激活、
  身体 sprite 隐藏、LitBlendUber 透明材质、_ReflectionYOffset=1000、航向 QuantizeFloat(_,11.25)、
  crawlSpeed=8；EndContinuousUpdate 恢复 actor 状态。
- MeduziStoneEyesBehavior：Firing 状态播放动画，动画事件里写 CurrentStoneGunTimer=3s 并调用
  Exploder.DoDistortionWave(center,intensity,thickness,maxRadius,duration)；只遍历 authority 玩家。
- MeduziDeathController：OnBossDeath 播 "death"；真实弹丸碰到尸体时 Shatter() 播 "burst"。

产品通道（GPL 边界内只读行为/API，不抄代码/素材）：
- 0xAD bossChildren：src/EtgMultiplayerBossChildren.cs:213 / :260 / :536 / :555（Meduzi 爬行附件镜像）。
- 水面复述：src/EtgMultiplayerRoomPresentation.cs:74-79 与 :463。
- 石化平色与计量 bit3：src/EtgMultiplayerMeters.cs:41-43 与 :91。
- 手动死亡回放白名单：src/EtgMultiplayerBossDeath.cs:45、:110-140；watchdog :58/:141-155。
- 幽灵碰撞：src/EtgMultiplayerMod.cs:3954。

## 3. 夹具（本 lane 新增，不部署正式插件）

- tests/RealPlayBossPresentationGorgun.cs：驱动。A 侧生成并驱动原组件；B 侧只读产品副本表。
- tests/projectile-instances/boss-presentation-gorgun-normal.json：实例记录（arena 准入）。
- tests/fixtures/boss-presentation/gorgun/gorgun-normal.case.json：case 与收据字段。
- tests/test_gorgun_native.ps1：wrapper。一个 GO 内顺序 Repeats 次独立 runner 运行（默认 3），
  每次一份独立收据；compile-only 只编译一次。
- tests/analyze_gorgun.py：离线复算器（组通过从 checks 重算、跨端石化/碎裂不变式）。

共享登记（append-only，按 W-SHARED-4 窗口提交，第一段不提交）：
- tests/RealPlayProbe.cs：安装/每帧采样/检查协程 3 行。
- tests/RealPlayProjectileInstanceArena.cs：实例常量 + arena 准入 2 行。
- tests/run_real_play_probe.ps1：源码清单 2 处 + 三个实例白名单各 1 项。

## 4. 观测窗口与采信口径

- 入场：显式 GenericIntroDoer.TriggerSequence（arena 无原生触发区，逐帧发布显式调用帧）。
- 爬行：原 MeduziUnderwaterBehavior.Init/Start，逐帧 SetDeltaTime/Upkeep/Update → RunContinuous →
  ContinuousUpdate → Finished → EndContinuousUpdate；只调用原方法，不改参数。
- 石眼：原 MeduziStoneEyesBehavior 同样泵；玩家站在波带内且背向 Boss（原判定要求夹角 >45°），
  逐帧记录 Firing、动画 clip、波参数与 CurrentStoneGunTimer。
- 死亡：真实 HealthHaver.ApplyDamage(...Unstoppable...)；记录 death clip、StealthDeath、
  persistsOnDeath、actor 销毁帧与尸体存续帧。
- 碎裂：真实玩家武器经 forceAimPoint/forceFire 三帧脉冲射击尸体；记录 burst clip 与
  SpeculativeRigidbody 关闭；不改伤害/碰撞。
- 采信 A 侧：组件族、相位 0..5、阴影 alpha、三态/材质/量化/速度、石眼 Firing+波+石化、
  死亡演出+碎裂；B 侧：replica 帧、0xAD 爬行 path、ghost 平色、death clip 与退役。
- 跨端：A 石化 ⇒ B ghost 石色窗口；A 碎裂脉冲>0 ⇒ shatterObserved 必须为真。
- 性能：两轴各自采帧，p50/p95/p99/max 只发布，不设通过阈值。

## 5. 明确未覆盖（UNCOVERED，不折进通过）

- product-gap:meduzi-shatter-client：客机尸体碎裂回放未测（通用回放只调用 OnBossDeath；
  碎裂由真实弹丸碰撞触发，decompiled/MeduziDeathController.cs:20-27；watchdog 6s 见 BossDeath.cs:58/:141-155）。
- product-gap:meduzi-stone-eyes-client-player：石眼循环只遍历 authority 玩家
  （decompiled/MeduziStoneEyesBehavior.cs:70-100），客机本地玩家石化未测。
- arena-water-channel：fixture arena 是 ENTRANCE 房间，MeduziWaterHelper.Start 需要
  AIActor.ParentRoom.hierarchyParent（decompiled/MeduziWaterHelper.cs:16-24），房间水面/反射通道不在本夹具。
- arena-trigger-route：arena 无原生 boss 触发区，入场是原 TriggerSequence 的显式调用（同 #81 先例）。

## 6. 原生窗口计划（待 sisyphus 排期，prometheus 执行）

- 两次 GO：Motion 轴一次、Performance 轴一次；同参数（-ProjectileSeconds 90、CameraView room）、同日串行。
- 每次 GO：wrapper -LaunchGame -Repeats 3；两进程 A/B 同一 argv；每周期独立收据。
- 采信边界：productAcceptance=false、issueClosureEligible=false；未覆盖项如实发布，缺样本不充当通过。
- 回执：cycle-<n>/native/<role>/projectile-instance.json + gorgun-analysis.{csv,json} + wrapper-result.json。

## 7. 离线门

- compile-only：tests/run_real_play_probe.ps1 -ProductPath <候选 DLL> -OutputDirectory build/lane-84-a1/compile-<n>，
  成功标志 COMPILE-ONLY NOT-LAUNCHED 且生成 RealPlayProbe.dll。
- 复算器自测：对手工构造的 PASS/FAIL 收据分别跑 tests/analyze_gorgun.py，期望 0/1。
