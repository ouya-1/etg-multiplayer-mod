# 新会话Goal提示词

下方文本可直接设为新会话Goal。当前任务与状态以项目GOAL.md为准，
本文件只提供入口和交接约束，避免维护第二份易过时的完整任务清单。

```text
继续完成 Enter the Gungeon 联机 Mod 的完整目标，不缩减为五层通关或当前几个测试通过。

来源会话ID：01a10755-7496-7b92-96a6-6580971ee009
已从来源会话的CODEX_SESSION_ID与CODEX_THREAD_ID核实。
项目：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod

先读取以下文件，以当前文件为准，不用历史摘要覆盖现有修改：
1. G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md
2. C:\Users\17559\.codex-bili\attachments\a2a631f9-1714-433e-b72d-8625a7185e99\pasted-text-1.txt
3. G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\GOAL.md
4. 项目docs/fullrun-coop-water-20261005.md的最新补记
5. 项目docs/pi-floor-loading-review-20261005.md

GOAL.md是唯一任务总账：第1.0节是唯一当前断点，第1.3～1.5节列出授权、
维护规则与已知错误，第3节保留全部稳定任务ID和验收要求。
交接时83项全部开放；隐藏层、老国王、NPC、特殊敌人、统计、性能、
真实网络及所有历史反馈不能遗漏。第1.2／5节及历史快照只作证据索引，
其中“下一步／未启动／当前”不作为新指令。先复用已核验实现与研究，
再补明确缺口；关联反馈可以共用实现，但不得丢失各自验收。

交接断点：第35轮已结束FAIL，所属进程已收尾，不恢复旧session67718。
当前共享夹具的2.0实际距离／1.8预测选点候选只有离线和编译证据，
尚未重新冻结或实机；产品共享距离仍2.5。先核对文件和证据、审查候选、
补必要离线验证，冻结源码／DLL／测试配置后，通过普通
tests/run_real_play_probe.ps1 -FullRun统一复测。
继续二层主客各战中救援后再次命中Boss、三层客机战后救援、
一层战后救援／双向奖励共享／HUD回归、固定水桶与正常换层，
然后推进全部原任务及真实不同种子验证。64种模拟布局不是64种子实机。
运行选点不得写死当前地图坐标；种子之外还需记录存档、构建和模式。

普通游玩为主验收，Boss Rush仅补Boss视觉。按批次修复、反例／回归／
变异和编译，再冻结统一实机；不按每个小bug单独启动一轮。
用户已授权直接测试取证及所需存档变化，保留备份／审计，不重启隔离研究，
不重复询问测试许可，不部署正式插件。失败／未覆盖保持开放。
不强杀敌人、不传送、不强制开门／ready、不删危险弹幕或关闭伤害。
指定倒地场景只允许把当前HP>1降至1，不回血、不改护甲，最后由Boss打倒。
E或改绑后的交互键优先救援附近合格倒地队友，不吞无关输入。
共享的是武器／道具，不是台座。固定水桶采样点灭火不代表天然壁炉穿门。
最终宝箱实际抵达并交互后直接联机结算，不恢复普通终局Clockhair。

pi调查已交付并主审，用户自行管理，不轮询终端；历史OMP均已释放。
需要新并行任务时先读已安装orca-cli／orchestration指南，遵守AGENTS的
实际开工验证规则，不能把input_accepted或ready当作开始执行。
CodeGraph优先；手工编辑用apply_patch，保留已有改动。
PowerShell 7使用以下路径且禁用profile：
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe
工具参数完全省略sandbox_permissions；不沿用旧会话误带的参数或token预算。

每轮更新GOAL.md第1.0节，详细证据追加专项文档，不覆盖旧失败。
只有逐项证据满足全部仍适用要求后才可标记完整Goal完成；
不得因交接、整理文档、编译、离线绿色或单次五层PASS提前关闭。
```
