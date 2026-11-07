# #95 N2 客机机甲部件：0xAD 镜像通路打通（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、上一轮停在哪儿

窗口 `rat-mech-native-c` 拿到的是「两端建的是同一对装配件」：

```
A  -#214#1>-#168#1  → blank#121#1>blank#121#1   678 样本  differ=True  changed=True
B  -#214#0>-#168#0  → 恒定                        843 样本  differ=True  changed=False
```

客机那两具**存在、身份也对**，但全程无剪辑、`AutoAim=0`。当时记的两条可能原因是
`HasMirroredBossChildren` 不含该 GUID、副本 MonoBehaviour 全关。本轮确认前者是**唯一**原因。

## 二、根因

`MetalGearRatController.Tailgun` / `.Radome` 是 `MetalGearPart { AIAnimator, PixelCollider,
AutoAimer, ... }`（`decompiled/MetalGearRatController.cs:8-28`），各自带独立 `AIAnimator` +
独立 sprite。UnityPy 直读 `enemies_base_001` 证实层级是

```
MetalGearRat
  TailGun        [tk2dSprite, tk2dSpriteAnimator, AIAnimator]
    Radome       [tk2dSprite, tk2dSpriteAnimator, AIAnimator]
    VFX / VFX 2  [同上]
```

原生由 `MetalGearRatController.Update` 按部件血量播 `destroy_tailgun` / `destroy_radome`
（`:64`/`:81`）。客机副本上所有 MonoBehaviour 被 `enabled=false`
（`src/EtgMultiplayerMod.cs:2759-2762`），所以这两具在客机上没有任何驱动源——
除非产品把它们纳入 0xAD 子件镜像。而 `HasMirroredBossChildren` 是一张按类型/GUID
点名的白名单，MetalGearRat 不在里面。

## 三、改动（产品 1 文件 +31 行）

`src/EtgMultiplayerBossChildren.cs` 三处，全部沿用既有 Meduzi crawl / MineFlayer 倒计时的形状：

| 位置 | 改动 |
|---|---|
| `HasMirroredBossChildren` | 加 `GetComponent<MetalGearRatController>() != null` |
| `BossChildSources` | 只取 `mech.Tailgun.AIAnimator.sprite` 与 `mech.Radome.AIAnimator.sprite` 两具 |
| `BossChildSourcePath` | 按控制器引用认这两具，登记为 `$etgm-metal-gear-rat/tailgun/`、`.../radome/` |

按**控制器引用**而不是 GameObject 名（`TailGun`/`Radome` 是 prefab 里的名字，改名即失效）。
不枚举全量降级：本体、`intro dummy`、`VFX` 各有自己的通道，顺带镜像会凭空多出客机专有对象。

## 四、窗口 `rat95-mirror2-20261106`

候选 `build/EtgMultiplayerMod.dll`（`BUILD-OK NOT-DEPLOYED`，未正式部署）；
`-Cases mech-transition -Seconds 180 -Observation Motion`；两个真实 `EtG.exe`
（A PID=15780 / B PID=77792）。

```
RAT-ANALYSIS verdict=PASS failures=0
产品日志两端各一条：
  boss children mapped id=1 guid=4d164ba3f62648809a4a82c90fc22cae count=2 valid=True
```

客机镜像件读数（`part.sprite`，即产品自建并逐帧 `SetSprite` 的那一具）：

```
mechMirrorSeen=true  mechMirrorChanged=true
steps = 214>168  150>141  212>163  162>148  447>429  468>430  459>433
        456>452  467>451  448>471  465>435
```

12 个互不相同的帧对，两具各自变化。**这是「客机也在驱动这两具」的第一个直接读数。**
与原件读数分开记：`mechPartFirst/Last = -#214#0>-#168#0` 恒定的那两具是 prefab 上的原件，
产品按设计不驱动它们，拿它判红等于要求产品去跑副本的 AI。

## 五、一处我自己的判据缺陷（本轮修掉）

第一窗 `rat95-mirror-20261106` 判 `FAIL_NATIVE`，失败项是 `the client draws the mech
TailGun/Radome through the product 0xAD mirror table`。读 JSON：

```
mechMirrorFirst=none  mechMirrorLast=150>141  mechMirrorChanged=true
```

产品一直是对的。`none` 是**首帧采样时产品那张表还没建**（0xAD 表在 `GetBossChildren`
首次被调用时才建）。判据写成了「首帧必须读到」，改成「曾经**两具都**读到帧号」
（`none` 与 `->` 都不算），并把去重序列记进收据。**判据没有放宽**：仍然要求
「两具都有帧号」，只把「哪一帧开始有」这个与产品无关的时序排除掉。

## 六、边界

- 只证明客机**画出了**这两具、且帧号在变，不证明帧号与主机逐帧等值（0xAD 不传剪辑名）。
- 客机仍无机甲房接管：`zoomMax=1.0`，`UNCOVERED(product-gap:rat-mech-room-transition)` 照旧。
- `fixture:staged-same-room` / `fixture:pitfall-physics` 照旧。
- 同机双进程；Steam/异地四端仍属 #15。

## 七、#95 整体仍不勾

这一格补的是 N2 附属对象。整票 4 个子项里：

| 子项 | 状态 |
|---|---|
| N1 入场（主机） | 成立（`darkSeen`、`ambientIntensity 1→0.1`、dummy+lights、`ambientSettled=1`） |
| N1 客机侧 | 不可归因（单房间夹具，`UNOBSERVED(fixture:client-dark-same-room)`） |
| N2 附属对象 | **本轮补齐**：两端同一对部件、客机由 0xAD 驱动且帧号在变 |
| N3 转阶段 | 主机成立；客机无 Punchout 通道、无跨房接管 |
| 客机跨房接管 | 仍缺（`product-gap:rat-mech-room-transition`） |

客机侧三格仍不可归因或缺通道，所以 **#95 仍是 0/4**。已勾数不变。
