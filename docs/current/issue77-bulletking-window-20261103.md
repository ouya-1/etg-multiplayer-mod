# #77 Bullet King 原生窗：两端全绿（A 58/58、B 14/14），独立性复核 PASS

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) 子项 #77。

## 最终窗口 `build/_77native3`（本轮收敛）

候选 `local/issue4-20261103-095049159-de3ffca1`（`tools/build_review_candidate.ps1 -RetainCandidate`，
`stage=compiled`、`retained=RETAINED`，DLL `2F996C3A…`）。`-Measurement Motion -Repeats 1`。
四个真实 `EtG.exe` 进程（A 27076 / B 21308 起，各端独立收尾），两端均正常退出。

```
A: BOSSINTRO-EVIDENCE status=NATIVE_OBSERVED_REVIEW_REQUIRED passed=True checks=58 unobserved=0 uncovered=0
B: BOSSINTRO-EVIDENCE status=NATIVE_OBSERVED_REVIEW_REQUIRED passed=True checks=14 unobserved=0 uncovered=2
wrapper: status=NATIVE_OBSERVED_REVIEW_REQUIRED childExit=0
analyzer --receipts: status=PASS items=42 falseItems=[]  (A cases=3 items=30 PASS / B cases=3 items=12 PASS)
analyzer --offline : status=PASS
截图落盘：A 55 张、B 17 张（B 修前 0 张）
```

B 端 2 条 uncovered 都是本轮显式登记的 `bossChildrenRetirements on a non-Dragun boss`
（intro/death 两个用例各登记一次），**是有依据的不适用**，不是静默跳过。

## 本轮修的三处（都在夹具/包装器，产品源码一行未改）

1. **客机截图缺口**（真缺口，已闭合）：客机分支从不赋值 `bossPresentationKing`，
   而截图门要求它非空 ⇒ 客机一次都没请求过截图。改为按角色分派：
   主机看 `bossPresentationKing`，客机看逐帧重置的 `bossPresentationClientLiveParts`
   （产品复制体表里本帧可见的子精灵数）。`CaptureBossPresentationBulletKingInFire`
   的 `live <= 0` 早退同样两分，并新增 `clientLive` 字段/日志，不与主机口径混算。
2. **`client.retirement` 不可满足判据**：见下节（独立核验 confirmed）。
3. **wrapper 死哈希断言**：见下节。

## `client.retirement` 在本 Boss 上不可满足（独立核验 confirmed）

`bossPresentationClientRetirementSeen` 唯一来源是产品表 `bossChildrenRetirements`
（夹具 `:943-945`）。独立静态核验（Opus 5.5，只读、未执行）逐环确认：

1. 全 `src/` 只有一处写它：`src/EtgMultiplayerBossChildren.cs:121`
   `bossChildrenRetirements.Add(...)`，位于 `RetainBossChildrenForDeath` 内；
   其余 15 处命中全是读。没有客机收包分支能填它。
2. 该方法第一句就是 `if (!HasStreamedBossDeath(actor)) return false;`（`:103`），
   任何调用方都绕不过。
3. `HasStreamedBossDeath`（`:87-92`）硬性要求 `actor.GetComponent<DragunCracktonMap>() != null`
   **且** `DraGunDeathController`/`AdvancedDraGunDeathController` 之一。
4. `decompiled/BulletKingDeathController.cs:5` 是 `: BraveBehaviour`，与这两个控制器无关；
   `decompiled/DragunCracktonMap.cs:6` 是另一个独立类。Bullet King 两条腿都不满足。
5. 夹具里没有第二条赋值路径。

所以「retirement 表为空」是**原生机制边界**，不是客机表现缺口。处置：该子项改为显式不适用
（`observed=true` + 原因串，记录 `tableSeen` 实际值），并用 `BossIntroUncovered`
把边界登记进证据，避免被读成静默跳过；客机死亡终局仍由 `client.rootDestroyed` 承担
（同窗该项 True，且 `deathShow.kingDestroyed=true`）。
这与同文件既有 `intro.bossBar`（第二轮击杀后原生不再注册血条，故 round>1 标不适用）同一形式。

**这是判据更正，不是能力提升**：我没有让产品多退休任何东西，也没有改动 `bossChildrenRetirements`。

## 附带修掉的包装器死断言（跨 42 个 wrapper）

复验时 wrapper 在**原生跑完、两端全绿之后**抛 `Frozen input changed.`。根因不在本轮改动：

`tests/run_real_play_probe.ps1:2060` 自 `7a9556e0`（「取消当前测试哈希校验」）起把
`projectileInstanceCaseSha256` 恒写成 `$null`，而 wrapper 仍拿它与 `$recordHash` 比：

```powershell
if ($native.projectileInstanceCaseSha256 -cne $recordHash -or ...) { throw 'Frozen input changed.' }
```

`$null -cne <hash>` 恒真 ⇒ **原生一跑成功就必然抛**。全仓检索：该字段只有这一处赋值（`$null`），
没有任何代码把它填成真实哈希。带这条断言的 wrapper 共 **42 个**（另 2 个用 `-ceq`/`-eq`）。
本轮按 `7a9556e0` 同一口径只修 #77 这一个（去掉死断言，保留用例文件与候选 DLL 的真实前后一致性检查）；
其余 41 个**本轮不动**，另见 `docs/current/native-wrapper-dead-hash-assertion-20261103.md`。

## 另一个既有缺陷：分析器 receipts 模式一直取不到冻结输入（已修）

`tests/analyze_boss_presentation_bulletking.py` 在 `inputs/` 下找
`boss-presentation-bulletking.json`，找不到时的 fallback 又重复了同一个判据
（`next(p for p in candidates if p.name == INSTANCE + ".json")`），因此**永远取不到**；
而 runner 实际冻结的文件名是 `inputs/projectile-instance.json`
（`tests/run_real_play_probe.ps1:1182`）。结果每一轮 receipts 复核都在入口就
`ANALYZER-ERROR run directory has no frozen instance record` 退出——独立复核形同未跑。
本轮把 fallback 改成真实文件名，receipts 模式才第一次真正跑起来（本次 PASS 42/42）。

## 上一轮（窗口 `goal-20261103-i77c`）的读数，保留不改写

候选：`local/issue4-20261103-070000058-01c8b9f5/EtgMultiplayerMod.dll`
（`tools/build_review_candidate.ps1 -RetainCandidate`，`stage=compiled`、`retained=RETAINED`）。
窗口：`build/goal-20261103-i77c`，`-Measurement Motion -Repeats 1`。

## 读数

```
A(主机): BOSSINTRO-EVIDENCE status=? checks=14 全过；inFireCaptures=54 landings=54
B(客机): BOSSINTRO-EVIDENCE status=FAIL_NATIVE passed=False checks=7
         6 条通过 1 条失败
```

B 端失败的唯一一条：

```
screenVisible False  an in-fire screenshot landed on disk on this peer
```

B 端通过的 6 条：

```
objectExists    the client received boss frames naming real actor ids: ids=1
objectExists    the client's mirrored sub-sprite parts resolved a real source sprite: parts=503 resolved=503
screenVisible   a mirrored sub-sprite projected inside the camera rectangle on this peer
peersSync       the client's own boss presentation ran for the king's frame stream
peersSync       the client's boss presentation state was observed to change across the window
                (released=True retirementSeen=False)
performance     the measured window contained frames with the replicated boss presentation live:
                2922 of 2923 frames
```

## 根因：夹具的客机分支不赋值 `bossPresentationKing`

`tests/RealPlayBossPresentationBulletKing.cs:783`：

```csharp
if (bossPresentationCaptureDue() && bossPresentationKing != null)
    StartCoroutine(CaptureBossPresentationBulletKingInFire("intro"));
```

`bossPresentationKing` 只在主机采样链里被赋值（`BossIntroSampleHost` 一侧），
客机走的是 `bossPresentationClientParts` / `bossPresentationClientBossIds` 那一套，从不设置它。
于是客机上这个 `StartCoroutine` **一次都没被调用**——B 的 `inFireCaptures` 是空数组，
日志里 `BOSSINTRO capture` 出现 0 次。A 端对应 54 次请求、54 次落盘。

`CaptureBossPresentationBulletKingInFire` 自己还有一道 `live <= 0 → yield break` 的前置，
但客机根本没走到那一步。

## 这不证明产品在客机上少了什么

同一次窗口里，客机的镜像 Boss 是活的：收到 1 个真实 actor id、503 个子精灵部件全部解析到
真实源 sprite、投影落在相机矩形内、presentation 在 2923 帧里跑了 2922 帧。
唯一缺的是「本端存一张开火期间截图」这条**夹具证据**。

## 本轮不修的理由

补它需要把客机采样链接到 `bossPresentationKing`（或在客机分支另开一条截图路径），
属于夹具结构调整。按「不为理论上更稳扩大改动」的规则，本轮只记录不实施：
在没确认客机镜像体能否安全赋给那个字段之前，改动可能引入新的失明。

## 边界

- 本轮**没有**得出 #77 通过或不通过的结论。B 端的 1 条失败是夹具证据缺失，
  A 端 14 条全过、B 端其余 6 条全过。
- 截图是「证据落盘」判据，不是像素验收；A 端 54 张 PNG 本轮未做逐像素比对。
- 同机双端、正常难度；Steam/异地四端由 #15 追踪。
- `-Measurement Performance` 会被入口拒绝（冻结的 argv 是 `Motion`），这是入口设计，
  不是缺陷；性能轴要在别的入口跑。

## 清理

窗口 `build/goal-20261103-i77c`（约 60 MB）已删除。
候选 `local/issue4-20261103-070000058-01c8b9f5/` 保留——它是下一次原生窗的输入。

## 本轮清理

- 窗口 `build/_77native1`（73 MB）、`_77native2`（73 MB）、`_77native3`（73 MB）、
  `_77compile1`（64 MB）、`_77compile2`（64 MB）共 **347 MB** 已删除；
  配套日志与 Gitea 往返临时 JSON 一并删除。
- 保留轻量证据 `build/_keep77/`（约 329 KB）：A/B 两端 `projectile-instance.json`、
  `case-receipts-analysis.json`、wrapper `result.json`。它们是本文全部读数的来源，
  可用 `python -I tests/analyze_boss_presentation_bulletking.py --receipts <dir>` 复算。
- 保留候选 `local/issue4-20261103-095049159-de3ffca1/`（下一轮原生窗的输入）。
- 正式插件、游戏资源、存档/配置、`.codegraph`、`local/`（除候选外）未动。
