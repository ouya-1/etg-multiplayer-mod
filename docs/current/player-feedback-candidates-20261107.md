# 玩家反馈候选

更新：2026-11-07。refs #642 #643 #646。当前基线为已提交 `2764a75e`；本轮尚未部署正式插件、启动游戏或做原生双端验收。

## 当前结论

| Issue | 当前范围与结论 | 验收状态 |
|---|---|---|
| #643 持续围巾网格 | 独立 worktree 已冻结13个路径；六项离线检查通过后，独立路由核验指出单槽退役遗漏及无新包时显隐未随身体更新两处缺口 | 0/4；须修复并复核，原生R1/R2未跑 |
| #642 踢击原声 | 独立静态确认：排除 host-local Interact 会漏观察客机声音。广播只发 peer，不能用“避免主机重复”解释该排除；其它已核音频捕获不接此输入 | 真实清单0/4，本轮+0；修复与双来源回归正在独立 worktree 中进行 |
| #646 金属皮身体 | 独立静态及真实源码模型确认：退役后 `metalSkinLast[slot]=true` 残留，同槽新身体在源仍active时跳过shader应用 | 真实清单0/4，本轮+0；模型保留失败，缓存生命周期修复按顺序进行 |

#642/#646 之前正文末尾的“实现落地1/4”没有对应清单勾选。本轮已回写当前实际计数和复核结论；旧实现及旧测试记录保留，不把实现量当验收。未用 WINDOW，N/T 不适用。

## 已执行的检查

输出目录：`build/issue643-round-20261107a`。命令由主编排固定、独立 `wf-checker` 执行；均用缓存 PowerShell 7 `-NoProfile`。这里的模型、元数据与完整编译都不是 Unity/像素/听感验收。

| 检查 | 输入 | 实际结果 |
|---|---|---|
| 安装程序集元数据 | 安装目录 `Assembly-CSharp.dll`，Cecil只读 | exit0；`BlinkPassiveItem.m_scarf/ScarfPrefab`、`ScarfAttachmentDoer.m_mesh/m_mr/ScarfMaterial` 共5个字段的类型及访问级匹配；未加载游戏类型 |
| 基线完整产品编译 | `git archive 2764a75e src` 的395个源码，18个原安装引用，63个原嵌入资源 | csc exit0；有既有warnings。编译配方与 `build_and_run.ps1` 的flags/引用/资源一致，仅把源码、游戏和输出根显式分开；没有调用部署入口 |
| 基线opcode自检 | 同一已提交源码快照 | exit0；172个消息值全部可达、策略表171行、reasons=0；自检变异被捕获。自检段的UNREACHABLE不是基线失败 |
| 金属皮生命周期源绑定模型 | 从该基线抽取真实 `ApplyPresentation`、`ApplyRemoteMetalSkin`、`ReleasePresentation` 和shader常量 | **exit1，4项通过、1项失败**：`same-slot replacement while source remains active`。正常解除通过不能抵消重建失败；未修改该失败记录 |
| #643候选v1/v2 | 冻结worktree的7产品源、6测试路径 | v1完整397源编译、接线、opcode、角标均exit0；wire/model各有一处测试代码编译失败。仅修两测试后v2 wire59、模型50/0真实通过，未改产品源；旧失败保留 |

#643独立路由核验仍为 **refuted**：`RemoveRemotePlayer`未走单槽围巾清理；身体隐藏而暂时没有新包时，独立围巾根仍保持旧显隐。六项离线通过不覆盖这两条，须修复、补回归并重新核验。

原始轻量日志为 `native-bindings.log`、`baseline-full.log`、`baseline-opcode.log`、`metal-skin-baseline.log`；元数据及编译另有小型JSON结果。临时模型脚本为 `test-metal-skin-lifecycle-model.ps1`，只使用最小Unity对象模型，不能据此声称实机已复现。

## 后续检查边界

- #643 先冻结源/测试候选，再执行完整编译、wire/真实源模型/负控、opcode与版本角标检查，最后独立静态核验。
- #642 修复需覆盖 host-local 与 remote-request，两种输入均不再执行一份额外原生交互；保留 host primary 实际发射器语义。不能只把旧错误断言反向改写而不测真实生产函数。
- #646 修复需覆盖 `true → 退役 → 同槽位true重建 → false`，并清理身体相关缓存；不得借此扩出双手/其它shader等原票之外的范围。
- 原生仍需专用围巾观察场景。已定位 `run_real_play_probe.ps1` 与双端楼层wrapper；旧436越门测试不检查持续网格，不能替代本票。原生场景注册与采样尚未验收，不把搜索未命中写成通用夹具完全不可复用。

## 产物保留

本轮已核路径、所有权、祖先与消费者后删除重复的 `baseline-src.zip`。当前快照源码供独立核验/负控使用，基线DLL供对照；检查结束后按实际依赖退役，保留轻量日志和结果。不触及 `local/`、历史保护拒绝范围、正式插件、游戏资源、存档/配置或 `.codegraph`。删除产物不会把未运行检查变成通过。
