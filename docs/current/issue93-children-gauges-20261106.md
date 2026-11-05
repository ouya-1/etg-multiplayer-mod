# #93 N1/N3/N4 附属对象三格：量具补齐与四窗读数（2026-11-06）

关联 [#93](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/93)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
普查依据 `docs/current/boss-applicability-survey-20261106.md` §三。

**产品源码本轮一行未改**；全部改动在
`tests/fixtures/boss-presentation-advanced-dragun-room/`。

## 一、为什么要补量具

普查把这三格判成「缺量具(K)」：原版有产出点，但夹具没有对应读数，
所以「开窗」本身没有意义——窗口里没有东西可读。

| 格 | 原生产出点 | 本轮补的读数 |
|---|---|---|
| N1 入场 | `AdvancedDraGunIntroDoer.cs:41-43` 三具替身 `SetActive(true)`，`:55` 关本体 renderer | 按路径数 `IntroDummy` / `IntroDummy/baby` / `IntroDummy/vfx` 的「存在 / 点亮」，两端各数各的 |
| N3 旧体退役 | `DraGunController.cs:505` 换体后 `Object.Destroy(旧体)` | 换体前普通体亮着的子精灵数（峰值）；客机扫 `bossChildren[id]` 全表挑「actor 不是高级体」的 part 数 |
| N4 三具动画器 | `AdvancedDraGunDeathController.cs:66-75/:110-119` 左/右手与 head 各播各的 | 三具 `tk2dSpriteAnimator.CurrentClip` + spriteId，以及去重后的变化序列 |

发布方式：新增独立一行 `ADVDRAGUN-CHILDREN`，不改既有 `r[0..6]` 的语义
（observation-gate 与既有窗口读数都按那七行解析）。
observation-gate 加了满值 / 全空 / 未换体三组控制，**30 项全过**。

## 二、八个窗口，五处判据缺陷

同候选、同参数（`Seconds=400`、`PostKillHoldSeconds=60`、`Repeats=1`）。

| 窗口 | 目的 | 结果 |
|---|---|---|
| `go93-children-native-a` | 首次三格读数 | N1/N3 成立；N4 只有单帧快照 |
| `go93-armsteps-native-b` | 加变化序列 | N4 拆分时序成立（14 步） |
| `go93-clientarm-native-c` | 加客机帧号序列 | **失败**：24 条全落在 79–104 秒的 idle 段 |
| `go93-abrsplit-native-d` | 只记死亡段（血量门） | **失败**：`clientArmSteps=0` |
| `go93-retain-native-e` | 门改成产品保留表 | **失败**：客机仍 0 条；末段摘要没读到就被我删了目录（见 §五） |
| `go93-retained-native-f` | 复制体离开 `enemyStates` 后从保留表继续采 | 客机拿到 **60 条**，但三条 spriteId 恒为 `242>242>242` |
| `go93-id-native-g` | 改成按变换身份取（不再按路径子串） | 客机仍 60 条恒定，但变成 `46>87>43` |
| `go93-drawn-native-h` | 改读 `part.sprite`（产品自建镜像件） | **客机拿到与主机同先后的 60 条** |

五处都是我写错的判据，不是产品缺陷：

1. **「帧号变了就记一条」在 idle 段就会填满缓冲。** 主机的左右手空闲时本来就循环换帧
   （`lefthand_idle#46` → `#87`…），拿整行去重等于每帧都是新值。改成只按**剪辑名**去重
   （`AdvClipKey` 剥掉 `#帧号`），并把客机侧改成 0.25 秒节流。
2. **`!replica.healthHaver.IsAlive` 不是客机的死亡门。** 客机血量只由带 health 位的
   0x70 帧写入（`src/EtgMultiplayerBosses.cs:902`），而主机的**死亡帧不带血量**，
   于是复制的 `GetCurrentHealth()` 永远停在最后一次 >0 的值。窗口 d 里
   `advancedRetired=0`、`clientArmSteps=0` 都是这一条造成的。
3. **改成保留表之后仍然 0 条，因为采样在更早一步就返回了。** 死亡后复制体离开
   `enemyStates`，`BossFixtureFindReplicaBoss()` 返回 null，`SampleAdvancedClient`
   第一句就 `return`——门再对也走不到。修法是在 `replica == null` 时从
   `bossChildrenRetirements` 里取同一具继续采。
4. **读错对象**：拿到 60 条之后读的是 `part.source.spriteId`。`source` 是复制体 prefab
   上那具**被产品关掉的原件**，它的 animator 冻结在初始帧 ⇒ 60 条恒定（窗口 f 的
   `242>242>242`、窗口 g 的 `46>87>43` 都是这么来的，后者正是三个 prefab 初始 spriteId）。
   要读的是 `part.sprite`——产品自建并逐帧 `SetSprite` 的那具镜像件。

## 三、已取得的读数

### 主机（窗口 b / d）

```
CHILDREN  introDummy=3/3  oldBodyParts=30  armSteps=14
ARMSTEP   t=301.63  LeftHand:lefthand_idle#46        > RightHand:righthand_idle#87          > head:head_idle#31
          t=304.01  LeftHand:death_hand_left_explode#384 > RightHand:death_hand_right#373     > head:death_head_left#420
          t=306.02  LeftHand:death_hand_left_explode#242 > RightHand:death_hand_right_explode#388 > head:death_head_right#421
          ...
          t=312.72  LeftHand:death_hand_left_explode#242 > RightHand:death_hand_right_explode#242 > head:death_head_explode#382
```

左臂先炸 → 2 秒后右臂 → 再 1.5 秒头部，与 `AdvancedDraGunDeathController.cs:78-110`
的 2s / 1.25s / 0.5s 一致。

### 客机（窗口 a / b）

```
CHILDREN  clientIntroDummy=3/3  clientNormalParts=29  clientAdvancedSeen=1  clientNormalDropped=1
```

换体后旧体的镜像表真的退到 0。判据写的是「**曾见 29 → 现 0**」才算退役；
从没见过记 `0/0`，不当成已退役（observation-gate 有对应负控）。

### 产品侧（同一窗口）

```
主机  BOSS-INTRO-MATERIAL id=35 sprite=9   flags=89 visible=1
      BOSS-INTRO-MATERIAL id=85 sprite=129 flags=91 visible=1
      introMat:290/2  introMatMiss:0/0  introNoMat:0/0  introBad:0
客机  introOn=1 ×29   introBad:0
```

## 四、客机侧同一时序（窗口 `go93-drawn-native-h`）

```
idle 9 → 左臂 explode（右臂仍 deathRight）5 → 右臂也 explode（头还在 death_head_*）19+3+5
      → 三具全 explode 11
```

主机 14 条 `ARMSTEP` 的先后是：idle → 左臂先 explode（右臂首帧）→ 右臂 explode（头还在
`death_head_left/right` 之间来回）→ 头落到 `death_head_explode`。**两端同序**。

这一格到此为止成立的是「客机三个部件按与主机相同的先后切换」，不是逐帧等值：
客机按 0.25 秒节流采样（60 条），主机按剪辑名变化记（14 条），两端采样率不同，
所以只能比**先后**，不能比条数。

## 五、边界

- 客机侧读的是 `part.sprite`（产品自建并逐帧 `SetSprite` 的那具）。
  读 `part.source` 会永远停在 prefab 初始帧——这是本票第五处判据缺陷（见 §二 第 4 条）。
- 两窗 wrapper 都自报 `INVALID(fixture-exit:1)`——是该夹具一贯的
  `INCOMPLETE(native-presentation-not-implemented)` 收尾值，不是新失败
  （两端 NRE=0、`transportPassed=True`、`floorAfter=5`/`DraGunRoom01`/`pinUsed=False`）。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

## 六、一次自己造成的证据丢失（照实记）

窗口 e 跑到 `t=306` 刚进死亡段时，我在读末段摘要**之前**就把
`build/go93-retain-native-e` 删掉了，所以那一窗的 `ADVDRAGUN-CHILDREN` 终值没有留存。
删前确认过的事实只有两条，都来自当时的实时 tail：

- 主机 `ARMSTEP` 已记到 14 条，末条 `head:death_head_explode#382`；
- 客机 `ADVDRAGUN-CLIENTARM` **0 条**。

第一条与窗口 b/d 的读数一致（可复现），第二条正是 §二 第 3 条判据缺陷的直接证据。
后续窗口的清理一律先落盘摘要再删目录。
