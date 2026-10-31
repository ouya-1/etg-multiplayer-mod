# #318 黑化节段原生取证与同具链判据

## 本次范围与结论

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) 的 `product-gap:jammed-replica-body-parts`。从实际 Gitea/fetch 基线 `0adc4c557143b1a5dbbd9912446d1fbf4e5c1128`（PR398）继续，仅补现役 Ammoconda 房间的默认关闭黑化前提、真实节段只读量具和分析器。此前产品 `ApplyReplicaPartJammed` 已合入，本轮产品 src/协议/概率/伤害/碰撞和产品 DLL 不改。

**一次双端原生窗已有本具合法原生黑化、客机真实部件材料与非根蛇身可见证据。** 游戏运行的是 r3 观察器，后续 r4/r5 只改两份 Python 判据，复算同一完整原日志，没有重新运行游戏。原 r3 分析器错串失败和 r4 静态反例均保留，不回填成通过。

本次仅接纳 **Ammoconda 标准 phantom 材质与指定两帧非根蛇身可见的有限检查点**。不代表 Beholster 触手、其它 shader/重建/寿命、全部帧或同刻像素一致性已验收，**不自动勾整个部件项、不关闭 #318**。黑化血条、其它部件及 Treadnaught 排气等缺项继续显式保留；没有正式永久部署或 Release。机器分析的 `productAcceptance`、`pixelAcceptance`、`ticketAutoPass` 始终 false。

## 实现与准入

- 现役 `boss-presentation-ammoconda-room`：GUID `da797878d215453abba824ff902e21b4`，真实 `BashelliskRoom01`/BOSS，目标2层；不恢复旧直接生成 Case。
- `-ForceBlackPhantom`、`-JammedPartsTrace` 默认关闭，Force 隐含 Trace。A 在正确原生 placement 只读绑定后，于本具 Start 前重新核当前 health/normal/companion/Prevent 等门，再只写原生 Force flag；不跳过 Start、不事后 BecomeBlackPhantom。B 不安装赋值钩子。
- 三处 Harmony owner/handler 全齐才启用，安装失败先禁用/卸钩，退出释放本 owner。wrapper finally 恢复原环境，包含 unset 和前检失败，不改变种子、电梯、100 玩家血量、原攻击或30秒死亡后保持。
- A 沿产品 `head.Body` 的真实节段顺序编号；B 读真实 `replicaBodyFrames` 的 wire/frame.actor/全 parts。root 单列，prefab 与 `health.bodySprites` 归属按实际名称/collection/引用核。本地 instance 只同端比较，wire 0 合法。
- `sharedMaterial` 只读，先 HasProperty 再读 Gradient/Contrast/Fade；缺项、隐藏、override 明记。renderer/active 不代像素。
- r5 分析器由完整有效 HOST-SAMPLE 的一致 instance 锚定链，核同安装/绑定窗口内的 placement/BIND/Start。正例要求原 SAMPLE 行在 POSTFIX 之后、TickCount 不早于前后阶段；跨窗口或重绑定不挑另一稳定样本洗绿。500 ms 只作部件关联，不新增票面时延门。

使用说明见 [夹具登记](../../tests/fixtures/boss-presentation-ammoconda-room/issue-registration.md)。

## 五轮准确候选与独立执行

| 轮 | index tree | staged patch SHA256 | 数字 exit | 实际 Python |
| --- | --- | --- | --- | --- |
| r1 | e1b8dd3f44ffd76857ca77ac63b0c8ca95210a0f | e807a5ff67e1811010ee18e7b6bc682ed9913d37601304eb47d1d2f43295afa2 | 1/1/1/0 | 32项、16 ERROR |
| r2 | 2b2e6d86f4ef0adf02a0f1d0845695b0717efa36 | 344d2238256eed5c87886005425ff0b03ea0239ebf7f1bb23069d970f9446ee8 | 0/0/1/0 | 38项、2 ERROR |
| r3 | 4691f670a5d687ae8ec71724f7d82882a3bf662c | c7a848fd2828f57465062c68f6f9858cca80d1ca1720ebacce46e8ed74d5d320 | 0/0/0/0 | 38项、0 ERROR |
| r4 | a0d21aab6fe20fcfa7a988ebca8028e4365112fa | ac756bff54da3e15f3951df45786e24c8b13c65af0ec1a03eec4b439e95f0ac1 | 0/0/0/0/0 | 48项、0 ERROR |
| r5 | 3ed10ee83d6d9c995d8ff33b691a3e67b193f0d0 | c8defce38471c2ec3f99a8c5dfe6cdf3f1a1b11db8c005ffbfd1d12fd4059523 | 0/0/0/0/0 | 54项、0 ERROR |

原四门为 static（含真实 fixture compile/selfcheck/原七变异）、完整实际 probe CompileOnly、Python 回归、staged 空白；r4/r5 追加准确完整原 A/B 日志 forced 复算。每项由独立 checker 在编排方准备的 exact snapshot 执行一次，120000 ms 上限。每轮七交付全 stage，完整3561 tracked/index 字节、78项程序集/工具引用和列明执行输入前后核同。78不是 Git refs 数，for-each-ref 数量与它无关。

r3/r4/r5 static 60行 PASS；selfcheck 运行期 **52检查、failed=[]**，JSON assertions 10只是元数据；原七死亡观察 mutants 实际 compiled7/caught7，不扩成新增 hook 故障注入。完整 probe 139来源，包含具名观察器及四个 Required 源（不是四程序集）。

r1 编译的 GameObject→AIActor helper 类型错误、Python 额外 list 包装 TypeError 分别独立确认；r2 sample 来源遗漏 KeyError 亦独立确认。失败门3→1→0，不回写旧失败。旧 freeze raw 范围与 executor 两层 timeout 回执反例被 refuted 后窄修，10/7项纯 helper 检查及有限静态确认不代真实 clean-filter 故障注入或 OS 终止测试。

r4 虽五项 passed，独立静态仍 refuted 两形状：只比较 PREFIX 不比较 POSTFIX，阶段安装窗口不绑定 SAMPLE。r5 补六测试（五负控、一正控）与窗口/POSTFIX/rebind 门，原48测试预期不改。独立 `v318-r5-sample-window` 实际读取两源码、准确 checker 回执和测试原 stderr，限定 confirmed 两反例拒收及正常同 tick/同窗/同 actor；其余四检查只审回执，不冒称它重跑了检查或核过全部原生寿命。

r5 真实执行回执 SHA `a9252dc06ce16c643b591086fa9d0b4ac92fa4b01accf4d733e2efba6b37a286`，before/after 同 SHA `eeb40aab21038a9fccb09d6cd03e952867dc01b462ebf0a83d5ea333bca37f4e`。实际 r3→r5 两文件三方增量应用 exit0，主 index/tree 和全部实际 tracked 字节与已测 r5 相同；应用回执 SHA `cd89e03b2487f1194b807b81cf2ed50c5a0288ba9d49fddc7c493b8f14f9c886`。最终含本文档的提交树另留，不能回填旧原生/r5冻结 manifest。

**流程偏差保留：** 初 r1 编辑者实际 general-purpose 而非 wf-editor；有效隔离不消除类型偏差。r2 超调查预算。r4 编辑者任务仅许 ast.parse，却自跑两次 unittest，初报“未跑回归”已纠正；工具回执44次超过任务16次。作者48/OK只记自查，不算独立证据；本表 r4/r5结果来自独立执行者，不替作者偏差洗白。

## 原生事实与原失败

窗口 `native-forced-r1`：2026-10-31 23:44:23.730–23:46:49.362 +08:00。独立 checker 一次执行现役 wrapper，数字 exit0、NATIVE_OBSERVED_REVIEW_REQUIRED；前后 EtG=0，A/B owned disposed=true、failures=[]，没有第二窗。

- r3运行 tree4691f670/patchc7a848fd；全部实际输入 before/after 同 SHA `9081433bab55eba83b9402cab915e1a1f95adc8125710715eda93dcd99f78aa5`。
- 产品 DLL `a6169bd3a81d6c7d43cd21c1dd9d345cc8b3e9b86382eabee1c7b8a37c11a86a` 两端副本一致；探针 `4e1e1cd65b7ea53e54ffe5bd9c600770e7da2fd220d43acde624d2e7fe63c623` 两端一致。落盘副本身份不冒称独立 OS 模块加载取证。
- A原 log217/218：currentFloor2 的 placement/BIND instance=-128870、tc704178687；495/496：同具 PREFIX flagBefore0/wrote1/flagAfter1/sameRoom1，当前 healthy/normal1、companion/prevent0；POSTFIX jammed1/flag1/alive1，tc704186734→704186750。有效 sample20 原 line498/tc704186828在 POSTFIX 后。
- A155/156曾为 currentFloor1 的同名房间绑定-73458。r3分析器贪心接到本具 Start，原分析 exit1/failed `HOST_FLAG_ENTRY_INCOMPLETE`。独立核验确认源码误选与原结果五 stage 归属；本具入口不是缺失。旧绑定具体何时销毁/清空与完整寿命未验，不猜。
- B only not-host install skipped，真实产品 IsBlackPhantom=1；同 wire25/GUID本票，B本端 instance=-171484。frameConflict/multipleLifetimes 取值集合 B=["0"]、A=[""]（A未写该字段），不是“各1次冲突”。
- A/B有效 sample195/174、Jammed176/174、renderer/active部件读数1805/1784；数量不是完成率。B sample150 原2256–2268的11个真实 parts，partIndex0..10，shader `Brave/LitCutoutUberPhantom`、Gradient .75/Contrast1.3/ApplyFade0与本端期待一致，root另行。

原 failed 分析 SHA `721edb2f6ddf0da397f3d55fceeb7287291c45753e243c09087388d224b669e6` 保持 failed。r5准确完整原日志复算 SHA `fdec60027d5d72ec1ac2a9c13149d7fcd12fe663de8bb9c5e968a792eb49a889`，passed/0错误；这是离线复算，不是新实机。

## 画面有限确认

B原生 begin role=B/room=BashelliskRoom01 实际发生；原 A/B index745/746行，各744 PNG。A0001、B0001/B0746缺失原样记录。main实际看四帧，独立 verifier 实际看两B帧及材料/角色原行：

- B0200（本端 realtime56.642/frame5999）：头后多枚独立蛇身节段和细尾红底黑轮廓/纹理，不是根头单独换色；SHA `8f89feb32b9d092e4002b2237efd9268cf93bfe1a57af4aa4a182c39596c3a3d`。
- B0400（76.640/frame7811）：多个中下部节段有红黑鳞格细节；上左弹幕遮叠，不能逐一数齐11具；SHA `787ce04e27c8dfbdcd890b8b4546c3f838b4095c140166eaf8d66776c9472905`。

只确认两静态帧多个非根真实蛇身可见；材料旁证不声称与每个像素逐对象同刻绑定。A/B realtime/frame/编号独立原点，其它 capture 请求 UTC不能转嫁给 boss PNG，无可靠共同锚则不标同刻一致。未给全帧、60Hz闪烁/动画自然性、性能、天然黑化概率、黑化血条或其它 Boss 验收。

## 审计边界

正式五文件前后相同，原永久安装插件 DDB66…与本次候选 A616分开。freshHost=false、SaveProtectionWaived=true、AllowSaveAdvance=false；现役 runner:1959跳过 save-after-audit，**本轮存档审计未执行**，不记通过或搬用旧 FORMAL_SAVE_CHANGED。nativeIsolationVerified=false，必要 save/config 回退保留；长期授权只许可测试，不证明隔离成立。

## 每轮即时清理

| 范围 | 前 B | 后 B | 回收 B |
| --- | ---: | ---: | ---: |
| r1离线生成物 | 2,183,338 | 1,407,056 | 776,282 |
| r2离线生成物 | 7,926,236 | 1,441,616 | 6,484,620 |
| r3离线生成物 | 7,940,213 | 1,438,033 | 6,502,180 |
| 原生 runtime/日志/重复输入 | 752,947,253 | 678,043,120 | 74,904,133 |
| 原生重复图像序列 | 678,043,120 | 5,449,012 | 672,594,108 |
| 原生 wrapper 编译前检 | 5,797,369 | 47,644 | 5,749,725 |
| r4离线生成物 | 8,020,548 | 1,518,368 | 6,502,180 |
| r5离线生成物 | 8,021,892 | 1,519,712 | 6,502,180 |

专用 PS7 逐文件来源/用途、身份、重解析和消费者审核；保留原失败、准确输入和轻量执行回执、必要回退、最小带原SHA/行号原行与四原PNG/原index。不删 local/.codegraph/正式插件/游戏资源/个人正式存档配置，守卫 BLOCKED 不换方法。首误用 Python 解释清理 PS1为 SyntaxError/exit1、PS和删除未执行；正确 PS7盘点后一次 Apply成功，原失败不改绿。

旧完整 runtime/图像回放已退役；未查看帧不因此通过。原生残留5,449,012 B主要轻量结果与必要 save/config回退。准确候选/editor 和3,009,628 B原A/B日志曾为接纳/应用的必要输入，接纳后按实际依赖退役并另记字节，不因历史引用永久保留。旧五#370 editor591,826,449 B仍 local 守卫 BLOCKED，本轮未重试。后续清理不能改历史 manifest 或把删除输入后的未运行检查记通过。

## Issue与同步

scope10641、r1失败清理10642、r2/r3离线及应用10643、首原生失败/有限画面/清理10644均已单次POST并回读相同。总票仍 open，之后继续小怪/Boss缺项，#21/#389暂缓。

### 2026-11-01 实际同步与接纳后退役

- **源检查点已正常同步：** [PR #399](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/399) 将任务提交 `13aa0b35c4816b551fb88daba51a2ea56b5c00a4` 合入 `f0f45050cb55333736997c21675e08bb1995ebf1`。fetch 后本地 HEAD/origin/main/Gitea main 对齐；合入 tree `93a33f4c626461ddd8daace8eaf72835de8c3231` 与已审13路径候选完全相同，`git diff 13aa0b35 origin/main` 无差异。没有强推、整区stage、正式部署或 Release。
- 最终13路径 staged patch SHA `23e8af0a1c661c2653cde780334326b1df1889a1ad78eb1f86b349b91b29199c`。独立最终四门（仓库安全、staged空白、文档证据、54回归）各一次 exit0，3563实际tracked输入前后核同；回执 `912654aa3d8ed0733f02aa62b209bc6ee514f996c502cb273dc494c48aa15d87`。唯一待推提交13aa0b35逐提交安全检查 exit0，回执 `c5de1211998a82f67a588f94ec8d9c7931866132220ccb14ff2ba084d8cb3949`。这不是重跑原生或编译；静态收尾仅确认所读四文档/执行回执的有限措辞，其余导航/登记为主编排审核与checker检查，不称六文档逐句独立认证。
- 接纳后准确复算/应用消费者已结束，专用PS7逐文件核原大小/SHA、全部保留selectedRows原行/文字并确认无当前输入/回退用途，一次退役 A/B完整原日志和全集重复摘录：**6,066,301→0 B，回收6,066,301 B**；回执 `4c8db5abc61263de5ac6c9618f8b62fb3cf197e12b063d3d63b3e6b14d8fbd6b`。保留26,037 B最小原生证据（SHA `eae1737dccf0a121c6b3fb9c06b721f74cdfcbdbfb29fc80c1d8f9a58194aa7e`）、四原PNG/index、原失败与原r5成功回执、输入身份和必要save/config回退。旧完整日志复算已失效，重测须重新生成输入；没有在删除后重跑或伪造通过。
- 最小证据独立核验只确认指定A/B原行的误串、同具Start和真实节段材料；不认证全部selectedRows/计数/寿命。A/B同sample150实际相差4890 ms，不拿同编号充同刻。清理脚本静态仅确认固定三目标/身份/用途/intent/部分失败门；进程筛查不证明动态文件消费者不存在或OS排他句柄成立，实际回收来自主编排PS执行，不冒称verifier执行清理。
- 最终四门输出的重复patch/before/after副本 **262,502→37,506 B，回收224,996 B**；candidate和执行原回执/日志保留，patch可从PR399不可变Git树检索。两项接纳后退役加原八项合计回收 **786,306,705 B**，只覆盖明确列示范围。
- **七份本轮完整候选/编辑工作树清理 BLOCKED：803,876,231→803,876,231 B，回收0 B。** 每份含19,336,936 B tracked local输入；目录移除会越过local仅schema3单文件prune边界，因此未执行删除或换方式重试。此前旧五#370的591,826,449 B另列、不重复相加。112条历史无关untracked未提交、未清理。

以上为源PR399后的真实收尾增补，随正常文档提交记录；最后文档PR/HEAD以#318同步评论回读为准。原r3原生、r5离线和最终含文档树分开记账，不回填历史manifest，不关闭总票。
