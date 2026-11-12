# 当前正控适配限定核

2026-11-13，独立Opus，只读5次调查/3文件。原runner从PR877产品commit4ca87f26导出，控制区只四处变更：取消originalRef解析、loop只candidate、双case合取改候选一侧、结果originalRefnull/baselineExecutedfalse/CURRENT_ONLY模式。完整methods/classes/fields、fixture取SourceRoot、提取/flags/正控/30秒ownedchild、owner/reparse/consumer/cleanup与原文件保持，git-show/negative分支不可达。

固定caller明确C SourceRoot、freshTEMP、一case30/0及两命令compile/run0无timeout，无FAIL，parse-only不能满足实际运行门。限定 **confirmed（静态适配）**；实际C产品/执行/清理当时未核，随后实际执行另记，未把此核当testpass。旧完整负控不重跑/失败不洗绿，原不可达分支可留，正式原runner未重写。
