# #620 Marine Past m5 最小证据（窗口 `build/native-620-marine-m5`，已按本轮清理规则退役）

- runner 记录的源码提交为 `ace590cc`；产品 DLL 来源未独立核实，不据此称产品与夹具同版。保留 runner `status=PASS` / `failure=""` / `launched=2`。
- 保留的收尾日志时间：A 686.67s / B 675.56s，两端 `OBSERVER-FINAL finalized=1 teardown=ran`；这些是各自日志时钟，不是配对时间。
- 2026-11-09 独立复核：以下摘录不足以关闭第 3 项，仍为 `REVIEW_REQUIRED`。此前的 3/3 结论已撤回，原读数不改写。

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
- 旧参数：`observationSeconds=600`、`postKillHoldSeconds=420`、`Seconds=900`。上文摘录的 verdict 日志时间分别约 474s/463s，不能作跨端同刻配对。
- 更正：旧版此处的 `health zero frame=11706 / 269s` 来自 m4，不是 m5；删除该混用，不补造 m5 的击杀帧。
- 完整原始输入已退役；以上只是新窗的参数参考，不是旧窗无损复现保证。

## 判据口径

见 `docs/current/evidence-614-622/marine-past-criteria-20261109.md`：
主机读 `PastLabMarineController` 字段，客机读 PAST-SCENE 通道
（`pastSceneViews` 的 renderer 可见性 + `pastSceneShownTexts` 里死亡后首次出现的对白）。
本窗没有完成 WINDOW 或 STRICT 配对；原先列出的 N=2/T=100ms 不作为本次重核的预登记证据，不倒填旧窗口径。四具本体、对白来源、雾状态和完整结局的证明限制见上述专题。
