# #116 Boss 黑化变体：当前候选双端原生窗与负载（2026-11-06）

关联 [#116](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/116)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、本票缺的是什么

票面自述 `planned_not_implemented`，三条静态被 `ticket-sweep-20261019` 退回，理由都是同一句：
「关闭本票至少需要绑定当前源码候选的独立原生双端观察和实际负载性能结果；只有源码、编译、
离线替身、启动或缺样本不能关闭。」

产品通道其实早就在 `main` 上：`CheckForBlackPhantomness` 的判定归属（0x90/0x91）、
宿主根精灵的 `MirrorJammedShader`、子精灵的 `ApplyBossChildJammedMaterial`
（`src/EtgMultiplayerJammed.cs:891`、`src/EtgMultiplayerBossChildren.cs:471`）。
缺的是**用当前候选跑一次双端 + 记一次负载**，不是写代码。

## 二、夹具只补了一个开关

`tests/fixtures/boss-presentation-ammoconda-room/run.ps1` 加 `-MeasurePerformance`，
照 #77 Bullet King 同名开关的既有先例：`ProbeProfile=Performance` + `PerfCounters`。
默认关，不传时窗口行为逐字不变。同时把 `measurePerformance`/`probeProfile`/`perfCounters`
写进 `wrapper-result.json`，让后来的读者能分辨这一窗跑的是哪一档。

**产品源码本轮一行未改。**

## 三、窗口 `j116-ammoconda-20261106`

```
wrapper  status=NATIVE_OBSERVED_REVIEW_REQUIRED  transport=True  presentation=True
         jamScope=forced  forceBlackPhantom=1  jammedPartsTrace=1
         measurePerformance=True  probeProfile=Performance  precheck=PASS

analyzer status=passed  errors=[]  productAcceptance=false  pixelAcceptance=false  ticketAutoPass=false
```

分析器是 **#318 口径**的（`"issue": 318`），只发布读数、不授予 #116 验收；
下面每格的结论是我按 #116 票面的 T-* 判据自己下的。

### T-state 成立

```
A  JAMMED:        key=25 slot=0 curseMean=0 roll=-1 jammed=1
B  JAMMED-REPLAY: key=25 slot=1 jammed=1 boss=1 forced=1 curseMean=0 roll=-1 hp=899.6->1179.52
```

同一个 id、同一个 Jam 位、两端都走强制分支（`roll=-1`，`Random.value` 产生不出来）。

**这两行在 `A/player.log` / `B/player.log` 里，不在 `realplay.log`。**
产品自己的日志走 BepInEx 通道，用 `realplay.log` 做复算脚本会一行 JAMMED 都找不到。

**这条判据不能靠血量算术**：`899.6 × 1.2 + 100 = 1179.52` 虽然正好对上原生 Boss 黑化公式，
但客机若拿同一个基数本地重算，也会得到同样的 1179.52。所以 `899.6->1179.52` **不构成**
「收到的是主机算出的值」的证据。T-state 的结论只建立在同 id + 同 Jam 位 + forced 这三件事上。

### T-body 成立

两端根精灵都在标准幻影 shader 上，参数三项与 `BlackPhantomProperties` 相等：

```
A  ROOT phantom=191 条  plain=21 条     ← 21 条是强制生效前的基线行
B  ROOT phantom=180 条  plain=0 条
B   shader=Brave/LitCutoutUberPhantom gradient=0.75 contrast=1.3 applyFade=0
    expectedGradient=0.75 expectedContrast=1.3 overrideShader=null usesOverrideMaterial=1
```

**日志标签陷阱**：主机的根行不是独立 `HOST-ROOT` 前缀，而是 `BASHELLISK-JAM-HOST-PART`
里 `root=1` 的那些；只有客机才用 `BASHELLISK-JAM-CLIENT-ROOT`。
按对称的标签去 grep 主机根行会得到 0 条。

主机多出的 21 条普通 shader 是**强制生效前的采样**（这一窗是半途才置上 Force 的），
不是缺陷。客机从不出现基线行，因为它的视图只在产品拿到 jam 位之后才建。

### T-child 成立

主机 2171 条部件行里 1961 条是 phantom（另 210 条是强制生效前的早期样本）；
客机 1884 条**全部**是 `Brave/LitCutoutUberPhantom`，且 `gradient=0.75 contrast=1.3 applyFade=0`
与 `expected*` 逐项相等。

**这两个总数不能相减**：它们是采样行累计数（主机 201 个采样、客机 180 个），
本来就不该相等（1884 vs 1883 不代表多出一个部件）。真正的配对判据是分析器
`pair_counterparts`：每个客机可见部件按 `wire + partIndex + prefab` 在 **±500 ms 窗口**里
找主机对应件，任何一条找不到就报 `NO_HOST_COUNTERPART`。本窗 `errors=[]`，一条都没有。

配对是 **WINDOW 判定**（Δt=500ms），不是严格同刻配对——这些是材质/可见性这类非时间敏感属性，
按 2026-11-02 用户口径允许窗口配对。两端只有 83/61 个样本是「有 wire 可配对」的完整样本
（其余是 `unbound`：还没绑上 wire 的采样），这一点记在证据 JSON 的 `unboundSamples` 里。

### T-death 成立

两端死亡材质流里都读到 `Brave/LitCutoutUberPhantom` 与 `Brave/Internal/SinglePassOutline`；
详单 A 180 条 / B 196 条，峰值部件 A 37 / B 41。**退休读数各端只报自己那一侧**：

```
A  N5 hostRetired=1 clientRetired=0     ← host 日志里 clientRetired 是主机看对端的字段
B  N5 hostRetired=0 clientRetired=1     ← 镜像
```

所以成立的表述是「每端自己那一侧的 retired=1」，不是「同一行里两个都 1」。

### T-unjam 缺证

这一窗**没有解除黑化的分支**：主机 `key=25` 的 JAMMED 行全是 `jammed=1`，
客机从未重放 `jammed=0`；`ClearJammedMirrors` 只在换层/会话复位时触发。
按票面「缺证保持 blocked」，这条**不判通过、也不判失败**。

## 四、负载（与正确性分开记录）

```
A  n=14724  p50=6.81ms  p95=13.59ms  p99=22.36ms  max=2587ms  over50=58  over100=34
B  n=11136  p50=7.80ms  p95=16.89ms  p99=26.27ms  max=2743ms  over50=42  over100=31
```

`max` 是加载切换（两端都在开局那几帧），不是战斗帧；稳态看 p50/p95。
`capture-profile.json` 两端都是 `profile=Performance`、`closeReason=probe-close`，
十个 heavy 采集器**全部未安装**（`installed=false`、`executed` 全 0、`patches=0`），
所以这次的帧表是轻量档，没有被重采集器污染。

## 五、边界

- **不是像素验收**：读的是 `sharedMaterial.shader` 与材质参数，不是客机屏幕上的实际颜色。
- **只覆盖 Ammoconda（Bashellisk）一具**。原生的「合法黑化/禁止」清单里还有 Double Lich
  （`PreventBlackPhantom`/`ForceBlackPhantom` 两具）与布局强制类，那些需要 Bullet Hell 路线，
  本窗不含。
- **`T-unjam` 未验**，见上。
- **force 而不是骰子**：`curseMean=0 roll=-1` 说明这一窗走的是强制分支。原生随机掷骰的
  一致性不在本窗结论内（`roll=-1` 与原生 `ForceBlackPhantom || Random.value < num` 的短路一致）。

## 六、结论

#116 票面要求的「当前候选 + 独立原生双端观察 + 实际负载性能」现在都有真实读数，
`T-state`/`T-body`/`T-child`/`T-death` 四条成立，`T-unjam` 缺证。
整票是否关闭仍取决于票面的 `variant_id` 覆盖（Lich 双体与布局强制类未跑），
本轮不据此宣称整票验收。
