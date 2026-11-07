# #614 / #615 / #616 / #619–#622 场景候选

## 分工与基线

基线 `ddffe8a4`，分支 `ouya_1/614-past-director-candidates`。Codex 在独立树实现，Claude Code 会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a` 保留 #332 的最终审查、原生验证和合并职责。本树没有修改主工作树、联系或操控该会话、启动游戏、替换正式插件、发行或合并。

本轮不再以“只建跟踪票”停止。源码候选不是原生验收，旧失败、缺证和暂停的 #95/#96 排期均不改写。

## 产品实现

- 主机原生导演照常执行；客机不反射启动 Lich、Megalich、Infinilich、Rogue、Marine、Robot、Agunim 的死亡导演。死亡终态先退出 gameplay，独立纯 Mesh/ParticleSystem 视图承载真实主机姿态，旧 replica 只保留退休与资源身份。
- #614：实际 `WarpToPoint`、`DoSpinfallSpawn`、房间镜头、`LockToRoom/isTransitioning`、P2 pit `IsPlayerInaccessible`、P3 nebula `ModifyWorld`、真实 HellDrag 与弹壳，分别承载，不把 world bool 当成整个过渡。
- #615：只有主机原生输入和 `CheckTarget` 推进 Clockhair。准星头与三根手针从最终 renderer 的 world mesh/rotation/color/layer 采样；desat/distort 参数单独承载。客机没有 BraveInput 或本地充能判定。
- #616：双体最后死亡走真实导演的 body/effect/camera/credits/outcome。宇宙材质战斗期属于独立 `ouya_1/616-lich-cosmic` 候选，本树不包含那一子范围。
- #619：具名 Pilot serialized 友舰、帝国舰、附加舰、杂物、岩石和背景 Quad；每具独立炮及真实 beam 各自 wire id，采最终 MeshFilter 的 vertices/UV/UV2/normals/colors/submesh，死亡漂移与直接爆炸由 host 捕获。
- #620：四具实验室演员、两门、胜利对白、TerrorPortal `_LocalTime`/UV2；DimensionFog 的真实 radius/target/state 与两个实际粒子集，不在客机重新发射随机粒子。
- #621：TerminatorPanel 的实际文本/尺寸/透明度、saturation/gamma/bloom，`m_extantRobots` 的真实随机背景机器人，皇帝/宠物关机，Robot 无 ManualDeathHandling 的死亡例外。
- #622：原 Bullet Start 初始化保留；Agunim 原生死亡、王座门刚体、对白和 floor burst 表现，实际 4×4 `fallingPrevented` 与 flight collider 后继；不重写 #17 反射弹，也不复制原生重复启动两次爆炸的逻辑。
- 片尾滚屏采用 host 实际 `ScrollPosition`，tunnel 只运行无 gameplay 的 Kvant 渲染器并应用 host 参数，diorama/TimefallCorpse 使用真实 host renderer。最终正常胜利交给已有多人结算，重开交给已有 coordinated floor restart；不另写玩家存档和解锁。

## 协议与发送

本候选 **214 / 0.214.0**。先前 208 被 PR641 与 #476 的独立候选使用，本树只改自己的号码，不改他们。`0xF5` 场景分片为 Bulk/Reliable，`0xFA` warp/floor/outcome/terminal/dialogue/world 为 Event/ReliableNoNagle；同时接 transport policy、world payload、dispatch、完整包边界。

场景为 Run scope，payload 携当前 floor，在组装前核当前 floor，换层/断线走已有 ClearEnemies→ClearBossState→ClearPastScene。每视图完整分片原子应用，已发送中的帧不被新帧打断，待发送状态取最新，LateUpdate 每次最多发 48 片。实际原生带宽/像素/相位仍待验，不能混装单票 201–214 候选。

## 离线与编译记录

- wire 最终实际 CLR：`PastSceneWireTests PASS 260`，覆盖 typed payload、逆序分片、MTU、UTF8、UV2/材质、非法数值、序列环绕与 reset。
- 同产品完整 capture/visual 源直接编入 CLR fixture：`PastSceneVisualTests PASS 15 nativeUnityExecution=false`，覆盖手针 world pose、最终 mesh/UV2/RGBA、独占材质、粒子 world position/seed/lifetime、不自主 emission/collision 和自身清理。
- Mono.Cecil 读取真实游戏程序集：`PastSceneNativeApiTests PASS 27 nativeExecution=false`。仅核方法/字段存在，不是 Harmony 已实机安装或 Unity 已执行。
- 最终全产品候选：392 源、63 资源、18 个真实游戏引用、编译 exit 0，73 条既有 warning、0 error；覆盖 Priority.First/outcome、Marine 作用域和新增 PlayerFrame。
- 原 wire 三轮 opaque CLR failure 保留；定位后第 232 个非法浮点检查揭示 `InvalidDataException` 非 `IOException`，补正确一次边界 catch，最终新 run 通过。包装命令漏 `-noconfig` 的 CS1703 也保留为工具失败，不伪装产品失败或抹掉记录。
- 静态复核揭示 transport policy、P2 pit 收口和 client Pilot 字段初始化缺口，已修。body/Clockhair 的纯 Mesh 独立承载反驳已提交复核，不当原生通过。

## 未验边界与接续

这是待原生的 WIP 修复代码，不是正常 Past 全段已验收。尤其需验证 serialized 来源在真实场景中的稳定匹配、native Start/trigger 初始化、客机跨房后原生碰撞/坑洞、粒子材质与 texture 身份、GPU tunnel/diorama 后处理、锁输入期间 PlayerFrame 的实际 cutscene 位置/动画、离房/重连及最终 retirement。实际服务器发送压力与 ≤2 帧相位未测。

本轮未用 WINDOW，也未运行任何原生配对窗口，不提供 N/T 倒填。上述离线测试不勾真实双端、Steam、四人或像素条款。Claude 应在自己的整合树合入候选，核各 controller 具体正常流程，再更新对应票面；Codex 不合并。

## 本轮清理

最终214编译、wire260、visual15与API27目录保留供Claude复核；旧208/214中间编译和CLR共12个本轮自有目录已核绝对路径、工作区祖先、无重解析点及零compiler/test进程，失败最小结论已记本文。执行清理被工具策略拒绝，记 **BLOCKED** 并立即停止，没有换方式/重试同目标；这些目录目前仍保留。未触碰local、历史首轮已被拒目标、.codegraph、正式插件、游戏资源和存档配置；不统计回收量，不把清理阻断当产品失败。
