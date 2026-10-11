---

### F.161 第 14–15 轮收口（2026-09-21）：3 档转绿 + 用户两条 bug 实证消除 + 7 个离线门全绿；4 处红在案

**取号说明**：落笔前 grep 全文，最大号已是 **F.160**（F.151/F.152 各有一处重号，属历史轮次并行写入，本条第 3 次说明此现象，不回改旧号）。

**构建/冻结**：第 15 轮开工三采全等 —— `src` 摘要 `8f742c0fb2118fcf`（最后写盘 01:51:12 `EtgMultiplayerProjectiles.cs`）、`tests` 摘要 `02af8735ceb00f68`（最后写盘 02:58:34 `FourPlayerMineCartScenario.cs`）；`build_and_run.ps1 -DeployOnly` ⇒ `BUILD-OK DEPLOYED-NOT-STARTED`（只编插件）；产物 md5 `2cbf13cc35bf052ffc9d75294bd9900e`、sha256 `a1e83a5f0fd4bcfe798ac68fd530b31d1e8b9da466e50f61ad5b3bd348c27289`；`R4BinaryProbe` ⇒ `protocol=64 recovery=6 opsAccepted=True requestAccepted=True`；候选 `build/candidates/r8-a1e83a5f0fd4-p64-d6337e.json`（inputs=264），**所有跑都带 `-CandidateProfile`**。

**顺带修掉一个 build 工具真缺陷**：`build/make_candidate.ps1` 原来**硬编码 `recovery = 5`**，与产物实际 `recovery=6` 不符（会让 profile 错描述产物）⇒ 已改为从 `src/EtgMultiplayerRecoveryState.cs` 的 `RecoveryFormat` 解析（与 `_r8_make_profile.py` 同口径）；属 build/ 工具，未碰 src/tests。

**✅ 转绿（第 14 轮那四类「夹具 oracle / 漏测量」红全部消失）**
- `twins` 召唤 `runId=20260921-030728-137`：四端 **0 失败**（A 23/23、B/C/D 20/20）；`TWINS-CONTACT-STRUCTURE clients=0/0 damage=0`（**结构面只判非主机列**）；4 条 `TWINS-CONTACT-STRUCTURE-HOST-PAIRING … subscribers=3/1 … verdict=steady-contract`（**主机侧原生合法 0 不再误报 INVALID**，根因 `decompiled/AIActor.cs:2128-2131` + `decompiled/BulletBroRepositionBehavior.cs:89-91`）；窗口门改「时长+样本」已生效（`TWINS-FRAMES … sampledMs=20375`）。
- `twins-arena` `runId=20260921-030818-752`：四端 **0 失败**（A 39/39、B/C/D 36/36）；`ARENA-PROOF ×4`（roomMatch=1 placedGuidCount=2 bossActors=2 bossIsBoss=2 intro=1 card=1 bar=1 boardings=1 inRoom=1）+ `BOSSCASE-PLATEAU-PASS ×3`。
- `cart` `runId=20260921-031034-913`：A 99/99、B 93/93、C/D 89/89 **全 0 失败**；3 条 `VERIFIED cart`（一车一身份 key=998685691、三人满油门不动、让座给最早乘员）。
- **7 个离线门（部署后重跑）**：SHOTS-GATE **46/0**、BOSSCASE-GATES **50/0**（含 twins-host-pairing 新例）、R4_CONTRACT_FAILURES **0 / cases=49**、opcode **declared=136 values=117 reachable=117 unreachable=0**、aliveset **25/25**、trap **10/0**、env-vis **16/0**。

**✅ 用户报的两条 bug 有新实证**
- **冰面/水地面四端不一致**：`gorgun-arena` `runId=20260921-030432-124` 的 `[room-pres]` 行 **`caustic=0.500,0.500,0.500` 与 `quad=FG_Reflection` 四端逐字相等**，`refl=1 helper=1 boss=1 fail=0` 一致（`src=host/client` 按端不同，属允许）。
- **毒液第 4 轮计数**（同 `gorgun-arena`）：四端 `:obd0 :glp0 :erm0 :sk0/0 :gmm0 :gko0 :gdu0`，digest `cells=0/00000000[raw… m1 MeduziPoisonGoop=…]`；`skip(:sk)=dup+exp+gl+gmm+gko=0` **自洽 ✅**（`:glp>0` 那条因本跑无突发不适用）。

**R1/R3 框架（硬要求）**：随机时刻四窗口截图目录 `build/visual/visual-20260921-030514-696`（前缀 `r15`，含每端裁剪与全景）；**先判读全景 ⇒ 四窗口 2×2 完整可见、无前台遮挡**；加载画面帧四端**同一张图/同一文字/同一布局**，Gorgun 激战帧**四端 HUD 齐、boss 血条同名（蛇发女怪）、同一房间同型红弹幕**。帧时：**无任何端 p95>50ms**（非主机 ~16–35ms vs 主机 ~8–12ms，已知形态）；`max` 两处**非裁判读数**在案（gorgun-arena B `maxMs=55174.36`（55s 单帧）、twins/cart/environment 三端 1.7–2.1s 长帧，均与载入/场景切换同址，未触发 p95 门）。**本轮零重跑**（未为求绿重跑任何档）。

**❌ 在案红（已派第 16 轮）**
1. `environment` `runId=20260921-031124-716`：四端各 1 条 `FAIL every process resolves the requested breakable` + 具名门 `ENVIRONMENT-TSV-MISSING A wrote no environment.tsv`（A `lastResult=PASS break target published | FAIL … | EXIT_REQUESTED`）⇒ 上轮把 `Break()` 排到四端解析 barrier 之后**未解决**。
2. `shots` `runId=20260921-031321-223`：**6 门**（`charge:charge-shot`/`charge:railgun RED(dim-replica) shared=1 moving=1`、`secondary:in-flight`×3/`secondary:on-death`×2 `RED(stale-replica)`、`summon:bee RED(offscreen-window)`、`stage 4 slot 3: A wrote 0 receiver rows`）；**新口径已生效**（Super Soaker 转 GREEN，`charge-shot` 不再被洗成「相机没看见」而报 `presented=0` 类产品红）。
3. `gorgun-arena` `runId=20260921-030432-124`：`GATE :: A did not write bosscase-frames.tsv` + `FAIL gorgun-arena: every end must stay alive on health refills alone, with armour pinned to 0 (alive 0/1 …)` + `gorgun-dead` barrier 未达成（`connections=1/2`）。
4. `altboss` `runId=20260921-031447-865`：新门 `BOSS-DPSCAP-NOT-RUN A did not write boss-dpscap.tsv`；B 端 `ALT-BOSS-STUTTER-SESSION-LOST role=B died=0 peers=0 remotes=0`（**新记账口径正确生效 ✅**）；帧时表 4 行 + 汇总（`worstP95Ms=18.633`）。
5. 前置门 `T06-01` `runId=r1-20260921-030100-850`（**独占跑**）：A/C/D `infra=PASS product=PASS`（85/85、87/87、86/86），**B `infra=PASS product=FAIL`（84 checks / 2）**：`PRODUCT-FAIL the poison victim really died and left a corpse on B ([status=1 corpse=0 corpseTint=none goopCells=32])` 与 `… the poison-death's corpse carries the same death tint on every end on B (mine=[status=1 corpse=0 corpseTint=none goopCells=32] host=[status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=418] delta=-1.00)` ⇒ **中毒死亡「墓碑 + 染色」在 B 端未到位**（第 13 轮同类红在 C 端、已修；本轮换到 B ⇒ 漏端路径仍在）。另存 `R1-ENV-VIS-FAIL`（`ENV-VIS-CROSS-END-FAIL kinds=cart,turret,trap`、`ENV-VIS-NOT-RUN`）与 `PHASE-DEGRADED gunbermuncher/simpleturret`。

**仍无法验（在案原因）**：goop `:glp>0`（本跑无突发，夹具未制造 burst）、goop id 跨度行 `… settle markers for ids <a>..<b> …`（无 settle-marker/回放场景，全部实跑 0 命中）、`applied ≥ 0.9×stamp` / `bparts ≤400` / `supersedes≈0` / `baseline verified`（未跑到 baseline/journal 重放路径）、陷阱弹丸 1+3 重放关系式（无 `[env-vis trap]` 行）、毒液第二段（B 端未活到 boss 死）、矿车有人/双子剪影**定向截图**（本轮只开一次截图专跑，给了 gorgun-arena）。

**遗留**：第 16 轮修 1–5；`F.13/F.14`（中毒死亡：墓碑与死亡染色）**未收口**，runId 与两条原文在案。
