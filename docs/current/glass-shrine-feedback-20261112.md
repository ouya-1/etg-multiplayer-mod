# 玻璃神龛祈祷与三声融合

## 当前候选

2026-11-12，refs #682/#685。已接受基线PR808/main `d506f754`，当前受检候选`814e66ff`，兼容261/内包255/插件0.261.0，不新增wire。原PR684/687通过正常merge保祖先，逐冲突保当前声画语义，不整旧文件覆盖#677碎裂。两票保 **1/4（本轮 +0）**；合入后按用户口径关闭功能票，不补实机勾选。

产品只改`EtgMultiplayerShrineTransactions.cs`：消费进度与回放完成分开；成功Glass/远端操作者按原Advanced发射器顺序Post mirror、crystal、accept，各一次，不依赖身体到位。Prayer使用实际`onPlayerVFX`，按远端操作者身体WorldCenter/原offset/MiddleCenter/parent/0.2高/AttachRenderer/0.0625量化附着。暂缺ghost/body只延期视觉，不二次消费/声音/碎裂；Spent/repeat、本机及非Glass不生成Prayer/三声。现租约、冲突/消费失败口、收益和原Killer退休不变。

初稿`4e9320ee`未执行编译/CLR；独立发现其虚构`onAcceptVFX`、`/noconfig`未显式引用System/Core、清理阻断仍写PASS。修后`422fbaae`同步产品/fixture/AST/负控到原生字段，补两引用，owner/live阻断写BLOCKED后失败退出；不能把静态预测写成已实际出现的编译错误。初稿260后正常融合当前261。

## 实际限定检查

独立执行者仅跑主控固定脚本，Candidate及Controls各一次，外层均exit0。产品180秒/内部编译150秒，其余每子检查120秒；PS7 `-NoProfile -NonInteractive`。完整编译455源/63PNG/18引用：compiler0、0诊断、102警告。只引用原游戏程序集，不运行游戏方法。

完整四产品文件与事务fixture：编译0、运行0、**163 cases / 0失败**；实际Harmony安装到手写原生靶，非Unity。原五碎裂与新增五Glass声画case保留。compile.log有三CS0649警告，不要求空日志。范围化CSharp5 Parse/AST：Prayer13、audio13、shatter12，各0失败；AST不是类型绑定或CLR通过。

主控从受检Git候选预备21份单改源输入；checker均`Mutation None -ExpectFailure`，未重写源码。每份编译0、运行1、163项完整summary及预登记具名FAIL，wrapper0仅表示负控命中：NoGlassHide3、NoGlassPlay5、WrongGlassVerdict4、NoGlassActiveGate1、EarlySpentReturn3、NoMirror/NoCrystal/NoAccept各4、WrongOrder/WrongEmitter/WrongPrayerPrefab/WrongOffset/WrongAnchor/NoParent/NoHeight/NoAttach/NoQuantize各1、NoFeedbackGate2、AlwaysConsume4、GhostNoRetry1、PrematureAttempt2。不把这21个失败写成21次产品通过或独立验收分母。

轻量结果见[evidence](evidence-glass682-20261112/result.json)，保命令/退出/来源与raw路径。旧原基线/旧AST结果保持历史；本轮没有原基线CLR或父hash套件，不补S2。首次主控内联准备命令因PowerShell变量转义Parse错误exit1，未进入任何准备脚本或套件；后固定-File准备成功，不改写原错误。

## 独立核验与边界

原始执行解释已由独立静态核验确认：亲读正控完整raw、21负控具名FAIL/163-summary及预登记输入，目标缺失0，原五碎裂和新五Glass案例均存在。完整构建来自独立checker product回执，未另逐读102warning全文或逐项列63资源；Harmony安装只核fixture调用+运行结果，未展开逐patch诊断。最终产品源审另提出迟到同ghost组件反例，窄独立反驳确认为**模型覆盖缺口**，不是已证实原生缺陷：`PlayerPresentation.cs:331–340`缓存首次sprite（包括null），原fixture直接读ghost.sprite。`TickGhosts/MakeGhost`在发布前完成身体，替换/删除/清场清缓存；没有建立真实同ghost迟加组件路径，原生可达性unverifiable，不新增缓存guard。修后`b28e9df0`仅两测试文件：AST执行实际GhostBody/field/GhostBodyFor/BodySpriteFor，组件发现仍fake；分别核同ghost补组件仍pending和身体替换清缓存后恢复。修后新正例编译0/运行0/163项0失败；NoFeedbackGate/AlwaysConsume/GhostNoRetry/PrematureAttempt/BypassBodyCache五负均编译0/运行1/163summary，失败2/4/1/2/1，唯一预登记迟到body FAIL均在。正例明确sameghost补组件仍pending，再替换完整body清缓存只完成一次；BypassBodyCache实际去掉缓存早退后被抓，不以编译失败充负控。新[cache-r2](evidence-glass682-20261112/cache-r2/result.json)与raw另记，旧163/0不用于证明同ghost迟加子句。修正及新正控回执已独立限定confirmed；该核验亲读实际缓存投影/fixture和正控raw，五负控只核checker汇总，未逐份亲读raw或变体diff，不冒全面核验。其余已检查产品分支未见新缺陷，不说整体正确。执行与静态职责分开，未实机、未用WINDOW，N/T不适用。Wwise实际发声/空间、Unity材质/挂点运动/原退休、发收相位、双端及换层失效owner仍缺证。无正式部署或发行，不关闭父总表。

## 清理

当前每个事务runner自清登记源/fixture/引用副本与EXE，保compile/test/result；物理完成仅执行者/runner来源。完整构建自清private compile并保候选DLL。主控在独立原始回执核完后核绝对路径、祖先/reparse、owner、CIM消费者和真实依赖，退役21份四源重复输入，仅留controls.json生成说明；原执行路径已失效，需新验时从Git再生成，不改写旧结果。保Git候选、原始最小日志与当前/回退DLL；不清local或任何旧保护拒绝，不恢复旧测试或倒写通过。
