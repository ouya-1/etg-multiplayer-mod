# #77 Bullet King 原生窗：A 端 14/14，B 端 6/7（缺口在夹具，不在产品）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332) 子项 #77。
候选：`local/issue4-20261103-070000058-01c8b9f5/EtgMultiplayerMod.dll`
（`tools/build_review_candidate.ps1 -RetainCandidate`，`stage=compiled`、`retained=RETAINED`）。
窗口：`build/goal-20261103-i77c`，`-Measurement Motion -Repeats 1`。

## 读数

```
A(主机): BOSSINTRO-EVIDENCE status=? checks=14 全过；inFireCaptures=54 landings=54
B(客机): BOSSINTRO-EVIDENCE status=FAIL_NATIVE passed=False checks=7
         6 条通过 1 条失败
```

B 端失败的唯一一条：

```
screenVisible False  an in-fire screenshot landed on disk on this peer
```

B 端通过的 6 条：

```
objectExists    the client received boss frames naming real actor ids: ids=1
objectExists    the client's mirrored sub-sprite parts resolved a real source sprite: parts=503 resolved=503
screenVisible   a mirrored sub-sprite projected inside the camera rectangle on this peer
peersSync       the client's own boss presentation ran for the king's frame stream
peersSync       the client's boss presentation state was observed to change across the window
                (released=True retirementSeen=False)
performance     the measured window contained frames with the replicated boss presentation live:
                2922 of 2923 frames
```

## 根因：夹具的客机分支不赋值 `bossPresentationKing`

`tests/RealPlayBossPresentationBulletKing.cs:783`：

```csharp
if (bossPresentationCaptureDue() && bossPresentationKing != null)
    StartCoroutine(CaptureBossPresentationBulletKingInFire("intro"));
```

`bossPresentationKing` 只在主机采样链里被赋值（`BossIntroSampleHost` 一侧），
客机走的是 `bossPresentationClientParts` / `bossPresentationClientBossIds` 那一套，从不设置它。
于是客机上这个 `StartCoroutine` **一次都没被调用**——B 的 `inFireCaptures` 是空数组，
日志里 `BOSSINTRO capture` 出现 0 次。A 端对应 54 次请求、54 次落盘。

`CaptureBossPresentationBulletKingInFire` 自己还有一道 `live <= 0 → yield break` 的前置，
但客机根本没走到那一步。

## 这不证明产品在客机上少了什么

同一次窗口里，客机的镜像 Boss 是活的：收到 1 个真实 actor id、503 个子精灵部件全部解析到
真实源 sprite、投影落在相机矩形内、presentation 在 2923 帧里跑了 2922 帧。
唯一缺的是「本端存一张开火期间截图」这条**夹具证据**。

## 本轮不修的理由

补它需要把客机采样链接到 `bossPresentationKing`（或在客机分支另开一条截图路径），
属于夹具结构调整。按「不为理论上更稳扩大改动」的规则，本轮只记录不实施：
在没确认客机镜像体能否安全赋给那个字段之前，改动可能引入新的失明。

## 边界

- 本轮**没有**得出 #77 通过或不通过的结论。B 端的 1 条失败是夹具证据缺失，
  A 端 14 条全过、B 端其余 6 条全过。
- 截图是「证据落盘」判据，不是像素验收；A 端 54 张 PNG 本轮未做逐像素比对。
- 同机双端、正常难度；Steam/异地四端由 #15 追踪。
- `-Measurement Performance` 会被入口拒绝（冻结的 argv 是 `Motion`），这是入口设计，
  不是缺陷；性能轴要在别的入口跑。

## 清理

窗口 `build/goal-20261103-i77c`（约 60 MB）已删除。
候选 `local/issue4-20261103-070000058-01c8b9f5/` 保留——它是下一次原生窗的输入。
