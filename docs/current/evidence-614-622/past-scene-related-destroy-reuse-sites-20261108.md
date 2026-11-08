# Past 场景里同类「换层销毁后复用」的另外三处（未修，留给对应票）

## 已修的一处（#619，`40931263`）

`PastSceneVisual`（Mesh/Particles 呈现）的 root 没挂 `DontDestroyOnLoad`，
客机换层加载自己的 Past 场景时被 Unity 销毁，而 `pastSceneViews` 只按 id 查、
查到就复用，此后每帧 `root.layer = ...` 抛 NRE。w24 单窗 89,182 次。

## 另外三处，同一个模式

| 字典 | 创建点 | 复用判据 |
|---|---|---|
| `pastSceneTunnels` | `:968` `new GameObject("EtgmPastTunnelContainer")` | `:965` 只查字典 |
| `pastSceneTextAnchors` | `:1086` `new GameObject("EtgmPastDialogue_"+id)` | `:1084` 只查字典 |
| `pastSceneCameras` | `:1156` `new GameObject("EtgmPastCamera_"+id).AddComponent<Camera>()` | `:1154` 只查字典 |

三者都是 `new GameObject(...)` 挂当前场景、没有 `DontDestroyOnLoad`，
字典只创建一次、之后无条件复用。**与已修的那处机制完全相同**，
所以不是「理论上可能」，是必然后果。

## 为什么本轮没修

**这三条路径在 w24 里一次异常都没有**：

```
90555  ApplyPastSceneFrame   （只有这一层出现在异常栈里）
      0  ApplyPastSceneTunnel / ApplyPastSceneCamera / ApplyPastSceneDialogue
```

原因是 `ApplyPastSceneFrame` 的 Mesh 分支先抛异常，**后续帧全被中断**，
这三条根本没机会执行。修复之后它们才会真正跑到。

也正因为如此，本轮没有可用读数证明它们坏了——**不能凭机制推断就改**。

## 它们什么时候会被执行到

- **Tunnel / Camera**：由 `TitleDioramaController`（`:577`）与
  `TunnelThatCanKillThePast`（`:582`/`:584`）发布，是**篇章结算画面**的对象。
  Pilot Past 的 Boss 战不涉及；`fs_guide` 实验室结局、Bullet Past 结局会用到。
- **Dialogue**：`PastSceneTextPrefix`（`:432`）挂在 `TextBoxManager.ShowTextBox` 上，
  原生 Past 里的对白会触发。

## 归属

不属于 #619 的验收范围（#619 第 3 项是 Pilot Past Boss 战的真实双端）。
应在跑 `fs_guide`（#620）/ `fs_bullet`（#622）/ `fs_robot`（#621）的窗口时
先做一次读数，确认这三条是否真的在换层后抛异常，再决定是否按同一模式修。

**在拿到读数之前不改。** 记在这里是为了不让这个发现丢掉。
