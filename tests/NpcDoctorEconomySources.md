# 医生表现临时分配回归（#1593）

基线 `ecc041e9`，隔离分支 `fix/audit3-economy-20261125`。只改医生专属产品和测试；不改协议、版本、共享入口、通用恢复、原生治疗或付款。不实机、部署、发行；未用 WINDOW，N/T 不适用。

## 原生对照与限定修复

- 主仓 `decompiled/SmashTentController.cs:65` 的 `HandleSmash`、`:115` 的 `HandleSmashEvent` 仍负责本人移动、输入、动画、治疗、瓶子与 fairy。观察者只写显示精灵，不能重放这些副作用。
- `NpcDoctorWire.Write` 仍发 169 字节/原偏移，直接编码六个标量，去掉每包五个临时 `float[6]`；仍有原 `BitConverter.GetBytes` 和包本身的分配，不称零分配。
- `RemoveDoctorParticipant` 只改对象字段、不增删列表，直接遍历。`ClearDoctorPresentation` 从列表尾部逐个调原 `RemoveDoctorShow`，仍销毁全部显示对象、恢复 mask 并清本地引用/序号；空列表不再构造集合。

## 执行入口

从候选树以 PowerShell 7 / `-NoProfile` 调 `tests/test_npc_doctor_presentation.ps1`：

```powershell
$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$Native = Join-Path $Game 'multiplayer_mod\decompiled'
& .\tests\test_npc_doctor_presentation.ps1 -GameDirectory $Game -DecompiledRoot $Native -Case economy -OutputDirectory (Join-Path $env:TEMP 'etgm-npc-doctor-<唯一新目录>')
```

另分别运行 `-Case presentation`、`-Case reconnect`，每轮全新输出。实际基线对照用同一新夹具 `-Case economy -SourceRevision ecc041e9`；它只替换两份医生产品，路由提取/夹具仍用当前树。预期退出1且只有三个“IL only”分配断言失败，不能称旧产品通过。IL 检查只确认三处已删除的分配，不证明 GC 或帧耗收益。

开发者自运行（不是独立执行）：

| 输出目录（TEMP 下） | 结果与边界 |
|---|---|
| `etgm-npc-doctor-audit3-economy-dev-r1` | 编译1，未执行；旧重连接线夹具缺五个鼠迷宫/门锁/拳击依赖。清理 `OUTPUT_HAS_LIVE_CONSUMER` BLOCKED，保留不绕过。 |
| `etgm-npc-doctor-audit3-economy-dev-r2` | compile/run/outer 0，89/0/0；86项字段/清理行为、3项分配 IL 检查。生成物已由入口清理，仅留轻量结果。 |
| `etgm-npc-doctor-audit3-economy-before-r1` | compile0/run1/outer1，89项/3失败/errors0；恰三项分配 IL，行为保持；生成物已清。 |
| `etgm-npc-doctor-audit3-presentation-dev-r1` | 77/0/0，compile/run/outer0，完整现有表现回归，生成物已清。 |
| `etgm-npc-doctor-audit3-reconnect-dev-r1` | 24/0/0，compile/run/outer0，真实分席/ready关键块；新增五项依赖是非本票桩，不表示鼠迷宫/门锁/拳击通过，生成物已清。 |
| `etgm-audit3-economy-build-dev-r1` | 主仓 `tools/build_review_candidate.ps1` 指向候选 `src`：575源/63PNG/18引用，0错误49警告，outer/compiler0；候选生成物已清，不部署。 |

原表现与重连夹具执行完整当前医生产品和实际 Harmony、提取的原生协程/fairy方法。Unity 资源、引擎销毁/渲染、真实动画/FSM、存档/网络/Steam仍是模型边界；多患者和空清理回归也不代像素或实机验收。独立命令执行、静态复核与实际修复 PR 由主代理接续，不将本开发者自检写成独立接受。

## 经济审查未修边界

优先核过 `HeartStorage` 的原生取出及第二消费方 `EmptyBottleItem.DoEffect`。客机原生消费后，下次 tick 用旧权威余额覆盖，重复取出窗口真实存在。仅对 pending 扣减不能覆盖同槽乱序/迟到 full 回退、5秒超时、主机八项事务记忆环和空瓶已改内容；未建描述票，未提交半修，旧 #887 的 PARTIAL/失败不改。

继续读过 NPC 授权/付款/结果/领取、个人奖励、商店和 Gunsling/Winchester/Ox 专属恢复、神龛预约/原生执行/重播、售卖及部分币 baseline/吸引入口。不将个人结果不同判为破坏；#710 收入停摆、Lost/Synergrace/医生本人服务恢复缺链仍无本轮完整修复，不能由本窄票关闭总表。CodeGraph仅只读导航，未补全的 partial 调用边以源码补核，未改 `.codegraph`。
