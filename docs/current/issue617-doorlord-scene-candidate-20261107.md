# #617 Door Lord 场景修复候选

基线 `ddffe8a4`，分支 `ouya_1/617-doorlord-scene`，协议210/0.210.0，`0xF6` Event/ReliableNoNagle。Codex提供修复PR；Claude最终审查、正常原生验证与合并。没有修改主树或操控 #332 持有会话，未运行游戏、部署、发行或合并。

## 实现

- host在真实 `PlayerWalkedIn/StartIntro/EndIntro` 捕获所选门体及 `Eye Fire` 的实际clip、playhead、visibility，不以根body快照代替真门。
- host从 `DungeonPlaceable.InstantiateInternal` 的实际 variant/room/instance 捕获 phantom blocker，不重新随机选variant；Seal/Unseal来自真实原生生命周期。
- client按host坐标匹配场景门、应用真门/眼火，按host真实room/variant重建blocker，执行其Seal/Unseal；不运行Boss AI或死亡/入场世界director。
- 房间尚未出现时保留待应用帧，actor销毁/换层清自身scene，不销毁host原生blocker或改普通门。

## 独立验证

- wire最终实际CLR：`DOORLORD-SCENE-WIRE PASS checks=227`。
- 完整产品runtime直接编入fixture：`DOORLORD-SCENE-PRODUCT PASS checks=34`；host来源、EyeFire、真实variant/room、pending、duplicate、Seal/Unseal、ownership及floor clear均执行产品代码。
- 全产品391源/63资源/18真实游戏引用编译exit0。
- 独立静态复核：来源与接线成立，`InstantiateInternal`方式与原生一致；撤回“必须绑定parentDoor/subsidiaryBlocker”的不正确要求，原生本来也未设置这两个关联。静态不是原生PASS。

旧失败保留：产品 `tk2dBaseSprite` 类型修正；wire原子out-frame失败后仍暴露partial数据的root修复；fixture missing using、RoomArea ctor/static实例、Component.name与Destroy的Unity桩语义、错误要求client发包、重建room旧引用/Unity destroyed-null断言已分别修正。只在最终fresh run记PASS，不改旧失败。

## 未验边界

真实多门匹配、资源variant/朝向、EyeFire原生像素/≤2帧相位、blocker碰撞和音频、正常终态、真实重连、Steam和四人均未验。实现/离线子项可勾，真实双端整票条款不勾。未用WINDOW，无N/T窗口结论。

最终fresh专项和编译供Claude复核；中间运行目录未清理，因本轮清理工具已拒绝同类删除，立即停止不绕过。未触碰local、历史拒绝目标或正式游戏文件。不统计回收量。
