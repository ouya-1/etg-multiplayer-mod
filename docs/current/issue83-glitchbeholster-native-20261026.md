# #83 故障宝箱双魔眼 Glitch Beholsters — 本轮验收记录（2026-10-26）

关联：[#83](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/83)、伞票
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
lane = `etgm-85-a4`，分支 `feature/boss-glitchbeholster-83-332`，PR #349 → `main` `12038fc6`。
本轮 `-- src` = 0，全部改动在 `tests/`。

## 1. 收单窗（Repeats=3，票面默认）

`build/glitch83f-20261026-193042`，候选 DLL
`57B1B24854AD2B022BD2A4C30686EF9BCB0E90F131104F3AAF48DC6345AF5B12`。

```
wrapper: NATIVE_OBSERVED_REVIEW_REQUIRED  runnerExit=0  receipts=18  missing=[]
peerStatus: A=NATIVE_OBSERVED_REVIEW_REQUIRED  B=NATIVE_OBSERVED_REVIEW_REQUIRED
peerProblems: null
analyzer: exit=0 verdict=PASS problems=[] productGap=[]
```

| 端 | checks | 五组 | 各 case 身体数 |
| --- | --- | --- | --- |
| A 权威 | 40/40 | objectExists/screenVisible/peersSync/performance/glitchMaterial 全 True | control 2、single 1、pair 2 |
| B 客机 | 33/33 | 同上全 True | control 2、single 1、pair 2 |

材质与身份（cycle 1 收据，cycle 2/3 同构）：

| 端 | case | shader | usesOverrideMaterial | 材质实例 | wireId |
| --- | --- | --- | --- | --- | --- |
| A | control | `Brave/LitCutoutUber` ×2 | False | -60366 / -60368 | 0,1 |
| A | single | `Brave/Internal/Glitch` | True | -61426 | 2 |
| A | pair | `Brave/Internal/Glitch` ×2 | True | **-63294 / -63990** | 3,4 |
| B | control | `Brave/LitCutoutUber` ×2 | True | -54554 / -54802 | 0,1 |
| B | single | `Brave/Internal/Glitch` | True | -55952 | 2 |
| B | pair | `Brave/Internal/Glitch` ×2 | True | **-57298 / -57544** | 3,4 |

主机 `pair`：`independent=True prefabShared=128780`、两具 `distinct=2 allBoss=True`、
`IsGlitchDungeon=True`、`hp=825 isDead=False`（活体采样）。两端 wireId 一致。
18 张 PNG 全非空（381423–405690 B），A/B `cycle-2/pair.png` 已目视比对：各两具独立故障魔眼。

**票面登记的 `UNCOVERED(product-gap:client-glitch-material)` 本窗未复现**：客机 single/pair 均读到
`Brave/Internal/Glitch` + override + `IsGlitchDungeon`。产品已有
`src/EtgMultiplayerGlitchBeholster.cs` / `EtgMultiplayerGlitchBeholsterRules.cs`，旧登记已过期，
不再作为关票障碍。

## 2. 本轮修掉的五个缺陷（前四窗的判红原因）

| # | 缺陷 | 实测后果 | 修法 |
| --- | --- | --- | --- |
| 1 | wrapper 与 analyzer 多一层 `native/` | 收据全在盘上却 `INVALID(missing-receipts)`、receipts=0 | 真实布局 `<output>/<role>/receipts/cycle-<n>/<case>.json`；analyzer 兼容旧布局并拒绝双布局歧义 |
| 2 | wrapper 只转发 `LaunchGame` | runner `NATIVE_STORAGE_ISOLATION_UNVERIFIED` 拒启 | 转发 `UserAuthorizedLive`/`SaveProtectionWaived` |
| 3 | 截图下一帧读文件 | `ScreenCapture.CaptureScreenshot` 异步，六份收据 `screenshot landed=false` 而 PNG 均已写盘 | 协程等非空且大小稳定的 PNG，10s 上限（同 #82 写法） |
| 4 | **上一 case 的 BossKillCam 特写未结束就生成下一 case** | 原生每帧 `KillAllEnemies()` 秒杀新魔眼：主机 `wireId=-1`、客机 `single` bodies=0 | 每个 case 边界与收尾先等特写结束（静态标志 + 组件），再等上一 case 副本移除 |
| 5 | control 也断言「独立 Glitch 材质实例」 | 全部 check 通过却 `FAIL_NATIVE` | 该格只在 glitch case 断言；control 保留观察值 |

### 2.1 第 4 条的死因取证（不是猜的）

t3 给每具身体挂 `OnPreDeath`，记录 `lastIncurredDamageSource` + 调用栈：

```
GLITCHBEHOLSTER-PREDEATH case=single actor=-61216 source=Boss Kill direction=(0.0,0.0) frame=2872 hp=0
  at HealthHaver.ApplyDamageDirectional(...)
  at BossKillCam.KillAllEnemies()
  at BossKillCam.InvariantUpdate(Single realDeltaTime)
  at TimeInvariantMonoBehaviour.Update()
```

对照 `decompiled/BossKillCam.cs:150`（每帧调 `KillAllEnemies`）、`:238-242`（phase 2 固定 3 秒）、
`:296`（`ApplyDamage(10000f, Vector2.zero, "Boss Kill", ...)`）。
`pair` 之所以以前看起来正常：`EndBossState` 在房里还有另一只活 boss 时不触发特写
（`decompiled/HealthHaver.cs:968-985`），所以只有「上一 case 最后一具 → 下一 case」这条缝会中招。
t4 起三 case 两端均为活体，主机 wireId 连续 `0,1 / 2 / 3,4`。

### 2.2 新增量具

- `bodies alive during measurement`：表现判据只对活体成立；尸体不再算合格样本
  （纯函数 `BossIntroGlitchBeholsterBodyAlive`，4 条单测 + 1 个突变负控）。
- `OnPreDeath` 死因取证：把「health=0」升级成「谁杀的、在哪条原生路径上」。

## 3. 离线验证

`tests/test_glitchbeholster_offline.ps1`：**23 项 PASS**
（AST、实例记录、纯函数 30 断言、6 个突变负控、analyzer 真实/旧/歧义三布局、
wrapper 路径与启动标志、截图等待、活体断言、kill-cam 排空及其与移除的先后顺序、
independent 只在 glitch case 断言）。
`-CompileOnly`：`COMPILE_OK`，`RealPlayProbe.dll` 生成，`errors=0`。

## 4. 验收边界（本窗未覆盖，不能据此宣称整票全绿）

- 受控 ENTRANCE arena 复现原生 `DoubleBeholsterRoom01` 判据
  （`decompiled/BeholsterController.cs:70-77`），**不是** Glitch Chest → 秘密层的自然路线；
  `Chest.ForceGlitchChest` / `InjectedFlowPath` 路线未覆盖。
- 夹具声明的 `UNCOVERED(out-of-scope:*)` 仍未验收：boss-ui-bars、n3-charge-laser、
  n4-death-vfx-lighting、n5-rewards-exit-material-restore、eyes-pupils-tentacles-gun。
- 性能只到「窗口采样完整、0 drops」；不做帧率/跨机/Steam 结论。
- 音频未在本 lane 断言。

## 5. 清理记录

| 项 | 值 |
| --- | --- |
| 退役范围 | `build/glitch83{,b,c,d,e}-20261026-*`（五个已结束窗的整窗产物），`build/issue83-compile-*`、`build/issue83-offline-*`（可再生编译/门输出） |
| 保留 | 收单窗 `build/glitch83f-20261026-193042`（18 份收据 + canonical + 18 张 PNG + analyzer），最终离线门 `build/issue83-offline-final-20261026-193904/offline-result.json` |
| 清理前占用 | 410,724,091 B（退役 346,665,635 B + 保留 63,870,302 B + 最终门 189,154 B） |
| 清理后占用 | 64,059,456 B；**回收 346,665,635 B（约 331 MiB）** |
| 未清理 | 收单窗与最终门结果（上述保留项，供复核）；`EtG` 进程数 = 0 |
| 说明 | 已退役窗的 `player.log` 行号级回放失效；死因栈与逐窗读数已保留在本文件 §2.1/§1 |
