# #452 抓手掌遣返主线整合

## 范围与候选

- 基线：main `942a5029244acf92bc834ffc579853cf08a5be6f`（PR732）；原PR453 `b6588fa9f463df0ae7a4db9a5f361b54458b4b91`。
- 受检候选：`0684a970ac08ec3d67f7805dcd0cfbe019bd7e35`，工作目录`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`（C）。独立checker前后核clean、源码未改；四入口各一次，无超时。
- 保真实Grab/hit捕获、owner CanBeGrabbed确认、原无回血GRIP_MASTER遣返、Applied后原动画退休，以及Commit后Cancel停止协程与恢复。公共入口与锻造锤/晶体双保；协议239/0.239.0，0xE0，52B弹丸不变。
- 模型删除固定164，runner从当前Protocol提取revision并生成同partial常量，不混入完整Protocol与fake同名WireProtocol；原断言不删。
- 当前进度：已勾 **2/4（本轮 +0）**。合入后依用户要求关闭功能票，保原S1/S2和R1/R2缺证。旧tests-only 7项3红、Cancel 83/1以及旧0xD6 policy失败保留，不重跑或改写旧结果。

## 本轮独立执行

公共前缀：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -WorkingDirectory C`。T=`C:\Users\17559\AppData\Local\Temp`，表内C/T为绝对路径缩写。stdout/stderr原日志为`C\build\issue452-{名称}-r1.log`。

| 名称 | 实际参数（前缀之后） | 限时ms | 实际结果 |
|---|---|---:|---|
| build | `-File C\tools\build_review_candidate.ps1 -RetainCandidate -SourceDirectory C\src -OutputDirectory T\etgm-452-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000 | exit0；429源、63资源、18引用；0错误/73警告，保留候选DLL |
| product | `-File C\tests\test_gripmaster_banish.ps1 -OutputDirectory T\etgm-452-product-20261111-r1` | 120000 | 顶层0；模型compile/run0，**83/0**；metadata compile/run0，**12/0**；生成协议实读239 |
| opcode | `-File C\tests\test_opcode_reachability.ps1 -SourceDirectory C\src -Detailed` | 120000 | exit0；186值可达/0不可达，185分类/1未分类，88 policy delta；E0双端2处、DD/DE各1处，三者Event/ReliableNoNagle |
| badge | `-File C\tests\test_version_badge.ps1 -Root C -Out T\etgm-452-badge-20261111-r1` | 120000 | exit0；42/0，visual pending |

四阶段非空且全0；83/12为本轮实际日志，不沿用旧数量。模型result内`sharedWiringInstalled=false`及“full integrated compile unverified”只描述该模型入口；full已由第一条另行执行，不篡改原result。未选`test_gripmaster_grab_static.py`：它是旧baseline名称缺失探针，安装位置固定搜Targets，而真实安装在Rooms；本轮不制造名称探针的当前失败。

## 独立静态与证据边界

- 测试verifier读4文件/4调用，核实版本单一定义、四阶段执行门及具体消息字段、事务顺序、重复提交和恢复断言。模型CanBeGrabbed、ForceAnimateCR及respawn coroutine是手写边界，respawn还手工接产品postfix；真实Harmony安装在夹具类型，不是游戏DLL安装验收。
- 产品verifier读6源文件/9调用，已对照Banish/Wire、Mod/World和原生GripMasterBehavior/PlayerController：hit/owner资格、原无回血协程包装、Applied前暂停退休、Cancel停同一Routine并恢复、房间reset和清弹限定未形成具体反例。ForceAnimateCR的player参数原生未使用，传null不构成该反例；elapsed与原生3.9秒逐MoveNext累加，达到后待Applied再进入销毁尾段。两个verifier均据各自静态及独立checker交接确认有限整合证据，未发现本范围已确认待修点；未由verifier执行或亲读本轮日志。退休顺序的限定依据是产品Banish.cs:267–270、301–312与原生GripMasterBehavior.cs:248–271；无回血只指false参数对应原生FullHeal条件，不等于无damage。
- Cecil只读取真实程序集的成员形状、调用存在与三个game-type getter站点，不执行原生方法。其“animates then ... without damage”断言名强于实现：只查指定调用存在及无PlayerController字段读取，**不能据此证明顺序或无伤害调用**。
- fake DieInAir零参和metadata实际四参是分离的模型/原生接口，不据此虚报产品编译缺陷；游戏实际安装仍未证。
- 编译不启动游戏；本轮不做真实NPC双端、自然房间reset、输入/身体/镜头恢复、异地四端或严格帧序验收。未用WINDOW，N/T不适用；未部署或发行。

## 清理与保留

保留四主日志、各输出根的原compile/test/metadata日志及result、当前full候选DLL。模型生成源/EXE与依赖DLL副本已核绝对路径、祖先/子项重解析、所有权及活进程后清理；既有旧拒绝目录和local不触碰。PR731旧停尾DLL已被PR732锤基线替代并退役，原result/日志保留，不承诺无需重建即可旧版完整回放。
