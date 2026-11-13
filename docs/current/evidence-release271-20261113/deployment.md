# v0.271.0 本机正式环境替换

2026-11-13，关联#411。用户在发行后另行要求“帮我替换到我的正式环境中，我要和朋友去实际游玩一下试试”。本轮正式替换授权不恢复PR合并，不修改发行tag/版本，也不把安装当实机验收；当前进度保4/4（本轮+0）。

## 实际执行

- 源为已发行Release7/asset25同源最终r3 `full.zip`，产品Git `4da3863c`，不是待合PR530或build旧候选。此前最终本地/实际下载双包75/0记录保持，未重跑结束检查。
- main使用指定PowerShell7 `-NoProfile -NonInteractive -File C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\deploy_release271.ps1`，单次timeout120000ms，exit0。流程开始及替换前检查EtG退出；未停止其他进程。
- 唯一正式写入：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\EtgMultiplayerMod.dll`。先备份旧DLL至下列plugins外目录，再从包抽单一联机DLL并替换。
- 安装前：0.151.0/wire151，无CompatibilityRevision；安装后：0.271.0/wire255/compat271，BepInPlugin注册0.271.0，63个EtgmSprites资源。Cecil仅元数据，不执行插件。
- 备份及轻量本地结果：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-deploy-backups\v0.271.0-20261113-231106\EtgMultiplayerMod.dll`、同目录`deployment.json`。
- 保留BepInEx core、loader/Doorstop、原生桥、其他三个本地插件、个人配置/存档和游戏资源。未因旧桥stamp字面差异新增hash门或替桥，未调用测试场景。

## 边界与回退

未启动游戏/Steam、未实际安装Harmony或运行原生桥、未验朋友连接/正常难度/长局/持久化；不会将本轮回读替代这些验收。未用WINDOW，不倒填历史判据。发行当时“未部署”的旧记录保持，本文件记录随后独立授权的安装。

如需回退，先退出游戏，再把上述备份DLL复制回唯一正式目标。该目录在plugins外，不会作为第二个插件加载；回退不是自动执行。

本轮已清安装`new-plugin.tmp`、结束的只读探针IL/专用取数脚本，以及票面body请求和一次性更新/提交脚本；删除前核绝对路径、祖先无重解析点、所有权及无活跃消费者。保旧插件备份、本地deployment.json、固定部署脚本、票面轻量回读和最终发行包，供游玩回退及最小追溯。未处理历史build/local、旧保护拒绝或他人WIP，不统计回收字节。三个现有插件均未移动/删除，未据名字判产品失败。

#411正文与≤300字评论已更新并精确回读，原closed状态及4/4（本轮+0）保持；开场已核最新main、84张开放Issue、3个里程碑及本票全部3条既有评论，不据安装补产品勾选。

独立限定静态核验：4文件范围confirmed固定脚本的单DLL范围、先备份/退出检查/元数据回读及本次结果记录。执行由main完成，不是独立checker执行。changed/preserved/gameStarted/cleanup为脚本字段，不是独立目录差异或进程观测；写入范围依据完整脚本，回读来自实际Cecil结果。来源同源关系依main发行记录，核验者未直接打开ZIP或新旧DLL；整体产品和朋友会话不在范围。
