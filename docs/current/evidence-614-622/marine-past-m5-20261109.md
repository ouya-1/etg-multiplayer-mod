# #620 Marine Past m5 最小证据（窗口 `build/native-620-marine-m5`，已按本轮清理规则退役）

- 候选 `ace590cc`（产品与夹具同版）；runner `status=PASS` / `failure=""` / `launched=2`。
- 窗口时长：A 686.67s / B 675.56s，两端 `OBSERVER-FINAL finalized=1 teardown=ran`。

```
A  evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
   observerFinalized=1 teardown=ran snapshots=6 finalSnapshots=1
   status=NATIVE_OBSERVED_REVIEW_REQUIRED
A  MARINE-VERDICT deathFrames=134 gone=1
   clips=[belch_attack,blank,die,idle,teleport_in,teleport_out,weak_attack,weak_attack_charge]
   portal=1 fogN=29165 fogRadius=0.0..16.0 actorsMax=4 actorsHidden=1 victoryTalk=1
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status=NATIVE_OBSERVED_REVIEW_REQUIRED error=-

B  evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
   observerFinalized=1 teardown=ran snapshots=6 finalSnapshots=1
   status=NATIVE_OBSERVED_REVIEW_REQUIRED
B  MARINE-VERDICT deathFrames=0 gone=1 clips=[]
   portal=1 fogN=45184 fogRadius=0.0..16.0 actorsMax=4 actorsHidden=1 victoryTalk=1 views=41
   freeze=1 credits=1 settlement=1 timeScaleRestored=1
   status=NATIVE_OBSERVED_REVIEW_REQUIRED error=-
```

## 完整窗口可复现所需的输入

- 夹具目录 `tests/fixtures/boss-presentation-marine-past-room/`（`0912899f` 起含本轮判据修正）。
- `run.ps1 -ProductPath <候选 DLL> -Out build/native-620-marine-<新名>`。
- 需要独占游戏进程（runner 检测到任何 EtG 会拒绝启动）。
- 观察预算 `observationSeconds=600`、`postKillHoldSeconds=420`、`Seconds=900`；实测击杀在
  约 269s（A `health zero frame=11706`），结局在约 463–474s 落地。

## 判据口径

见 `docs/current/evidence-614-622/marine-past-criteria-20261109.md`：
主机读 `PastLabMarineController` 字段，客机读 PAST-SCENE 通道
（`pastSceneViews` 的 renderer 可见性 + `pastSceneShownTexts` 里死亡后首次出现的对白）。
本窗未使用 WINDOW（时间不敏感项），预登记 N=2/T=100ms。
