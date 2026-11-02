# #213 Chicken / Snake：补跑受击与死亡相位后仍是 `NO_HOST_FORM`（2026-11-02）

## 为什么重跑

上一轮 `native-371n` 对 #213 的读数是 `NO_HOST_FORM`，但那一轮名单是
`dwell=14;form;transmog=…`——只有 `form`，**没有 `steps` / `death` / `shoot`**，
所以票面分支名里的「受击与异常」「死亡与转化」两个相位根本没被驱动。
独立核验据此判「#213 可以勾」为 **refuted**，并指出需要「变形前后各留可观窗口 + 带 steps/death」的重跑。

本轮就是那次重跑。

## 新名单

`tests/fixtures/enemy-roster/roster-371-transmog.tsv`：

```
76bc43539fc24648bff4568c75c686d1  213:Chicken   dwell=24;form;steps=2;death;shoot;transmog=01972dee…
1386da0f42fb4bcabc5be8feb16a7c38  213:Snake     dwell=24;form;steps=2;death;shoot;transmog=01972dee…
```

- `dwell=24` → 变形在第 12 秒，前后各 12 秒；
- `steps=2` → 驻留内两次非致命命中；
- `death` → 只读记录死亡链；
- `shoot` → 驻留结束后原生 `Mask_Gun` 正常枪击。

窗口 `build/real-play-20261102-transmog213-r2`，`status=PASS`、`entries=2 spawned=2 missing=0 killed=2`，
两具都被正常击杀（`ROSTER-KILL idx=0 dead=1`、`idx=1 dead=1`，`nativePreDeath=1`），
碎片各 `bursts=7 sent=7`。

## 读数

按 `(guid, inst)` 直对（`pair_transmog213_r1.py`，不用时间窗口）：

| 具 | 主机行 | 客机行 | 主机迁移 | 客机迁移 |
|---|---|---|---|---|
| Chicken `76bc4353` | 2 | 2 | **0** | 1 |
| Snake `1386da0f` | 2 | 2 | **0** | 1 |

主机两行内容（`ROSTER-FORM-US`）：

```
guid=76bc4353 … adapter=none state=-1 vis=1 tint=0,0,0,0
             shader=Brave/LitTk2dCustomFalloffTiltedCutout salpha=100 hp=40.0/40.0
guid=1386da0f … adapter=none state=-1 vis=1 tint=0,0,0,0
             shader=Brave/LitTk2dCustomFalloffTiltedCutout salpha=100 hp=1.0/1.0
```

两行唯一差别是 `shadow=` 字段（一行有、一行没有，是采样顺序造成的），
**`vis` / `shader` / `tint` / `salpha` / `hp` 全程没有变化**。

客机那 1 次"迁移"是 `vis: 0 → 1`（生成时可见性翻转），`shader` / `tint` / `hp` 全部不变——
这是客机副本**出生**的顺序，不是形态变化。主机侧那 2 行都采在生成之后（`vis=1`），所以看不到那次翻转。
不是 `CLIENT_EXTRA`，是两端采样起点不同。

## 判定：仍是 `NO_HOST_FORM`，不勾

即使补上了受击与死亡相位，**变形结果这一具都没有形态控制器**（`adapter=none`、`state=-1`），
`shader` / `tint` 全程恒定。票面要的「形态与重生时序」在这两具上**没有可观测对象**。

这与 #205/#212 的 `NO_HOST_FORM` 同源，但结论不同：#205/#212 是**权威端没有死亡剪辑**（判据第 1 条 N/A），
而 #213 票面第 1 条是「本票 focus 层没有候选接线缺口，没有独立待修项」——
这一条**没有被证实**，因为 focus 层（身体动画）自己的表格里还写着
「变形关联的双端时序未证实」「分裂/假死/转化的完整时序未证实」。

按票面「未跑本用例：不得判通过」与「未证实不得当成已失败或完成」，**不勾**。

## 这一轮真正证到的东西

- `Transmogrify` 的**源怪**（`01972dee` BulletKin）两端读数成立：主机 17 行、14 次迁移
  （`hp 15→9`、`tint` 从 `100,100,100,0` 走到 `100,100,100,66` 再淡出），客机 0 行——**客机没采到源怪**。
  这是夹具侧的采样覆盖问题（变形源不在名单里，客机只按产品表里有的 guid 采），不是产品缺陷。
- 变形结果的**死亡**确实发生了（`ROSTER-KILL dead=1`、碎片 `bursts=7 sent=7`），
  所以「变形结果能不能被正常击杀」这一层是成立的。

## 未使用 WINDOW

全部判定读同一窗口内的同实体直对，没有跨序号/跨时间窗口配对。
