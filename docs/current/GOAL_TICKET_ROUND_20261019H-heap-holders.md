# 2026-10-19H 客机每层分配的来源：postUpd + render，不是对象泄漏（五层 A/B）

## 1. 身份与命令

- 产品候选 **`5497AA6980389667539EC3B73E17279F53271A7FD65D5EE57E2FF47928F75DF7`**（未改产品；本轮只改夹具加普查）。
- 代码 head：`0655466` + 本轮夹具提交。
- 基线（含普查）：`flowrun-20261019-0945`，命令同下、无环境开关，两端 `PROGRESSION PASS floors=5 departures=4`（A 874.29 / B 864.28）。
- A/B（关掉逐颗复制弹丸）：`flowrun-20261019-1010`，命令同下但先 `$env:ETGM_REPLICA_OFF='1'`；
  该轮 floor1–4 全部 `PROGRESSION-FLOOR passed=True`，floor4 出层走路超时（`Connector_SpookyCatacomb_002`）未到 PASS，
  只取已完成的楼层窗口；开关确已生效：客户端 diag `rp=0`（基线同轮 `rp` 峰值 573）。

```
& ./tests/test_floor_progression_native.ps1 -ProductPath ./build/EtgMultiplayerMod.dll -Out build/flowrun-20261019-0945 -Floors 5 -Seconds 180
```

- 方法一：夹具新增 `HEAP-COMPOSITION` 逐层普查（enter/leave/pass 各一次，非逐帧）：
  `GC.GetTotalMemory(false)` + 全部 GameObject、`EtgmEnemy_*`、`Etgm*` 辅助体、`Projectile` 及其 `Etgm*`、
  `AIActor`、`Renderer`、`tk2dSpriteAnimator` 计数；普查自身分配记在 `scanKB`（88–304 KB，可忽略）。
- 方法二：直接读产品已有的 `ALLOC-ATTR` 10 s 窗口（`BepInEx/LogOutput.log`），按层窗口积分得到每层各阶段分配。

## 2. 对象数量：跨层基本不变（没有 GameObject 泄漏）

| 采样 | 主机 objects / renderers / animators | 客机 objects / renderers / animators | 客机 replicaEnemies |
| --- | --- | --- | --- |
| start | 1273 / 632 / 92 | 1110 / 520 / 61 | 0 |
| enter f1 | 3899 / 973 / 328 | 3935 / 995 / 336 | 4 |
| enter f2 | 3943 / 1090 / 342 | 3947 / 1088 / 344 | 2 |
| enter f3 | 4080 / 1146 / 419 | 4072 / 1144 / 424 | 2 |
| enter f4 | 3953 / 1030 / 304 | 3953 / 1028 / 307 | 2 |
| enter f5 | 4394 / 1325 / 470 | 4375 / 1315 / 468 | 1 |

- 四层之间对象数只在 ±5% 内波动，且随层数**不增**；客机复制体敌人 4→2→2→2→1。
  ⇒ 上一轮推测的"对象没释放"**不成立**（已验证）。heap 在进层时刻只 +45～90 MB/层（主 389→440→477→488→534，
  客机 340→432→483→501→542）——之前"每层 +300～400 MB"是**窗口内 heap 峰值**的增长，口径要区分。

## 3. 分配来源：客机多出来的是 postUpd 与 render 两段，插件自己 Update 反而更低

每层 `ALLOC-ATTR` 积分（GB；`mod`=插件 Update，`postUpd`=Update→LateUpdate，`render`=LateUpdate→下一帧）：

| 轮 | 层 | 端 | total | mod | postUpd | render |
| --- | --- | --- | --- | --- | --- | --- |
| 0945 基线 | 1 | A | 16.0 | 0.3 | 11.3 | 4.2 |
| 0945 基线 | 1 | B | 29.2 | 0.2 | 20.3 | 8.4 |
| 0945 基线 | 2 | A | 22.6 | 3.0 | 16.0 | 0.5 |
| 0945 基线 | 2 | B | 40.0 | 2.3 | 25.9 | 9.5 |
| 0945 基线 | 3 | A | 23.7 | 0.7 | 21.9 | 0.5 |
| 0945 基线 | 3 | B | 39.8 | 0.5 | 30.0 | 8.8 |
| 0945 基线 | 4 | A | 31.5 | 0.6 | 29.9 | 0.4 |
| 0945 基线 | 4 | B | 52.2 | 0.4 | 42.4 | 9.0 |
| 1010 无弹丸 | 2 | A | 36.3 | 2.4 | 15.0 | 0.5 |
| 1010 无弹丸 | 2 | B | 93.7 | 4.0 | 30.5 | 8.3 |
| 1010 无弹丸 | 3 | A | 56.7 | 0.7 | 27.1 | 0.4 |
| 1010 无弹丸 | 3 | B | 95.5 | 0.6 | 37.7 | 6.3 |

- **客机插件 Update（`mod`）不比主机高**（0.2～0.6 GB/层，主机 0.3～3.0）⇒ 不是我们的复制逻辑在 Update 里分配。
- **客机 render 段稳定 6～9.5 GB/层，主机第 2 层起因加载结束掉到 0.4～0.5 GB/层**——同一窗口内相差 13～20 倍。
- **关掉逐颗复制弹丸后这一差距仍在**（1010 第 2/3 层客机 render 8.3 / 6.3 GB vs 主机 0.5 / 0.4 GB）。
  ⇒ 弹丸对象不是客机 render 段分配的主因（已验证，floor2–3；floor1 与 floor4 因窗口/失败不可比）。

**口径警告（很重要）**：`ALLOC-ATTR` 记的是每帧净堆增长，按 10 s 窗口汇总，GC 负帧被截断为 0。
本轮两端各约 500 个 GC 帧（占 0.9% / 1.0%）被截掉，单帧可释放几百 MB，所以表里的 GB 数字是"正增长累计"，
**不是真实分配量、绝对值不可引用**；两端截断方式相同，跨端比较的方向可用，量级不可用。

## 4. 结论

1. 客机没有 GameObject 泄漏；跨层对象数不增（已验证）。
2. 客机每层的额外正增长集中在 `postUpd`（我们 Update 之后的其它 MonoBehaviour/物理/协程）与 `render`
   （LateUpdate→下一帧，引擎预渲染/渲染），插件自身 Update 不是来源（0945/1010 两轮同向；指示性，受上面的口径限制）。
3. **#244（批量绘制弹丸）不足以解释这部分**：关掉弹丸对象后客机 render 段在同口径下仍是主机的 13～17 倍
   （floor2–3；floor1/4 窗口不可比）。结论方向是"弹丸不是主因"，但还需 `NO_RENDER`/`TeammateCapture off` 复核后才算定案。
   所以下一步不该先做批量绘制，而要先定位 render 段里到底是谁在增长。
4. 本轮同时否掉"对象没释放"的假设，并把"每层 +300～400 MB"修正为窗口峰值增长，进层时刻只有 +45～90 MB/层（已验证）。

## 5. 未验证 / 下一步

- render 段内部分配的具体调用者未定位。候选：客机侧队友/敌人可视化复制（幽灵体、血条、精灵刷新）、
  引擎动态合批/sprite 系统、双层窗口渲染。需要一次只改一个变量的 A/B：
  1）`-TeammateCapture off`（wrapper 自带开关）五层；
  2）`ETGM_REPLICA_NO_RENDER=1`（弹丸 Renderer 关，确认非弹丸渲染）；
  3）必要时给 `LateUpdate→onPreRender` 之间加更细的探针（现有 `preRenderKB/f`/`inRenderKB/f` 已显示
     `inRender≈0`，分配集中在 `preRender`，即 `Camera.onPreRender` 之前）。
- 五层跑测仍不稳定：本轮 1000 轮两端各出现一次长冻结（A 90 s 心跳停、B 52 s 卡帧），1010 轮 floor4 走路超时；
  这些是夹具/环境问题，不是产品结论，但它们会吃掉 1080 s 预算，需要单独看是否放宽 runner timeout。

## 6. 证据

- `build/flowrun-20261019-0945`（普查五层 PASS）、`build/flowrun-20261019-1010`（无弹丸 A/B，floor1–4 已过、floor4 出层超时）。
- 脚本：`local/census_report.py`（普查 + 每层分配）、`local/alloc_per_floor.py`（每层分配，容量口径 MB）。
- 夹具改动：`tests/RealPlayFloorProgressionInstance.cs` 的 `LogHeapComposition`（只在 enter/leave/pass 调用）。
