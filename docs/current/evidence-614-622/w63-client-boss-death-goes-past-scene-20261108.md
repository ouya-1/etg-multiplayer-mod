# w63：客机 Past boss 死亡表现走 PAST-SCENE 通道（2026-11-08）

## 窗口

`build/native-619-w63`，1700 秒，`result.json: status=FAIL failure=INCOMPLETE B`。
w63 完整跑完了 420s 等出场 + 600s 观察 + 击杀后保持，是本轮第一扇真正跑到结局的窗口
（w62 的 900s 在观察窗中途被切断）。

## 夹具读数

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=0 drifted=1 credits=1
B  PILOT-OBSERVE status=INCOMPLETE(pilot-native-observation) deathFrames=0 drifted=0 credits=1
B  PILOT-OBSERVE heartbeat ... clips=[]   （全程为空，70 条心跳无一条非空）
```

## 根因：夹具读的是产品故意藏起来的那一具

`src/EtgMultiplayerPastScene.cs:389-404`（`TryRetainPastSceneTerminal`）：

```csharp
if (!IsClient || actor == null) return false;
foreach (string type in PastSceneDeathTypes) if (actor.GetComponent(type) != null) { supported = true; break; }
if (!supported) return false;
...
foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
foreach (SpeculativeRigidbody body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true)) body.enabled = false;
actor.gameObject.SetActive(false);
```

`PastSceneDeathTypes`（`:99-101`）含 `BossFinalRogueDeathController` —— 正是 Pilot Past 的 boss。
客机收到死亡终态时，产品**故意**把 replica 的 renderer 全关、刚体全停、GameObject 停用，
改由 PAST-SCENE 通道逐帧推送渲染器状态来呈现这场死亡。

夹具的 `PilotReplica` 就来自 `BossFixtureFindReplicaBoss()` → `enemyStates`，
读的正是这一具被 `SetActive(false)` 的 actor：
- `actor.sprite.GetComponent<tk2dSpriteAnimator>()` 在产品关闭的 animator 上取不到当前 clip ⇒ `clips=[]`；
- `!healthHaver.IsAlive` 永不成立（血量镜像停在 4，主机在归零那一帧直接发移除包，不发 0）⇒ `drifted=0`。

## 双端读数：通道两端都在正常工作

主机在 boss 死亡时登记 19 个死亡特效源，客机 5 秒内全部建成 view：

```
A 19:53:31.946  PAST-SCENE sources=21
A 19:53:36.949  PAST-SCENE sources=40   (+19)
A 19:53:41.955  PAST-SCENE sources=40
A 19:53:46.958  PAST-SCENE sources=19   (40 → 19：死亡特效播完退役)

B 19:53:31.731  PAST-SCENE views=20
B 19:53:36.732  PAST-SCENE views=20
B 19:53:41.733  PAST-SCENE views=39     (+19)
B 19:53:46.733  PAST-SCENE views=18     (39 → 18)
```

客机 `views` 的增/减与主机 `sources` 逐轮对齐，数量一致（+19 / 退役后 18 vs 19 差一具）。
这是**非时间敏感**量（存在性 + 段数），按 2026-11-02 口径可窗口配对：

    WINDOW(Δt=4.8s, Δseq=n/a)  —— 两侧采样间隔都是 5s，配对用相邻两拍，理由：
    views/sources 只在对象登记/退役时变化，跨拍之内不会变。

客机产品侧同时有：

```
19:53:36.769  ENEMY-HEALTH key=0 host=4 local=4 max=5200 src=delta
19:53:36.998  Client unsealed own room Pilot_End_Room after authoritative clear.
19:53:36.998  Client applied the authoritative room clear of Pilot_End_Room (native chain owed by the frozen dummies).
19:53:39.840  [enemy-vfx] client ... dyingNoted=1 dyingReplays=0
19:53:39.130  replica visuals: ...|posed=1|body=1|clip=core_idle
```

`dyingNoted=1` 说明产品的死亡登记跑过了；`body=1` 是 PAST-SCENE 通道接管之后的状态。

## 产品侧无缺陷（本窗口不构成缺陷证据）

| 判据 | 读数 | 归属 |
|---|---|---|
| boss 副本存在并跟随 | `EtgmEnemy_0[sprite=363]`、`sprite=41` 与主机逐条一致 | 产品正常 |
| 动画相位下发 | `stClip=26 stFrame=0`，主机 `stClip=0` | 产品正常（索引按各自库） |
| 死亡终态到达 | `enemyStatesNow: 1 → 0`、`dyingNoted=1` | 产品正常 |
| Past 死亡表现通道 | 主机 `sources` +19 / 客机 `views` +19 | 产品正常 |
| 结局链 | 两端 `credits=1` | 产品正常 |

## 夹具需要改的两处（量具缺陷，不是产品缺陷）

1. `PilotSampleBody()`（`RealPlayBossPresentationPilotPast.cs:471-472`）读
   `actor.sprite.GetComponent<tk2dSpriteAnimator>()`，产品在客机上把这一具整个停用了；
   Past boss 的死亡表现不在 replica 上，应该读 PAST-SCENE 通道的 view 存活/退役。
2. `PilotBodyDrifted` 要求 `!healthHaver.IsAlive`（`:475`），而客机血量镜像停在 4 ——
   主机在归零那一帧直接发移除包，不发 `0`。这个前提在客机上永不成立。

## 结论

w63 的 `INCOMPLETE B` 是夹具判据读错对象，不是产品缺陷。
按 2026-11-02 口径，客机侧可勾的子项判据应改读 PAST-SCENE 通道；
改判据之前不勾 #619 子项 3。
