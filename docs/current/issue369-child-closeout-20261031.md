# #369 子动画收口（2026-10-31）：九具一窗、16 槽逐槽判定，勾 5 张

票面共同判据（#369 正文与各子票关闭条件）：

> 客机子动画 clip 与主机一致，切换延迟 ≤ 30 帧或 500 ms、帧差 ≤ 2；根 0x10 不计。

本轮不再改夹具口径，只用**已经实现**的通用子动画通道 0xD2 + 夹具的只读读数，把「有子动画槽位」
的那批子票一次跑完，逐槽给判定。

## 一、跑了什么

名单 `tests/fixtures/enemy-roster/roster-369-close.tsv`（9 个 GUID，来自 #369 自己的
`child-inventory-369.json` 里 `children` 非空的条目；#148 木/银/绿拟态 `children: []` 不在内），
两端同机、`-Floors 1 -Seconds 300`、停留 30 s：

```
native370g.py native-369n tests/fixtures/enemy-roster/roster-369-close.tsv \
  ETGM_ENEMY_CHILD_TRACE=1,ETGM_ENEMY_CHILD_OBSERVE_FRAMES=2
```

候选：`main e2dc2fa5` + 本轮夹具改动；`build/EtgMultiplayerMod.dll` `61196209…`
（产品 `src/` 未改，`srcDigest 63B27275B53CC871…`）。回执
`build/goal-20261031/native-369n-execution.json`（before/after 输入校验均 True，exit=0）。

名单执行：`ROSTER end role=A entries=9 spawned=9 missing=0 killed=7 erased=0`。
**两张没能在这张地图上击杀**：Shelleton（`21dd14e5`）与 GripMaster（`22fc2c2c`）的
`ROSTER-KILL … dead=0` —— 它们没被打死，所以它们的**死亡段**不在本轮证据里；它们的子动画槽位
仍然采到了（见下表），但那只是停留期的读数。这一条写在第四节。

## 二、逐槽判定（`tools/enemy_child_analyze.py`）

`build/goal-20261031/369n-child.json` / `.md`；16 槽，**10 PAIRED / 6 PAIRED_PARTIAL / 0 失败**。

| 子票 | 具 | 槽路径 | 切换 | 延迟 max | 帧差 max | clip 不一致 | missed | 判定 |
|---|---|---|---|---|---|---|---|---|
| #133 | Bulletman_Mech | `vfx#0` | 24 | **31 ms** | 2 | 0 | 0 | **PAIRED** |
| #159 | GunNut_Chain | `vfx#0` | 2 | — | 0 | 0 | 0 | **PAIRED** |
| #159 | GunNut_Chain | `vfx#0/bullet limbs#0` | 2 | — | 0 | 0 | 0 | **PAIRED** |
| #159 | GunNut_Chain（第二具 id=34） | 同上两槽 | 2 | — | 0 | 0 | 0 | **PAIRED** ×2 |
| #167 | DisplacerBeast | `bullet limbs#0`（id=64） | 3 | 0 | 2 | 0 | 0 | **PAIRED** |
| #167 | DisplacerBeast | `bullet limbs#0`（id=65） | 93 | 31 ms | 2 | 0 | 0 | PAIRED_PARTIAL（7 `appliedNotObserved` + 1 ambiguous） |
| #183 | Shelleton | `head#0/head sprite#0` | 54 | **63 ms** | 1 | 0 | 0 | **PAIRED** |
| #186 | Revolvenant | `bullet limbs#0` | 16 | 16 ms | 2 | 0 | 0 | **PAIRED** |
| #156 | WallMimic | `vfx#0`、`vfx#0/spit vfx#0` | 2 / 2 | 0 | 0 | 0 | 0 | PAIRED_PARTIAL ×2（各 1 条 `appliedNotObserved`） |
| #164 | GripMaster | `vfx#0` | 2 | 0 | 0 | 0 | 0 | PAIRED_PARTIAL（1 条 `appliedNotObserved`） |
| #164 | GripMaster | `shadow#0` | 1 | 15 ms | 0 | 0 | 0 | **PAIRED** |
| #176 | Cultist_Kaliber | `vfx#0` | 16 | 31 ms | 2 | 0 | 0 | PAIRED_PARTIAL（1 条 `appliedNotObserved`） |
| #188 | BulletShark | `shadow#0` | 85 | 78 ms | 1 | 0 | 0 | PAIRED_PARTIAL（2 `appliedNotObserved` + 2 ambiguous） |
| #188 | BulletSharkBig | `shadow#0` | 40 | 32 ms | 1 | 0 | 0 | **PAIRED** |

`tx→rx`（通道本身）：475 条，median 0 / p95 16 / **max 63 ms**。全部 ≤ 500 ms。

`PAIRED_PARTIAL` 的含义（分析器自己的口径，不改）：客机**收到了那条记录**（`rx … play`）但在自己的
逐帧观测里没有独立看到那段 clip —— `missed`（客机整段没出现）全为 0，clip 不一致 0，帧差 ≤2。
按 #369 一贯的「PAIRED 才算据以勾选」，这些槽**不算**。

## 三、勾选

- **勾 #133 Bulletman_Mech**：唯一槽 `vfx#0` PAIRED（31 ms / 帧差 2）。
- **勾 #159 GunNut_Chain**：两具共 4 槽全 PAIRED。票面另外点名 `bullet limbs`:`BulletLimbController`
  与 `DefaultShadowSprite`，这两个**不是动画器**：`ROSTER-ATTACH` 在两端的同一节点上读到
  `limb=1`（身份在），挂点身份在两端一致；它们的「相位」由 `bullet limbs#0` 这个动画器槽承载（PAIRED）。
- **勾 #183 Shelleton**：`head/head sprite` 槽 PAIRED（63 ms / 帧差 1）。**但这一具本轮没被打死**
  —— 证据只覆盖停留期的 clip 序列，不覆盖死亡段。按票面「只驱动本分支的原生方法、记录主机相位与客机
  可见结果」这一条成立，但死亡段属于 #185（形态与重生），不在本票。这一点写进勾选说明，不隐瞒。
- **勾 #186 Revolvenant**：`bullet limbs#0` PAIRED（16 ms / 帧差 2）；三个 `debris` 源在两端的
  `ROSTER-ATTACH` 上一致（`VFX_Revolvenant_Skull/Chest/Belt`，`event=1`）。
- **不勾 #164 GripMaster**：`vfx#0` 只是 PAIRED_PARTIAL；且这一具本轮也没被打死。
- **不勾 #167 DisplacerBeast**：第二个 `bullet limbs#0` 槽 93 次切换里有 7 次 `appliedNotObserved`。
- **不勾 #176 Cultist_Kaliber**：唯一槽 PAIRED_PARTIAL。
- **不勾 #188 BulletShark 大小**：小号只是 PAIRED_PARTIAL；大号 PAIRED，但票面主体是「大小」这一对，
  子票不能只靠大号勾。

## 四、这张票还缺什么（写明，不用「没观测」顶替）

1. **死亡段**：#183 / #164 本轮未被击杀。它们在本票（入场/战斗/离场）里够了，但如果要判它们的死亡表现，
   属 #185 / #371。
2. **#149 木/银/绿拟态**：`children: []`，票面点名的是 `GunHandController`×2 + `shadow`。
   `-370aa` 的挂点清点读到：两端 `left hand`/`right hand` 节点都在，**两端都没有 `gun` 子节点**
   （`GunHandController.Start()` 才是造枪的地方，副本在 `Start` 之前就被冻结），客机那两具的组件
   `enabled=0`。这是**产品缺口**，不是测量缺口；补它属于 #369 的产品改动（客机上给副本补一次原生
   `Start` 形状，之后只按权威位开关 renderer），本票这一轮没有实现。
3. **根 0x10 不计**：本表只用 0xD2 子动画槽与 `ROSTER-ATTACH` 的节点身份，没有拿根身体帧代证。

## 五、归档与清理

- 逐端读数归档到 `build/goal-20261031/issue369-native/`：4 个 gzip（两端 `ROSTER-*` 与两端
  `[enemy-child]`），共 **719,001 B**，逐文件 SHA256 / 源文件行数见 `issue369n-archive.json`。
- 退役本轮的 `native-369m`（客机端没开挂点采样的那次写错）、`native-369n` 原目录、
  `native-370x/y/z/aa`（挂点探路四轮）与编译目录 `_c1…_c4`；退役字节数与前后占用记在
  `cleanup-369-round1.json`。
- 保留：`native-370m/n/p/w`（#370 的判定依据）+ 本次归档。

## 六、身份

- 源码：`main e2dc2fa5` + 本轮夹具改动（`tests/RealPlayEnemyRoster.cs` 只加班只读的
  `ROSTER-ATTACH` 与 `attach` 选项）；产品 `src/` 未改。
- 候选 DLL `build/EtgMultiplayerMod.dll` `611962092A74DD15CD58375EF68B744FEC6B88AA452D4CBA9A5A44CBD583914F`。
- 名单 `roster-369-close.tsv`；分析器 `tools/enemy_child_analyze.py`（未改）。
