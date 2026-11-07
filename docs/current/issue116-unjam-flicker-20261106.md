# #116 T-unjam：解除黑化后客机闪回约 30 ms 是产品缺陷，已修（2026-11-06）

关联 [#116](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/116)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、为什么之前是「缺证」

`docs/current/issue116-jammed-native-20261106.md` 把 `T-unjam` 记为缺证：那一个窗口里
主机从头到尾 `jammed=1`，解除分支根本没被走到。判据没被验证，不是被判失败。

本轮补上触发路径：夹具名单加 `unjam=<秒>` 选项，到点调**原生**
`AIActor.UnbecomeBlackPhantom()`（`decompiled/AIActor.cs:1940`）——正是原生 Boo 房
（`decompiled/BooRoomChallengeModifier.cs:103`）与 `BuffEnemiesBehavior.EndContinuousUpdate`
（`decompiled/BuffEnemiesBehavior.cs:209`）用来解除的同一个入口。夹具不写 `m_championType`、
不碰材质。

## 二、第一次跑出来的不是「通过」，是一个真缺陷

窗口 `j116-unjam2-20261106`（`roster-116-unjam.tsv`，`phantom=force;unjam=1;dwell=40;parts`）：

```
主机 20:04:02.339  JAMMED: key=60 jammed=1        （强制黑化）
主机 20:04:03.353  ROSTER-UNJAM before=1 after=0  （原生解除）
客机 20:04:03.353  JAMMED-REPLAY jammed=0          ← 还原，比主机晚 0 ms
客机 20:04:03.819  JAMMED-REPLAY jammed=1          ← 又黑回去了
客机 20:04:03.846  JAMMED-REPLAY jammed=0          ← 再还原
```

客机部件 shader 读数同步显示：`58.73 phantom/LitCutoutUberPhantom` →
`59.63 phantom=0/LitCutoutUber` → `60.09 phantom=1/LitCutoutUberPhantom` →
`60.12 phantom=0/LitCutoutUber`。

**一次回弹，持续约 27–30 ms（约 1.6–1.8 帧）**——不是两次。

### 根因

`PublishJammedAssign` 把每条判定排进 `jammedResends`，以 0.5 s 间隔**重发 3 次，
重发的是原始包**（`src/EtgMultiplayerJammed.cs:637-643`、`:713-739`）。
一次解除发出去之后，先前那条 `jammed=1` 的旧包还在重发队列里，客机无条件采用，
于是刚还原的复制体又闪回幻影。

客机侧 `JammedMirror.revision` 早就从 0x90 包里读出来并向来只写不读
（字段注释写着「判定序号（单调；诊断/idempotency 用）」）——幂等判定这件事没实现完。

## 三、修法（4 行）

`src/EtgMultiplayerJammed.cs` `HandleJammedAssign`：比它旧的判定号一律丢弃。

```csharp
uint revision = BitConverter.ToUInt32(data, 10);
JammedMirror mirror = EnsureJammedMirror(id);
if (mirror.revision != 0 && revision != 0 && revision < mirror.revision) return;
```

`jammedAssignRevision` 本来就是单调递增的（`:631` `++`），0 是未初始化哨兵。
0x91 快照走另一条路径、不写 `mirror.revision`，所以这条比较只约束 0x90 之间的先后，
不影响快照的「集合外 = 清除」语义。

## 四、修后实测（窗口 `j116-unjam3-20261106`）

```
主机 68.88  ROSTER-UNJAM before=1 after=0   tc=419606000
主机 68.89  PART-SHADER phantom=0           tc=419606015   全部 10 节段 LitCutoutUber
客机 57.51  PART-SHADER phantom=0           tc=419606015   全部 10 节段 LitCutoutUber
客机 87.69  PART-SHADER phantom=0           tc=419636203   30 秒后仍是 LitCutoutUber
```

**没有回弹**：客机在解除后 15 ms 内还原，之后 30 秒的采样里再没出现 phantom。

| | 修前 `j116-unjam2` | 修后 `j116-unjam3` |
|---|---|---|
| 客机还原延迟 | 0 ms | 15 ms |
| 闪回次数 | **1 次**（约 27–30 ms） | 0 |
| 30 s 后仍还原 | 是 | 是 |

## 五、T-unjam 判据成立

票面 §5 第 5 条要求「unjam 后 1 个 tick（≤0.5 s）内 shader 回到捕获的 originalShader」。
实测还原延迟 15 ms，远在 0.5 s 内，且两端 shader 名逐项一致
（`Brave/LitCutoutUber`，即 `PrepareJammedShader` 捕获的基线）。

## 六、顺带修掉一处夹具缺陷

客机的 `parts` 采样要求 `roots.ContainsKey(guid)`，而 `roots` 只在 `root`/`attach`/`form`/`rootpose`
时创建。只写 `parts` 的名单在客机侧一条读数都不出（`j116-unjam-20261106` 实测 `B: 0 行`）。
`parts` 已加入同一个开关列表。这是夹具缺陷，`_318jam13` 因为名单里另带了 `attach` 而没暴露。

## 七、边界

- **不是像素验收**：读的是 shader 名与材质参数，不是屏幕颜色。
- 只覆盖 Ammoconda（Bashellisk）一具；Double Lich 的 `PreventBlackPhantom` 路径仍未跑。
- 强制分支（`roll=-1`）不是原生随机掷骰。
- 修复针对的是**实测到的**两帧闪烁，不是假想的并发窗口：每一条解除后面都跟着两条旧包重发，
  这是 3 次重发机制的必然结果，不是低概率竞争。

## 八、独立核验（wf-verifier / Opus 5.5，只读）

7 条里 6 条 confirmed、1 条 refuted。refuted 的是我写错的**数量**：replay 序列
`1→0→1→0` 只有**一次**回弹，我先写成两次。文档与证据 JSON 已按核验值改为 1 次、
持续 27 ms（etgm 时间戳 `03.819→03.846`）——即约 1.6–1.8 帧，原文「约两帧」保留。

核验员同时指出一处**未被本窗触发的残留**，我照实记下而不是顺手改掉：
0x91 快照路径不写 `mirror.revision`，所以一条与末次已应用 revision **同号**的旧
`jammed=1` 重发，仍能盖掉「由快照触发的解除」。那需要「快照解除且其间没有任何 0x90」
的组合，本窗没出现过；已写进证据 JSON 的 `knownResidue`。

核验员另外确认：`ApplyJammedSnapshotSet` 直接写 `mirror.jammed` 再调 `ApplyJammedMirror`，
**不经过** 0x90 的 revision 比较，所以快照的「集合外 = 清除」语义没有被这次修改挡住；
`jammedAssignRevision` 全文只有 `:631` 一处 `++`，没有重置，所以「更小的 revision」
确实等于「更早的判定」。
