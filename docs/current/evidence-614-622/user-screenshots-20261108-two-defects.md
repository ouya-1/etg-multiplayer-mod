# 用户实机截图（2026-11-08）：两处可见缺陷的直接证据

## 一、激光贴图不对——已定位并修复

用户截图（`H 13:48:40.615` 主机 / `C 13:48:40.628` 客机，同一秒）：

| | 主机 | 客机 |
|---|---|---|
| 两道激光 | **亮黄白色光束**，贯穿画面 | **两块棕色方块** |

客机不是「没有激光」——是**激光画成了不发光的基础色**。

这与 w36 的读数完全吻合：

```
主机  rogue-beam/71/=1:g100/102:L22:...:s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0
客机  [72]rogue-beam/71/=...:s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e0.0
```

**`_EmissivePower` 17.0 vs 0.0。**

修复（`0cecea00`）：把 `_EmissivePower` / `_EmissiveColorPower` 加进
`PastSceneCapture.FloatProperties`。

> **这条更正了我此前「客机没有激光」的描述。** 客机一直画着，只是画错了。
> 我基于截图的「有无」判断错在把「不发光的基础色」当成了「不存在」。
> 用户一眼看出是贴图问题，而我在四轮窗口里都没看出来。

## 二、结局隧道整片洋红——未修

用户第二组截图（`H 13:52:09.844` / `C 13:52:09.836`）：

| | 主机 | 客机 |
|---|---|---|
| 结局隧道 | 绿色漩涡隧道 + 橙色星空 | **整片洋红色，中间一个洋红圆** |

**洋红是 Unity 在 shader 丢失时的默认占位色。**

这与 w34 的读数一致：

```
PAST-SHADER-MISSING count=3
owners= credits-tunnel/Quad[0]/:Standard
        credits-tunnel/Tunnel[0]/Particle System[0]/:tk2d/LitCutoutVertexColor
        credits-tunnel/Tunnel[0]/Particle System (1)[0]/:Particles/Alpha Blended Premultiply
        credits-tunnel/TimefallBullet[0]/GameObject[0]/Particle System (3)[0]/:tk2d/LitCutoutVertexColor
        credits-tunnel/TimefallBullet[0]/GameObject[0]/Particle System (2)[0]/:tk2d/LitCutoutVertexColor
```

三个 shader 全部属于 `credits-tunnel`，客机 `Shader.Find` 取不到。

### 为什么取不到

`Shader.Find(name)` 只能返回**已经加载进内存**的 shader。一个 shader 只有在
「当前场景里有材质引用它」或「被代码显式加载」时才会加载。

这三个都是通用 shader：
- `Standard`（Unity 内置）
- `tk2d/LitCutoutVertexColor`（2D Toolkit）
- `Particles/Alpha Blended Premultiply`（Unity 内置粒子）

主机在它的 Past 场景里天然引用了它们，所以读得出名字；
客机在同一时刻的场景里没有引用它们的对象，`Shader.Find` 返回 null。

### 影响范围

只影响 **结局隧道**（credits 过场）。战斗画面完全正常（用户第一组截图已证明）。
`TunnelThatCanKillThePast` 的 `ShellRenderer` / `BulletSprite` / 粒子系统
在客机上全部没有材质。

## 三、这两个缺陷的关系

**独立**，但同一个根因家族：**客机的资源可见性与主机不同步**。

| 缺陷 | 根因 | 状态 |
|---|---|---|
| 激光棕色方块 | 材质属性没被复制（`_EmissivePower`） | **已修**（`0cecea00`） |
| 隧道洋红 | shader 在客机上未加载（`Shader.Find` 返回 null） | 未修 |

## 四、隧道问题需要怎么修（未做）

两条路：

1. **让客机提前加载这几个 shader**——在 `InstallPastSceneHooks` 里
   对这三个名字各调一次 `Shader.Find` 不会有用（没加载就是没加载）；
   需要把 shader 打包进 Mod 资源或 `Shader.WarmupAllShaders()`。
2. **回退到等价 shader**——取不到时按前缀找已加载的同类变体
   （`tk2d/*` → 任一已加载的 tk2d 变体）。

**本轮不改。** 先验证激光修复的像素效果，隧道另开一轮。

## 边界

- 激光修复**尚无原生窗口验证**（`0cecea00` 之后没跑）。
- 隧道洋红的具体修法未定，两条候选都未验证。
- 用户截图是本轮最直接的证据来源；此前我基于自己截图的判断被它纠正了两次
  （激光「没有」→ 实际是画错；`Salvage` 方块 → 实际就是激光本体）。
