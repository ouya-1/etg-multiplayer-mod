# boss-presentation-bullet-past-room（#622 / #113 / #114）

## 身份

| 项 | 值 | 来源 |
|---|---|---|
| 场景 | `fs_bullet` | `tests/FourPlayerParitySweepScenario.cs:797-798`（`BossFinalBullet*` → `fs_bullet`） |
| Boss 1 | `BossFinalBullet_Agunim` = `1ffc5cf829894f0dbb7f7c0ec9785af7` | 实读 `EncounterTrackable.m_encounterGuid`（`tools/inspect_bullet_past_boss_guids.py`） |
| Boss 2 | `BossFinalBullet_Gunon` = `d60cb515fd584a789f37642c28f0c8d5` | 同上 |

产物：`docs/current/evidence-614-622/bullet-past-boss-guids-20261108.json`。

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
