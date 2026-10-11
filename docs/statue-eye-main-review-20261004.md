# 四柱视觉：主代理审查与实现记录（2026-10-04）

## 独立开放项

1. intro 时两眼红光缺失。
2. 用户另报：战斗中眼睛射出激光，主机可见、客机不可见。

二者不能以同一张入场截图互相替代验收。全部 GOAL 的其他开放项仍保留。

## OMP 正式交付及主审纠偏

- `task_80bbbf80b5b4 / ctx_a6466f03ff30` 报告 `msg_e54313d83d61`；收件 `delivery_4b8f7d0baa7c` 已确认，worker released，transcript captured。
- 报告：`docs/statue-eye-glow-repair-design-20261004.md`、`docs/statue-eye-laser-attack-findings-20261004.md`。
- 原生 `BossStatuesIntroDoer : SpecificIntroDoer` 是与 `GenericIntroDoer` 并列的组件，不能把后者 `as BossStatuesIntroDoer`。实际代码用 `GetComponent<BossStatuesIntroDoer>()`。
- intro 设置 `AIActor.IsGone=true`，这阶段不能套用普通攻击效果的 `state.visible && !IsGone` 门。仍校验实体身份、当前层、当前房间、存活、世界许可、墓碑和帧时效。
- 报告称眼激光一定是 VFX 的话过强：当前没有捕捉用户说的时刻。`VfxController.PlayVfx(AttackVfx)`、`FakeFireVFX`、`LevelUpCR` 的爆发／眼拖尾是候选，暂不能确认其中一个就是用户看到的激光。
- 不采纳“只修 sprite，拖尾改为后续票从验收剔除”。TrailRenderer 若证实属于缺失目标，仍必须修复及验收。
- 根控制器命名 VFX 没有每具石像归属时，不能把 id=0 塞进以敌人身份为门的流。需明确房间级所有者协议，或从真实 anchor 确认每具归属，不能猜。
- 不采纳“两个系统重复画只是美容无害”的说法。intro 动态池必须与静态 BossChildren 身份明确分离，避免建表时机差导致数量不一致或双画。

## 本次产品候选（尚无实机通过）

- 新增 `src/EtgMultiplayerStatueEye.cs`、`src/EtgMultiplayerStatueEyeWire.cs`；独立 opcode `0xB6`，协议97。
- 主机只读原生 `eyeVfx.ForEach`，沿真实 parent 链归属雕像，发送实际精灵帧／颜色／世界位置；没有生成原生眼效果，没有推进 intro。
- 客机只建裸 `tk2dSprite`，使用本地同一序列化资源，沿用经校验的 sprite 编解码几何，但与 Beholster 攻击流保持独立 opcode、replay 和生命周期。
- 内部观察和安全门已编译；离线 `build/statue-eye-wire-20261004-201548-246` 为13项 PASS，只证明编码／拒绝／重放规则，不证明红眼可见。
- 新增只读 `tests/RealPlayStatueVfxTrace.cs`：记录真实命名 VFX、FakeFire、LevelUp 调用，并在发现原生／复制红眼时请求截图。没有直接触发攻击或胜利。

## 当前实机

- 上轮 `build/real-play-20261004-200303-763` FAIL：`FRAME_HEARTBEAT_STALLED A`，发生在大厅行走约23秒，资源扫描已完成，未出现实际爆炸事件。A/B 原生转储及线程快照已保留；不能算爆炸／四柱验收。只读诊断进行中，尚未归因。
- 20:16:25 已在确认无 EtG／测试进程后启动新双端五层轮次，supervisor PID37584；所有者记录 `build/eye-explosion-live-20261004-201625.owner.json`。这轮包含协议97的 intro 眼候选及爆炸资源审计改动；结果待运行完成。
- 九种敌人的逐种分支、眼部战斗激光、四人要求、Spent 真场景及非 Dragun 死亡表现仍未关闭。
