# 存心当前组合执行

refs #887，2026-11-13。main 非编辑者执行，非 wf-checker、非静态核验者执行。已安装 checker 强制哈希回执与项目规则冲突的入口仍 BLOCKED，未改配置或加哈希。

## 候选

- 目录：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-ac4906297c4565f2c`
- HEAD：`1f46c2fdcc7847fa732bbd2afc74e2df6849f2be`；待融合正式 PR895：`aac7ecf5595124eb7d2470f5caabdb8449a2307f`。
- 编辑者 STOP；十条具名 deliverable 全 staged，无 unstaged / untracked；实际 patch 与清单见同级上两层 `heart887-staged-r1.diff`、`heart887-staged-r1-paths.json`（main Git 来源，不冠独立执行）。
- 停写后固定脚本只新跑完整产品编译与角标；逐命令绝对路径、arguments、cwd、timeoutMs、启动时间、退出码、detail 见 `result.json`。字面原日志见 `raw.json`。

## 实际结果

1. 完整产品：指定 PowerShell7 `-NoProfile -NonInteractive`，外层180000ms，编译子预算150秒。外层/编译0；正常 EXITED / drained，464源、63资源、18引用、0 diagnostics；100 warnings 为 builder 摘要，未逐条警告审计。`-RetainCandidate` 私有 DLL 留作活跃候选；scratch 自清。只读游戏程序集引用，不执行游戏方法。
2. 角标：指定 PowerShell7，外层120000ms；compile/test/outer 均0；wiring5、versionRule0.267.0；stdout 逐项计数在 raw，未只凭空 error 当通过。生成源码和 EXE 入口清理 completed。

## 历史局部限定复用

正式 PR895 原 result 仍原样保存，基线2290：当前74/0、actual Git2290原版70/7恰七TARGET；local outer1 / status BLOCKED，原因 PID336消费者元数据未知。当前 main Git 对实际 HeartStorage、Wire、fixture、runner 及原 result 与正式 head 逐名无差异，限定沿用原局部行为与负控证据；`rerun=false`，不是本轮新局部PASS或独立命令绑定。

不再运行旧局部入口，不改清理守卫、不尝试删除其两generated目录，不洗旧FAIL/BLOCKED。无条件所有重复事务 once-only 已被既有8项环覆盖反驳；仅 HeartTxnSeen 仍命中的分支成立。原进度1/3（本轮+0），第三独立输入绑定缺证。未实机、WINDOW、部署或发行，wholeSession / native副作用仍未验。
