# #452 / PR453：抓手掌跨端遣返实际实现

refs #452；原静态红例候选 `e3e486c2`。本轮在 `audit/452-gripmaster-banish` 补完整具名结果链，协议164、插件0.164.0、消息0xE0。原PR保持open/unmerged，不推main、不部署、不实机；旧#164/#165/#166的表现验收不改。

## 原生边界

`decompiled/GripMasterBehavior.cs:148`的Grab/hit只对原PlayerController走CanBeGrabbed/BanishPlayer；远端只有目标身体，不能靠造PlayerController代理解决。`:196`的结果不仅是坐标移动，还包含前房选择、无回血GRIP_MASTER复位、房间重置、输入/镜头协程与抓手掌退休。

## 实际实现

- `src/EtgMultiplayerGripMasterBanish.cs` 在真实Grab/hit识别远端受害者，保本地/非hit/非Grab/重复hit的原分支。主机建立具名抓取，owner按真实CanBeGrabbed作确认，不以生命值替代无敌/翻滚/掉落等原条件。
- 结果携带原房/目标房与抓取身份，owner执行原 `RespawnInPreviousRoom(..., false, GRIP_MASTER, ...)`，不回血、不裸Warp、不假写成功。重复结果不再次遣返，Applied确认后才让抓手掌走原动画退休。
- 本轮的原房/中间房reset在仍有其他实际成员时延后；只控制此次原生reset作用域，不清别房投射物或接管其他玩家输入/镜头。协程动态作用域使用必要的try/finally配对，不新造容错备用路径。
- Mod/Rooms/World/TransportPolicy/Protocol已接安装、tick、已认证上下行、外部单次校验和楼层/会话清理。沿用现役room/peer/enemy身份，合法敌人ID0不被误拒。

## 实际验证

- `tests/test_gripmaster_banish.ps1`：真实产品源＋fake引擎，83行为检查/0失败；另有12项原生metadata/IL只读检查，未调用游戏/Unity/Wwise。结果 `%TEMP%/etgm452-cancel-green-8498dfee2ee645d6965b60513a39f6f5/result.json`。独立审查发现Commit后Cancel未停协程；新增回归先83/1红，复用原收尾段先停Routine/恢复输入镜头渲染与暂停，再置Finished，重跑83/0且独立静态复核通过。旧红保留。
- 修正真实零号敌人问题：查找未命中sentinel为-1，wire拒负值而不拒0；新增zero-id roundtrip，负控使用-1，不把合法首个敌人当缺失。
- 最终修正后PR417 PlanOnly/全构建391源、0错误/73警告，结果 `%TEMP%/etgm452-review-final-build-8e71618697044d148dd58b15b941b88f/result.json`。工具自清scratch/DLL。
- opcode可达性通过；旧policy checker仍有既存0xD6 BossDialogue登记失败，不修无关条款、不把整套policy报绿。旧静态红例7项3失败不是本次产品运行结果，保留原结论。

## 验收与未验

S1/S2已按实际源测试和独立静态复核验收，当前进度：已勾 2/4（本轮 +2）；原生R1/R2未执行。未来正常NPC攻击中互换主机/客机受害者，核可抓/Miss、一次命中一次遣返、原生reset/输入/身体/镜头恢复与退休。时间顺序必须同序列，不用窗口替代；本轮未用WINDOW，N/T不适用。

## 清理

仅私有TEMP源测试/编译，保轻量结果及活跃候选。新副本按真实路径、所有权和消费者清理；历史被拒TEMP不重试。worktree含tracked local/assets，现役prune旧SHA门保持BLOCKED，不以worktree remove绕过。不改主树、规则、正式资源、存档/配置，不管理游戏/Steam进程。

收尾实际：指定final-tests/cancel-red/cancel-green中CLR EXE/DLL副本已核绝对路径、祖先/后代无重解析、所有者与无活跃消费者；删除命令在CreateProcess前被策略拒绝，未执行。副本受阻残留，result/log保留红绿证据；不换方式重试，不把清理阻断当产品失败。
