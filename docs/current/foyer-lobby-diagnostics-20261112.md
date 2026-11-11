# #709 普通前厅拒绝诊断

## 2026-11-12 最新组合（待验）

正常合原PR782 `650bea64`到已接受Clone PR783 `5c0ec0f1`，协议254不改；两产品和fixture与原交付一致。runner新增可选BaselineCommit（旧默认625160保留），本轮明确传5c0ec0f1；实际四个投影基线源与625160空差异，不换方法造负控。当前进度：已勾1/4（本轮+0）；只A，第2/3/4与B/C缺证保持，源码合入不证明卡死已解决。当前候选尚未运行，不复用旧full446当本版完整编译。

## 原A交付范围与进度

当前进度：已勾 **1/4（本轮 +1）**。本轮仅 A：普通门开局失败、出发成员变化及三个 epoch 拒绝路径的限流诊断。基线 `3fee435b`（协议253）；原 `625160ae` 到本基线的两份 Foyer 源无差异。未修改 Mod/Menu、协议/版本、门几何、B/C 自愈或身份退休水位。

独立 Opus 已按原第1条核定：诊断字段齐全、限流且无新增产品接纳/拒绝判据。第2/3/4条未验；B 正常停/开主机的触发闭环及 C 当前复用前提仍缺证。本 PR 不等于“门口卡死已解决”，不另加 B/C 同轮完成的验收前置。

## 改动

- `TickFoyerGate` 保留原短路、角色/扫描和 Rush 分支；普通门失败只在计时到期后补读并写 present/required/admissions/chars/foyer/members/epoch/stage/ready/work。
- `RequestLobbyStart` 保原 CanStart、成员比较、Steam joinability 拒绝和 prepare 事务；两个拒绝原因共享每秒限流，成员行带 observed/current。
- 三个 Accept 保原 role/session/local、epoch、peer/mask/revision 拒绝语义；仅记录 source/received/current，State 另带 retired。
- 五个入口独立计时器每秒最多一行，`ResetFoyerLobby` 清零；不抽通用 helper 或新增开门 guard。

## 独立执行

真实 Roslyn 切片六入口/复位、门几何/观测、半径和 LobbyRules；每变体207断言，完整同名同序、summary/失败名单精确匹配：

| 变体 | 编译exit | 测试exit | 检查/失败 |
|---|---:|---:|---:|
| candidate | 0 | 0 | 207/0 |
| 修前 baseline | 0 | 1 | 207/48（诊断失败） |
| no-log | 0 | 1 | 207/45（诊断失败） |

Baseline 固定 `git show 625160ae:<path>`、同 fixture，仅补不存在的零计时字段；no-log 只在临时切片替换六个 LogBoth，源与计时器不变。不是编译失败负控。时间点0/.2/.99/1.0，另核原早退、成功状态和 reset 后首条。

完整产品446源/63PNG/18引用，73警告/0诊断，编译exit0；实际工具和源码基线均3fee435b。大厅规则60、队伍协议62、导航14及原静态接线通过；旧 hash heartbeat 尾明确未跑。Unity/时间/输入、名单/集合、Steam发送/Rush副作用/事件UI为边界 stub，不能证明实际重连、加载或画面。

[轻量结果与原测试输出](evidence-foyer709-20261112/)保准确命令/exit与失败名单。完整编译原流由现役工具退役，未保73条警告原文。Opus 完整核补丁/源/fixture/runner、编译和回归JSON；诊断逐项 grep 截断，未人工核完三份207条和全部48/45名单，这部分仅独立执行者与编排方读取结果支持，不扩大静态核验范围。

## 清理与边界

新 runner Out 只能为候选 build 的全新直属子目录；祖先 reparse/output owner、全部 generated 叶与 CIM exe/cmd 消费者先全核再删。已退役三 CS/三 EXE及回归三 EXE，普通清理 completed；异常分支只静态核，未做 owner/reparse/活消费者故障注入，不称 fully exercised。

补丁应用最初文本管道失败，目标源未变；改 Git 原生 binary 输出 clean apply，应用补丁与测试候选相同，无产品合并差异。未实机、socket、WINDOW、部署或发行。原 B 的 unverifiable 不改写。
