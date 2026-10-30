# 敌人名单夹具输入（#368 起，#369–#371 共用）

`tests/RealPlayEnemyRoster.cs` 读取环境变量 `ETGM_PROBE_ENEMY_ROSTER` 指向的名单，在第 1 层入口房间逐个生成、唤醒、
停留、原生击杀并清场（详见该文件头注释）。本目录是 #368 实际跑过的名单与分析输入。

## 名单格式

每行 `guid<TAB>标签[<TAB>陪练 guid[<TAB>方位[<TAB>选项]]]`，`#` 开头的行是注释。

- 陪练：先生成并留在场上，给增益、召唤类敌人找对象，随其他残留一起清掉。
- 方位 `N/S/E/W`：放在主机玩家该侧 6 格处（冲撞和方向攻击要对齐目标才出手）；不填则放在房间中心的环上。
- 选项用 `;` 分隔：
  - `dwell=秒`：覆盖默认停留时间，范围 2–120 秒。
  - `ghost`：停留期间，主机端所有玩家及其跟随者（猎人的狗）不与其他刚体碰撞，冲撞能穿过玩家撞到后面的墙。
  - `steps=N`：停留期间分 N 次，各打 40% 最大血量的非致命伤，用来解锁按血量阈值出现的攻击（如 Kaliber 的 `eye_vfx`）。
  - `nounseal`：停留期间关掉该敌人的原生 `KillOnRoomUnseal`。GrimReaper 是增援兵，入口房间没有封门，不关的话它一生成完就自杀。
  - `lane`（只对 N/S）：先把主机玩家沿本行挪到一列，要求这一列向上、向下的射线（按敌人碰撞层，覆盖立方体宽度）
    都打到墙且只经过地板格，竖向冲撞才会撞墙。入口起点正上方 2.9 格有一个 `Candle` 刚体，第 2、3 轮的竖向冲撞全停在它那里。
  - 以上改动都在击杀前还原；玩家在该条目结束后挪回原处。

## 文件

| 文件 | 内容 | sha256 |
|---|---|---|
| `roster-368-full.tsv` | #368 38 张子票涉及的 63 个 GUID，去掉 `MetalCubeGuy_TrapVersion` 后剩 62 个，每行 `guid<TAB>issue:name` | `7009f95b…` |
| `roster-368-cover.tsv` | 补测 1：`roster-368-full` 一轮没观察到的名字，35 行，带陪练与方位 | `2f3e757d…` |
| `roster-368-cover2.tsv` | 补测 2：前两轮仍没观察到的名字，18 行，首次用选项列 | `2abae4db…` |
| `roster-368-cover3.tsv` | 补测 3：立方体竖向撞墙（`ghost` 加上狗）与 GrimReaper（`nounseal`），8 行 | `b126a81e…` |
| `roster-368-cover4.tsv` | 补测 4：立方体竖向撞墙（`lane`），6 行 | `39981d79…` |
| `vfx-inventory-368.json` | 每个 GUID 的 AIAnimator 配置：`OtherVFX` 名字及有无挂点、`OtherScreenShake`、有无 ChildAnimator、`ForceKillVfxOnPreDeath` | `a0337895…` |

名单文件按跑测时的字节原样保存，日志里 `ROSTER begin … sha256=` 与上表一致。

`MetalCubeGuy_TrapVersion`（`ba928393…`）被排除：离开陷阱房生成时，原生 `ZeldaChargeBehavior.Start` 会抛
`AIAnimator.GetDirectionalAnimationLength` 空引用，探针见到异常行整轮拒收（#368 的 native-368f）。

`vfx-inventory-368.json` 由 `tools/enemy_vfx_inventory.py` 逐字节生成，票号是：
`122 127 128 129 130 136 139 143 144 152 155 158 160 162 163 169 170 171 172 173 174 177 178 179 180 181 182 184 187 190 194 195 198 200 201 206 209 210`。
它的输入是本地发现产物 `docs/current/enemy-presentation-discovery-20261016-*.json`（矩阵约 21 MB，不入库）。

## 跑法

```
$env:ETGM_ENEMY_VFX_TRACE = '1'
$env:ETGM_PROBE_ENEMY_ROSTER = '<绝对路径>\roster-368-full.tsv'
$env:ETGM_PROBE_ENEMY_ROSTER_DWELL = '12'      # 2–60 秒，默认 9；条目里的 dwell= 优先
pwsh -NoProfile -File tests/test_floor_progression_native.ps1 -ProductPath <候选 DLL> -Out <输出目录> -Floors 1 -Seconds 300 -TimeoutSeconds 1800
```

结束后把两端 `BepInEx/plugins/etgm_logs/etgm_pid*.log` 里的 `[enemy-vfx]` 行，以及 A 端 `realplay.log` 里的 `ROSTER` 行摘出来，交给
`python -I tools/enemy_vfx_analyze.py <主机行> <客机行> tests/fixtures/enemy-roster/vfx-inventory-368.json <输出前缀> <ROSTER 行>`。
多轮结果用 `python -I tools/enemy_vfx_merge.py <各轮 -pairs.json…> <合并输出.json>` 合并，同一名字取最好的一轮。

## #369 子动画器与挂点

协议 145 的 `0xD2` 默认枚举非 Boss 敌人 prefab 的子 `tk2dSpriteAnimator`，包括带动画器的影子；
根动画器不计。四条旧敌人通道与两条 Boss 子件通道仍保留兼容，**不能把兼容保留写成六条已全部归并**。

- `wall`：只在两个相邻地板格上方均有墙时生成墙拟态，使用原生整数坐标 Spawn 保留配置位置；无合法位置时明确 MISS。
- `replay=clip名`：临时关闭主机该敌人的 AIAnimator/行为更新，以原生动画器完成回调连续重播三次 Once；
  结束恢复原值。它是针对同 clip 重播的受控回归，不冒充自然战斗触发。
- GripMaster 补测名单带普通 Bullet Kin 陪练，避免它在入口房间没有其他活敌人时按原生规则自行离场。

| 输入 | SHA256 |
|---|---|
| `child-inventory-369.json` | `645cbe7d73cf78af156eb4fa12d5964e5ed6d0c6467f389c2c9a4a76dec4e089` |
| `roster-369-smoke.tsv` | `c7c5b8f845e3189cafcd9035489ee6292e345f5daa33dd892475691afaebb028` |
| `roster-369-full.tsv` | `1d180f5f83627313d2a8f4a206a5d277cb4fbb03d40a372fe07ae90245a27ec9` |
| `roster-369-regression.tsv` | `484fac638d26232143455a46a03ee23b81b79acea7deef5cddc96e11cdcd0ef4` |
| `roster-369-rest.tsv` | `ce44d97f966bac31a9052699c5964bc254cc42ab582cd9aef52d9288d96c293b` |
| `roster-370-all.tsv` | #370 的 21 个 GUID（11 张合并子票）：3 个头盔、16 个碎片、2 个无死亡控制器；WallMimic 带 `wall;dwell=30;steps=1` | `0325d7e13a9dbdfcd867797976a355bd2fc5cc51b8d2649b918216cfca735039` |
| `roster-371-all.tsv` | #371 的 11 个 GUID（10 张合并子票）：6 个形态适配器覆盖的敌人，Bloodbulon/T-Bulon/Shelleton 带更长 dwell（致命伤触发形态转换而不是死亡） | `f1e565cf00ae82f1a42fe3e744aabf5ab5c2b9301e0846da9f3a7d3c5a1fd31c` |

取证环境变量：`ETGM_ENEMY_CHILD_TRACE=1`。`ETGM_ENEMY_CHILD_OBSERVE_FRAMES=1` 用于补测逐帧观测，
默认每 6 帧；关闭 trace 时不生成这些观察日志。名单仍由 `ETGM_PROBE_ENEMY_ROSTER` 指定，
使用上面的原生 floor-progression 入口和新的 build 输出子目录；同一时刻只跑一票原生双端。

分析命令：

```
python -I tools/enemy_child_analyze.py <A-child行> <B-child行> child-inventory-369.json <输出前缀> <A-ROSTER行>
python -I tests/test_enemy_child_analyze.py
pwsh -NoProfile -File tests/test_enemy_child_animator_wire.ps1
pwsh -NoProfile -File tests/test_enemy_child_playback.ps1
```

分析器严格要求所有已配对帧差 ≤2，不用 95% 阈值。clip/播放代次按客机 episode 一对一关联；
只有 rx 而未被独立观察采到、重复借用同一 episode、或没有完整终端观察窗，都保留为未核验，
不得作为 `PAIRED` 通过。老日志的 `S` 槽只是在看根 0x10 的影子贴片，不能当成 0xD2 的语义子动画通过。
离线契约桩只验证播放分支；原生资源、帧事件隔离与功能验收必须另看本轮候选的双端证据。
