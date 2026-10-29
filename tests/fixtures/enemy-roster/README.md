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
