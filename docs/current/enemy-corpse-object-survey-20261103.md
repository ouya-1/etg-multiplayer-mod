# 敌人 prefab 的 `CorpseObject` 普查（2026-11-03，只读）

关联 [#412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/412)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 为什么查这个

产品的尸体位置通道 `MsgCorpseState`（0x87）只在死亡描述符策略为 `CorpseAuthoritative` 时认领尸体
（`NoteCorpseClaim`），而 `CorpseExpectedNatively` 要求原生 `actor.CorpseObject != null`
—— 这与原生 `decompiled/AIActor.cs:3039` 的留尸分支是同一个条件。

所以「这具敌人原版留不留尸体」直接决定 0x87 有没有东西可同步。
以前这条只能靠运行时读数反推；现在可以直接读 prefab。

## 方法

`tools/inspect_enemy_corpse_objects.py`（本轮新增，只读 UnityPy，不 deref 外部 CAB、不启 Unity）：

```
python -I tools/inspect_enemy_corpse_objects.py \
  --bundle "<game>/EtG_Data/StreamingAssets/Assets/enemies_base_001" --name Spectre
```

判定：`m_PathID == 0` ⇒ **null**（原版不留尸体）；`m_FileID == 0` ⇒ local；
`m_FileID != 0` ⇒ 引用在外部 CAB。

## 结果

`enemies_base_001` 共 **260** 个带 `AIActor` 的 prefab，其中 **112 个 `CorpseObject` 为 null**
（约 43%）。样例：FleshCubeGuy、GrenadeGuy、Blobulon、Bombshee、Shelleton、KeybulletMan、
MushroomGuy_Small、CoalGuy、Revolvenant、Mouser、**TankTreader**、Fusebomb、
Tutorial_Gun_Turret、BossFinalRogue…

有尸体的对照：`BulletKing`（local，`BulletKingCorpse`）、`Blobulord`（local）、
`GunNut` / `GunNut_Spectre`（external）。

### #412 的直接结论

`Spectre`（GUID `56f5a0f2c1fc4bc78875aea617ee31ac`）的 `CorpseObject` **就是 null**。
这解释了 `build/real-play-20261102-spectre-rootpose-r2` 里的全部读数：

- 客机副本 `hp=2.5 dead=0 x=168.010` 冻结，随后 `ROSTER-ROOT-GONE`；
- 主机同一段 `167.750 → 163.188`（约 4.5 单位）继续漂移；
- 0x87 全程没有认领 —— **不是通道坏了，是这具原版就没有尸体可同步**。

客机看到的残差是「正在播放 `die` 的垂死 actor 本身在被击退漂移」，而 0x10 已因墓碑停发。

## 边界

- 只读了 `enemies_base_001` 一个 bundle；其他 bundle（Boss 专属、DLC）未读，
  112/260 是**这个 bundle 的**数字，不是全游戏。
- `StealthDeath` 在该 typetree 里全部读到 `null`（未序列化），不能据此断言其为 false；
  本工具只把它原样记录。
- 这是静态资源读数，**不是原生验收**，不改变任何票的勾选状态。
- 外部 CAB 引用（`GunNut` 一类）未 deref，只记录 `m_FileID`。

## 对 #412 的处置含义

「无尸体敌人的垂死漂移」覆盖 43% 的 prefab，不是单票单敌人的窄缺口。
要补它必须给死亡演出期一个位置来源，而最小改法（推迟所有敌人的移除）会改变全局移除时序 ——
这正是 #412 票面此前记录为「不做」的那条。本文给出的是**范围依据**，不是实现许可。
