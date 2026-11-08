# w34：三个缺失 shader 的归属终于读到了——全部属于 `credits-tunnel`

## 读数（w34，13:10:19.682）

```
PAST-SHADER-MISSING count=3
names=Standard | tk2d/LitCutoutVertexColor | Particles/Alpha Blended Premultiply
owners=
  credits-tunnel/Quad[0]/:Standard
  credits-tunnel/Tunnel[0]/Particle System[0]/:tk2d/LitCutoutVertexColor
  credits-tunnel/Tunnel[0]/Particle System (1)[0]/:Particles/Alpha Blended Premultiply
  credits-tunnel/TimefallBullet[0]/GameObject[0]/Particle System (3)[0]/:tk2d/LitCutoutVertexColor
  credits-tunnel/TimefallBullet[0]/GameObject[0]/Particle System (2)[0]/:tk2d/LitCutoutVertexColor
```

## 这说明什么

三个一直出现的缺失 shader **全部属于 `credits-tunnel`**（结局时间隧道），
不是战斗画面里的任何东西：

| shader | 归属 |
|---|---|
| `Standard` | `credits-tunnel/Quad` |
| `tk2d/LitCutoutVertexColor` | `credits-tunnel/Tunnel/Particle System` ×3 |
| `Particles/Alpha Blended Premultiply` | `credits-tunnel/Tunnel/Particle System (1)` |

## 这解决了什么

### 1. 它们与客机巨型激光缺失**无关**

之前几轮把「三个缺失 shader」列在 #619 第 3 项的不勾理由里，
隐含假设它们和战斗呈现有关。**实测证明无关**——它们是结局隧道的粒子。

激光缺失的原因在材质属性/纹理那一侧（w35 在读），不是 shader 取不到。

### 2. 它们为什么取不到，现在有了明确解释

`credits-tunnel` 是**结局过场才创建**的对象（`TunnelThatCanKillThePast`，
`TickPastScene` 里 `FindObjectsOfType<TunnelThatCanKillThePast>()` 时登记，
`src/EtgMultiplayerPastScene.cs:674-678`）。客机在建这些 view 时，
自己的场景里还没有对应的材质引用这些 shader，所以 `Shader.Find` 返回 null。

**这是「客机时间线晚于主机」的必然结果，不是随机故障。**

### 3. 画面影响范围收窄

缺失只影响 **结局隧道的粒子与 Quad**。战斗期画面（巨舰、弹幕、飞船、
Boss 血条、背景）全部正常——这与 w31–w34 的截图一致。

**但结局隧道本身在客机上有什么表现，仍然没有读数。**

## 与 #619 第 3 项的关系

不勾的理由需要更新：

| 旧理由 | 新状态 |
|---|---|
| 三个缺失 shader 的实见效果未验 | **范围已明确**：只影响 credits-tunnel 粒子；实见效果**仍未验** |
| 客机巨型激光缺失 | 已证实（w34 同窗口） |
| 死亡演出双端无读数 | 仍成立 |

**「三个 shader」这条从「不明范围的隐患」降级为「已知范围的具体缺口」。**

## 下一步

结局隧道（credits）的客机呈现需要单独截图对照。现有夹具的 `done` 相位
在 w34 两端都有截图，但那是结算页不是隧道。

## 边界

- 只有 w34 一次读数。
- 「客机时间线晚于主机导致 Shader.Find 失败」是**静态推断**，
  没有逐帧的 shader 加载时序读数。
