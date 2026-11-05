# #92 收据分析器残留断言：`particleMax>0` 是错挂，已删除（2026-11-05）

## 一、症状

原生窗口 `dragun92-dv-20261105b` 的离线复算给出：

```
intro: A=PASS B=FAIL_NATIVE
    FAIL B particleMax>0
```

同一个 case 里 `streams>0`、`partsMax>0`、`visibleMax>0`、`childrenMax>0` **全部通过**。
流有、部件有、可见部件有，只有 `Kind==1`（粒子件）为 0。

当时没能当场判定，因为跑测副本已删，收据里只留了 case 级判定，没有主机侧
`thirdEyeParticleMax` 原始读数。本轮补做的是**静态定因**，不是重跑。

## 二、根因：断言挂在错误的对象上

`tests/analyze_dragun_receipts.py` 的客机分支当时的五条规则里有一条：

```python
rule("particleMax>0", num(c.get("particleMax"), 0) > 0),
```

而 `docs/current/issue92-dragun-prereg.md` §4.1 早在 2026-10-25 就写明要删掉它：

> **改前**：`BpDrCheck("clientIntro", bpDrClientIntroParticleMax > 0, …)`
> **改后**：删除该 `BpDrCheck`；读数保留为诊断单元 `thirdEyeParticleMax` …
> 注释写明「普通 DraGun prefab 全子树 0 个 ParticleSystem，`DraGunThirdEyeController`
> 只在 `AdvancedDraGun/GreenEye`，三眼属 #93」

驱动侧**确实照做了**：`tests/RealPlayBossPresentationDragun.cs` 里
`BpDrCheck("clientIntro", … particleMax …)` 已不存在，只剩
`:1759` 的诊断单元写 `thirdEyeParticleMax`。

**分析器漏改。** 它建立于 10-24（`d7a917cf`/`255d3db6`/`b9c1c4fd`），
prereg 定稿于 10-25（`fa6c2646`）——分析器是在 prereg 之前写的，之后没人回头把它对齐。
于是「驱动不判、分析器判」的错位一直留着，直到这次原生窗口把它暴露出来。

## 三、独立复核了前提（不轻信自己 10-24 的笔记）

用 UnityPy 直接读 `EtG_Data/StreamingAssets/Assets/enemies_base_001`，
按 Transform 父链走完整子树：

| prefab | 子树对象数 | ParticleSystem | DraGunThirdEyeController |
|---|---|---|---|
| `DraGun`（普通，`465da2bb…`） | 61 | **0** | **0** |
| `AdvancedDraGun` | 65 | 3（全在 `GreenEye` 下） | 1（`particleSystems` 3 条全部解析） |
| `GreenEye` | 5 | 3 | 1 |

三个粒子分别是 `VFX_Gold_Dragun_Eye_Fire_Exhaust`、`…_Interior`、`…_Interior_rear`，
父链实测为 `… > GreenEye > AdvancedDraGun`。
同 bundle 内共 38 个 ParticleSystem（正对照：同一条脚本确实能看见粒子组件，
`DraGun` 的 0 不是索引漏筛出来的假 0）。
全 bundle 只有一个对象暴露 `particleSystems` 字段，就是 `GreenEye`（3 条）。

### 3.1 补上池链路（独立核验方指出的缺口）

核验方指出：光看 prefab 子树不够。客机准入还有一条
`AIAnimator.OtherVFX → vfxPool.effects[].effects[].effect` 的路径
（`src/EtgMultiplayerDragunIntroResources.cs` 的 `AddPool`/`AddRoot` → `AddParticles`），
而那些 effect prefab **可以在子树之外**。若其中任何一个带 ParticleSystem，
这条规则就是可满足的，删它就是真放宽。

实走这条链路（`DraGun` 的 `OtherVFX` 四组），结果：

| 组 | effect prefab | 子树 ParticleSystem | 组件 |
|---|---|---|---|
| `heart_burst` | `VFX_DraGun_HeartBurst` | 0 | Transform/MeshFilter/MeshRenderer/MonoBehaviour |
| `hand_poof_left` | `VFX_DraGun_IntroHandPoofLeft` | 0 | 同上 |
| `hand_poof_right` | `VFX_DraGun_IntroHandPoofRight` | 0 | 同上 |
| `heart_heal` | `VFX_DraGun_HeartHeal` | 0 | 同上 |

四组全是**无子节点的 sprite 叶子**，一个粒子都没有。
⇒ 普通枪龙的 **两条**准入路径（子树 + 池引用）都是 0，
`particleMax>0` 在本票夹具上确实恒不可满足，不是「这次没满足」。

⇒ 普通枪龙**在结构上不可能**产生 `Kind==1` 的部件。
这条断言在本票的夹具上恒假，不是「这次没满足」。

## 四、改了四处

1. `tests/analyze_dragun_receipts.py` `rules_intro` 客机分支：删掉 `particleMax>0`，
   并把为什么删、读数还在哪写成注释。剩 `streams` / `partsMax` / `visibleMax` / `childrenMax` 四条。
2. `tests/fixtures/boss-presentation/dragun/cases.json` 的 `client_rules` 同样删掉 `particleMax>0`。
   **这是独立核验方发现的遗留漂移**：分析器硬编码 `RULES`、从不读这个文件，
   所以它是文档而不是活门禁；但仓库同时声明两套规则集，下一个人照 cases.json 写检查就会把错挂带回来。
   `client_cells` 里的 `particleMax` **保留**——驱动确实还在采集它，它是读数不是规则。
3. 三个金标 `input.json` 的 `particleMax` 由 `3` 改为 `0`。
   原来的 `3` 是 10-24 手写的合成输入，与真实普通枪龙不符；一条不参与判定的单元留着假值，
   下一个读它的人会以为客机本该收到 3 个粒子。
4. 无源码改动。

> 核验方另指出 `partsMax>0` 的驱动文案写的是 "hand-poof/particle parts"，
> 容易被读成「粒子已覆盖」。它统计的是**聚合部件数**，不含 `Kind==1` 语义；
> 删掉粒子规则后这条通道在本票确实无人断言。这符合上面的结构事实（本票不存在该通道），
> 但文案会误导，记在此处而不在本轮顺手改措辞——改文案属于驱动文件，与本轮范围分开。

## 五、验到了什么

- `python tests/analyze_dragun_receipts.py --self-test`：4 个金标全对（`PASS`），
  `pass`/`fail-intro`/`fail-death`/`invalid-missing` 状态与期望一致。
- **变异测试**（证明删掉规则后金标不是空转）：
  - 把 `particleMax>0` 加回去 → `pass` 变 `MISMATCH`，真实 exit=1。规则确实生效过。
  - 分别把 `streams`、`partsMax`、`visibleMax`、`childrenMax` 在 `pass` 金标里归零 →
    四次全部 CAUGHT（exit=1）。删的这一条之外，客机判据没有一条被顺带废掉。
- `fail-intro` 仍失败，且失败原因与粒子无关：把 `pass` 与 `fail-intro` 两个金标展平逐键比对，
  差异**只有**两条，都在 A 端——
  `A.caseCells.intro.cameraZoomMin`（0.75 vs 1.0）与 `introDummyIntroSeen`（true vs false）。
  删粒子规则**没有**把这个反例洗绿。

## 六、边界与未解决

- **没有重跑原生窗口。** 本轮结论是「这条断言不成立 + 移除它不降低覆盖」，
  不是「#92 入场段通过」。`dragun92-dv-20261105b` 的 B 端 `particleMax=0` 是这次问题的
  **症状**；删除断言只说明它不该判失败，不证明客机入场表现合格。
- **两套判据并存，本轮没有合并它们。** #92 在 2026-10-26 以 N1–N5 字段矩阵收口
  （`NATIVE_OBSERVED_REVIEW_REQUIRED`，`transportPassed=True`/`presentationPassed=True`）；
  `analyze_dragun_receipts.py` 是后来 `dragun92-dv-*` 窗口才启用的第二套离线复算，
  与那套矩阵**不是同一组判据**。本轮只修了后者的错挂，没有回头改前者的结论，
  也没有把两者对齐——那是独立议题，不在本轮范围。
- **独立核验方给的两个非缺陷提醒**（本轮不处理，记录以免遗忘）：
  - 删除后，`docs/current/evidence-91/dragun-deathview-20261105.json` 里那条
    `intro: B=FAIL_NATIVE (particleMax>0)` 会从「红」变成「不存在」。
    它不是缺陷修复，是**错挂断言消失**；该窗口的其他判读不受影响。
  - 本轮没有引入替代断言。结构事实决定了本票不存在这条通道，所以「不引入」是对的；
    但若日后普通枪龙真的加了粒子根，需要**另开票**补判据，而不是把这条规则加回来。
- #93（高级枪龙/三眼）的粒子判据**不受影响**，仍属该票。
- 临时脚本 `build/_dragun_particles.py`、`build/_dragun_pool_particles.py`、
  变异用副本 `build/_mut`、票面拉取副本 `build/_i92.json`/`build/_c92.json` 已删除。

