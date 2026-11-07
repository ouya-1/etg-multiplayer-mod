# boss-presentation-bullet-past-room（#622 / #113 / #114）

## 身份

| 项 | 值 | 来源 |
|---|---|---|
| 场景 | `fs_bullet` | `tests/FourPlayerParitySweepScenario.cs:797-798`（`BossFinalBullet*` → `fs_bullet`） |
| Boss 1（主目标） | `BossFinalBullet_Agunim` = `2ccaa1b7ae10457396a1796decda9cf6` | 实读 `AIActor.EnemyGuid`（`tools/inspect_bullet_past_boss_guids.py`） |
| Boss 2（只观测） | `BossFinalBullet_Gunon` = `39dca963ae2b4688b016089d926308ab` | 同上 |

**只有 Agunim 是战斗目标。** `BossFixtureCombatTargetsPrimaryOnly` 对 Past 场景返回 true
（`tests/RealPlayBossPresentationFixture.cs:179-186`），所以即便 `bossGuids` 列了两具，
夹具也只会打主 GUID。本夹具因此**不设 `bossGuids`**：Gunon 只用于只读观测（各自的剪辑族与死亡帧），
不是击杀目标。

产物：`docs/current/evidence-614-622/bullet-past-boss-guids-20261108.json`，
内含 `BossFinalRogue` 对照组（读得 `b98b10fca77d469e80fb45f3c5badec5`，与现役 Pilot 夹具一致）。

**字段口径**：夹具运行时按 `actor.EnemyGuid` 精确匹配（`tests/RealPlayBossPastFixture.cs:24`），
所以必须读 `AIActor.EnemyGuid`。`EncounterTrackable.m_encounterGuid` 是**图鉴 GUID，值不同**——
本夹具初版误用了它，在第一个原生窗口就被 `INVALID(fixture:past-boss-not-found)` 证伪
（`docs/current/evidence-614-622/bullet-past-w1-20261108.md`）。

`docs/current/boss-asset-table-20261025.md` 长期把这两行标为「UNVERIFIED（缺 guid）」，
本轮由资源直读补上。**房名仍 UNVERIFIED**，夹具用场景名 `fs_bullet` 作 `expectedRoom`，
这一点沿用其它 Past 夹具的口径（`fs_pilot`/`fs_guide`/`fs_robot` 同样如此）。

## 原生流程（`decompiled/BulletPastRoomController.cs`）

- `Start()`（`:62`）按 `RoomIdentifier` 分 `ROOM_A/B/C/D`（`:72-131`）。
- `ROOM_A` 在 `:131` 起 `AgunimIntroDoer`；`ROOM_C` 在 `:120` 写
  `m_agunimFloorBasePosition`（客机的地板断裂 apply 依赖它，见 #622 已撤回的缺口主张）。
- `HandleAgunimIntro`（`:268`）先播 `AgunimPreDeathTalker` 对白
  （`while (IsTalking)`），推完才对房间里每个 `GenericIntroDoer` 调 `TriggerSequence`。
- `TriggerBulletmanEnding`（`:326` 起）、`EnteredThroneDoorTrigger`、
  `TriggerAgumimFloorBreak`（`:350` 读上面那个基准位）是同段后半的原生入口。
- 产品侧：`HandleAgumimDeath` / `TriggerBulletmanEnding` / `EnteredThroneDoorTrigger`
  三个入口在客机被 `PastSceneClientDirectorPrefix` 接管
  （`src/EtgMultiplayerPastScene.cs:119-121`）；`TriggerAgumimFloorBreak` 有
  `PastSceneFloorBreakPostfix`（`:122-123`）把断裂格发布给客机。

## 夹具做什么

- 打开 `"fs_bullet"` 场景，按 `fs_bullet` 的 boss GUID 严格匹配（`bossGuids` 两具）。
- 补丁挂 `BraveInput.MenuInteractPressed`（不是会被内联的
  `OneAxisInputControl.WasPressed`，见 #108 w10 的 `hits=0` 证据），
  在有输入锁时每 1 秒喂一次确认键，推完 `AgunimPreDeathTalker` 等原生对白循环。
- 只读观测：两具 boss 各自的死亡剪辑帧数/剪辑族/身体消失、王座房门/相机、
  freeze、时间管、settlement。**不传送、不改输入覆盖、不改 timeScale。**

## 已知不覆盖（本轮明确不记）

- **地板断裂的客机侧应用**：产品只 `PublishPastScene`（`src/EtgMultiplayerPastScene.cs:423-430`），
  没有可读计数器。夹具不造永远为 false 的假读数，故该项**无读数**。
- **Bulletman ending 的客机侧呈现**：同上，无可读计数器。
- **关机/胜利页的像素级验收**：不做。

## 边界

- 夹具是只读观测；唯一主动行为是喂原版自己的确认键。
- 不部署、不发行、不合并。
