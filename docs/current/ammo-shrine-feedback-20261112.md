# 弹药神龛反馈当前融合

2026-11-12，refs #693/原PR696。已接受基线PR812/main `8f03149d`，当前受检`4fcf14fb`，兼容261/内包255/插件0.261.0。原PR696正常merge保祖先；仅移植Ammo视听，保已合PR811 Glass/碎裂/真实缓存测试，不整旧Transactions或fixture覆盖。当前进度：**已勾1/4（本轮+0）**；S2基线/完整控制及R1/R2仍缺证，不以行政关票补勾。

## 产品与原判据

产品只一个Transactions文件11增1删：现Ammo分类、真实Granted、非本机操作者才播放原`Play_OBJ_shrine_accept_01`，Advanced.gameObject发射器不改。保原ammoAcceptAttempted副作用前置位、声音成功返回后entry.attempted恢复false，不等ghost/body；Prayer复用已合几何块，原onPlayerVFX/offset/MiddleCenter/parent/0.2/AttachRenderer/0.0625量化。消费仍一次、Spent/repeat静音，先终态再新Granted不吞事件；不再执行补弹/诅咒/成本/通知或ammo_pickup，不增wire/版本/缓存guard/helper。

原四Ammo行为case移植到现fixture，新增具体声音/Prayer顺序、发射器、prefab/几何及use-state读数。原第四case字面“Glass零反馈”不再成立，合法改为保已接受Glass三声/Prayer并明确ammoAcceptAttempted=false；保Ammo隔离语义，不删原Glass163项。实际GhostBody/cache/BodySpriteFor由现runner AST编入，组件发现仍fake；同ghost迟加组件缓存null保持pending，正常替换并清cache才恢复，不宣称原生同ghost迟加可达或缓存修复。

## 当前限定检查

编辑仅必需语法检查：PS7禁profile，四PS脚本与两C#5含SHRINE_BODY_CACHE Parse0错，未编译/CLR，无输出；路径限定`git add -A -- 六明确文件`，没有整库暂存。

独立执行者仅主控固定Candidate阶段一次，outer0；完整455源/63资源/18refs/compiler0、0诊断、102warning，180秒/编译150秒。事务fixture编译0/运行0、**167项/0失败**（原163+4Ammo），实际Harmony假靶与真实缓存AST，不Unity。compile.log三CS0649warning，不要求空日志。范围化AST Ammo15/GlassPrayer13/GlassAudio13/Shatter12均0失败，仅Static，不代类型绑定/CLR。

十个主控预制单改负控已在新阶段各一次执行，outer0、每wrapper0/compile0/test1，167summary和各预登记具名FAIL均在：NoAmmoAccept3、RepeatAmmoAccept2、NoAudioResume1、AudioWaitsForGhost2、WrongAmmoOwner3、WrongAmmoKind5、WrongAmmoVerdict3、WrongAmmoEmitter3、NoAmmoPrayer2、WrongPrayerOffset2；额外Glass关联失败保持，不抹掉。负控命中不是十次产品PASS。[轻量原始结果](evidence-ammo693-20261112/result.json)与raw分记。主控在Controls启动后只写未提交专题doc，执行者post核wholeWT已不clean，当前又有状态摘要doc改；src/tests/tools未改，结果仅冻结输入范围成立，不冒wholeWT-clean。

原15/23历史AST结果不改写，本轮未运行原基线CLR或旧hash套件，S2不补勾。

## 独立核验与限制

产品及四原用例移植经独立限定STATIC confirmed，12calls/5sources；读取当前实际diff、分类/markers、replay/lease/失败口及fixture断言。Glass/Blood等marker优先于Ammo收益判型，故Glass含AMMO_PERCENTAGE不扩Ammo音频。原变化范围及Git身份来自主控，非verifier执行Git；该source核未读当前runner宏定义/执行raw，执行来源与缓存绑定由另回执核验负责，不洗其当时unverifiable。原始执行回执、实际缓存宏接线与十负控原始FAIL/SUMMARY另由独立静态核验confirmed，12calls内亲读；十快照单改仅主控准备声明未再审十diff。实体清理未独立物理核；原S2整体仍unverifiable，不补勾。

未实机、真实Steam/Wwise/听感、Unity动画/材质/挂点运动/自然退休、发收相位、完整房间生成/双端或WINDOW，N/T不适用。无部署发行、不关父表。按用户口径检查收口后正常PR合入即关本功能Issue，保真实1/4(+0)/旧失败缺证。

## 清理

现完整构建/事务runner自清登记源/引用/EXE并保当前候选DLL与raw/result，物理完成仅runner/checker来源。主控在十负控独立raw核完后核绝对路径、祖先/reparse、所有权、CIM消费者与依赖，退役十份五源码重复输入，仅保controls.json生成说明；原input路径已退役，未来从Git新生成，不改写旧执行。保Git候选和最小证据。local/全部历史保护拒绝、游戏资源/存档配置/正式插件/.codegraph不碰。
