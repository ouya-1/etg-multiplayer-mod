# 客机卡顿修复接手提示词（2026-10-19）

> 直接复制下面“提示词正文”到新会话。

## 提示词正文

```text
目标：修好客机卡顿。分两段，先让小夹具不卡，再跑真实实机。

仓库：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
Gitea：http://192.168.5.4:51873/admin/etg-multiplayer-mod  admin / Gitea@192.168.5.4
票务一律 python tools/gitea_api.py；pwsh 用 C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile；不要嵌套 pwsh。

先读：
- docs/current/GOAL_TICKET_ROUND_20261019A-boss-intro.md 第 15–23 节（尤其 20–23）。
- tests/RealPlayShotgrubManAttackInstance.cs 的 HurtMoveCapture / MeasureHurtWarm。
- tests/RealPlayProbe.cs、tests/RealPlayCombat.cs、tests/analyze_boss_shots.py。
不要重测下面已确证的事实，不要重复已否证方向。

═══ 已确证（直接引用）═══
1) 小夹具：ETGM_HURT_MOVE=1 + Shotgrub 场景，玩家强制射击、移动、每 2 秒一次原生 ApplyDamage，1 Hz 截图。
   run50/run54/run57：客机第一次伤害 564–624 ms、gc=1、heap +46~50 MB；之后同一会话的伤害 15.6–16.5 ms、gc=0。
   主机第一次同伤害 20.5 ms、gc=0、heap +1.2 MB。
   一次 DOT 预热后，普通 preload hit 15.6–19.5 ms；即 50 MB 是一次性成本，不是每次受击都分配。
2) 已逐项预热且都只有几十 KB：Pixelator.HandleDamagedVignette、Exploder.DoRadialKnockback、
   CameraController.DoScreenShake、GameUIRoot.UpdatePlayerHealthUI、Debug.Log、
   HealthHaver.FlashOnHit、AkSoundEngine.PostEvent("Play_CHR_general_hurt_01")。
   ⇒ 50 MB 在 HealthHaver.ApplyDamage 的剩余路径。剩余未测候选：
   StickyFrictionManager.RegisterPlayerDamageStickyFriction、HandleInvulnerablePeriod、
   ModifyDamage 订阅者、OnLostArmor、玩家伤害后的某个一次性子系统。先用逐项预热测量，不要猜。
3) run54 的客机 p99 181 ms / >100 ms 114 帧是夹具伪影：为了让 30 只怪同时攻击，两端各自 AIActor.Spawn 了 native AI，
   客机在本地跑 30 只完整 AI，不是产品 EtgmEnemy_N 复制体。不能拿它当产品卡顿证据。
4) 100 只 pot 克隆不同步：产品 ENV-PROBE 只登记原生 12 只，主机 Break 产生 ENV-MISS。
   破坏物必须只用原生对象；本地克隆不能算同步证据。
5) 已修且不要回退：客机 boss 入场镜头（commit 64f4ee3）、客机音频 PostEvent 快路径（362574a）、
   复活后清除 generic gun/hand hide override（7bf1c44）。

═══ 第一段：小夹具必须先不卡 ═══
夹具命令（示例，输出目录必须是新的 build 子目录）：
$env:ETGM_HURT_MOVE='1'
& ./tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -ProductPath ./build/EtgMultiplayerMod.dll -ProjectileInstance shotgrub-grub-wiggle `
  -ProjectileInstanceArena -ProjectileSeconds 30 -ProjectileCount 6 `
  -ProjectileObservation Performance -ProjectileFrameRate 60 `
  -OutputDirectory build/<new> -RoleCount 2 -DifferentCharacters `
  -ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default `
  -ScreenshotCapture unity -TimeoutSeconds 400

先改夹具，使其成为产品有效场景：
- 30 只怪只在主机 native 生成；客机必须通过产品复制体看到（检查 COMBAT-ACTOR / EtgmEnemy_N / B 端日志）。
  如果产品不复制临时 AIActor.Spawn，就改用原生房间敌人，不能两端各自 spawn。
- 破坏物只用原生 MinorBreakable；先统计当前房间原生数量，再决定能测几只，不用克隆凑数。
- 玩家保持 forceFire 和 forcedInput 移动；1 Hz 截图保留。
- 保留每 2 秒一次原生 ApplyDamage 和第一个 DOT 预热，用来区分“首次伤害成本”和“持续战斗成本”。

第一段验收（同窗口、同夹具参数）：
- 客机 30 s 内 >100 ms 帧数、p99、max、GC 次数；主机同窗口对照；
- 第一次伤害 <50 ms；DOT 预热后普通伤害 <50 ms；
- 如果第一段仍卡：先用逐项预热定位 50 MB 的剩余来源，再改产品；不要在未定位时接回 GC 节拍器。
- 目标：小夹具客机 p99 < 50 ms、>100 ms = 0；达不到就写清剩余长帧的 gc/plugin/phase 归因。

═══ 第二段：真实实机 ═══
小夹具达标后，用同一候选跑真实场景：
- 先用 tests/test_floor_progression_native.ps1 -Floors 2 -Seconds 180（或 direct-boss ETGM_DIRECT_BOSS=1）；
- 再用用户真实玩法（双人实机）复测；记录 run 目录、head、候选 SHA256、夹具参数。
- 汇报只写：p99、>100 ms、max、GC、hero 进程、插件 pluginFrame；与 run50/54 或上一真实基线同窗口对比。

═══ 纪律 ═══
1) 起原生跑测前确认 ETG=0；同一时刻只跑一票；跑测期间不编译。
2) 进程不动先查 Responding + CPU 累计 + 日志最后一行；禁止无差别 Stop-Process -Name EtG。
3) 不使用过滤日志做统计；早断样本不下结论；引用基线必须写 run 目录+head+候选 SHA+时长。
4) 不把 30 只本地 AI 的 181 ms 当产品证据；不把本地 pot 克隆当同步证据。
5) 每项写“已验证/未验证”；主观观察不等于修复。
6) 完成后更新 Gitea #23（必要时 #242）和 docs/current/，提交明确路径，核对 HEAD=origin/main。

═══ 汇报格式 ═══
短句；票号 / 冻结身份（提交或候选 SHA256）/ 命令原文 / 指标前后对比；未验证就写未验证。
```

---

## 本轮结果（2026-10-19F，三轮同候选实机）

- 证据：`docs/current/GOAL_TICKET_ROUND_20261019B-client-stutter-fixture.md`（小夹具）、`C-alloc-attribution`（分配归因）、
  `D-menagerie`（5 种怪×4 的压力夹具）、`E-replica-object-ab`（关掉逐颗复制弹丸的 A/B）、
  **`F-variance`（本轮：0717/0724/0726 三轮 CV）**。
- 候选 `5497AA69…` 三轮两层实机：客机 p99 97.27±10.58 vs 主机 106.89±26.79（主机 CV 25% > 两端差 9% ⇒ 不可区分）；
  最差单帧三轮均在主机（客机 max 617±19 vs 主机 777±63）；客机 GC/100s 70.2→82.3（×1.17）、heap 峰 +190 MB。
- 结论：**"主机不卡、客机卡"在楼层推进夹具上未复现**；剩余长帧两端都是 Boehm 全堆 GC（124–194 ms）与换层加载（605–849 ms）。
  小夹具"客机 p99<50 ms"未达成，因为同负载主机自身 p99 65–150 ms，下限由引擎 GC 决定。
- 唯一数据支持的下一步：把逐颗弹丸对象改批量/实例化绘制（E 轮测得该部分占客机毛分配 24%、关掉后 p99 −30 ms），
  需单独开票，含轨迹与命中回归。
- **补记（五层复测）**：两层夹具的第二层只玩 ~5 s，F 的三轮"不可区分"只覆盖第一层；五层推进（`flowrun-20261019-0746`）
  客机 p99 95→121→142→155 ms 逐层变差、heap 每层 +300～400 MB，见 `GOAL_TICKET_ROUND_20261019G-five-floor.md`。
