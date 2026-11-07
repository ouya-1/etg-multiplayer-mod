# #625 邪教徒 Past 网络决斗

## 分工与基线

独立分支 `ouya_1/625-cooppast-duel`，基线 `90eb1f90`；最新 `origin/main=9c03a039` 仅增加当前文档，没有改本票产品源。Codex 写实际代码、离线测试和 PR，Claude Code 最终审查、正常原生验证与合并。本轮不编辑主树，不操控会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a`，不部署、不发行、Codex 不合并。

## 范围

本候选只处理 `fs_coop` 的联网决斗。客机继续控制自己的真实 `PrimaryPlayer`，远端玩家保持现有 ghost 表现；不生成原生 `SecondaryPlayer`，不运行原生 `CoopPastController.Start/Update/HandleIntro/HandleOutro` 默认链。协议 `215`，独立消息 `0xFB`（Event/ReliableNoNagle）。

## 位次与胜负

- 连接槽位按升序组成首轮席位；首场固定最小两个实际连接槽位（通常 `0/1`）。
- 采用逐场败者淘汰：一场结束只淘汰败者；若还剩至少两人，下一场从仍存活者中选择“已打场数最少、同数取较小槽位”的两人。三人/四人因此都有真实上场路径，其余人在 state 包的 spectatorMask 中显式观战。
- 两人同时死亡时没有可用的“后死者”事实：本场两人都淘汰；若还有存活者则按剩余人数进入下一场/成为冠军，若已无存活者则整场无冠军，不再宣布被淘汰者为胜者。规则函数对同时死亡返回无胜者，由 `ResolveWinner` 负责双死淘汰与最终无人存活分支。
- host 只用实际 vitals（`flags`、health/armor）判定死亡；client 不写 persistent flag，也不自行宣布胜者。

## 命中与死亡

- host 从现有 `0x77` 实际射击帧/原生 Projectile 位置取 segment，与目标端上报的 `playerVitals.hitboxOffset/hitboxSize` 盒体求交。
- 命中伤害来自实际投射物 `baseData.damage` / `damageTypes`；远端描述无法解析时不凭空生成伤害。
- host 对目标发出唯一 `KindHit`；目标端本地真实 `HealthHaver.ApplyDamage`。`ClaimsDeath` 仅在本模块授权伤害调用内接管 `PlayerController.Die`，不进入普通合作倒地/救援/团队全灭。不是放行原生 PvP：场景内保持 `PVP_ENABLED=false`，原生四个导演入口被抑制，host 使用实际零血/零甲事实淘汰。
- 观战者禁止新射击命中；host 死亡状态依据其真实 healthHaver，远端依据 vitals。

## 表现与清理

- intro 调原生 `Pixelator.TriggerPastFadeIn`、相机对话锁定、Boss 音乐；进入 Fight 释放自己启动的 `"past"` 对话锁；outro 调原生输入锁定与淡出。最后有冠军或无冠军都复用 `RequestVictorySettlement(3)`，结算原因 3 表示决斗结束，不是通关。既有无参调用默认原因 2 不变；客机结算入口接受 3，页头显示“邪教徒决斗结束”和授权冠军 Pn / 无冠军。冠军仍由 `0xFB` 提供，不调用原生 `HandleOutro`，不写 `KILLED_PAST`/`COOP_PAST_REACHED`。
- 会话断开只按本场弃权处理：不把断线者直接封为全场冠军；仍有至少两名存活者时继续下一场，只剩一名存活者才 final，零存活者以无冠军 Complete 保持终态。换层、状态清理和插件销毁才清空本模块状态并恢复本端输入/渲染/伤害/碰撞覆盖；本模块调用过的 `PastCameraUtility` 对话锁也会显式解除。
- 本票没有 hit ACK/重发：1 秒重复包只重发 state，不重发 `KindHit`；client 跳射/Beam 类不取得 host 原生模板伤害，不宣称完整 PVP 覆盖。

## 本轮验证与旧失败

- `tests/test_cooppast_duel.ps1` 提取实际产品字段和方法，包含实际 `RequestVictorySettlement`；fixture 只替代 Unity/会话等外部依赖，不复制核心状态机来证明自身。
- 独立命令槽 `build/215-duel-product5-20261107-032708-157`：wire 22、规则 15、实际 runtime 43 检查通过，exit 0。覆盖 state 先到不吞唯一 hit、旧 round hit 不倒退、伤害首次未解析不消耗身份、真实锁模型、双 KO 0/1/2+ 幸存结果、断线续战、无冠军终态以及原因 2 默认行为。
- 最终命名整理后新窗口 `build/215-duel-product6-20261107-032919-407` 仍 wire 22 / 规则 15 / runtime 43、exit 0；全产品 `build/215-compile-final3-20261107-032925-902`：392 源 / 63 资源 / 18 真实游戏引用，0 error、exit 0。未启动游戏、未部署。
- 旧失败保留：首轮 CS0246 缺 fixture using/类型；第二轮 CS0103 漏抽取四个新增真实成员；第三轮 CS0136 同作用域 `packet` 名冲突；误用 bash 的命令未启动 csc，不是有效编译结果。更正后新 run 通过，不改旧结论。
- 独立静态复核确认实际 `HealthHaver.IsDead` 由血/甲派生，`OnPreDeath` 先于玩家 Die；抑制玩家 Die 不伪造零血，原生额外生命先执行。该只读核验不是原生测试。

## 未验与交接

真实伤害会经过玩家原生 0.5 上限、无敌和额外生命；CLR 的 4.75 只证明发包携带原投射物伤害，不证明本端最终扣 4.75。真实场景入口、死亡/身体呈现、镜头/音乐/淡出、严格发收相位、结算与 FB 到达顺序、重连、Steam、异地四人正常流程未验。客户端纯观战表现与冠军持久化解锁不声称完成。未用 WINDOW。

本票另有 PR659（`216/F9`）Punchout 独立候选，最终wire31 / 实际CLR32 / 392源全编译通过。两候选已有实际源码PR657/659，#625 第1/2条已勾，当前进度：已勾 2/3（本轮 +2）；第三条真实多端仍不勾。必须由 Claude 在整合树统一协议重验，不能把两个独立候选混装。其他实际代码PR与交接清单见PR659专题。

本轮保留最终源码候选与最小证据。此前本轮中间目录的清理已遭工具策略拒绝，立即停止，不重试或绕过被拒目标；不触碰 `local/`、正式插件、资源、存档或 `.codegraph`。

末尾仅申请清理具名 215/216 owned 中间 run，工具在进程启动前拒绝，因此命令内路径/活跃依赖检查和删除都未执行。本树最终 product6/compile-final3 保留供复核，中间目录也仍在；没有重新执行或改方式绕过，不声称清理完成。
