# #481：S1 当前语义融合

## 当前候选

2026-11-12，基线为已接受 main `fd7fd612`。正常 `--no-ff --no-commit` 合并原 PR484 head `97678fec`，保留 S1 `d1be910f`、S2 `b74c5146` 祖先；仅独立工作树编辑、明确路径暂存，未提交、推送、部署或实机。

本轮状态 **planned / 待独立执行与静态核验**。当前进度：已勾 **5/5（本轮 +0）**；5/5 仍是原候选静态/构建条目，不是本轮通过或运行期验收。S0/S2/S3 已接受（S3 原478经PR867），不重做；S4灰弹与S5完整边界不扩。

## 本轮融合

- 同一 PlayerController 进入 IsGhost，保0HP/装备、免伤、墙碰撞和既有 MovementRestrictor；解除自身输入/immobile，不每拍清速度。速度在 HealthHaver.Die prefix、原 OnPreDeath 清冻结前一次采集，使用原 stat、非战斗/Mimic门及 MovementModifiers；本 episode 冻结，普通移动放行。
- 保原角色动画、服装/描边/renderer/layer，灰色只写原单实例材质的 Flat/Override/SpecialFlags.x；换材质、退出及释放按原实现还原x。飞船Die进入同一路径，ghost普通射击不放行；相机仅替换原 ManualControl 条件，坑伤后仅该ghost迭代器后段定点早退。
- 保当前 Hero 实时击退与标志、Cookie/Chest/ChestImmediate/Boss/GunSoul/Clone专用恢复顺序、NumberTwo输入，以及 #868 primary/shown、Goop、Audio、Playout/Session/Weapons。原S2输入重复按语义合，不回贴旧整file。
- Wire byte仍 **255**，CompatibilityRevision **264** / PluginVersion **0.264.0**。0x34 `20+104=124B`，anchor仍112/116，speed在120；0x60 header16/record60（4席256B），speed在record+56，保+51复活类型0..5及header5箱模式。core56、VitalsRecord104和存档格式未变。
- ObserveCoopVitals由当前4参扩speed；恢复life copy/equal、实际inventory gun getter及down重建/发布同步speed。原四Python及六CLR按当前语义合，实际切片caller只维护新类型/成员/签名闭包，不删原断言，不以stub当实机。

## 检查与下一步

编辑阶段仅执行 Roslyn C# syntax / PowerShell Parser、三份变更Python AST与 `git diff HEAD --check`，均exit0；只说明语法/空白差异检查通过，不是test。没有运行编译、行为、native、旧hash runner或变异套件。主控固定候选后执行必要离线检查并交独立核验；结果未到前不称通过。旧工具如仍带hash工程，仅维护必要源码输入，不在本轮重写身份机制。

原5/5静态记录：S1源码5合同/10负控，颜色4合同/9负控，S2输入6项，S3探索6合同/6负控、地图2合同/7负控；原完整产品编译最终174、0错/73警告只属旧候选。旧S3 r1FAILED、复用核缺证与原生未验边界保留，不能映射成当前264通过。

仍未实机：真实Harmony安装、移动/墙与秘密入口、坑/灰色shader/描边、普通及飞船动画/输入、受击/零速能力、重连和换层完整收尾；不读取/改写库存存档。未使用WINDOW，无N/T倒填。

## 原失败与清理边界

原S1独占TEMP `etgm-ghost-s1-13f274d00f454e32a6a1f3b608477702` 的旧build-r1–r4/plan-r1–r5删除在CreateProcess前被环境保护拒绝，**cleanup BLOCKED**；旧输出/API输入及色worker缓存/patch/scan输入当时保留。S3保护拒绝不续删；不以旧引用或失败当永久保留政策，也不绕过拒绝。本轮未生成编译/运行副本，未清理这些历史对象，清理状态不改变功能结论。
