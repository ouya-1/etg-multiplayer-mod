# #620 独立静态核验：推翻「PAST-SCENE 对 `body/` 的处理完整」这一结论

2026-11-10，独立只读核验代理 `verify-620`（opus，无 shell）。
核验对象是我写在 m20/m21 证据页与 #620 票面里的四条断言。
**判定：`VERDICT: refuted`**——(a)(b) 成立，**(c)(d) 被推翻**。

## 核验结果（原文）

```
VERDICT: refuted
(a) confirmed — TryRetainPastSceneTerminal is client-only
    (src/EtgMultiplayerPastScene.cs:410), matches BossFinalMarineDeathController
    (:110), disables all child renderers and rigidbodies (:418-419) and calls
    actor.gameObject.SetActive(false) (:420); invoked from EtgMultiplayerMod.cs:4277.
(b) confirmed — host-only registration into hostPastSceneSources
    (EtgMultiplayerPastScene.cs:360-362, called from :195), published per frame in
    the loop at :748-765; only renderers with a MeshFilter or ParticleSystem register
    (:358) and a null sharedMesh yields no frame (EtgMultiplayerPastSceneVisual.cs:109-110).
(c) refuted — End fires on source.Renderer == null (:751-753), but End is control
    (EtgMultiplayerPastSceneWire.cs:157) and broadcast immediately
    (EtgMultiplayerPastScene.cs:534-536), while Mesh frames stay deferred in
    pastSceneLatestStates (:538) drained under a 48-packet budget (:549-561);
    SendPastSceneStates() runs before the publish loop (:710-712), so End can
    precede still-queued Mesh frames of the same id.
(d) refuted — bodyEnds is pastBodyEndsClient (:585), incremented for any End whose
    Source starts with body/ (:995); a second publisher emits per-body End with
    synthetic id PastSceneId("body-end/" + id) and Source "body/" + id (:776-782)
    that never had a view, so 4 Ends does not mean 4 views were created and disposed.

NOTES:
- Correct instrument exists but is uncited: per-frame MarineBodyViewsPeak /
  MarineBodyViewFirst (tests/.../RealPlayBossPresentationMarinePast.cs:479-480,620-629).
- bodyBlocked=0 shows only that the (c) race did not fire in that run; it is not
  proof of the invariant.
- Which publisher produced each of the 4 Ends, and the actual peak view count,
  remain unverifiable statically.
```

## 我自己的逐行复核（不是转述）

`PublishPastScene`（`src/EtgMultiplayerPastScene.cs:528-538`）：

```csharp
if (control) pastSceneControls[frame.Id] = packets;
if (PastSceneWire.IsControl(frame.Kind))
{
    foreach (byte[] packet in packets) if (BroadcastWorldPacket(packet)) pastSceneSent++;
}
else pastSceneLatestStates[frame.Id] = packets;
```

`SendPastSceneStates()`（`:541-561`）在 `while (budget > 0 ...)` 里每 tick 只发
**48 个包**，且 `pastSceneLatestStates[frame.Id] = packets` 是**按 id 覆盖**；
`TickPastScene` 的调用顺序是 `SendPastSceneStates()`（`:710`）**先于**
发布循环（`:748-765`）。

`PastSceneWire.IsControl`（`src/EtgMultiplayerPastSceneWire.cs:155-158`）包含 `End`，
但**不包含 `Fog`**（`Fog = 15`，`:28`）。

第二个 End 发布点（`:776-782`）确实存在：

```csharp
foreach (int id in new List<int>(pastSceneBodies.Keys))
    if (pastSceneBodies[id].Root == null)
    {
        PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.End,
            Id = PastSceneId("body-end/" + id), Source = "body/" + id }, true);
        pastSceneBodies.Remove(id);
    }
```

`HandlePastScene` 的 End 分支（`:992-997`）对 `frame.Source.StartsWith("body/")`
无条件 `pastBodyEndsClient++`，然后才 `pastSceneViews.TryGetValue(frame.Id, out visual)`
——**取不到 view 也会 +1**。

**核验成立。** 我此前写的「`End` 是在 Mesh 发完之后才发，先后顺序本来就是对的」
（m20 证据页第三节）是错的；「`bodyEnds=4` ⇒ 4 个视图建成后正常 Dispose」
（m20 第一、二节、#620 票面 m20 段）也是错的。

## 对已发文结论的影响（逐条）

| 位置 | 原结论 | 处理 |
|---|---|---|
| `m20-window-20261110.md` §1–3、#620 票面 m20 段 | `bodyEnds=4` 证明 4 个视图建成并正常 Dispose | **撤回**。4 个 End 里有多少来自 `:753`、多少来自 `:780` 没有量具区分 |
| `m20-window-20261110.md` §3 | m19 的「End 抢跑」推断被证伪 | **只保留一半**：`bodyBlocked=0` 是真读数，但按核验只能说「那一窗没触发」，不能说「顺序有保证」 |
| m21 / m23 / m24 页、票面 | 「PAST-SCENE 对 `body/` 的处理完整」 | **撤回这一整句**。原生读数（`bodyViewsPeak`、`bodyViewFirst` 命中 `BraveOutlineSprite` on:1 v1）**仍然有效**，它们不依赖 (c)(d) |
| `m24-window-20261110.md` §5 | 雾半径「客机更新得慢（61ms vs 20ms）」、根因未归因 | **补一条静态解释**：`Fog` 不在 `IsControl` 里 ⇒ 走 `pastSceneLatestStates` 队列 + 48 包/tick 预算 + 按 id 覆盖，`src/EtgMultiplayerPastScene.cs:722-723`、`EtgMultiplayerPastSceneWire.cs:155-158`。这是**候选机制，不是已验证因果**；本窗没有量具隔离队列与客机本地推进 |

## 不撤回的部分

- (a)(b) 的源码机制由独立核验确认。
- m15 的对象级读数（主机 `active=True`/`nlinth_melt_die_001`，客机全 False）不受影响。
- m21/m24 的 `bodyViewFirst` 实测值（本体 `BraveOutlineSprite`、`on:1 v1`、
  `m1/0`、`g4/6`、`b2.4x3.1`、shader/图集/位置）不受影响——那是**直接读视图表**，
  不是从 End 计数反推。
- m24 的 `WINDOW(Δt=50ms)` 配对读数（507 对、`|Δr|` 中位 0.040）不受影响。
- 四个窗口的 `bodyBlocked=0` 是真实读数，只是**语义**要缩到「该窗未触发」。

## 下一步（新增，优先级最高）

加一条量具区分两个 End 发布点：在 `PublishPastScene` 里按 `frame.Source` 是否为
`"body/" + <纯数字>`（`:780` 的合成身份）与是否带 `/`（`:753` 的 renderer 身份）
分别计数。有了它才能回答 `bodyEnds` 到底由谁构成。
**这是量具改动，不是产品修复**；在它落地前，#620 第 3 项继续不勾。

## 边界

- 核验是纯静态复核（4 个源文件、无编译、无运行、无原生窗）。
- 静态不能回答「哪几个 End 来自哪个发布点」「实际峰值视图数」——核验自己标为
  `unverifiable`。
- 本页不改写旧窗口的原始读数，只撤回从读数推出的两个结论。
