# Issue #14 全玩家可见同步验收缺口矩阵

- 生成日期：2026-10-12；本轮审查与加固：2026-10-13
- 受审源基线：`23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（= origin/main，0/0 ahead-behind）
- 关联 Issue：[#14 范围清单：全量可见机制与证据分母](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/14)
- 关联评论：#14 comment 267（本轮范围与验收）、#4 comment 261（本轮协调规则与开工范围）
- 检查器：`tools/audit_player_visible_sync.ps1`
- 正负控测试：`tests/test_audit_player_visible_sync.ps1`

### 本次核验回执（可独立复算）

| 项 | 值 |
|---|---|
| 检查器 SHA256 | `6E9D135467F6C62C4DE9F48AB12AC9ADF9AB051BBB21C95F83308640BB0FB05F`（57,632 字节） |
| 正负控测试 SHA256 | `D45A5C63CF944937613BC4D9AF88E8CF744CD3E33688422806C8E38426D2B59E`（88,620 字节） |
| 证据身份表 SHA256 | `DDD75BCFCA26C0239E996C51C5734A34A86E27F7F6125CAD5D111A6CAC3F60A3`（`local/issue14/identity.json`，2,623 字节，23 个文件） |
| 正负控结果 | `PASS=51 FAIL=0`（退出码 0）；真实矩阵判 `NON-PASS`（结构 VALID、绑定全绿、29/29 行未闭环）；合成完整证据合同判 `PASS`（8 行闭环） |
| 临时目录清理 | 本轮 `before=226004 after=0 deleted=226004`；回收动作 39 次（测试体内 8 项 before=41 after=0，`finally` 本段 before=225963 after=0）；总账 40 项全额交代（CLEAN=38 BLOCKED=0 无需动作=2）。另一次性清算早先**被中断失败运行**的遗留：68 个目录 593,508 字节 + 2 条悬空链接（非递归摘链，未穿透目标），清后 `REMAIN=0` |

**本矩阵文件自身的 SHA256 不写进本文件**——把自身哈希写进自身，会立刻让该哈希失效（写文档→哈希变→再写→再变，无限追赶）。它的身份由本文件之外的交付回执登记。

**受审源基线的语义**：`sourceIdentity.headCommit` 指向**被审定的那份产品源码快照**，不要求等于执行时 HEAD（提交本矩阵/本测试本身就会推进 HEAD）。调用方可用 `-ExpectedHead` 显式冻结该基线；未给定时检查器退而核实该提交在仓库中真实存在（`git cat-file -e`），并把它记为「未冻结」。执行时 HEAD 单独记录，仅供参考。

## 本文件是什么，不是什么

**是**：一份可机读、可被离线检查器逐行证伪的缺口台账。它记录每个玩家可见机制当前**真实**的入口、权威、复制、恢复与表现链路，以及**还缺什么**。

**不是**：完成率报告。历史审核的 83 项只是夹具（fixture）；旧观察计数
`644550`、`379556`、`1353035`、`86358`、`168862` 属于不同类别、可能互相重叠，
**它们不是机制数量，也不是任何完成比例的分母**。

**完整分母仍然未知。** 本文件在任何位置都不给出百分比，因为给出百分比就等于承认
我们知道分母——而我们不知道。下面每组的「组内已登记机制数」只表示本矩阵登记了几行，
不表示该组只有这么多机制，更不表示其余机制已完成。

## 源码身份（本矩阵所有证据只在此身份下成立）

| 项 | 值 | 性质 |
|---|---|---|
| HEAD / origin/main | `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076` | 已核对一致 |
| 现役插件（build 与 BepInEx/plugins 字节级同一） | `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293` | **未接受候选** |
| 最近已接受原生检查点 | `V47` | 已接受 |
| 最新发行包 | `81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683` | 内含 DLL 3,739,648 字节 ≠ 现役 3,824,640 字节 |

三点必须说清：

1. 现役插件是**未接受候选**，不是 V47。任何"跑过就算过"的推论都不成立。
2. 现役二进制比最新发行包更新，且**不包含工作区未提交的 src 改动**。源码改动与运行二进制是否对齐，属另案。
3. 矩阵中凡标 `unverified` 的行，其证据**不**来自一次真实四端会话——因为没有这样一次会话被记录在案。

## 缺口分类定义

| gapClass | 含义 |
|---|---|
| `implementation-missing` | 产品源码里**没有**这条入口/这条语义，不是没测。 |
| `test-missing` | 产品实现存在且有代表性离线回归，但覆盖不到原生/特殊分支。 |
| `input-retired` | 曾经用于验证的输入已被授权清理，**无法原样重放**，因此**不能据它证明当前实现**。注意它**不表示历史结论作废**——历史结论按当时的源码身份仍然有效，只是不能给当前实现背书。 |
| `unverified` | 实现存在、也有离线证据，但**缺原生或真实四端证据**，因此未获验收。 |

`status` 取值：`not-started` / `implemented-offline` / `needs-investigation` / `verified-native` / `verified-live` / `unknown`。

`needs-investigation`（待调查）的含义：这一行原先写的是**否定性结论**（如「没有入口」「零实现」「没有拦截点」），但该否定性结论**未经机制链证据查证**。它既不算实现缺失，也不算已实现——只能记为待调查。它**不在**检查器的已闭环集合里，因此永远计入未闭环。本轮把三行（Phantom、复合特效、独立拥有者清单）从旧的 `implementation-missing` 降级到这里。

检查器硬规则（结构 / 绑定 / 机制验收三档分开判）：

- `input-retired`、`implementation-missing` 永不接受 `verified-*`。
- 声称 `verified-native` / `verified-live` 必须给出 `evidence.nativePoint`（**必须真实可解析**，不许写 `none`/`unknown`）、`evidence.nativeArtifactSha256` 与 `evidence.nativeArtifactPath`，且该路径实物哈希必须等于声明值。
- 多个证据点必须显式声明 `primaryEvidencePath`，且它必须是 `evidence.points` 之一；`evidence.sourceHash` 必须等于该主证据文件的真实 SHA256，其余证据点由完整身份表逐个背书（禁止「任一匹配即过」的 OR 逻辑）。
- `sourceIdentity.candidatePluginPath` 必填，候选身份必须绑定到该路径的实物；部署身份用 `deployedPluginPath` + `deployedPluginSha256` 另记，二者不得互相顶替。
- 机制验收只认 `verified-native` / `verified-live`：源码文件存在、哈希对得上，都只说明「引用绑对了」，不说明「行为被证明了」。

本矩阵当前**没有任何一行**是 `verified-native` 或 `verified-live`——这是诚实状态，不是遗漏。因此本矩阵的机制验收结论必然是 `NON-PASS`，且**不允许**为了凑 `exit 0` 而改动这一结论。

---

## 机读矩阵

```json
{
  "schema": "etgm-issue14-acceptance-matrix",
  "version": 1,
  "generatedFor": "gitea#14",
  "headRef": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076",
  "denominator": "unknown",
  "denominatorNote": "完整分母未知。83 项为历史夹具；644550/379556/1353035/86358/168862 是不同类别的旧观察计数，可能重叠，不可相加，不作为分母。",
  "sourceIdentity": {
    "headCommit": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076",
    "candidatePluginPath": "build/EtgMultiplayerMod.dll",
    "candidatePluginSha256": "0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293",
    "candidateAccepted": false,
    "deployedPluginPath": "G:\\SteamLibrary\\steamapps\\common\\Enter the Gungeon\\BepInEx\\plugins\\EtgMultiplayerMod.dll",
    "deployedPluginSha256": "0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293",
    "lastAcceptedNative": "V47",
    "releaseBundleSha256": "81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683",
    "candidateIdentityNote": "候选=build 产物（未部署语义）；部署=父游戏目录现役插件。两者本轮字节级相同（同 SHA256、3824640 字节；build 产出后 13 秒复制到父目录），但**身份链分开记录**，任一方变化都必须各自重算，不许互相顶替。repo 内 multiplayer_mod\\BepInEx\\plugins\\ 不存在该 DLL，上轮「repo 内任一匹配即过」因此是错的。"
  },
  "rows": [
    {
      "id": "authority-events::projectile-reflection-handoff",
      "group": "authority-events",
      "visible": "客户端开枪打到敌人后，弹丸被反射/被夺走时，所有权转移在四端看到同一颗弹丸的同一归属，不出现两个玩家同时「拥有」同一发弹丸。",
      "entry": "src/EtgMultiplayerProjectileReflectionHandoff.cs:239",
      "nativeMeta": "src/EtgMultiplayerProjectileReflectionNative.cs:38",
      "authority": "src/EtgMultiplayerProjectileReflectionHandoff.cs:287",
      "copy": "src/EtgMultiplayerProjectileReflectionDelivery.cs:9",
      "recovery": "src/EtgMultiplayerProjectileReflectionHandoff.cs:245",
      "presentation": "src/EtgMultiplayerProjectileReflectionReplicas.cs:1",
      "evidence": {
        "points": [
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:245",
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:314"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerProjectileReflectionHandoff.cs",
        "sourceHash": "4988E24867A1925B2DE78D93888CAAC68A9674B3EDBD5F7708599F9D0979372C",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "严格说不是「只缺证据」：离线契约覆盖了 lease 版本推进与 stale 命名空间拒绝（`Handoff.cs` 为 Unity-free 纯逻辑），但出站授权只是链路的一半——入站 Request/Grant 的实际解析与执行、以及原生父调用者接入点尚未确证落地，同时也没有一次真实四端会话记录「原生回调返回后客户端与服务端看到同一归属」。因此本行同时含实现缺口与原生验收缺口，不得简化为「实现已完成」。"
    },
    {
      "id": "authority-events::goop-step-authority",
      "group": "authority-events",
      "visible": "玩家把可燃污渍点着/被电到时，四端看到的燃烧与导电范围一致，不出现某端火在烧另一端没烧。",
      "entry": "src/EtgMultiplayerGoop.cs:688",
      "nativeMeta": "src/EtgMultiplayerGoopNativeAdapter.cs:140",
      "authority": "src/EtgMultiplayerGoopNativeAdapter.cs:411",
      "copy": "src/EtgMultiplayerGoopWire.cs:902",
      "recovery": "src/EtgMultiplayerGoopBaseline.cs:1",
      "presentation": "src/EtgMultiplayerGoop.cs:586",
      "evidence": {
        "points": [
          "src/EtgMultiplayerGoopNativeAdapter.cs:152",
          "src/EtgMultiplayerGoopNativeAdapter.cs:153"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerGoopNativeAdapter.cs",
        "sourceHash": "FD2B674461C495E6B65A8FFC67025A6B2D5826EC0416D6BBBAEF657C3C4EEB03",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "原生透镜已读 IsOnFire/IsElectrified 等字段，但没有原生证据证明「点火触发点」与「持续伤害结算」在权威端只发生一次。缺原生时序证据。"
    },
    {
      "id": "authority-events::event-delivery-dedup",
      "group": "authority-events",
      "visible": "同一事件被重复投递时，玩家只看到一次效果（例如只响一次爆炸、只掉一次物品）。",
      "entry": "src/EtgMultiplayerReliableStream.cs:1",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerTransactionLedger.cs:1",
      "copy": "src/EtgMultiplayerReliableStream.cs:1",
      "recovery": "src/EtgMultiplayerTombstoneLedger.cs:1",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerTransactionLedger.cs:1",
          "src/EtgMultiplayerTombstoneLedger.cs:1"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerTransactionLedger.cs",
        "sourceHash": "9E8C8D5725494D8236EBB9F1348A017BC6EE1439350A1E74C1E1991256FA2B38",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "去重账本存在，但每个机制的「谁是权威生产者」语义未被逐机制验证。通用 ACK 不能代替机制级权威语义（#6 原文要求）。"
    },
    {
      "id": "authority-events::terminal-ack-scope",
      "group": "authority-events",
      "visible": "玩家做出一个动作后，界面上的结果（伤害数字、掉落、门开）在四端收敛到同一终态，不会某端一直转圈。",
      "entry": "src/EtgMultiplayerNpcRewardReceipt.cs:1",
      "nativeMeta": "none",
      "authority": "src/NpcTradeLedger.cs:305",
      "copy": "src/NpcTradeWire.cs:10",
      "recovery": "unknown",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/NpcTradeLedger.cs:305",
          "src/NpcTradeLedger.cs:311"
        ],
        "primaryEvidencePath": "src/NpcTradeLedger.cs",
        "sourceHash": "32C54AC932AB225D7A7F18718070C9708F2885410A77A79B22D1B383D9896F6A",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "终态回执只对 NPC 交易路径有强制（CommitClaim/Acknowledge 必须有主）。其余机制的终态闭环缺逐机制回归。"
    },
    {
      "id": "recovery-namespace::baseline-namespace-identity",
      "group": "recovery-namespace",
      "visible": "断线重连后玩家回到的是同一局同一层的同一进度，不会拿到上一局的存档状态。",
      "entry": "src/EtgMultiplayerRecoveryReadiness.cs:47",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerRecoveryReadiness.cs:68",
      "copy": "src/EtgMultiplayerRecoveryJournal.cs:12",
      "recovery": "src/EtgMultiplayerRecoveryReadiness.cs:16",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerRecoveryReadiness.cs:68",
          "src/EtgMultiplayerRecoveryReadiness.cs:75"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerRecoveryReadiness.cs",
        "sourceHash": "B62A353D8AD601E14E667AA5A7BFE6825B0E668956662D8CF36F374812467CEE",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "SameNamespace/SameDescriptor 两级命名空间比较已实现，但实例/世界/连接代次的交叉组合组合矩阵没有回归覆盖。"
    },
    {
      "id": "recovery-namespace::domain-barrier",
      "group": "recovery-namespace",
      "visible": "恢复期间玩家不能操作，直到所有必须域都报完成；不会出现「一半物品已恢复、一半还是空的」就放人进门。",
      "entry": "src/EtgMultiplayerRecoveryReadiness.cs:93",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerRecoveryReadiness.cs:147",
      "copy": "unknown",
      "recovery": "src/EtgMultiplayerRecoveryReadiness.cs:103",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerRecoveryReadiness.cs:112",
          "src/EtgMultiplayerRecoveryReadiness.cs:117"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerRecoveryReadiness.cs",
        "sourceHash": "B62A353D8AD601E14E667AA5A7BFE6825B0E668956662D8CF36F374812467CEE",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "屏障本身不假设「按玩家数或计时器算完成」（源码注释明说），但只注册了 recovery-handshake 一个 provider；inventory/income/goop/effects/life 的 provider 是否全部接上未见证据。"
    },
    {
      "id": "recovery-namespace::stale-identity-rejection",
      "group": "recovery-namespace",
      "visible": "上一局的迟到消息不会在重连后的新局里生效（不会突然多出一件上个世界的道具）。",
      "entry": "src/EtgMultiplayerRecoveryCompletion.cs:48",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerRecoveryCommit.cs:142",
      "copy": "unknown",
      "recovery": "src/EtgMultiplayerRecoveryState.cs:49",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerRecoveryCompletion.cs:48",
          "src/EtgMultiplayerRecoveryCommit.cs:68"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerRecoveryCompletion.cs",
        "sourceHash": "C6A3A69F14558CB9E78C7B49CB6D86AA6C720520008D6E55D7BEB9A4ECCBC7D5",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "跨代迟到（late arrival across generation）与分区后再合并的时序没有回归；换层中途重入未覆盖。"
    },
    {
      "id": "clock-and-budget::frame-budget-accounting",
      "group": "clock-and-budget",
      "visible": "卡局时游戏不会因为 mod 每帧花掉的时间失控而持续掉帧；单帧预算不被无形重置。",
      "entry": "src/EtgMultiplayerWorkScheduler.cs:266",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerWorkScheduler.cs:376",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerProfiler.cs:642",
      "evidence": {
        "points": [
          "src/EtgMultiplayerWorkScheduler.cs:31",
          "src/EtgMultiplayerWorkScheduler.cs:32"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerWorkScheduler.cs",
        "sourceHash": "73BB39037CFC1CB93B07E3B8999CA15A4194181414655BD4F6EB6AD71230DCA3",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "会计缺陷（嵌套重复计时、帧内重置 2ms 预算）已按源码注释所述修复，但没有任何一次在最新合法构建上、用规定的默认图形后端、在真实负载与长局下测得的 OverBudgetFrames 记录。"
    },
    {
      "id": "clock-and-budget::defer-vs-unschedulable",
      "group": "clock-and-budget",
      "visible": "预算不够时 mod 推迟非紧急工作而不是硬切，玩家不会看到物品突然不生成。",
      "entry": "src/EtgMultiplayerWorkScheduler.cs:500",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerWorkScheduler.cs:450",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerWorkScheduler.cs:500",
          "src/EtgMultiplayerWorkScheduler.cs:274"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerWorkScheduler.cs",
        "sourceHash": "73BB39037CFC1CB93B07E3B8999CA15A4194181414655BD4F6EB6AD71230DCA3",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "deferred（可重试）与 unschedulable（原生不可分割）两条路径已分开计数，但弱网下的实际分布无真实测量。旧协议/glcore/裁剪视野的数据不能替代。"
    },
    {
      "id": "goop-authority::type-and-lifecycle",
      "group": "goop-authority",
      "visible": "不同种类的污渍（水/油/毒/岩浆）在地面按原生规则蔓延、留存与消失，四端一致。",
      "entry": "src/EtgMultiplayerGoop.cs:505",
      "nativeMeta": "src/EtgMultiplayerGoopNativeAdapter.cs:108",
      "authority": "src/EtgMultiplayerGoop.cs:513",
      "copy": "src/EtgMultiplayerGoopWire.cs:902",
      "recovery": "src/EtgMultiplayerGoopNativeAdapter.cs:293",
      "presentation": "src/EtgMultiplayerGoop.cs:731",
      "evidence": {
        "points": [
          "src/EtgMultiplayerGoop.cs:505",
          "src/EtgMultiplayerGoopNativeAdapter.cs:321"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerGoop.cs",
        "sourceHash": "BE3AD7B7225769BB5E3ECC7693BA3F1CA8472E2F14ACA1D391F8384190A59CCD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "实现存在，不是从零待办：src/EtgMultiplayerGoop.cs:505 InstallGoopHooks 已给 5 个原生创建入口（AddGoopCircle/Ring/Line/Rect/RemoveGoopCircle，:513-517）装 postfix；恢复侧 src/EtgMultiplayerGoopNativeAdapter.cs:293 GoopNativeRestore 走同一条原生 add/sweep/write 序列、:321 GoopNativeWrite 逐字段写回约 17 个状态值。缺的是「每种污渍类型的完整生命周期（产生→蔓延→衰减→清除）在权威端逐类型成立」的覆盖证据——已有离线回归未逐类型枚举，故标 test-missing（覆盖不全），不是实现缺失。"
    },
    {
      "id": "goop-authority::ignite-extinguish",
      "group": "goop-authority",
      "visible": "点燃可燃污渍后火焰按原生规则蔓延并烧到接触的玩家/敌人，灭火后彻底停止。",
      "entry": "src/EtgMultiplayerGoop.cs:523",
      "nativeMeta": "src/EtgMultiplayerGoopNativeAdapter.cs:116",
      "authority": "src/EtgMultiplayerGoop.cs:547",
      "copy": "src/EtgMultiplayerGoopWire.cs:902",
      "recovery": "src/EtgMultiplayerGoopNativeAdapter.cs:321",
      "presentation": "src/EtgMultiplayerGoop.cs:739",
      "evidence": {
        "points": [
          "src/EtgMultiplayerGoop.cs:523",
          "src/EtgMultiplayerGoop.cs:566"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerGoop.cs",
        "sourceHash": "BE3AD7B7225769BB5E3ECC7693BA3F1CA8472E2F14ACA1D391F8384190A59CCD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "拦截点存在——旧写法「当前没有拦截点」经查证不成立：src/EtgMultiplayerGoop.cs:523-540 已给 Ignite/Freeze/Electrify × Circle/Line 六个变换入口装 GoopTransformPostfix / GoopTransformLinePostfix；:547-558 给 DoGoopEffect 与 DoTimelessGoopEffect 装 GoopEffectPrefix + GoopEffectPostfix；:566-571 给 IgniteCell 装 GoopIgniteCellPostfix。源码注释 :518-520 记录了动因：真实运行里创建在复制，但客户端格子始终不燃烧，因为 ignite/freeze/electrify 从不进入那五个原语。缺的是原生/真实四端证据证明「点火触发点唯一、灭火后彻底停止」，故标 unverified（缺原生证据），不是实现缺失。"
    },
    {
      "id": "goop-authority::contact-and-tick-damage",
      "group": "goop-authority",
      "visible": "站在燃烧/电击污渍里的玩家按原生节奏掉血，四端掉血节奏一致。",
      "entry": "src/EtgMultiplayerGoop.cs:559",
      "nativeMeta": "src/EtgMultiplayerGoopNativeAdapter.cs:143",
      "authority": "src/EtgMultiplayerGoop.cs:574",
      "copy": "unknown",
      "recovery": "src/EtgMultiplayerGoopNativeAdapter.cs:321",
      "presentation": "src/EtgMultiplayerGoop.cs:747",
      "evidence": {
        "points": [
          "src/EtgMultiplayerGoop.cs:559",
          "src/EtgMultiplayerGoopNativeAdapter.cs:321"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerGoop.cs",
        "sourceHash": "BE3AD7B7225769BB5E3ECC7693BA3F1CA8472E2F14ACA1D391F8384190A59CCD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "持续伤害路径已拦截——旧写法「未被拦截」不成立：src/EtgMultiplayerGoop.cs:559-563 给 ProcessGameActor(GameActor) 装 GoopProcessActorPrefix 与 GoopPlayerStepTranspiler，:574 GoopEffectAllowed 判定该 actor 是否由本端结算，:547-558 的 DoGoopEffect 前后缀记录并约束效果进入。缺的是「权威端只结算一次、四端掉血节奏一致」的原生证据（离线 tests/GoopEffectAuthorityTests.cs 只覆盖语义层），故标 unverified。"
    },
    {
      "id": "goop-authority::world-reclaim",
      "group": "goop-authority",
      "visible": "换层或回到已清空的房间时，旧污渍不会残留、也不会把新房间污染。",
      "entry": "src/EtgMultiplayerGoopNativeAdapter.cs:471",
      "nativeMeta": "src/EtgMultiplayerGoopNativeAdapter.cs:147",
      "authority": "src/EtgMultiplayerGoopNativeAdapter.cs:506",
      "copy": "src/EtgMultiplayerGoopWire.cs:902",
      "recovery": "src/EtgMultiplayerGoopBaseline.cs:1",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerGoopNativeAdapter.cs:293",
          "src/EtgMultiplayerGoopNativeAdapter.cs:471"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerGoopNativeAdapter.cs",
        "sourceHash": "FD2B674461C495E6B65A8FFC67025A6B2D5826EC0416D6BBBAEF657C3C4EEB03",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "恢复/写回路径是真实的，不是只读透镜：src/EtgMultiplayerGoopNativeAdapter.cs:293 GoopNativeRestore 经 :305 GoopNativeRestoreBatch 走与原生 spike 相同的 add/sweep/write 序列（注释 :287-290 明说创建占用后把残余状态按值写回，全程不调用 ignite/freeze/electrify，因此伤害/声音/生成都不会发生两次），:321 GoopNativeWrite 逐字段写回；:471 ClearGoopNativeCells 负责清除。缺的是「世界回收后基线重建」与「迟到 goop 消息」组合的原生证据。"
    },
    {
      "id": "transaction-result::npc-trade-authority",
      "group": "transaction-result",
      "visible": "多人同时和同一个 NPC 交易时，付款从正确玩家的钱里扣、奖励只发一份，不会重复给。",
      "entry": "src/NpcTradeLedger.cs:321",
      "nativeMeta": "none",
      "authority": "src/NpcTradeLedger.cs:305",
      "copy": "src/NpcTradeWire.cs:79",
      "recovery": "src/EtgMultiplayerNpcTradeStorage.cs:62",
      "presentation": "src/EtgMultiplayerNpcRewardDelivery.cs:9",
      "evidence": {
        "points": [
          "src/NpcTradeLedger.cs:327",
          "src/NpcTradeLedger.cs:340"
        ],
        "primaryEvidencePath": "src/NpcTradeLedger.cs",
        "sourceHash": "32C54AC932AB225D7A7F18718070C9708F2885410A77A79B22D1B383D9896F6A",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "账本已硬约束「不能回撤已发布付款/不能替换奖励/真实付款人绑定」（lost or rebound payment、reservation revoked）。但只覆盖 kind 1/2/3 三种普通服务，13+ 个 Npc* 文件的特殊分支无回归。"
    },
    {
      "id": "transaction-result::duplicate-and-late",
      "group": "transaction-result",
      "visible": "重复/迟到的交易请求不会二次扣钱，也不会凭空多出一个奖励。",
      "entry": "src/NpcTradeLedger.cs:321",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerNpcTradeAdmission.cs:14",
      "copy": "src/NpcTradeWire.cs:10",
      "recovery": "src/EtgMultiplayerNpcTradeStorage.cs:10",
      "presentation": "src/EtgMultiplayerNpcRewardDelivery.cs:131",
      "evidence": {
        "points": [
          "src/NpcTradeLedger.cs:328",
          "src/NpcTradeLedger.cs:339"
        ],
        "primaryEvidencePath": "src/NpcTradeLedger.cs",
        "sourceHash": "32C54AC932AB225D7A7F18718070C9708F2885410A77A79B22D1B383D9896F6A",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "claim regression / payment terminal regression 已在 ValidateSuccessor 强制，但拒绝、重复、迟到、库存变化与恢复的组合未被逐场景回归。"
    },
    {
      "id": "transaction-result::reward-origin",
      "group": "transaction-result",
      "visible": "NPC 给出的奖励出现在正确的位置、属于正确的玩家，能看到它从 NPC 手里交出来。",
      "entry": "src/EtgMultiplayerNpcRewardOrigin.cs:29",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerNpcRewardDelivery.cs:9",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerNpcRewardDelivery.cs:11",
      "evidence": {
        "points": [
          "src/EtgMultiplayerNpcRewardDelivery.cs:13",
          "src/EtgMultiplayerNpcRewardDelivery.cs:16"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerNpcRewardDelivery.cs",
        "sourceHash": "E93CDA3B4E7098C817C0C947ECAB9DA92155596AF1AA62FB1A77649220283BA3",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "奖励投递有 routing/published/retryAt 三态，但没有原生证据证明「原生奖励实体只被创建一次」。"
    },
    {
      "id": "lease-aware-visual::reflection-lease-epoch",
      "group": "lease-aware-visual",
      "visible": "被反弹的弹丸在换归属后不会在旧位置闪一下或变成别人的颜色；旧归属的迟到包不会把弹丸拽回去。",
      "entry": "src/EtgMultiplayerProjectileReflectionHandoff.cs:215",
      "nativeMeta": "src/EtgMultiplayerProjectileReflectionNative.cs:38",
      "authority": "src/EtgMultiplayerProjectileReflectionHandoff.cs:287",
      "copy": "src/EtgMultiplayerProjectileReflectionDelivery.cs:186",
      "recovery": "src/EtgMultiplayerProjectileReflectionReplicaState.cs:8",
      "presentation": "src/EtgMultiplayerProjectileReflectionReplicas.cs:1",
      "evidence": {
        "points": [
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:129",
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:245"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerProjectileReflectionHandoff.cs",
        "sourceHash": "4988E24867A1925B2DE78D93888CAAC68A9674B3EDBD5F7708599F9D0979372C",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "lease 带 Floor/ProjectileId/Version 三段身份且 SameProjectile 拒跨弹丸复用；但对象池复用、重绑定、归属转移、墓碑与旧包的组合无回归。"
    },
    {
      "id": "lease-aware-visual::lease-exhaustion",
      "group": "lease-aware-visual",
      "visible": "极端长局下弹丸不会因为编号用尽而表现异常或卡死。",
      "entry": "src/EtgMultiplayerProjectileReflectionHandoff.cs:299",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerProjectileReflectionHandoff.cs:186",
      "copy": "src/EtgMultiplayerProjectileReflectionDelivery.cs:9",
      "recovery": "unknown",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:299",
          "src/EtgMultiplayerProjectileReflectionHandoff.cs:306"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerProjectileReflectionHandoff.cs",
        "sourceHash": "4988E24867A1925B2DE78D93888CAAC68A9674B3EDBD5F7708599F9D0979372C",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "test-missing",
      "status": "implemented-offline",
      "productGap": "Version 用尽时按 RejectedExhausted 拒绝并给出 reflection-lease-exhausted 原因，但「拒绝后玩家看到的替代行为」未定义、未测。"
    },
    {
      "id": "lease-aware-visual::player-shot-lease",
      "group": "lease-aware-visual",
      "visible": "玩家自己的弹幕/光束/拖尾在对象池复用后不会串到别的玩家身上。",
      "entry": "src/EtgMultiplayerPlayerShotLease.cs:1",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerPlayerShots.cs:1",
      "copy": "src/EtgMultiplayerPlayerShotProduction.cs:1",
      "recovery": "src/EtgMultiplayerTombstoneFilter.cs:1",
      "presentation": "src/EtgMultiplayerPlayerPresentation.cs:349",
      "evidence": {
        "points": [
          "src/EtgMultiplayerPlayerShotLease.cs:1",
          "src/EtgMultiplayerTombstoneFilter.cs:1"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerPlayerShotLease.cs",
        "sourceHash": "BCAF611028BBA60B6E26003DB71E63030C335192626B17744726FC4D8F586425",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "PlayerShotLease 与 PlayerPresentation.ReleasePresentation 存在，但「池化出生」时旧拖尾被正确掐断，缺原生视觉证据。"
    },
    {
      "id": "floor-readiness::floor-ready-handshake",
      "group": "floor-readiness",
      "visible": "四人同时下电梯时，所有人都加载完才一起进入新层，不会有人先掉进空房间。",
      "entry": "src/EtgMultiplayerFloors.cs:836",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerFloors.cs:699",
      "copy": "src/EtgMultiplayerFloors.cs:735",
      "recovery": "src/EtgMultiplayerFloors.cs:26",
      "presentation": "src/EtgMultiplayerRoomPresentation.cs:1",
      "evidence": {
        "points": [
          "src/EtgMultiplayerFloors.cs:731",
          "src/EtgMultiplayerFloors.cs:736"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerFloors.cs",
        "sourceHash": "476088F52B356ADE06001585B9D1E76F703076360FE5FD7AA73283DDBB94C217",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "MsgFloorReady(0x0C) 以 0.5s 周期重发并携带「本层是否已开始游戏」标志，但真实换层（含首次进层与 Past/Boss Rush 目的地）的合法性验收未做。不得用强制 readiness 或传送伪造接受（#12 原文）。"
    },
    {
      "id": "floor-readiness::generation-authority-gate",
      "group": "floor-readiness",
      "visible": "客户端不能抢在权威生成之前把房间布局画出来（不会看到和主机不一样的房间结构）。",
      "entry": "src/EtgMultiplayerFloors.cs:764",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerGenerationAuthority.cs:15",
      "copy": "src/EtgMultiplayerDungeonLayout.cs:1",
      "recovery": "src/EtgMultiplayerCheckpointTransfer.cs:1",
      "presentation": "src/EtgMultiplayerRooms.cs:1",
      "evidence": {
        "points": [
          "src/EtgMultiplayerFloors.cs:764",
          "src/EtgMultiplayerGenerationAuthority.cs:15"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerFloors.cs",
        "sourceHash": "476088F52B356ADE06001585B9D1E76F703076360FE5FD7AA73283DDBB94C217",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "ClientGenAuthorityReadyForFloor 闸门存在，但断流、重启、重连、丢包与换层的组合时序无原生证据。"
    },
    {
      "id": "floor-readiness::client-load-wait",
      "group": "floor-readiness",
      "visible": "某个玩家机器慢时，其他人等的是他的真实加载完成，而不是等一个固定超时就把人扔进空层。",
      "entry": "src/EtgMultiplayerFloors.cs:26",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerFloors.cs:437",
      "copy": "src/EtgMultiplayerFloors.cs:508",
      "recovery": "src/EtgMultiplayerFloors.cs:316",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerFloors.cs:460",
          "src/EtgMultiplayerFloors.cs:466"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerFloors.cs",
        "sourceHash": "476088F52B356ADE06001585B9D1E76F703076360FE5FD7AA73283DDBB94C217",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "lobbyLoadDeadline/lobbyLoadAcks 与 180s 等待上限存在，但「慢机器真实场景下不丢人、不软锁」没有真实四端证据；180s 是本地上限不是验收。"
    },
    {
      "id": "owned-presentation::companion-orbitals",
      "group": "owned-presentation",
      "visible": "同伴/环绕物（orbitals）跟着正确的玩家转，四个人都看到同一个同伴在同一个位置。",
      "entry": "src/EtgMultiplayerCompanions.cs:239",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerCompanions.cs:1318",
      "copy": "src/EtgMultiplayerCompanionsWire.cs:28",
      "recovery": "src/EtgMultiplayerCompanions.cs:247",
      "presentation": "src/EtgMultiplayerCompanions.cs:1156",
      "evidence": {
        "points": [
          "src/EtgMultiplayerCompanions.cs:287",
          "src/EtgMultiplayerCompanions.cs:297"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerCompanions.cs",
        "sourceHash": "2610B0CCB3034741EB141FFE12E2D1904CE2580B26D678A4BAFBBE9F50FF62CD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "implementation-missing",
      "status": "not-started",
      "productGap": "同伴与 orbital 有完整自研线协议（0x9E/0x9F），但源码明说 HoveringGunController 与 PlayerOrbitalFollower 只计数不重建（src/EtgMultiplayerCompanions.cs:75-77、:304-309）。不存在枚举全部 IPlayerOrbital 或 9 种 Guon 的静态清单，因此「独立拥有者清单」无法构成完整验收证据。"
    },
    {
      "id": "owned-presentation::companion-admission",
      "group": "owned-presentation",
      "visible": "同伴只生成一份，不会因为两端都生成而出现两个相同的同伴。",
      "entry": "src/EtgMultiplayerCompanionAdmission.cs:114",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerCompanionAdmission.cs:67",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerCompanions.cs:169",
      "evidence": {
        "points": [
          "src/EtgMultiplayerCompanionAdmission.cs:133",
          "src/EtgMultiplayerCompanionAdmission.cs:135"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerCompanionAdmission.cs",
        "sourceHash": "252050A8D3D0C06504A14F93F5E6B9B40E2758C7017D2BBA1B591ADECC4B5B62",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "implemented-offline",
      "productGap": "契约式 transpiler 会硬校验调用点数（不符直接抛 Companion Instantiate contract changed），但这是编译期契约，不是原生单次生成的运行时证据。**旧写法称它是「唯一」契约式 transpiler，经查证不成立**：src/ 内至少 12 个文件、40 余处在 shape/个数不符时直接抛异常（含 src/EtgMultiplayerAuthoredAudioCapture.cs:120、src/EtgMultiplayerGoop.cs:625、src/EtgMultiplayerNpcTalkAdmission.cs:118-120、src/EtgMultiplayerPickupAcquisition.cs:283、src/EtgMultiplayerRoomEntryScope.cs:161-162 等），硬校验并非独此一家。"
    },
    {
      "id": "owned-presentation::authored-audio",
      "group": "owned-presentation",
      "visible": "敌人/同伴发出的音效在四端位置一致、只响一次，不会某人听到有人听不到。",
      "entry": "src/EtgMultiplayerAuthoredAudioCapture.cs:88",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerAuthoredAudioCapture.cs:225",
      "copy": "src/EtgMultiplayerAuthoredAudioDelivery.cs:7",
      "recovery": "src/EtgMultiplayerAuthoredAudioJournal.cs:8",
      "presentation": "src/EtgMultiplayerAuthoredAudioPlayback.cs:81",
      "evidence": {
        "points": [
          "src/EtgMultiplayerAuthoredAudioCapture.cs:120",
          "src/EtgMultiplayerAuthoredAudioEmitterLease.cs:9"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerAuthoredAudioCapture.cs",
        "sourceHash": "7E8B2680F69DB8BF93E7ECA51357AD4A86D88A1F7B8C13C47453F75DF68FBDD2",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "implementation-missing",
      "status": "not-started",
      "productGap": "捕获入口只有 4 个 site 且仅限 AIActor 来源：src/EtgMultiplayerAuthoredAudioCapture.cs:249 显式排除 actor.CompanionOwner != null（:93、:99 的 `for (byte site = 1; site <= 4; site++)` 可核）。**「同伴音频/玩家武器音频/Wwise 全量映射均无入口」这句经查证不成立，已撤回**：src/ 内另有 6 处直接 `AkSoundEngine.PostEvent` 调用点（src/EtgMultiplayerBlanks.cs:1136、:1137、src/EtgMultiplayerCurrency.cs:2645、src/EtgMultiplayerEnvironment.cs:1723、src/EtgMultiplayerGullOutro.cs:258、src/EtgMultiplayerMenu.cs:399）以及 src/EtgMultiplayerAuthoredAudioPlayback.cs 内的播放入口——文档未区分「捕获入口」与「播放入口」，不能笼统说无入口。仍然成立的是源码自带免责声明 :12「Observation only: this ring is not a reliable outbox or a playback baseline」，以及捕获侧不覆盖同伴来源。"
    },
    {
      "id": "owned-presentation::phantom",
      "group": "owned-presentation",
      "visible": "被诅咒的敌人（Phantom）以原生外观显示给所有玩家。",
      "entry": "src/EtgMultiplayerJammed.cs:400",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerJammed.cs:456",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerJammed.cs:861",
      "evidence": {
        "points": [
          "src/EtgMultiplayerJammed.cs:405",
          "src/EtgMultiplayerJammed.cs:423"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerJammed.cs",
        "sourceHash": "33ABDB48633E4FD35F9F3449E7BBE991490E8550BA51C5283F9AB480F66C4DD3",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "needs-investigation",
      "productGap": "待调查，不得由名字搜索下结论。实测反证：Phantom 在 src/ 内有非注释命中——src/EtgMultiplayerJammed.cs:949、:968 是 ShaderCache.Acquire(\"Brave/LitCutoutUberPhantom\")，:953、:955、:978、:980 是 _PhantomGradientScale / _PhantomContrastPower 的读写；:400 InstallPatch 装在 AIActor.CheckForBlackPhantomness 上。因此「全库只命中测试替身与注释」与「产品源码零入口」都不成立。当前可下的结论只有：独立 Phantom 敌人类别语义侧未见入口证据，需按真实机制链逐条查证。故 gapClass 由旧的 implementation-missing 降为 unverified、status 记 needs-investigation。"
    },
    {
      "id": "owned-presentation::composite-fx",
      "group": "owned-presentation",
      "visible": "复合特效（预制体+粒子+描边）在所有玩家处表现一致。",
      "entry": "src/EtgMultiplayerCompanions.cs:1156",
      "nativeMeta": "none",
      "authority": "unknown",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerEnemyExplosionVisuals.cs:1",
      "evidence": {
        "points": [
          "src/EtgMultiplayerEnemyExplosionVisuals.cs:1",
          "src/EtgMultiplayerBashelliskDeathVisual.cs:1"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerEnemyExplosionVisuals.cs",
        "sourceHash": "128E6F61A2D7346B5EDACDD7C7E36A4CDDDCF5CB1E67FAA96F4679341A003E75",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "needs-investigation",
      "productGap": "已确认存在单点复合模块：companions 的 BuildCompanionProxy，以及 BashelliskDeath*/CannonbalrogSmoke*/DragunIntro* 等。但「是否存在统一复合特效框架」**不能由「没有统一类名」推出**——那是架构偏好，不是实现缺失的证据。当前只能记为待调查：未见统一框架证据，需按机制链查证。故 gapClass 由旧的 implementation-missing 降为 unverified、status 记 needs-investigation。"
    },
    {
      "id": "owned-presentation::independent-owner-registry",
      "group": "owned-presentation",
      "visible": "每个独立拥有者（同伴、召唤物、被夺走的弹丸）的表现跟随正确玩家。",
      "entry": "src/EtgMultiplayerCompanions.cs:1318",
      "nativeMeta": "none",
      "authority": "src/EtgMultiplayerJammed.cs:456",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "src/EtgMultiplayerPlayerMeshes.cs:163",
      "evidence": {
        "points": [
          "src/EtgMultiplayerCompanions.cs:1318",
          "src/EtgMultiplayerPlayerMeshes.cs:169"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerCompanions.cs",
        "sourceHash": "2610B0CCB3034741EB141FFE12E2D1904CE2580B26D678A4BAFBBE9F50FF62CD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "unverified",
      "status": "needs-investigation",
      "productGap": "判定散落在 ≥10 个文件（BeholsterCharge:65、CannonbalrogEyes:34、DaggerReticles:104、DemonWallDeathCapture:87、EnemyLaserSights:86/101、MeduziMuzzle:57、MimicBeam:197、Jammed:456、AuthoredAudioCapture:249/266、AuthoredAudioTransport:268）。**注意**：验收标准要的是「每个独立拥有者跟随正确玩家」这一归属**行为**，不指定必须存在集中式注册表——「没有单一事实来源」是架构观察，不能直接当作产品缺陷。待调查的是「是否真的存在归属判定遗漏」。故 gapClass 由旧的 implementation-missing 降为 unverified、status 记 needs-investigation。"
    },
    {
      "id": "owned-presentation::sourceitem-unidentified",
      "group": "owned-presentation",
      "visible": "同伴给出的道具即使被 mod 认不出，玩家仍能看到正确的原生表现。",
      "entry": "src/EtgMultiplayerCompanions.cs:311",
      "nativeMeta": "none",
      "authority": "unknown",
      "copy": "unknown",
      "recovery": "unknown",
      "presentation": "unknown",
      "evidence": {
        "points": [
          "src/EtgMultiplayerCompanions.cs:311",
          "src/EtgMultiplayerCompanions.cs:316"
        ],
        "primaryEvidencePath": "src/EtgMultiplayerCompanions.cs",
        "sourceHash": "2610B0CCB3034741EB141FFE12E2D1904CE2580B26D678A4BAFBBE9F50FF62CD",
        "appliesTo": "23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076"
      },
      "gapClass": "implementation-missing",
      "status": "not-started",
      "productGap": "SourceItem == null 时只有跳过计数（companionSkippedUnidentified++），没有反向还原路径。任何「SourceItem 为空的研究」都不构成完整接受证据（#13 原文）。"
    }
  ]
}
```

---

## 中文逐组说明

### authority-events（权威事件与终端闭环）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| 弹丸反射所有权交接 | 未验证 | 离线已实现 | lease 版本推进与 stale 命名空间拒绝有离线契约，缺真实四端「同一归属」证据 |
| Goop 步骤权威 | 未验证 | 离线已实现 | 原生透镜可读燃烧/导电，缺「点火触发点唯一」的时序证据 |
| 事件投递去重 | 测试缺失 | 离线已实现 | 去重账本存在，但每个机制的「谁是权威生产者」未逐机制验证 |
| 终端回执作用域 | 测试缺失 | 离线已实现 | 终态强制只对 NPC 交易路径成立，其余机制缺闭环回归 |

**通用 ACK 与结构断言不能代替机制级权威语义**——这是 #6 正文的硬要求，本组四行都据此降级。

### recovery-namespace（恢复命名空间与生命周期）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| 基线命名空间身份 | 测试缺失 | 离线已实现 | 两级命名空间比较已实现，实例/世界/连接代次交叉组合无回归 |
| 域屏障 | 测试缺失 | 离线已实现 | 屏障不靠计时器或玩家数，但只注册了一个 provider |
| 过期身份拒绝 | 测试缺失 | 离线已实现 | 跨代迟到与分区合并时序未覆盖 |

源码注释本身写明了设计意图：「协调器从不因为玩家数或计时器就假定某个域已完成」。这一点是已经做对的，但不等于已被验收。

### clock-and-budget（时钟、预算与默认后端性能）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| 帧预算记账 | 未验证 | 离线已实现 | 嵌套重复计时与帧内重置预算两个缺陷已修，但无真实负载测量 |
| 推迟 vs 不可调度 | 未验证 | 离线已实现 | 两条路径已分开计数，弱网分布无测量 |

硬常量：`SoftBudgetMs = 2.0`、`BurstBudgetMs = 4.0`。旧协议、glcore、裁剪视野、仅编译都不能替代默认后端下的真实测量（#8 正文）。

### goop-authority（Goop 全量原生语义）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| 类型与生命周期 | 测试缺失 | 离线已实现 | `InstallGoopHooks` 已给 5 个创建入口装 postfix，恢复侧有真实写回；缺逐污渍类型的生命周期覆盖 |
| 点火与灭火 | 未验证 | 离线已实现 | Ignite/Freeze/Electrify × Circle/Line 六入口 + DoGoopEffect 前后缀 + IgniteCell 均已装钩；缺原生/四端证据 |
| 接触与持续伤害 | 未验证 | 离线已实现 | `ProcessGameActor` 前缀 + `GoopPlayerStepTranspiler` + `GoopEffectAllowed` 已拦截；缺「只结算一次」的原生证据 |
| 世界回收 | 未验证 | 离线已实现 | `GoopNativeRestore`/`GoopNativeRestoreBatch`/`GoopNativeWrite` 是真实恢复与写回路径；缺回收×迟到消息组合证据 |

**此前把前三行写成「实现缺失」是错的，本条已按实际调用链更正。** 查证依据（全部为 `src/` 内非注释命中）：

- `src/EtgMultiplayerGoop.cs:505` `InstallGoopHooks`；`:513-517` 给 `AddGoopCircle`/`AddGoopRing`/`AddGoopLine`/`AddGoopRect`/`RemoveGoopCircle` 五个原生原语装 postfix。
- `src/EtgMultiplayerGoop.cs:523-540` 给 `IgniteGoopCircle`/`FreezeGoopCircle`/`ElectrifyGoopCircle` 与 `IgniteGoopLine`/`FreezeGoopLine`/`ElectrifyGoopLine` **六个变换入口**装 `GoopTransformPostfix` / `GoopTransformLinePostfix`；源码注释 `:518-520` 记录了动因（真实运行里创建在复制，但客户端格子始终不燃烧，因为 ignite/freeze/electrify 从不进入那五个原语）。
- `src/EtgMultiplayerGoop.cs:547-558` 给 `DoGoopEffect` 与 `DoTimelessGoopEffect` 装 `GoopEffectPrefix` + `GoopEffectPostfix`；`:566-571` 给 `IgniteCell` 装 `GoopIgniteCellPostfix`。
- `src/EtgMultiplayerGoop.cs:559-563` 给 `ProcessGameActor(GameActor)` 装 `GoopProcessActorPrefix` + `GoopPlayerStepTranspiler`；`:574` `GoopEffectAllowed` 判定本端是否结算。
- `src/EtgMultiplayerGoopNativeAdapter.cs:287-308` `GoopNativeRestore` → `:305` `GoopNativeRestoreBatch`：注释明说创建占用后把残余状态**按值写回**，全程不调用 ignite/freeze/electrify，因此伤害/声音/生成不会发生两次；`:321` `GoopNativeWrite` 逐字段写回约 17 个状态值；`:471` `ClearGoopNativeCells` 负责清除。

因此**原生透镜不是「只读」**：它有恢复与批量写回路径。能佐证的离线回归也已存在：`tests/GoopStepAuthorityTests.cs`、`tests/GoopEffectAuthorityTests.cs`、`tests/GoopStepNativeIlTests.cs`、`tests/GoopOperationTests.cs`、`tests/R4GoopContractTests.cs`、`tests/GoopDefinitionTests.cs` 等。

**仍然缺什么**：原生/真实四端证据（点火触发点唯一、灭火彻底、持续伤害只结算一次、逐污渍类型生命周期、回收 × 迟到消息组合）。有 Goop 通道不等于整组验收通过（#9 正文口径保留）。

**已撤回的旧写法**：正文曾称「原生透镜只覆盖约 33 个字段」「33 个控制断言」。该计数口径本轮**未能复现**（`EtgMultiplayerGoopNativeAdapter.cs` 内不同字符串字面量 39 个，其中可确认为原生字段名的约 21–24 个，其余为方法名与状态字面量），因此不再作为论断使用——保留的是「字段可读 ≠ 语义被拦住」这一定性判断，而不是那个数字。

### transaction-result（NPC、奖励与事务结果）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| NPC 交易权威 | 测试缺失 | 离线已实现 | 账本硬约束到位，只覆盖 3 种普通服务 |
| 重复与迟到 | 测试缺失 | 离线已实现 | 回退约束已强制，组合场景未回归 |
| 奖励来源 | 未验证 | 离线已实现 | 三态投递存在，缺「原生奖励实体只创建一次」证据 |

### lease-aware-visual（展示租约与迟到清理）

| 机制 | 缺口类型 | 状态 | 一句话 |
|---|---|---|---|
| 反射租约世代 | 测试缺失 | 离线已实现 | 三段身份 + 拒绝跨弹丸复用，池化组合缺回归 |
| 租约耗尽 | 测试缺失 | 离线已实现 | 拒绝路径明确，替代表现未定义 |
| 玩家弹幕租约 | 未验证 | 离线已实现 | 掐断逻辑存在，缺原生视觉证据 |

`#5` 的修复**已进入当前源码**（`PROJECT_STATUS.md:137`），不属于本组可作为「已完成证据」的项：它在 `PROJECT_STATUS.md:150` 明示「非 Unity 原生验收」，且 `:151`「#5 与整组均不关闭」。被降格为历史角色的只是旧 95/15/8 提案（`:143`「不再作为当前待合入任务」）——**不能把「旧提案未合入」说成「#5 未合入」**。

### floor-readiness（合法就绪与真实换层）

三行全部是**未验证**。`MsgFloorReady(0x0C)` 以 0.5 秒周期重发并携带「本层是否已开始游戏」标志；`ClientGenAuthorityReadyForFloor` 闸门存在；180 秒是本地等待上限。

**不得强制 readiness、强开门、传送或以测试注入伪造接受**（#12 正文）。因此本组没有任何 `verified-*`。

### owned-presentation（独立拥有者、同伴与复合表现）

七行里三类要分清（**不是「六行实现缺失」**）：**三行实现缺失**（同伴/orbital、授权音频、`SourceItem == null`）、**一行未验证**（同伴准入：实现已在，缺运行时单次生成的原生证据）、**三行待调查**（Phantom、复合特效、独立拥有者清单：原先的否定性结论未经机制链查证）：

1. 同伴/orbital —— 协议完整，部分轨道类型（`HoveringGunController`/`PlayerOrbitalFollower`）只计数不重建。**注意**：「无 orbital 静态清单」是**架构观察**，不是验收项——验收要的是「每个独立拥有者跟随正确玩家」这一归属行为。是否存在重建遗漏需按机制链逐条查证，当前记为**待调查**（机读行仍为 `implementation-missing`，因为「只计数不重建」有 `src/EtgMultiplayerCompanions.cs:304-309` 的非注释证据）。
2. 同伴准入 —— 契约式 transpiler，编译期硬校验，非运行时单次生成证据（此行为未验证）。**旧写法称「唯一」不成立**：硬校验 transpiler 在 src/ 内至少 12 个文件出现。
3. 授权音频 —— 捕获侧只有 4 个 site 且排除同伴来源；源码自带「不是可靠 outbox」免责声明。**旧写法称「4 个 site 之外全无入口」已撤回**：播放侧另有 6 处直接 `AkSoundEngine.PostEvent` 调用点，文档未区分捕获与播放。
4. Phantom —— **待调查**：`Phantom` 在 `src/` 内**确有非注释命中**（`src/EtgMultiplayerJammed.cs:949`、`:968` 的 `ShaderCache.Acquire("Brave/LitCutoutUberPhantom")`；`:953`、`:955`、`:978`、`:980` 的 `_PhantomGradientScale`/`_PhantomContrastPower` 读写）。因此「全库只命中测试替身与注释」「产品源码零入口」都**不成立**。当前只能说：独立 Phantom 敌人类别语义侧的入口未见证据，需按真实机制链逐条查证后才可定性。
5. 复合特效 —— **待调查**：已确认存在单点复合并行模块（`BashelliskDeath*`/`CannonbalrogSmoke*`/`DragunIntro*`），但「是否存在统一框架」**不能由「没有统一类名」推出**。当前只能说：未见统一框架的证据，需按机制链查证。
6. 独立拥有者清单 —— 判定散落 ≥10 个文件，**无单一事实来源属架构观察**；验收要的是归属行为，不指定架构。待调查的是「是否真的存在归属判定遗漏」。
7. `SourceItem == null` —— 只有跳过计数（`src/EtgMultiplayerCompanions.cs:311-314`、`:318`、`:330`），无反向还原路径；此条**有**机制链证据，属实。

---

## 下一波最重要产品缺口优先级（有证据）

排序依据：玩家可见程度 × 当前证据空洞大小 × 是否阻塞其他组。**不是**按工作量排序。

| 序 | 缺口 | 组 | 类型 | 证据锚点 | 为什么排这个位置 |
|---|---|---|---|---|---|
| 1 | **独立拥有者归属行为未证** | owned-presentation | 待调查 | `src/EtgMultiplayerCompanions.cs:1318`；判定散落 ≥10 文件 | 它是 #13 验收的核心，也是 #10/#11 归属判定的共同依赖。**注意**：验收要的是「每个独立拥有者跟随正确玩家」这一**行为**，不指定必须有集中式注册表；「无单一事实来源」是架构观察。首要动作是查证是否存在真实的归属判定遗漏。 |
| 2 | **Phantom 表现入口** | owned-presentation | 待调查 | `src/EtgMultiplayerJammed.cs:949`、`:953`（shader 属性确有读写；`src/EtgMultiplayerJammed.cs:400` patch 位置） | 玩家直接可见的外观差异。**注意**：不能从「有 Phantom 字样」推「已实现」、也不能从「没有独立类」推「零入口」。需先按机制链查证 shader/属性读写是否已覆盖独立 Phantom 语义，再定性与定序。 |
| 3 | **Goop 原生/四端证据（覆盖不全 + 缺原生证据）** | goop-authority | 覆盖不全 / 缺原生证据 | `src/EtgMultiplayerGoop.cs:505`、`:523`、`:547`、`:559`、`:566`；`src/EtgMultiplayerGoopNativeAdapter.cs:293`、`:321` | 玩家可见（站在火里掉血、火烧蔓延）。**旧写法「实现缺失 / 有透镜无权威」已更正**：拦截点与恢复写回路径都真实存在（六个变换入口、`DoGoopEffect` 前后缀、`IgniteCell`、`ProcessGameActor` 前缀+transpiler、`GoopNativeRestore`/`GoopNativeWrite`）。真正缺的是原生/真实四端证据，以及逐污渍类型的生命周期覆盖。 |
| 4 | **同伴来源的授权音频捕获** | owned-presentation | 实现缺失（限捕获侧） | `src/EtgMultiplayerAuthoredAudioCapture.cs:249`（显式排除同伴）、`:93`/`:99`（site 上限 4） | 玩家直接可听。捕获侧确实不覆盖同伴来源，且源码自声明当前 ring 不可靠。**注意**：「4 个 site 之外全无入口」已撤回——播放侧另有 6 处直接 `AkSoundEngine.PostEvent`，须区分捕获与播放两个口径。 |
| 5 | **轨道路由与复合特效框架** | owned-presentation | 待调查 | `src/EtgMultiplayerCompanions.cs:75-77`、`:304-309` | 与 #1 同源。**注意**：单点复合模块确实存在，「无统一框架」需按机制链证明，不能由「没有统一类名」推出。 |
| 6 | **NPC 特殊分支回归** | transaction-result | 测试缺失 | `src/NpcTradeLedger.cs:321` | 实现已硬约束到位，补回归成本最低，且直接提升「奖励只发一份」的可见信心。 |
| 7 | **换层组合时序原生证据** | floor-readiness | 未验证 | `src/EtgMultiplayerFloors.cs:764` | **是**真实四端验收的时序类缺口之一。**注意**：本组另有 2 行同为未验证，「唯一阻塞」属排他性推断，未经逐组排除不得成立。 |
| 8 | **默认后端真实负载性能测量** | clock-and-budget | 未验证 | `src/EtgMultiplayerWorkScheduler.cs:31`、`:32` | 缺一次合规的真实负载测量记录。**注意**：「记账缺陷已修」目前只有源码注释自述这一离线依据，不能说成「只缺测量」——测量之外仍可能暴露新问题。 |

**第 1 与第 2 应先动**：两者都直接决定 #13 的可见结论，且第 1 与另外三组共享归属判定。两者的首要动作都是**查证**（按真实机制链确认是否真的缺入口/缺判定），而不是先假设实现空白；没有链路证据的缺失断言一律记为待调查。

---

## 证据边界与诚实声明

1. **本矩阵没有任何一行是 `verified-native` 或 `verified-live`。** 本轮没有做原生验收，也没有启动游戏。
2. 本矩阵每行的 `evidence.sourceHash` 指向**该行 `primaryEvidencePath` 所指源码文件的真实 SHA256**（不是台账身份，也不是常量）。它证明的是「引用绑到了这一版源码」，**不**证明机制完成。历史版本的本文档曾把 `evidence.sha256` 统一写成 `tools/sync_implementation_progress.json` 的哈希 `5BC73F90…`，那是**字段名与绑定对象都错**的旧写法，已废弃。
3. `input-retired` 在本矩阵中出现 0 次：不是因为没有退役输入，而是因为本轮**没有把任何旧输入当作可用证据**，因此无需标注退役。这一条本身不应被读成「旧输入仍可用」。
   另需澄清语义：`input-retired` **只表示不能据旧输入证明当前实现**（旧产物已退役、无法原样重放），**不表示**抹掉当时的历史结论。历史结论仍按当时的源码身份与证据范围有效，只是不能拿来给当前实现背书。
4. 83 项历史夹具、旧观察计数 `644550`/`379556`/`1353035`/`86358`/`168862` 在本文件中**只作为被排除项出现**，不作为任何分母、比率或结论依据。
5. 本矩阵的每一行都可能被检查器证伪；**通过检查器只证明本文件自洽，不证明机制完成**。
