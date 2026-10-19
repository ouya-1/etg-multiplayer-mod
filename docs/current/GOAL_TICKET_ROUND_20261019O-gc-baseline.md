# O 轮（2026-10-19）：#23/#238 周期性整堆 GC 基线归因（只读诊断轮）

## 结论（一句话）

#238 run4 双端基线里“约每 2.4–2.5s 一次、100–135ms”的整堆 GC 单帧，是**引擎/游戏环境基线**：
产品插件 Update 只占每帧正向分配的 2.3–3.4%，其余约 26–31MB/s 来自引擎/其它脚本；测试入口
（probe/fixture/observer）静态上界 ≤1.3MB/s（典型 0.3–0.8MB/s），不可能解释该分配率。夹具 spawn 前
已有同节奏 GC、攻击/空闲 tail 同节拍、历史 40 个 run 的 ALLOC-ATTR 与 foyer 低活动负对照都支持
同一判断。**不是 #238 夹具专属问题，不是产品可窄修点**；本轮不做产品修复，#238 保持 open。

## 本轮范围与做法

- 承接 N 轮遗留问题：run4 的攻击期卡顿未定位，但双端出现与攻击无关的周期性整堆 GC 单帧
  （`maxGeneration=0`、tail 空闲段同样发生），来源未分。
- 目标：区分“夹具/观测器/测试入口开销”与“游戏/产品基线”；不改产品、不重建候选，离线证据优先，
  必要时最多 2 次短原生对照。实际只使用 **1 次**诊断跑（O1）。
- 团队分工：#A 帧表/历史 ALLOC-ATTR 盘点；#B 测试入口静态上界 + 冻结清单；#C 产品静态审计 +
  40-run ALLOC-ATTR 独立复核；#D 唯一原生 slot 的诊断跑与证据归档；Lead 合并、冻结、验收与收尾。

## 输入与冻结

- 产品候选：`local/issue4-20261019-215218725-4944d2f2/EtgMultiplayerMod.dll`
  SHA256 `9D2FA938FD1C6A6DF06CF614D953E26EF77BC7057CD262CC3C6BF88C87B11CE7`（4006400B），
  manifest `B6E56F67…`；来自 HEAD `3e11d87…`，本轮无产品源码改动（`git status -- src` 空）。
- freeze-o1（诊断跑冻结，不重建候选）：`build/chaingunner-freeze-o1-20261019-231914`
  - freeze-inputs.json `A40C544072859B2729821A4747C0BCBDF5BECAD332CE9DDA39158A6273DBFB0A`
  - freeze-inputs.md `7737EB313A177137E5D3BD0A0A6A27DE81DEA75F8C9A377570716412255B508B`
  - 9 个输入 frozenSha256=currentSha256 全 match=true（build_and_run `D2DC93E5`、runner `797CE269`、
    probe `1E6384B9`、arena `E5931765`、driver `6BABE66F`、wrapper `F797B77F`、options `F2F96069`、
    analyzer `B5643D2D`、config `A7E67B56`）；相对 v4（`3C1AAF65…`）唯一新增是启动前 env
    `ETGM_ALLOC_INTERVAL=2` 与保留 player.log/BepInEx/etgm_logs，命令与参数不变（90s/10 攻/420s）。
- 证据边界：诊断轮**不是** #238 验收基线；不改变 primary 口径（frame-times.tsv 仍是主口径）；
  不用于关闭或重开 #238。

## 证据一：run4 帧表（N 轮，离线重算）

- A 52 次 GC / 125.9s，间隔 p50 2.467s、pause p50 116.7ms（max 135.1，不含加载）；B 50 次 / 113.4s，
  间隔 p50 2.316s、pause p50 113.8ms。GC 帧三计数同时 +1（A 51/52、B 48/50）⇒ Mono/Boehm 非分代整堆回收。
- 每次回收释放 heap 均值 A 66.0MB/B 64.4MB，间隔均值 2.43/2.24s ⇒ 反推分配约 27.2/28.7MB/s；heap 平台
  351–354MB 不增长（非泄漏）。
- **fixture spawn 之前已有同节奏 GC**：A 30.71s/94.2ms、32.71s/77.2ms、34.57s/103.1ms（spawn 36.67s）；
  B 20.33s/106.5ms、21.68s/89.1ms、23.16s/94.4ms（staging 24.43s）。
- **攻击窗与空闲 tail 同节拍**：A 攻击 p50 2.506s/116.2ms vs tail 2.452s/118.1ms；B 2.354s/114.6ms vs
  2.283s/113.8ms。同帧产品 pluginFrame p50 仅 1.05/1.01ms（FRAME-SPIKE 对齐），长帧不是插件代码在跑。

## 证据二：历史 40 个 run 的 ALLOC-ATTR（产品自有仪表，离线）

- 产品源码自带分配归因（`src/EtgMultiplayerAllocAttribution.cs`，默认 10s 窗口、env `ETGM_ALLOC_INTERVAL`
  可调 0.5–60s，`LogBoth`→player.log）；build 历史 240 个日志中 80 个含 ALLOC-ATTR = 40 run × A/B，
  共 1576 原始窗口/1496 可用（A 扫 1024 个日志口径）。
- 产品 Update（`mod`）份额：A 加权 p50 **4.23%**（p90 8.95、max 11.67）；C 独立解析非加载窗
  p50 **2.62%**、p90 **20.13%**；other 分配 p50 约 **60.9–100MB/s**（不同场景/口径）。
- 相关性：GC 频率与总分配率 r=**0.686/0.823**，与 mod 份额 r=**−0.114**；mod 越高 GC 反而越稀。
- foyer 低活动负对照（`build/foyer-f1-20261019-013835`）：约 **4MB/s**、GC 20–25s 一次、pause 54–64ms、
  30s 后 0 个 >100ms 帧 ⇒ GC 由分配量/存活堆驱动，不是固定定时器。
- 反例记录：6 个 capture/floor-progression run 出现 33/1086（3.0%）mod 份额 >50% 的窗口，全部 host、
  t≈234–324s、mid 段主导，上下文为楼层切换/boss 捕捉等一次性批量；判为相位/加载归因，不推翻稳态基线。
- run4 分配负载（27.2/28.7MB/s、每帧 152/158KB）属历史**轻场景**区间（hurtmove-run85/86 仅
  10.35/10.59MB/s），其 GC 节拍仍落在历史分布上带（directboss/hurtmove 等 20 run 的 gap p50 2.0–3.0s）。

## 证据三：测试入口静态上界（B，只读审计）

- probe 每帧表写入（`tests/RealPlayProbe.cs:250-277` frame-times 行 ~1–2.5KB/帧；相机 gate 若激活
  0.26–0.52MB/s，但 run1–4 无 room-camera-gate.tsv，按 0 计）、heartbeat 1/s、chain observer 行缓冲
  ~12KB/s、enemy watcher 0.1s、driver B 每帧采样 <20KB/s：合计典型 **0.3–0.8MB/s**、最坏 **<1.3MB/s**。
- 与 run4 的 27–29MB/s 相差 20–100 倍，按 2.4–2.5s 周期折算每周期 <4%，**不可能贡献主分配**。
- env 透传与日志链已实证（调用方 env → wrapper → runner → 游戏），`player.log`/`LogOutput.log`/
  `etgm_logs/*.log` 是现有行为、无需改代码；run4 缺 player.log 是 N 轮事后人工清理所致（教训已记录）。

## 证据四：O1 诊断跑直接测量（唯一一次原生对照）

- run：`build/238-chaingunner-baseline-o1-20261019-2323`（23:22:29–23:25:08）
- wrapper 状态 `NATIVE_OBSERVED_REVIEW_REQUIRED`（成功状态，非字面 PASS）、childExit=0、
  issueClosureEligible=false、error 空；runner PASS、launched=2、residual EtG=0、remainingGamePids=[]；
  A/B 各 26/26 checks、attacks 10/10；A rootsSeen=10、B remoteReceived=140、双端 unbound=0、drops 0。
- analyzer `658763EEC2E5CD22C30FCC123B55D5A681CFE770B96C41CAE5668171C0F72EB0`，cross matched
  A 18085/18086、B 18456/18456、maxAbs 0.0005ms、overTol=0（env 未改变夹具行为）。
- ALLOC-ATTR 2s 窗口（A 61 个 win=2.0s / B 53 个）：
  - A：total **27.66MB/s**、mod **0.95MB/s（3.44%）**、other **26.71MB/s**、每帧 161.8KB、gc/min 28.8；
  - B：total **30.47MB/s**、mod **0.70MB/s（2.30%）**、other **29.77MB/s**、每帧 171.0KB、gc/min 27.73。
  - 相位 pre-phase2/attacks/tail 几乎不变：A 27.10/27.59/28.13MB/s，B 28.38/30.46/31.42MB/s
    ⇒ 攻击活动不驱动节拍。
- ALLOC-SPIKE 首次落盘（正常 quit 才 flush；历史 40 run 0 条是旧 build/强杀所致）：
  A 20 条 + SUMMARY（reason=quit，loading 398/gameplay 44，maxWallMs 1522.2，maxHeapDelta 93,155,328B）；
  B 20 条 + SUMMARY（383/42/2447.8/21,782,528B）。游戏期 GC 尖峰 wallMs **113–131ms**、engineMs
  p50 仅 **5.0ms**、heapDelta −61~−77MB（整堆）；暂停落点散布在 late/postRender/mid/pre/inRender 等
  不同 probe 相位区间（C 独立解析：A late9/postRender7/preRender1/mid1/inRender1，B postRender14/
  inRender2/preRender1/late1）⇒ 是 GC 停在哪段探测区间的问题，不是 probe 代码分配触发 GC。
- C 独立复核（排除首窗加载窗与 spawn 异常窗）：A gameplay 61 窗/124s，mod **0.98MB/s（3.54%）**、
  other 26.74、total 27.72；B 54 窗/110s，mod **0.72MB/s（2.35%）**、other 29.77、total 30.49；
  GC 回收率与总率自洽（A 58.4MB/2.11s≈27.7 vs 27.72MB/s；B 73.2MB/2.37s≈30.9 vs 30.49MB/s），
  tail 仍同形（A t>90 20 次 gap 2.07s/pause 114.0ms；B 14 次 2.36s/117.2ms）。
- 与 run4 帧表反推对照：A total 27.66 vs 27.2–28.7MB/s、间隔 2.11 vs 2.47s、pause 113.5 vs 116.7ms；
  B 30.47 vs 28.7、2.37 vs 2.32s、117.7 vs 113.8ms；B 独立解析与 A 差 ≤3%（mod）/≤2%（other）。
- 边界（C 发现并剔除）：fixture spawn/资源加载有一次性别 1.2–1.3s 阻塞（A t=37.19 wall 1244.0ms、
  heapDelta +93.2MB、late 1236.7ms；B t=26.10 wall 1291.3ms、heapDelta +20.8MB），落在 other/postUpd
  桶、紧邻 CHAINGUNNER-DISCOVERY/SPAWN，是 setup 阶段 probe/fixture 侧阻塞与分配，**不是 GC、不是产品**；
  已从 GC/聚合统计中剔除，记录为边界而不是攻击期卡顿。
- 日志归档：`<run>/logs/` 6 个文件（A/B player.log、BepInEx/LogOutput.log、etgm_pid*.log），
  已设只读锁；汇总 `<run>/238-o1-diagnostic-summary-d.md`
  `853E9D50EB47A4167790412A5DAC982DBE6DFD4ADE16C9967A78AA98AC583BFE`。

## 判定

1. 周期整堆 GC（~2.4s、100–135ms、27–31MB/s 分配）是**引擎/环境基线**，与 #238 甩链夹具、
   ChainGunner observer、probe 每帧写入均无因果关系；产品插件 Update 仅 2.3–3.4%，不是窄修点。
2. 因此本轮**不做 T7 产品修复**，不新增 fixture-off/observer-off 对照（O1 直接测量已闭环 chain 入口归因）；
   诊断轮不改变 #238 的四项验收结论。
3. 环境口径（供 #23 弹幕性能票复用）：本机 ETG/Mono Boehm 为非分代整堆回收，GC 由分配量/存活堆驱动；
   轻场景约 10MB/s、GC 20–25s 一次、pause 55–65ms；重场景约 27–31MB/s、GC 2.1–2.5s 一次、
   pause 110–135ms，且可落在任意帧相位。**性能测量必须把 GC 帧单列**（run4 主口径已如此），
   不得把环境 GC 停顿当作弹幕/网络回归，也不得用降低弹丸/特效的方式“消除”。
4. #238 保持 open：live 场景“450+250+250 三连”与客机运动跟随/甩链肢体动画仍未覆盖；本轮只关闭了
   “周期性 GC 是否夹具专属/产品可修”这一性能归因问题。

## 清理记录

- build：O1 run 85MB → 保留证据（logs 7MB、d-analysis 1MB、analysis/case-result/frame-times/realplay 等）
  后删除 native 游戏副本 62MB、formal-save-backup 及中间副本；清理后约 10MB。freeze-o1 1MB 保留（身份）。
- run4/N 轮基线目录 12MB 保留；旧非 V1–V47 产物按规则可直接删除，未扩大范围。
- local/：本轮新增分析/回执（238-o-a/b/c、238-20261019N-d）为轻量文本，保留；未用 prune_local 删除目录。
- 未清理项：run4 的 player.log 已在 N 轮被删（历史教训，不重造）；历史其它 run 的 player.log 属旧证据，
  不在本轮清理范围。

## 产物与身份

| 产物 | 路径 / SHA256 |
| --- | --- |
| freeze-o1 | `build/chaingunner-freeze-o1-20261019-231914`（json A40C5440…、md 7737EB31…） |
| O1 run | `build/238-chaingunner-baseline-o1-20261019-2323` |
| case-result | `7996012AC101912B2A26BD6AC2391EA2BBA18A6F4BDF6BEC9A13987D7338E15C` |
| native/result | `D45CBB3ED7BC1E7CB6888D8DDF11B88F1251897406ED2D3F0AA4475D3F3A2D09` |
| frame-times A/B | `BFB5E6B7248804A4E999FBDFF67AA8616D4E24B34FF282C4A6473617BAFC1A73` / `31A1E4EDD2749165CAD494639F5E6C61AFBEC7787EC3EEB365F4B2BF9C92C3C2` |
| O1 summary（D） | `853E9D50EB47A4167790412A5DAC982DBE6DFD4ADE16C9967A78AA98AC583BFE` |
| A 证据 | `local/238-o-a/allocattr-scan.md` 9508AF2D…、scan.md 069F02DC…、o1-alloc.json B25421DE… |
| B 证据 | `local/238-o-b/harness-audit.md` 10988BCD…、o1-verify.md 69961AF5… |
| C 证据 | `local/238-o-c/product-alloc-audit.md`、`allocattr-verify.md`（含 40-run 独立复核） |
| 冻结清单 | `build/chaingunner-freeze-o1-20261019-231914/freeze-inputs.json` A40C5440… |

Gitea：#238 记录本轮归因结论并保持 open；#23 记录环境 GC 基线口径。提交：refs #238。
