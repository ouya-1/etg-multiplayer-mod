# #481：S1 当前语义融合

## 当前状态

2026-11-13，refs #481。基线为已接受PR876/main `fd7fd612`，正常融合原PR484 `97678fec`，保原S1/S2祖先；当前受检组合`825bd917`。当前进度：已勾 **5/5（本轮 +0）**，仍仅原C1–C5静态/构建，未实机，S4灰弹/S5完整生命周期另票。当前完整编译、角标及原文限定核完成，已PR878合入main并关闭#481/原484；行政关闭不提高原验收。

## 限定融合

- 同一PlayerController进入IsGhost；健康Die prefix读取stat、非战斗/Mimic门及MovementModifiers后乘1.5，episode不重采。保tilemap碰撞与S3 MovementRestrictor接线，正常移动放行；静态接线不证明原生物理/速度。
- 一处GhostFormColor，Flat/透明Override/white顶点与SpecialFlags.x。原角色动画/服装/轮廓保，飞船Die接同路径、ghost普通Fire拒绝；相机仅替原ManualControl条件，坑伤后只退出该ghost迭代器后段。真实Harmony/材质/像素未验。
- 保Hero/Cookie/Chest/ChestImmediate/Boss/GunSoul/Clone专用恢复顺序、NumberTwo、首枪shown同拍、Goop/Audio。wire255、compat264/PluginVersion0.264.0；0x34 124B（anchor112/116、speed120），0x60四席256B（record60、speed+56），保revival+51<=5/header5箱模式。core56/VitalsRecord104未改，存档消费者未完整审，不称持久化验收。
- 恢复copy/equal/down rebuild/publish携speed，观察实际inventory两枪getter。旧Recovery/RevivalReceipt哈希及240B capture入口未执行，不冒当前兼容证据。

## 实际检查

独立editor完成24项stage并停写，主控作为非编辑执行者运行固定命令；源码核与执行原文核分别独立。

| 范围 | 实际结果及限制 |
|---|---|
| W-r1完整编译 | 461源/63PNG/18refs，compiler0/0诊断错误/100warnings，仅builder结构摘要 |
| 五源码入口 | S1形态5合同/10内存负控、颜色4/9；S2输入6；S3探索6/6、地图2/7，各exit0，仅源码合同 |
| Cookie CLR | compile/test0，80Check/0失败，Unity/原生协程等边界桩 |
| Hero r1 | compile0/test1，1434/4；随后Chest/Boss/NumberTwo未运行，旧FAILED保 |
| W-r2 | 独立核定位Hero恢复stub漏IsGhost，仅fixture加1行；Hero1434/0、Chest137/0、Boss78/0、NumberTwo62/0（common54subset），四compile/test/outer0 |
| 应用后当前组合 | 完整461/63/18、compiler0/0diag100warnings；badge42/0、compile/test0、wiring5/version0.264.0，另1CS0649；两outer0 |

应用前cached patch仍相同，binary3way应用src/tests与原候选`22f33efa`一致；应用提交`4099e10b`后正常merge保原候选父链。主控Git核当前组合与原受检W的src/tests/tools/资源空diff，因此复用W-r1/r2有限结果；不重复跑已过入口、旧Git负控或未变产品。Git/超时/物理项保主控作者来源，不冒verifier亲执行。

Life/wire及颜色子范围分立静态核，Hero首核差异confirmed但因果缺证保；另8调用窄核才确认flags链和单行fixture修法，新r2实际验证，不改产品迎合旧桩。两轮原文核5次Read/4成功result/raw，只数值/退出码/来源有限confirmed，未读execution文件、未独立核Git。Cecil只读/fake Harmony不当原生安装。

orphan释放RAW仅局部分支短路：正常RemoveRemotePlayer以已有slot释放的反例成立；整体Clear同时销毁body，未建立存活材质消费者，未报告真实残留或扩guard。旧checker哈希定义BLOCKED零执行保；旧S1/S3失败、缺证、清理拒绝均不改绿。

证据：[r1执行](evidence-ghost481-20261113/staged-r1/execution.md)、[r2执行](evidence-ghost481-20261113/staged-r2/execution.md)、[当前组合](evidence-ghost481-20261113/current-r1/execution.md)。

## 清理与未验

各轮入口自清生成source/exe/core副本；主控归档后受控退役重复日志，交付后再清当前角标重复日志、S1 W-stage DLL及旧Goop DLL，保当前S1/回退Weapon、轻量失败/结果、真实Parser/core依赖。W有385tracked local，不force移除或绕prune；历史拒绝对象不续删，不以引用当永久保留。正式插件/资源/存档配置/.codegraph与三项用户WIP未动，无回收统计。

未Unity/Steam/正式部署/发行/WINDOW。真实ghost移动/墙/秘密入口/材质像素/特殊角色/零速能力/Harmony、完整重连换层与S4/S5仍未验。关功能票按用户行政交付口径，不关闭父总表或提升原验收。
