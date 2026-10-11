# 持续目标：01a105d3-942c-7690-8767-a4f6b6094fe0

状态：active／进行中。没有设置 token 预算。总体未完成，不因本会话交接、编译或局部 PASS 自动关闭。

## 完成条件

完成 `GOAL.md` 的全部仍开放要求：产品实现、回归、当前版本真实双端及要求的多人／网络验收、证据和交付复核。既有条目和后来新增的 Spent 黑暗、Boss 死亡镜头／模型、九种及同类敌人爆炸均保留。SAFE-01 按用户要求停止隔离研究，保留历史未证，不作为已授权实机的阻塞。

最新终局要求：正常走完五层、桥梁和终局路线，抵达最上方宝箱并正常交互，直接显示多人结算，不播放 Clockhair／原生结束动画。禁止传送、强制换层、代清怪或探针直接触发胜利。历史 PASS、离线测试和编译均不代替当前实机。

## 本次推进顺序

1. 接管实际 Orca Run，回收原 B 组、补齐 C 组记录，主代理独立复核，不伪造旧终端身份或重复派单。
2. 针对已证根因批量修复：结算样式缓存失效异常、参与者布局；爆炸根据主机真实触发同步纯视觉（默认资源、连锁实际落点／预警／时间），不恢复客机伤害 AI。
3. 回归后核验现有进程、备份和正式文件哈希，显式 PS7／PrimaryDisplay／window 捕获重新跑真实五层双端；保留失败日志、性能／网络数据、进程收尾和截图证据。
4. 继续四柱红眼、Spent 实际场景、非 Dragun 死亡及 GOAL.md 其余所有开放项。每项按独立验收条件推进，不由通关替代。

## 不变约束

- 不部署正式插件，不修改原始会话、零售 AppID、不初始化 Git／回滚用户文件。
- 使用指定 PowerShell 7 `-NoProfile`；先 codegraph explore，再定点读源码，不重建索引。
- OMP 只读调查由主代理复核，最多并发10个；完成回收归档后释放所属终端，保留用户接管终端。
- 不抢焦点、不发送全局输入；仅清理本轮可证明归属的进程。
- 产品 BuildOnly 不部署；测试脚本不带 LaunchGame 只编译探针。每次测试结果记录限制、未知和未完成项。

## 新增用户反馈

- 四柱有时眼睛发射激光攻击：主机可见、客机不可见。与 intro eyeVfx 红光为独立开放项。必须定位实际原生视觉来源并同步纯视觉；主机保留伤害权威，客机不能启动完整攻击 AI。OMP 与主代理源码调查已完成，尚未捕捉用户描述的攻击时刻、未实测通过。不能将“未找到 Beam 类型”推断成“用户说的必然是某个 VFX”。

## 状态记录

2026-10-04 滚动记录（具体运行时间以各轮 manifest／日志为准）：

- B 正式报告 `msg_0bb53df016c9` 已回收（`delivery_4a0488f32012`）；C `msg_fe84527fe488` 已交付归档。A/B/C 均已释放并保留 transcript。研究结论已独立纠偏，不能用旧配置推断九种全部通过。
- `src/EtgMultiplayerScoreboard.cs` 修复首次创建样式时 `SettlementPanelScale()` 清掉刚创建样式的确定性空引用；参与者列按实际本局人员生成，不再显示空 P3/P4。样式回归 18 项通过。
- 本会话真实双端五层运行 `build/real-play-20261004-191628-698/result.json` 为 PASS，双端正常路线及宝箱交互后直接多人结算，外层 faultCheckCompleted=true／faultCheckError 为空。产品 SHA256 `18EAE07582411662821EA678D609B10F377CEFE7F2F6560C31E5C67095DB9CE0`。此证据只覆盖结算修复版，不覆盖其后爆炸改动，其他 GOAL 条目不自动关闭。
- 新爆炸产品候选：真实 `ExplodeOnDeath.OnTrigger` 归属 + `Exploder.HandleExplosion`／连锁协程上下文 + 原生实际 SpawnVFX/Despawn，发送 0xB5 纯视觉流。移除旧死亡类型推断触发，解析原生默认资源后的实际结果；客户端仍禁止运行 Exploder／攻击 AI。协议现为97（新增独立四柱 intro eye 流 0xB6），双方必须同版。
- OMP hook review `task_ae50e20cef50 / ctx_fd1ff4d3dcb3` 已正式交付并 released／captured；主审已补显式 chainScope、单帧无效观察只丢该帧、序号跨清理单调、父 AIActor 兜底及 debris 子资源审计。报告 P0-1 未注意观察回调原已有 try/catch，不能把其“会终止原生死亡”的推论当作已实证故障。
- `build/enemy-explosion-20261004-202046-107` 离线27项、`build/statue-eye-wire-20261004-202025-866` 离线13项、`build/settlement-styles-20261004-202046-316` 离线18项均通过，均不是实机验收。
- 四柱专门 OMP `task_80bbbf80b5b4 / ctx_a6466f03ff30` 正式报告 `msg_e54313d83d61` 已回收，delivery 已确认，released／captured。主审纠偏和 intro 产品候选见 `docs/statue-eye-main-review-20261004.md`。
- `build/real-play-20261004-200303-763` FAIL（A 帧心跳停滞）、`build/real-play-20261004-201626-195` FAIL（B 帧心跳停滞），都在大厅；完整 dump／线程／截图／收尾已保留，不能算爆炸或四柱验收。只读诊断 `del_muts4fto_xf0r` 正进行。
- 当前真实双端五层：`build/real-play-20261004-202112-639`，supervisor12484／A10024／B15188；运行版 SHA256 `A56877486D3772E257B7314EF60440CE0BA703946CC2BFD29420481CD9102518`。产品完整开启，测试额外资源预加载改为 `ETGM_PROBE_EXPLOSION_RESOURCES=1` 才执行，本轮关闭扫描；不能据单轮恢复推断前两轮卡死根因。
- 本轮已有双方实际爆炸事件同序号／位置及截图，客机 resourceMissing=0／observerErrors=0；但 Nitra 在已有观测中仅出现 Blast，当前资源 chain=true 而还没有 Warning／ChainBlast，**连锁不通过**。本轮后续结果仍待收尾。
- 当前源码相对上述运行版又增加：NativeExplosionCapture 的 OnTrigger 前归属复用到连锁（防止初爆后实体退役导致重取失败）、持有 warningEffect 不依赖已死亡源、有限 trigger／chain 诊断和 Spawn 观察异常隔离。此改动还未构建／实机，不能宣称连锁已修复。
- 已另派只读审查：`del_mutsko1z_hmnc` 检查现有四人 DeathProbe 如何逐种逐分支实测；`del_mutsvp2t_l98k` 审查爆炸漏连锁与衍生碎片所有权／清理风险。未完成报告不能视为通过。
- 眼睛红光与眼部攻击、九种逐项、Spent 实際场景、非 Dragun 死亡视觉和全部剩余 GOAL 持续开放。
