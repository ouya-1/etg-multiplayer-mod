# #1104 玩家弹丸直接爆炸伤害离线夹具

## 2026-11-19 #1159 扩展

同一 runner 现为 24 case：新增 `matter-antimatter-source` 正控与 `matter-antimatter-nonlocal-control` 负控。`MatterAntimatterProjectileModifier` 入口在 `DieInAir` 前捕获本地 `projectile`，两处 `Explode` 使用入口捕获值，仍进入 flag 4 的既有宿主裁决。本轮当前版离线 24/24、0 error；固定 `2fe41037` 精确 16 个指定失败、0 error；这些新增项只属于 #1159，原 #1104 结论、其 22 项边界与实机未验状态均不变。

基线固定 `2fe41037`；产品 `8b341f75`，满 byte 后移除逐记录无效 flag 判断的源差量 `34d0c420`。独立集成树、兼容版本与 PR1105 由 lead 管理。本文件是执行前设计，不是通过报告。实现者未测试、未编译、未调用 API、未推送；当前仅语法解析、提取声明与源码依赖自审。没有使用 WINDOW。

## 执行入口

执行者在已整合全部产品与本夹具的工作树使用 PowerShell 7、`-NoProfile`。两次分别生成独占 TEMP 目录，不复用旧失败目录：

```powershell
& 'C:/Program Files/PowerShell/7/pwsh.exe' -NoProfile -File tests/test_player_explosion_damage_temp.ps1 -Control Current -Out "$env:TEMP/etgm-player-explosion1104-current-r1"
& 'C:/Program Files/PowerShell/7/pwsh.exe' -NoProfile -File tests/test_player_explosion_damage_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-player-explosion1104-baseline-r1"
```

`NativeRoot` 默认本机游戏 `multiplayer_mod/decompiled`，`CoreDirectory` 默认游戏 `BepInEx/core`，`ParserDirectory` 默认 PS7 的 Roslyn 目录；可显式提供实际安装位置。原生输入只在执行时读到 TEMP，不入仓库。runner 分别读取当前工作树与 `git show 2fe41037`，不将 current 产品嫁接到负控。当前集成树版本无需等于本实现树版本。

## 实际覆盖与边界

- 原生：完整 `ExplosiveModifier.cs`；`Exploder.Explode / DoDefaultExplosion / DoExplode / HandleExplosion` 原文，其中整个 iterator 不删分支；Bore `HandleBoring / OnDestroy` 与实际所需字段原文。`Move` 的派发、Bore 追踪/捕获、资源预制体不是执行证据。
- Harmony：实际产品安装器打三处 source transpiler、factory postfix、编译后 MoveNext transpiler；HealthHaver 边界挂实际 `NetworkDamagePrefix`。不手工在原生方法里插 helper。`HealthHaver.ApplyDamage` 本体是记录参数、遵循显式 vulnerable 状态的 CLR 健康值模型，不宣称执行了真实游戏 HealthHaver；产品完整编译另行执行。
- 产品：完整发送 snapshot 方法与 HandleEnemySnap，真实 sample/state/pending、marker 类型，生成时原 pending if 条件和 body；完整 BeforeEnemyDamage、QueueEnemyHit、HandleEnemyHit、DrainDeferredHostHits、队列/历史类型、BuildHitAck、BuildPacket/WritePacketHeader；ACK dispatcher 的真实 body 清除请求。字段按 Roslyn span 去重，同一多变量声明只取一次。
- Unity 对象存储/真假值、房间查找、矩形距离、时间推进、协程调度、外部 effects 是明确桩边界。首次 StartCoroutine 会立即 MoveNext，后续按 WaitForSeconds 或 yield null 恢复；异常不改写为成功。完整 iterator 的 Goop/声音/环境/击退辅助函数以边界桩满足类型，未被声称同步。
- transport 的 WrapWorldPacket/SendTo/SendWorldPacket 是抓包边界，不执行握手、信封、Steam 或 run-scope 跨层。主机接收使用同一 QueueEnemyHit 产生的实际 32B 请求，并验证实际 ACK 里的序号、敌人、applied、remaining 和 pending 释放。额外手造 `0x04` 请求只用于独立隔离 inline/deferred 的接纳差异。
- 不要求原弹在 yield 后仍存活。来源验证仅现有 session/epoch/floor/player。该契约不改变已发 EnemyHit 的既有 run-scope；不表示所有玩家爆炸、回调附带伤害、Goop、击退、环境或视听全部同步。

## 22 case 与固定基线

候选预期 **22 case、0 failure、0 error**；真实基线预期 **15 个精确指定 failure、7 pass、0 error**，均尚未执行。runner 同时约束 case 名单、数量、进程退出、完整异常类型和逐字消息；一般异常/编译失败/超时均是执行失败。

| case | 当前意图 | 真基线预期 |
|---|---|---|
| modifier-inline-ack | 原生迭代→snapshot marker→请求→inline→ACK，重发不重复扣血 | FAIL：native local explosion did not queue its damage request |
| modifier-deferred-ack | 相同原生请求进实际队列，落地前无 ACK，drain 后回执 | 同上 FAIL |
| bore-completion-source | 实际 HandleBoring 普通命中及后续爆炸各自保参数 | FAIL：Bore completion did not retain ordinary hit plus explosion |
| bore-destroy-source | 实际 OnDestroy 发爆炸 | FAIL：Bore OnDestroy did not bind the local explosion source |
| destroyed-source-delayed | comprehensive delay＋队列等待后恢复，原弹 Owner 清空且销毁 | FAIL：destroyed projectile lost delayed local explosion provenance |
| callback-nested-isolation | OnExplosionTriggered/嵌套 callback 伤害及无来源嵌套爆炸不得继承；外层稍晚仍有效 | FAIL：outer source was not restored after unrelated nested explosion |
| boss-native-damage | 爆炸12保持12，玩家 Boss 倍率3不作用 | FAIL：Boss explosion damage did not reach QueueEnemyHit |
| ordinary-hit-control | 普通7×3=21，flags3、collider/types/category 与 ACK 保持 | PASS |
| snapshot-live-engaged-order | true→false；旧 true 不覆盖，setter0 | FAIL：engaged bit did not reach the live replica marker |
| snapshot-pending-engaged | pending 新 false 压旧 true，adopt 消费；后续新 true 到 marker | FAIL：pending true engaged pose did not reach marker without setter |
| native-unengaged-control | 原生 getter 为 true 但同步 marker=false，不发请求 | PASS |
| native-selection-controls | ignoreList、不同房间、半径严格等于边界仍排除 | PASS |
| host-explosion-inline-eligibility | engaged true、Gone/disabled/noncolliding 按爆炸 ApplyDamage | FAIL：host explosion incorrectly used ordinary hit eligibility |
| host-explosion-deferred-eligibility | 同条件延后落地 | 同上 FAIL |
| host-unengaged-and-ordinary-gates | 爆炸 false engaged 拒绝；普通 Gone 继续拒绝 | FAIL：host accepted unengaged explosion |
| deferred-engaged-recheck | 入队 true、drain 时 false，不扣血并回零 ACK | FAIL：deferred explosion ignored current engagement |
| host-native-invulnerability | 真实产品调用边得到模型 ApplyDamage 零扣血，ACK 为0/100 | PASS |
| source-session-floor-player-expiry | 延期来源 session/epoch/floor/player 变化不排新请求 | PASS |
| host-and-other-owner-control | 非 local owner 不发；host 原生本端仍扣12 | PASS |
| iterator-exception-restores-source | callback 精确异常传播后无来源爆炸不继承 | PASS |
| default-explosion-factory | 实际 default 转发 factory 消费来源、保原17 | FAIL：default explosion factory did not consume the local pending source |
| source-il-labels-and-stack | source 替换入口 label/block 与参数个数、Bore 单 ldarg0 | FAIL：player explosion source transpiler is absent |

FAIL 的唯一可接受异常类型为 `EtgMultiplayer.EtgMultiplayerPlugin+FixtureAssertion`；完整消息冻结在 runner。baseline marker 原来为空，以反射读可选新字段避免编译差异；没有补新产品方法或改旧 required bool 签名。基线本来没有安装器，反射查无即不安装；这不是 NoHook 变异。

## 旧合同维护

#1124将实际BeforeEnemyDamage来源参数统一为byte；本runner继续抽所选版本的真实prefix与爆炸caller，不替换参数或基线产品。当前Combat引用链电标志时，仅从同一版本新文件抽取该常量以满足inline/deferred编译依赖；不安装链电hook，不把22项爆炸回归当链电验收。真2fe41037基线不读取新文件，原22项与15条负控判据保持。

- `EnemyPresenceTests`/runner 改八位、20B实际 record size 和 marker 初始化，256组合保 visual/activity 独立并加 engaged。无效“未定义第8位”用例/变异退役；旧历史结果不改写、数量不沿用。旧 CombatEnemies 已变成逐条 continue，提取其六条已有生命/存在条件替代失效旧正则，不执行房间判断。
- `BossRushNativeIlTests` 要求 engaged128、mask255。`ClockMechanismTests` 初始化 marker；`sync_implementation.ps1` authority/clock 提取新增 flag。未运行其旧哈希入口。
- `test_enemy_height_snapshot.ps1` 仅给已有 actor 模型补 HasBeenEngaged，继续抽实际 sender；已有 undefinedFlags 输出槽保0，不代表产品还判断未定义位。
- `test_enemyvisual_contracts.ps1` 与 `EnemyVisualContractCases` 同步八位合同，删除必须存在逐记录守卫的旧要求；它们是旧布局模型入口，不计入本次22 case，旧 PS5/hash 入口未运行、不列本票执行命令。
- 产品 `snapUndefinedFlagCount` 及原输出字段保留；仅删除 HandleEnemySnap 的恒 false 分支、局部变量、累加与失效邻注释。完整定义 mask 常量继续供既有布局读者读取，不新增逐记录工作。

## 清理与交付

runner 完成或失败均复核绝对 TEMP 子路径、所有权、祖先重解析点和活跃进程依赖；逐个删本轮拥有的源码复制、exe、DLL。不递归删除，不触安装/资源/local；清理阻断单独保留。留下 compile/test/stderr、spans、result。提取 span 只记录出处，不新增文件哈希或前后身份断言。尚无本轮执行产物可清理。

源差量需独核，完整组合编译与22 case/真基线由独立执行者完成；静态解析不证明可编译、Harmony 成功安装或行为通过。
