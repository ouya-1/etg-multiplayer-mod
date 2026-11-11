# #709 普通前厅拒绝诊断

## 2026-11-12 最新组合检查

正常合原PR782 `650bea64`到已接受Clone PR783 `5c0ec0f1`，实际候选`f6999989`、协议254不改；两产品和fixture与原交付一致。runner新增可选BaselineCommit（旧默认625160保留），本轮明确传5c0ec0f1；实际四个投影基线源与625160空差异，不换方法造负控。

独立固定脚本一次：完整447源码/63PNG/18引用，编译0错误/73警告；诊断正207/0、修前207/48、去日志207/45，三组编译0、运行0/1/1且完整同名同序207行/单SUMMARY，负控精确诊断失败名单匹配。大厅回归规则60、队伍协议62、导航14和原wiring前段通过，旧hash heartbeat尾明确未跑。当前完整编译不借旧446结果；真实Unity/时间/加载/Steam/Rush/状态机B/C副作用仍未验。

独立STATIC核当前全部两产品增量及pure读取函数，限流/reset/字段成立、原条件与短路顺序不变；full结果和固定三命令身份已独立读，三份208行诊断raw与完整2847行result另独立核同名同序/状态及精确失败名单；回归原始输出和三编译/运行回执同核。main只读实际输出无重解析/消费者，六CS/EXE与三回归EXE已由入口退役，仅轻量日志/result，当前产品DLL另保；清理异常未故障注入。现役回归外部harness为临时输入，退役后新检查须重新生成，不将旧结果改写。

当前进度：已勾1/4（本轮+0）；仅A，第2/3/4与B/C缺证保持。按用户合入即关闭口径关对应功能票，行政关闭不证明门口卡死已解决，不补勾；未实机、未用WINDOW（N/T不适用）、未部署/发行。当前轻量证据在`%TEMP%/etgm-triage-20261110/integrated-709-r1/`和本候选`build/foyer709-integration-{diagnostics,regression}-r1/`，当前DLL/result在`%TEMP%/etgm-integrated-709-build-r1/`。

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
