# #83 证据与身份记录（Glitch Beholsters 双体与独立故障材质）

- 状态：**第一段（自有文件）已实现，离线门 PASS；尚未提交、尚未跑原生。**
- issue：83
- 票面测试 ID：`boss-presentation/beholster-glitch-pair`
- 实例 id：`bossintro-glitchbeholster`
- 基线：worktree `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-83-a1`，branch `wt/83-a1`
- 产品：本 lane **不改 src**；产品缺口登记为 `UNCOVERED(product-gap:client-glitch-material)`
- 环境：Windows / PowerShell 7 / csc v4 `-langversion:5`（与 probe 编译同一种）

## 1. 身份与发现

| 项 | 值 |
| --- | --- |
| 驱动 | `tests/RealPlayBossPresentationGlitchBeholster.cs` |
| prefab 发现 | 活 `EnemyDatabase.Instance.Entries`：要求 prefab 带 `BeholsterController` + boss `HealthHaver`（`IsBoss`）+ sprite renderer；多条命中取字典序最小 entry，其余只登记；0 命中 = FAIL_HARNESS |
| 原生触发点 | `decompiled/BeholsterController.cs:70-77`（房间名 `DoubleBeholsterRoom01` → `IsGlitchDungeon` / 血量倍率 / `usesOverrideMaterial` / `ShaderCache.Acquire("Brave/Internal/Glitch")`） |
| 客机缺口 | `src/EtgMultiplayerMod.cs:2474-2499` 复制体禁用全部 MonoBehaviour；`:2560-2563` `RestoreReplicaNativeVisuals` 只恢复 outline/shadow ⇒ 原生 `Start` 不运行 |
| 夹具边界 | 只在两端 fixture arena 的 `room.area.PrototypeRoomName` 上按 case 设置判据并恢复；不改房间几何、伤害、碰撞、权限、正式角色配置、平台/存档 |

## 2. 用例与判据

| case | 身体数 | 房间名 | 原生期望 | 客机期望 |
| --- | --- | --- | --- | --- |
| `control` | 2 | `etgm-glitch-control` | 无 Glitch shader；`IsGlitchDungeon` 不变 | 无 Glitch shader |
| `single` | 1 | `DoubleBeholsterRoom01` | Glitch shader、`usesOverrideMaterial`、独立 material 实例、`IsGlitchDungeon=true` | 如实记录；缺口登记，不记 PASS |
| `pair` | 2 | `DoubleBeholsterRoom01` | 两具 id 独立；两套 material 实例互异且都 ≠ prefab shared | 两具 replica id 独立；material 状态如实记录；缺口登记 |

断言组：`objectExists / glitchMaterial / peersSync / screenVisible / performance`；每个 case/cycle 一份收据，canonical 证据保留 cycle 1。

## 3. 离线门结果（2026-10-24）

- `OFFLINE-GATE PASS items=13 failed=0`
- 单测：`SUMMARY pass=26 fail=0`
- 5 突变全部被拒（详见 `docs/current/issue83-plan-20261024.md` §10.3）
- analyzer 自检：PRODUCT_GAP 通过；篡改/缺失收据被拒

## 4. compile-only 身份（本地共享 append，不入第一段提交）

- `RealPlayProbe.dll` bytes=4,089,344
- sha256=`F0DEE864EFD14957519B19951545A3CCCAE77065DEB6BE5B2F9262A4C9845062`
- wrapper status=`COMPILE_OK`；runner 末尾 `COMPILE-ONLY NOT-LAUNCHED`
- 共享 append patch：`build/lane-83-a1/w-shared-5.patch`（15,806 B，sha256 `F86600091E821F4184A7A81BCB0FFCB911EE56E03C38EA4220D438DC33875025`）

## 5. 未覆盖（如实登记，不冒充通过）

- `UNCOVERED(product-gap:client-glitch-material)`：客机复制体不携带原生 Glitch shader/`IsGlitchDungeon`；产品修复前本票不可据此关闭（`issueClosureEligible=false`）。
- `UNCOVERED(out-of-scope:boss-ui-bars)`：ENTRANCE arena 不把 Boss 血条 UI 可见性作为断言。
- `UNCOVERED(out-of-scope:eyes-pupils-tentacles-gun)`：`src/EtgMultiplayerBossChildren.cs:59-71` 白名单无 Beholster，留给 #82/产品缺口 wave。
- `UNCOVERED(out-of-scope:n3-charge-laser)` / `n4-death-vfx-lighting` / `n5-rewards-exit-material-restore`：票面 U/U，不造相位/不做断言。

## 6. 待办（本 lane 后续）

1. 第一段本地提交（只含自有文件）→ COMMIT-READY-1。
2. W-SHARED-5 开窗 → 落地 patch → rebase latest main → 重跑离线门/compile-only → 重报 diffHash。
3. 签章后排 native（#82 之后，prometheus 一窗 9 测量：pair×3 + single×3 + control×3），收据/证据包写回本文件。
