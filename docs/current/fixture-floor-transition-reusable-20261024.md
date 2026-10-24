# 双进程房间类夹具：FLOOR-TRANSITION 可复用形态（#298-a3 抽取，供 #297-a3 接入）

- 日期：2026-10-24 (+08) | owner：hephaestus-298-a3 | 来源：#298 gob3e1b 实测（首个"门开→进场→case 开始"的原生窗）
- 形态：**函数/脚本段 + 判据口径**。本文可直接贴给 #297-a3；不跨 lane 改文件。
- 定位：解决"双进程房间类夹具什么时候才算真的进场"。四步：选主门 → 等 roster 满 → 触发 departure → 等 FLOOR-TRANSITION 三阶段 + B 端 `entered <room>` → 才进 case。

## 1. #298 实测行（原样，gob3e1b）

A（host）日志：

```
[Info   :EtG Multiplayer] LOBBY_EVENT P2 加入
[Info   :EtG Multiplayer] LOBBY_EVENT 已发起出发
[Info   :Boss Room Restore Fixture] wait foyer departure satisfied after 8.1s menuFound=false;hasGameManager=true;isLoading=false;initialized=false;doIntroSequence=false;isFoyer=false;foyerMask=3;roster=3;hosting=true;peers=1;...
[Info   :Boss Room Restore Fixture] wait floor ready satisfied after 0.0s ...;isFoyer=false;...
[Info   :Boss Room Restore Fixture] wait boss room exit satisfied after 0.0s ...;isFoyer=false;...
```

B（client）日志：

```
[Info   :EtG Multiplayer] Remote slot 0 is character 0
[Info   :EtG Multiplayer] Remote slot 0 entered Boss Foyer (client observation)
[Info   :EtG Multiplayer] FLOOR-TRANSITION floor=1 epoch=44992234 wire=a2c89598 target=tt_castle stage=descriptor-accepted terminal=False frame=1356 elapsed=0.000 ...
[Info   :EtG Multiplayer] FLOOR-FINGERPRINT end=client floor=1 scene=tt_castle seed=25236 index=1 foyer=1 loading=0 rooms=4 layout=B3415992
[Info   :EtG Multiplayer] FLOOR-TRANSITION floor=1 epoch=44992234 wire=a2c89598 target=tt_castle stage=snapshot-wait terminal=False frame=1356 elapsed=0.003 stageElapsed=0.000 ...
[Info   :EtG Multiplayer] GENAUTH-WAIT floor=1
```

关键事实：
- 门必须由 **host 的 mod 门禁**开：`LOBBY_EVENT 已发起出发` 之后 `wait foyer departure` 才在 8.1s 内满足。
- `stage=descriptor-accepted` / `snapshot-wait` 是 **client 侧**（mod `src/EtgMultiplayerFloorTransitionTrace.cs:116-145`）自报的阶段，夹具不要自己重造一套；夹具只负责"等到 terminal 阶段 + 房间名落地"。
- `Remote slot 0 entered <room>`（`src/EtgMultiplayerRooms.cs:509,703`）是 client 观测到 host 进房的权威行；`FLOOR-FINGERPRINT end=client` 用来证明两端拿到同一 floor/layout。

## 2. 夹具侧三段等待（C#，可直接贴）

> 口径：每个 Wait 的 deadline **>= 300s**（本仓硬规则），每 5s 打诊断；失败必须带值，且**不许**用固定短 deadline 或 sleep 代替。

```csharp
// 1) 离场：等 mod 门禁把整队带出 foyer（host 触发、client 跟随）
private IEnumerator WaitForPartyDeparture(FoyerGungeonDoor door)
{
    yield return Wait("foyer departure", delegate
    {
        GameManager manager = GameManager.Instance;
        return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel;
    }, 300f);
}

// 2) 落地：floor 数据与本地玩家都就绪（!= foyer、非 loading、有 CurrentRoom、Dungeon.data.rooms > 0）
private bool FloorReady()
{
    GameManager manager = GameManager.Instance;
    return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel
        && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
        && manager.Dungeon != null && manager.Dungeon.data != null
        && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Count > 0;
}

// 3) 目标房离场/进场（房间类夹具按需）：先 WarpToPoint，再等 CurrentRoom 变化
private IEnumerator WaitForRoomExit(RoomHandler from)
{
    yield return Wait("boss room exit", delegate
    {
        PlayerController current = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        return current != null && current.CurrentRoom != null && current.CurrentRoom != from;
    }, 300f);
}
```

调用顺序（**这就是"能进 case"的门票**）：

```csharp
FoyerGungeonDoor door = FindMainFoyerDoor();   // 见 §3
yield return WaitForPartyDeparture(door);      // 门禁出发 → !IsFoyer
yield return WaitForFloorReady();              // floor ready
yield return WaitForRoomExit(bossRoom);        // 需要进/出目标房时
// 到这里才允许开始 case（写 baseline 快照/收据）
```

## 3. 选主门（C5 的 `FindMainFoyerDoor`，必抄）

```csharp
private static FoyerGungeonDoor FindMainFoyerDoor()
{
    // 与 mod 门禁同谓词：src/EtgMultiplayerFoyerGate.cs:28-32
    FoyerGungeonDoor[] doors = UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>();
    for (int index = 0; index < doors.Length; index++)
    {
        FoyerGungeonDoor door = doors[index];
        if (door != null && !door.LoadsCustomLevel && !door.LoadsCharacterSelect
            && !door.ReturnToFoyerFromTutorial && !door.southernDoor
            && door.specRigidbody != null)
        {
            return door;
        }
    }
    return null;
}
```

集合点仍用 mod 的 `UnitCenter + down*1.5 + slot 偏移`（`src/EtgMultiplayerFoyerGate.cs:46-50`），不要自造坐标。

## 4. runner 侧等待（PowerShell，可直接贴）

```powershell
function Wait-BossRoleDeparted {
    param($Process, [string]$Tree, [string]$Role, [string]$CaseId, [int]$TimeoutSeconds, [string]$DiagPath)
    $started = Get-Date
    $deadline = $started.AddSeconds($TimeoutSeconds)
    $nextDiag = $started
    $logPath = Join-Path $Tree 'BepInEx/LogOutput.log'
    while ((Get-Date) -lt $deadline) {
        $now = Get-Date
        $elapsed = [math]::Round(($now - $started).TotalSeconds, 1)
        $text = Read-SharedText $logPath
        if ($text -and ($text -match 'wait foyer departure satisfied')) {
            $line = 'DEPARTED case=' + $CaseId + ' role=' + $Role + ' seenSeconds=' + $elapsed
            Write-Output $line; Add-Content -LiteralPath $DiagPath -Value $line -Encoding utf8NoBOM
            return
        }
        if ($Process.HasExited) { throw ('INVALID(role-departed): case=' + $CaseId + ' role=' + $Role + ' ' + (Get-BossRoleState -Process $Process -Tree $Tree -Role $Role -Elapsed $elapsed)) }
        if ($now -ge $nextDiag) {
            $nextDiag = $now.AddSeconds(5)
            $line = 'WAIT case=' + $CaseId + ' phase=role-departed role=' + $Role + ' ' + (Get-BossRoleState -Process $Process -Tree $Tree -Role $Role -Elapsed $elapsed)
            Write-Output $line; Add-Content -LiteralPath $DiagPath -Value $line -Encoding utf8NoBOM
        }
        Start-Sleep -Milliseconds 500
    }
    throw ('INVALID(fixture:floor-transition-timeout): case=' + $CaseId + ' role=' + $Role + ' stage=departure timeoutSeconds=' + $TimeoutSeconds)
}
```

## 5. 判据口径（三态，互不清零）

| id | 判据 | 证据 |
|---|---|---|
| `floor-transition/departure` | host 的 mod 门禁发起出发，双方 `!IsFoyer` | A 日志 `LOBBY_EVENT 已发起出发` + `wait foyer departure satisfied`；诊断行 `isFoyer=false` |
| `floor-transition/floor-ready` | `FloorReady()` 成立且 **B 端** 有 `Remote slot <host> entered <room>` | A `wait floor ready satisfied`；B `Remote slot 0 entered … (client observation)` |
| `floor-transition/client-fingerprint`（可选，建议） | 两端同 floor/layout | B `FLOOR-FINGERPRINT end=client floor=<n> scene=<scene> layout=<hash>` |

失败分类（带值，不吞）：
- 300s 内没出发：`INVALID(foyer:departure-timeout:menuFound=…;hasGameManager=…;isLoading=…;initialized=…;doIntroSequence=…;isFoyer=…;foyerMask=…;roster=…;hosting=…;peers=…;currentRoom=…)`
- 出发了但 B 没进房：`INVALID(fixture:floor-transition-timeout:party=departure;bEntered=false)`
- B 端 stage 停在非 terminal：把最后一条 `FLOOR-TRANSITION … stage=<stage> terminal=False` 原样贴进失败串。

## 6. 接入 #297-a3 的位置

1. `tests/RealPlayRoomSnapshotFixture.cs`：把现有"等 lobby roster 后直接 `SeekCombatRoom`"替换成 §2 的三段等待；门用 §3；主菜单前保留 `Foyer.DoIntroSequence=false`。
2. `tests/run_room_snapshot_fixture.ps1`：在起 B 之后、判 case 之前，用 §4 的等待 + `isFoyer=false` 诊断；失败分类按 §5 写 `INVALID(foyer:…)` / `INVALID(fixture:floor-transition-timeout)`。
3. 收据只记"观察到的事实"（本条与 #298 相同口径）：不改 v1 DTO、不改判据阈值。

## 7. 边界

- 本形态只到"进了房、可以开始 case"，不覆盖房间内 intro/装饰/回卷判据本身。
- `stage=*` 的 client 侧序列由 mod 自身打印，夹具只在失败时引用，不重造。
