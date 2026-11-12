# S4 暂存组合实际执行

2026-11-13。关联#487；候选为隔离W `agent-ac1e460c3ce512601` 的17个已暂存文件，base `0cda694b`、MERGE_HEAD原PR499 `aeb3ad64`。HEAD仅识别accepted基线，不代表S4已提交。编辑者停写后由**主控非编辑者**执行，不是独立checker。主控执行后实际Git核17stage、无未暂存/未跟踪交付物、相同base/merge；没有哈希或新增身份收据。完整argv/cwd/开始时间/超时/exit在result，完整原文在raw。

固定入口：`T/scripts/check_ghost487_staged.ps1 -CandidateRoot W -StagedPathsFile T/ghost487-staged-paths.json -Round r1`，T为本轮`etgm-triage-20261110`控制目录。测试前独占输出为T/ghost487-staged-r1；私有TEMP `etgm-ghost487-build-staged-r1`、`etgm-ghost487-cookie-staged-r1`；版本检查W/build/ghost487-badge-staged-r1。所有入口只跑一次，full外层180000ms/csc150秒，其余120000ms，无超时，11个outer均0。

| 输入/入口 | 实际结果 | 边界 |
|---|---|---|
| 完整产品编译 | 464源/63PNG/18引用，compiler0、0诊断、100警告 | builder结构摘要，不是逐警告审查；游戏程序集仅编译引用 |
| S1形态、颜色 | 5合同/10内存负控；4合同/9负控 | 源码合同，不是灰色像素或实际Harmony |
| S2输入、S3探索/地图 | 6 unittest；6合同/6负控；2合同/7负控 | 源码检查，不是游戏输入/移动 |
| S4 shots/wire | 5合同/18负控；2合同/11负控 | 实际源码内存破坏，不是CLR伤害或双端网络 |
| 支持的opcode及SelfTest | 225声明/199值全部可达，198策略、93delta、0reason；11parser项、1派发项、1漂移项和7policy项均caught；派发破坏1不可达且surgical=true | 当前有限工具域；内存override，sourceCopies=0/filesystemMutations=0；不证明所有间接计算域空闲 |
| Cookie完整原CLR夹具 | compile0/test0、80 Check/0失败；28警告 | Unity/协程/恢复/发送/Harmony是既有桩；新增ghost clear空seam只维护闭包，不验证S4清理行为 |
| 版本标识 | compile0/test0、42 CLR Check/0；5wiring组、版本0.265.0、1 CS0649 | 非像素；5登记组不能代42个Check |

Cookie只有两个真实切片方法新增依赖，fixture补3行成员；原runner与全部Check断言不改。其余专用复活和NumberTwo未改对应输入，不重复执行；旧负控与旧hash/capture整套NOTRUN。原D6SelfTest FAIL保留为历史，本次当前工具已经包含后续D6审计修复，不能把本次0反写旧结果。

产品私有编译scratch已入口删除，保本轮DLL；Cookie生成slice/exe、badge复制源/exe已入口按本轮owner/路径/消费者检查删除。结果和完整原文已归档；重复child logs待本轮受控退役。原清理拒绝/local/正式插件、资源、存档配置与.codegraph未触碰。不统计回收字节。

独立核验另列；没有Unity/Steam执行、真实最终damage/碰撞/材质/相位或全S4/S5生命周期验收。未WINDOW/部署/发行。本次成功检查不能代表整体幽灵功能完成。
