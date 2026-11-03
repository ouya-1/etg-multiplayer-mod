# #318 `jammed-replica-body-parts`：Ammoconda 双端节段材质（2026-11-03）

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)
（`product-gap:jammed-replica-body-parts`）、[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 本轮做了什么

上一轮把 `phantom=force` 改成调原生 `AIActor.BecomeBlackPhantom()`（`decompiled/AIActor.cs:1903`），
编译通过但窗口在 foyer 握手超时、没跑到 roster。本轮把它跑通，并补了一件此前**根本不存在**的量具。

### 量具缺口（这一条值得单独说）

产品探针 `JAMMED-BODY`（`src/EtgMultiplayerJammed.cs:1046-1058`）遍历的是
`healthHaver.bodySprites`。主机侧蛇身节段确实在这一群里
（`decompiled/BashelliskBodyController.cs:68` 把它们 `Add` 进去），
但**客机的节段视图不在**：它们是产品自己按 0xAC 建的独立根对象
（`src/EtgMultiplayerReplicaParts.cs:220` → `CreateRocketSprite`，`new GameObject(name)`、不挂父节点）。

所以「客机节段有没有跟着黑化」这件事，在补量具之前**没有任何读数**；
修没修、修对没修对，都只能靠读代码猜。本轮在夹具里补了 `ROSTER-PART-SHADER`
（`tests/RealPlayEnemyRoster.cs`，名单选项 `parts`）：

- 主机读 `BashelliskHeadController.Body` 的原生节段（跳过头部自身，根精灵另有读数）；
- 客机扫全场的 `EtgmBossPart_<wireId>_<i>`（**必须全场扫**——它们是根对象，
  `GetComponentsInChildren` 一个都找不到；这一版我先写错过一次，`parts=0` 才暴露出来）；
- 每一项写成 `画着没有:shader 名`。只报 shader 名不够：换对了材质但 renderer 关着的节段
  在画面上一片都没有，票面要的「不是占位、不是静默不画」要求这两件事分开写；
- 只用 `sharedMaterial`——`.material` 会实例化材质，那就是改产品，读数会污染被观测对象。

## 读数

窗口 `build/_318jam13`（候选 `local/issue4-20261103-095049159-de3ffca1`，
`-Floors 1 -Seconds 300`，名单 `roster-318-jammed-boss.tsv`，dwell=40）：

| 端 | phantom | 节段 | 结果 |
|---|---:|---:|---|
| A 主机 | 1 | 10 | 全部 `1:Brave/LitCutoutUberPhantom` |
| B 客机 | 1 | 10 | 全部 `1:Brave/LitCutoutUberPhantom` |

同一具、同一时刻（`tc` 132671437 / 132671468，Δ31 ms；这是非时间敏感属性，
按预登记窗口 `N=2, T=100ms` 配对，判定标 `WINDOW(Δt=31ms, Δseq=0)`）。

客机侧的 `phantom=1` 不是夹具强制的：A 端 `JAMMED: key=60 ... jammed=1`，
B 端 `JAMMED-REPLAY: key=60 ... jammed=1 boss=1 forced=0`，即复制体黑化来自主机状态，
由产品自己在本端调 `BecomeBlackPhantom()` 落地（`src/EtgMultiplayerJammed.cs:891`）。

### 阴性对照（`build/_318jam14ctl`）

只有「黑化时是 phantom 材质」还不足以排除「这量具无论什么都报 phantom」。同一具、同一窗口配置，
`curse=0` 不加 `phantom=`：

| 端 | phantom | 节段 | 结果 |
|---|---:|---:|---|
| A 主机 | 0 | 10 | 全部 `1:Brave/LitCutoutUber` |
| B 客机 | 0 | 10 | 全部 `1:Brave/LitCutoutUber` |

两端都回到普通 shader ⇒ 量具会随状态变化，上面的读数不是恒真。

## 三处必须写清楚的边界

1. **这一窗的 `blackPhantom=1` 不能记在原生掷骰头上。** 日志顺序是
   `PHANTOM-FORCE-APPLY`（`before=0 after=1`）先、`ROSTER-CURSE-RESULT`（`blackPhantom=1`）后，
   是夹具先强制、再回报。要单独看原生掷骰结果，必须用不含 `phantom=` 的名单另跑。
   （上一轮 `_318jam3` 曾有过一次纯掷骰读数：`curse=10` 通道生效但没掷中，`blackPhantom=0`。）
2. **截图不是像素证据。** 本轮顺手给 `parts` 选项加了 `ROSTER-PART-SHOT`，两端各落了一张 PNG。
   实际看图：画面里是玩家和房间中央，**Boss 不在取景框内**（那个红色物体是场景里的可破坏物）。
   所以这两张图只能证明「夹具能截图」，**不能**用来证明「客机画面上确实有黑化节段」。
   票面的「真实呈现（不是占位、不是静默不画）」在像素层面**本轮仍未证**。
3. 本轮**产品源码一行未改**。`ApplyReplicaPartJammed` 早已在 `main` 上
   （`a7578b12` / `51c876f4`）；本轮补的是读数和原生窗。

## 独立核验

`verify-318-parts`（wf-verifier / Opus 5.5，只读）判定 **confirmed**，要点：

- `ApplyReplicaPartJammed` 只看本端 `actor.IsBlackPhantom`（`src/EtgMultiplayerReplicaParts.cs:293`），
  拿不到 shader/参数时不假装黑化（`:303-304`），非黑化时主动还原基线（`:307-310`）；
- 客机的 `IsBlackPhantom` 本身来自主机（`src/EtgMultiplayerJammed.cs:769` 分包、`:843` 楼层快照），
  由产品自己调 `BecomeBlackPhantom()` 落地（`:891`），不是夹具写进去的循环自证；
- 节段视图与根精灵是**两个**可观测对象（根走 `MirrorJammedShader`，节段走本模块），
  所以节段的 phantom 材质不是根精灵那次赋值顺带产生的；
- `CreateRocketSprite` 只在 `source.usesOverrideMaterial` 时复制源材质
  （`src/EtgMultiplayerRocketSync.cs:397-401`），阴性对照也实测全部 `Brave/LitCutoutUber`
  ⇒ 排除了「prefab 本身就带 phantom 材质」这条替代解释。

## 由此暴露的相邻缺口（本轮未修，未验证）

`BossChildIsNativeBodySprite`（`src/EtgMultiplayerBossChildren.cs:408-418`）只认两类精灵：

```csharp
AIAnimator.ChildAnimator.IsBodySprite && ChildAnimator.sprite == part.source
// 或 TankTreaderController 的 hatch / guy
```

而 Beholster 把眼睛/瞳孔登记在 `BeholsterController.cs:82,87`、六条触手身体登记在
`BeholsterTentacleController.cs:181`——这些都在 `healthHaver.bodySprites` 里、
**原生会给它们换 phantom 材质**，但它们不是那唯一一个 `AIAnimator.ChildAnimator`。

`EtgMultiplayerBeholsterChildren.cs:306-311` 要求 14 个源**互不相同**（`seen.Add` 重复即 Skip），
而 `ChildAnimator.sprite` 只能等于其中一个 ⇒ 推断：黑化 Beholster 的客机眼睛/瞳孔/触手
只有至多一个部件会换到 phantom 材质。

**这是静态推断，本轮没有跑黑化 Beholster 的原生窗，没有读数。** 按项目规则不能凭推断算缺陷已证，
所以：不勾该项、不据此改产品。需要一轮 Beholster 黑化的 `ROSTER-PART-SHADER` 才能定性。

## 逐轮清理

删除窗口 `_318jam7`（78 MB）、`_318jam11`、`_318jam12`、`_318jam13`（79 MB）、
`_318jam14ctl` 的全部 `native/` 运行副本，以及 `_318jam8/_318jam9/_318jam10` 编译检查目录。
保留 `docs/current/evidence-318-parts/readings.json`（4 KB，两端原行）；
输入 `tests/fixtures/enemy-roster/roster-318-jammed-boss.tsv` 保留。

---

# 追加：Beholster 侧是真缺口，已修（2026-11-03）

上面那节把 Beholster 写成「静态推断，未跑原生窗」。**原生窗跑了，推断成立，而且是真缺陷。**

## 修前的原生读数（窗口 `build/_318beh2`）

`ETGM_JAMMED_PROBE=1` 打开产品自己的探针，同一具 Beholster（id=60）两端：

```
A(主机) ROSTER-PART-SHADER ... body0=1:Brave/LitCutoutUberPhantom@Beholster(Clone)
                              body1=1:tk2d/CutoutVertexColorTintableTilted@eye
                              body2=1:Brave/LitCutoutUberPhantom@sprite
                              body3..8=1:Brave/LitCutoutUberPhantom@tentacle ×6
                              bodies=9
B(客机) JAMMED-PROBE: tag=tick role=B ... phantom=1 main=Brave/LitCutoutUberPhantom
                              bodies=1 children=14 eligible=0 phantom=0
```

主机原生 `healthHaver.bodySprites` 里 9 个精灵、其中 **7 个非根精灵是 phantom**；
客机 14 个部件视图 **一个都没换**。这就是缺口本身，不需要再推断。

## 修法与一次自我纠正

`BossChildIsNativeBodySprite`（`src/EtgMultiplayerBossChildren.cs`）加两支：
`BeholsterController.pupilSprite` 与每个 `BeholsterTentacleController.sprite`。

**第一版我还放了 `eyeSprite`，跑出来是错的。** 窗口 `_318beh3` 的主机读数：

```
body1=1:tk2d/CutoutVertexColorTintableTilted@eye     ← 眼睛在主机上根本不是 phantom
```

原因在 `decompiled/BeholsterController.cs:146`：`LateUpdate` **每帧**都写
`eyeSprite.usesOverrideMaterial = false`，于是 `UpdateBlackPhantomShaders` 写进该精灵自身材质的
phantom shader 永远到不了 renderer。**登记在 `bodySprites` 里 ≠ 画出来是 phantom**——
第一版按「谁被登记」判定，而正确的判据是「谁真的被画成 phantom」。眼因此被移出，注释里留了这条原因。

改后（窗口 `build/_318beh4`）：客机 `children=14 eligible=7 phantom=7`，
与主机 7 个非根 phantom 精灵（pupil + 6 触手）**数目与身份都对上**；
dwell 内 40 次采样全部是 `14/7/7`，没有波动。

根精灵不在此列：它由 `MirrorJammedShader` 单独负责（`ApplyBossChildJammedMaterial` 只管子部件）。

## 独立核验

`verify-318-beholster-fix`（wf-verifier / Opus 5.5，只读）对**改后**版本判 **confirmed**：

- 放行集合 `{pupil} ∪ {每个触手 sprite}` 与主机实测的非根 phantom 集合逐一对上；
- 排除眼是正确的、不是缺口，理由即 `BeholsterController.cs:140-153`；
- 六条触手的 **枪** 精灵在 `BeholsterTentacleController.cs:179-181` 只被挂载/加描边、
  从未 `RegisterBodySprite`，因此排除是对的；
- 它自查过的另一条原生换色路径（`AIActor.cs:1343-1372`，`aiShooter.CurrentGun`）在 Beholster 上
  没有对象——`children=14` 就是 眼+瞳+6 身体+6 枪，主机 body 表里没有任何手部精灵。

它同时写明：**执行证据是我提供的读数，它只做了静态审读**，没有自己跑窗口。

## 边界

- 本轮验证的是「客机部件视图拿到了 phantom 材质」（产品读数 `phantom=7`），
  **仍不是像素验收**：没有放大截图确认这 7 个部件在客机屏幕上真的以黑化外观呈现。
- 只在 Beholster 与 Ammoconda 两族上取过证；其它 `bodySprites` 用法（若有）未普查。
- 产品协议与通道语义未改：只改了「哪些视图有资格接收既有材质」这一判定。

## 补：核验者指出的剩余缺口，已用测量关掉

`verify-318-beholster-fix` 先给 `unverifiable`、后给 `confirmed`，两次都点到同一处：
`AIActor.UpdateBlackPhantomShaders` 还有一条**不在 `bodySprites` 里**的换色路径——
`aiShooter.CurrentGun.GetSprite()`（`decompiled/AIActor.cs:1343-1372`，`_ApplyFade=0.3`）。
它没有 Beholster 的组件清单，无法排除这具 Boss 身上也挂着 `AIShooter`，
所以「谓词没漏」这句话它只能写成推理。

**这一条我自己先判断错了一次**：我一度认为 `UpdateBlackPhantomShaders` 有
`bodySprites.Count == m_cachedBodySpriteCount` 的早退（`:1306`），黑化时数量没变所以不会进去。
读 `:1910` 才发现 `BecomeBlackPhantom` 先把 `m_cachedBodySpriteCount = -1`，早退不成立，
那段枪的代码**确实会跑**。核验者是对的。

关掉它的办法是直接量，于是给主机的 `ROSTER-PART-SHADER` 加了两个字段：
`shooterGun=`（有没有 `aiShooter.CurrentGun`）与 `gunSprite=`（那个精灵的 shader 与对象名）。
窗口 `build/_318beh6` 两端读数：

```
A(主机) ROSTER-PART-SHADER ... phantom=1 ... shooterGun=0 gunSprite=- ...
B(客机) JAMMED-PROBE: tag=tick role=B ... children=14 eligible=7 phantom=7
```

**Beholster 没有 `aiShooter`**，所以 `AIActor.cs:1345` 的
`if (!base.aiShooter || !base.aiShooter.CurrentGun) return;` 直接返回，那条路径对这具 Boss 不适用。
「14 个子部件 = 眼+瞳+6 身体+6 枪，所以没有对象」这条推理因此换成了实测的 `shooterGun=0`。

边界照旧：这条排除只对 **Beholster** 成立。其它 Boss 若有 `AIShooter`，枪精灵的 phantom 换色
仍然不在 `BossChildIsNativeBodySprite` 的覆盖范围内——本轮没有普查，不当作已覆盖。
