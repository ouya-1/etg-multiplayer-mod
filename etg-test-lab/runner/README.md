# 双端测试 runner

默认只预检暂备输入并以 Framework C# 5 编译，不启动游戏。需要在本目录下的 `staged/game`（或 `-GameTemplate` 指定的本目录内位置）提供无插件、无补丁器、无配置和无存档的合法 ETG/BepInEx 模板，以及仓库内明确指定的候选 DLL。Unity 引用和 Mono.Cecil 均来自该模板，不去游戏正式目录搜集。可选 `-ProbeDll` 走相同隔离目录及 NDJSON 协议。

实际运行限定离线隔离测试账户，显式通过 `-Launch -IsolatedTestAccount` 授权；有启用的网卡或活动 Steam 进程则不启动。两个角色各自拥有游戏副本、BepInEx 与新旧存档目录。原生预加载补丁复用 `tests/ProbeSaveIsolationPatcher.cs`，不使用 Steam 绕行补丁。交互模式拒绝 Session 0、要求可交互桌面和主显示器；无头模式不提供画面证据。

- `foyer`：实际新游戏、主客选角、双角色阵容与 foyer 掩码均为 3。
- `kickable`：真实进入一层，两端一致选择产品已登记的原生桶 ID；主机原生交互一次，以两端实测位移及停止窗口判定。没有合适原生桶、走位未达成或被遮挡则超时或失败，不传送、不伪造通过。备用桶只来自同一真实场景，不生成假物件。
- `run.json`、角色事件及 Unity 日志保留在独占 OutDir；`-RunCompare` 只在运行结束后调用相邻的只读结果比较器。只清理由本次启动持有的进程；主动结束和场景/退出结果分别记录。

入口 `../run_e2e_duo.ps1` 只转发到本目录的隔离 runner，不读取正式安装作为模板，不在系统 TEMP 创建运行副本，不伪造存档补丁回执。默认只编译；显式启动前必须有已授权的本目录镜像和隔离测试账户。

`native_floor_wait` 与超时记录原生 loading、generating、生成结束帧、玩家／房间，以及候选提供的原生迭代器诊断。只有原生读取完成且产品 `NativeFloorReady` 成功才记 `floor1_loaded`。不替换原生分辨率结果，不传送入门或接近桶。曾有布局生成到 CASTLEGEON 但仍 `IsLoadingLevel=True`、玩家无房间的运行；布局、楼层计数或对象数量不代表原生楼层已就绪。

首跑需验证模板上 `foyer`，再验证 `kickable` 的原生路线、桶可达性和服主／客机同时完成。编译或 PS 解析通过不能替代双端实机。
