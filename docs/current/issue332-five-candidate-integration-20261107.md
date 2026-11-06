# #332 五候选整合：协议 208（2026-11-07）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)、
[#609](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/609)、
[#610](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/610)、
[#611](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/611)、
[#612](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/612)、
[#613](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/613)。

五个候选 PR（#627/#636/#633/#632/#635）都从 `54c65059` 开出，各自预留了一个**互不兼容**的
协议号 201–204/207。它们在 `src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerMod.cs`
的版本行上必然冲突，并且谁都不能单独领走 201（#610 与 #613 用的是不同消息号，但协议号
只能有一个）。本分支 `integ/332-five-candidates` 做的是把它们合成一个可编译、
可离线验证的候选。

## 一、为什么必须重新编号

开放 PR 的协议号占用（按 `src/EtgMultiplayerProtocol.cs` 的 `Revision` 常量实测，共 101 个
开放 PR）：

```
152 153 154 155 156 157 158 159 160 161 162 163 164 167 168 169 172 173 174 175 176 177
178 179 180 181 182 183 184 185 186 187 188 189 190 191 192 193 194 195 196 197 198 199
200 201 202 203 204 205 206 207
```

`204` 被两个不同分支同时占用（`fix/476-payday-drill-room` 与 `ouya_1/611-timed-goop`），
这本身就是一处真实的号段碰撞。整合只取一个号：**208**（当前最大值 207 的下一个）。

真正的约束不是版本常量本身，而是**每个分支的收包校验都写死了自己的号**：

- `0x10` 敌人姿态：`data[7] == ProtocolRevision` 且整包长度严格等于 `8 + 20 * count`（#612）；
- `0xB5` 爆炸：kind 白名单到 `MechDeath = 5`（#609）；
- `0xF3` / `0xF4`：新消息号，151 端在 dispatch 处直接落到未知分支（#610 / #613）；
- `AddCell`：半径分数允许 0（#611）。

因此旧 151 端不是「静默忽略」，而是分别在长度、kind、未知消息、值域四处**拒收**。
这也意味着集成候选只能整包部署，不能与任一单候选混装。

## 二、合并方式

按 `#610 → #611 → #612 → #613 → #609` 顺序 `git merge --no-ff`，冲突全部落在共享文件：

| 文件 | 冲突性质 | 处理 |
|---|---|---|
| `src/EtgMultiplayerProtocol.cs` | 版本常量 5 选 1 | 统一 208，把五个候选各自的线上变化写进版本注释 |
| `src/EtgMultiplayerMod.cs` | 版本常量 + `WireGen` 注释 | 统一 `0.208.0` |
| `src/EtgMultiplayerWorld.cs` | **语义冲突**：#610 与 #613 往同一个「立即处理消息类型」判断链各加一行 | 两行都保留 |

`src/EtgMultiplayerWorld.cs` 是唯一一处真正的语义冲突。若按「取一侧」的机械解法处理，
会静默丢掉 Fuselier 地刺或幼龙其中一条通道的即时派发资格——这一点在合并时必须人工判断，
不能交给默认策略。

## 三、本轮实测

全产品编译（`build_and_run.ps1 -BuildOnly`，真实游戏程序集作引用、不启动 Unity/游戏）：

```
BUILD-OK NOT-DEPLOYED
```

五个候选自带的离线套件，在整合树上各自重跑：

| 候选 | 套件 | 结果 |
|---|---|---|
| #613 | `tests/test_baby_dragun.ps1` | `Wire checks=33` / `Capture checks=32` PASS |
| #610 | `tests/test_fuselier_traps.ps1` | `Wire checks=74` / `Capture checks=96` PASS |
| #611 | `tests/test_goop_timed_rect.ps1` | `checks=28 failures=0` PASS |
| #612 | `tests/test_enemy_height_snapshot.ps1` | `checks=30` PASS |
| #609 | `tests/test_mech_death_explosions.ps1` | `checks=144` PASS |

相邻回归：

| 套件 | 结果 |
|---|---|
| `tests/test_version_badge.ps1` | `checks=42 failures=0` PASS |
| `tests/test_enemy_explosion_lifecycle.ps1` | `checks=144 cases=1 mutants=4` PASS |
| `tests/EnemyVisualContractCases.cs`（手工等价执行，见下） | 主用例 25/25；变异对照 22/25（3 项按预期红） |
| `tests/test_goop_cell_capture.ps1` | **BLOCKED**：依赖未入 git 的 `tools/sync_audit/bin/Debug/Microsoft.CodeAnalysis.dll` |
| `tests/test_opcode_reachability.ps1` | **BLOCKED**：同一缺失 DLL |
| `tests/test_companion_admission.ps1` | **FAIL（既有，非整合引入）**：见 3.2 |
| `tests/test_s2_integration.ps1` | **FAIL（既有，非整合引入）**：无 stdout/stderr、exit=1；在未合并的 main 上同样 exit=1 |

### 3.1 `test_enemyvisual_contracts.ps1` 为什么手工跑

该脚本第 19 行硬性要求 Windows PowerShell 5.1（`if ($PSVersionTable.PSEdition -eq 'Core') { throw }`），
而项目规则禁止用 Windows PowerShell 5.1。本轮改用等价步骤在 pwsh 7 下手动执行：
按脚本自己的五条正则从 `src/EtgMultiplayerMod.cs` 提取布局，把同一个
`EnemyVisualContractCases.dll` 用同一条 csc 命令行编译并执行。

提取到的布局：

```
flip=1 hittable=2 visible=4 mask=31 recordSize=20 flagsOffset=6 seqOffset=10 gunHidden=8 handHidden=16
```

主用例 `25/25 passed; failures=0`；把 visible/hittable 两位对调的变异对照
`22/25 passed; failures=3`（3 项 FAIL 是红能力证明，不是回归）。

**这不算该脚本通过**：脚本本身没跑，我跑的是它的等价步骤。记录在此供复核。

### 3.2 `test_companion_admission.ps1` 的 FAIL 在 main 上同样存在

该脚本自己切片生成 `Wiring.generated.cs` 并编译，报三处 CS1061
（`EnemyState.lastPacket`、`AIActor.transform`、`EnemyState.net`）。原因是
`tests/NativeCompanionAdmissionTests.cs:96` 里的 stub
`private class EnemyState { public AIActor actor; public int floor; public string guid; public ushort wireId; }`
缺少这三个成员——**该文件在本分支与 main 上逐字节相同**（两侧 `:96` 同文）。

已在**未合并的 main** 上直接跑同一条脚本复现同一个失败
（`build/companion-admission-20261107-021041-491`）。所以这是**既有缺陷，不是整合引入**，
本分支不改它。

`tests/test_s2_integration.ps1` 同理：在整合树与未合并的 main 上都是 exit=1 且无任何
stdout/stderr。两侧表现一致，同样判为既有缺陷；它的内部原因本轮未定位，不猜。

### 3.3 编号之后 `0x10` 的兼容面

`EnemyVisualContractCases` 明确要求记录长度为 20（#612 的布局），而 `0x10` 的
`1/2/4` 三个位语义、`flagsOffset=6`、`seqOffset=10` 都未变。也就是说 #612 只加宽了记录，
没有动位布局；这是老的 flag 断言仍然通过的原因。

## 三点五、#612 的原生 A/B 结果（本分支已包含该修复）

在 `main + #612 三处改动` 上跑了真实双端挑战墙窗口（夹具
`tests/fixtures/boss-presentation-challenge-demonwall-room/`，4 层 seed=7 正式存档口径）：

| | 主机 | 客机修复前 | 客机修复后 |
|---|---|---|---|
| `HeightOffGround` | 0.000 → 7.000 | 0.000 | **7.000** |

细节与缺口见 `docs/current/issue612-demonwall-sniper-height-20261107.md`。
**这不改变本 PR 的验收口径**：仍是离线 + 单机制，没有全流程、没有负载档、没有像素。

## 四、边界

- **没有原生双端**：五个候选各自的原生验收项都仍是未勾状态，本整合不改变任何票面勾选。
- **没有像素、没有 Steam、没有四人、没有重连**。
- 协议 208 是一个**未部署**的开发候选；`0.208.0` 的 `DeploySeq = 0`。
- 五个原分支保留不动，本分支只是把它们合成一个可编译候选，不合并原 PR、不改原 PR。
- 未用 WINDOW，没有虚构 N/T 或配对记录。
