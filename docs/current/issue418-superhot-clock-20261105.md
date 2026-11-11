# #418 全楼层手表钟：开放候选

日期：2026-11-05。refs #418 #8 #13 #14；基线`f6d04783`、分支`fix/418-superhot-clock`、独占稀疏树`../etgm-418-audit`。本次从既有PR429续修首次入层准入及消息冲突，不重做此前实现。只实现A全楼层合格席位max的手表合成项，不扩全时钟/径向慢速/Boss框架。协议**154 / 0.154.0、0xD8/0xD9**：开放PR424已用152、PR426已用153，本票不混用、不包含或合并其内容。正式下载仍151，未发行/部署。

## 2026-11-12 最新组合检查

接受Clone PR783 `5c0ec0f1`上正常合原PR429 `8e2e55a1`至prepared `41d4f05b`，再与前厅A PR785 `d1f2554c`正常融合；协议255/0.255.0。r1实际`1751fd80`没有Git冲突但有产品同号：旧手表D8已被当前PlayerItemPoof占用，完整448源编译1/CS0152 duplicate case216，opcode门1/policy-duplicate D8。Python7/0只是源码文本，**r1整体FAILED保留**。另一独立核确认重复case/策略首项和report派发遮蔽，未把7项绿当通过。

仅把新手表上报号D8迁至FE，状态D9保留；产品/策略/两checker和255注释同步，不改已占用Poof D8，不加长度分流或新guard。新候选`adc3ee5c`独立固定三项各一次：完整448源码/63PNG/18引用编译0错误/73警告，源码文本7/0，opcode 215声明/190值均可达、policy189/90delta/reasons0。唯一未分类值是world-envelope 0x0F，不是其它缺项；FE上报、D9状态与D8 Poof各自typed可达，Poof仍Event/ReliableNoNagle，FE/D9 State/UnreliableNoDelay。9 parser与7 policy自测均caught；删除Goop分支的内存负例0→1、策略负例0→4，正常终点/sourceCopies0/filesystemMutations0，不能把变异红算当前失败。

独立核数学/原时间source与新FE修补接线、完整编译/result和opcode全部696行原始结果；Python命令/exit独立读，7项raw因跨代理Read抑制只采用主控亲读原文及checker来源，不冒verifier亲读。旧388/154与r1失败原样保；math有限静态不代真实Unity。当前Clone waiting4、Hero/Chest/Boss、个人菜单、LAN与前厅A保留；#419已随PR778关闭3/4(+0)；API/祖先确认#420/原PR428此前随PR715合入关闭3/4(+0)，本轮未改其源或新增验收，先前误标已纠正。

兼容切片`test_haspos_availability.ps1`、`test_room_admission.ps1`、`test_player_shot_lease.ps1`涉及新增时间源清理，但现役入口仍有旧SHA/身份门，本轮未运行、记BLOCKED/缺证，不绕入口；只读mapping不当其编译失败或通过。新完整构建scratch自清，main核r1只result、r2只当前DLL/result，无重解析/消费者；轻量三命令与日志在`%TEMP%/etgm-triage-20261110/integrated-418-r{1,2}/`。正式插件/local/旧拒绝范围不动，真实时间/安装/混版/四端/C4未验。

当前进度：已勾3/4（本轮+0），C4实机未验。只全楼层合格max/持有者roll/多表乘积的手表项，不扩全时钟、旧失败或其它族验收。opcode checker保当前入口，仅同步FE/D9必要delta，不引入ParserDirectory额外路径；将用当前C已存在Roslyn依赖。未用WINDOW（N/T不适用）、未部署/发行，原历史与清理拒绝不改写。

## 原版与规则

wiki [Super Hot Watch](https://enterthegungeon.fandom.com/wiki/Super_Hot_Watch)只作覆盖面；wiki的1/60与源码0.01冲突，以`decompiled/SuperhotItem.cs:22`为准。

`decompiled/SuperhotItem.cs:10`原资格为已拾取、非加载、允许AllInput/OnlyMovement、未坠落且活着；`:13`真实Velocity/MovementSpeed连续夹取，`:14`本地双人已max且无房间过滤，`:23`只有该持有者roll把自己的项置1。`:27`按每物品source Set，`decompiled/BraveTime.cs:85`各source相乘，`:96`写全局时钟。

**A全局共享**：同层已进入、当前连接、存活/未落坑且可移动输入的席位移动比max。每有效手表保`.01→1`，持有者roll只使自己的项1，多表仍乘积；两静止表`.0001`。不选同房max：同房不能隔离全局时钟，却增加房间判定。非持有者roll只通过实际移动比，稍动不等于完全正常速。规则已自主确定，无用户拍板。

## 最小实际实现

- `src/EtgMultiplayerSuperhot.cs:27`仅手表Update中原生Set调用替同栈代理，保base.Update/原active/掉落/Destroy；`:45`仅sessionStarted接管，监听/等待阶段继续原生。网络只清该手表的旧本地source，不删除其他倍率。
- `src/EtgMultiplayerSuperhot.cs:56`从真实PrimaryPlayer一次采集资格/移动比/roll/有效PickedUp+Owner手表数。客机复用`ClientFloorEstablished()`区分楼层已确立与本端资格：本人落坑/NoInput仅上报零样本，不撤仍适用的主机项，OnlyMovement不被通用readiness误挡。
- `src/EtgMultiplayerSuperhot.cs:123`上报首次仅在loadedFloor已准入当前层时记superhotFloor，未准入直接返回且不更新seq/样本。`:94`主机只枚举已准入且当前连接的Peer，不再动态读loadedFloor；无同房条件，max后按非roll持有者表数乘积。客机只读主机项；其他Boss/挑战/hit-stop来源不重复乘入。
- 两条新24字节消息`0xD8`上报、`0xD9`主机状态，复用现役floor/session/origin。主树#94已合入0xD6 BossDialogue，本票只迁自己的消息号，不合入或修改对白源码。保持原87字节pose、38字节武器和17字节room footprint原样，不私占尾部。上报字段：`+6 roll/+7 revision/+8 seq/+12 ratio/+16 count/+22 floor`；状态`+8 seq/+12合成倍率`。
- 同现有非缩放cfgSendRateHz周期重发，资格撤销也发送零样本，不依赖pose成功。边界只检形/finite/range/count一次，handler直接读类型字段；序号沿现役wrap比较，不新增ACK/TTL/身份回执。
- `src/EtgMultiplayerSuperhot.cs:145`使用独立child GameObject网络source，不能复用plugin.gameObject（Boss已有Clear）。结束仅清此来源。ClearEnemies、ClearPeerState、client DropConnection与重绑ResetRemotePoseState接清理；ReleasePeerOrigin三行清保席重连样本/水位，避免复用旧Peer压新进程seq。

## 旧阶段与末审失败

实现/命令执行/独立只读审查分开；审查者没有执行checker或编译。初版7/7文本checker和编译0错误真实，但独立审查发现两处P1：pendingStartSeen误将本端落坑清全队钟，hosting提前接管而session未开不计算。初版不接受，旧结果保留；r2改楼层确立采样与一致session gate，曾获定向静态接受。末审再确认第三处P1：HandleFloorReady看主机身体，主机无表落坑时可把持两表合格客机的loadedFloor置0，Tick误排后手表项`.0001→1`。此前无阻断ACCEPT已撤、C1/C2退勾至1/4，不改写旧绿色结果或3/4阶段记录。

- r2 `tests/test_superhot_static.py -v` **7/7**，只源码契约，未覆盖第三处准入P1，不实际运行游戏算法。
- 专属opcode入口初次在稀疏树缺Roslyn引用；只读main入口指向此src后，D6/D7有dispatch但审计delta漏登记而失败。仅本票测试新增D6/D7集合及可选ParserDirectory（默认原样），显式复用已有parser引用、不复制/编译工具。修后**170/170 reachable、policy169、reasons0**；既有失败不改写。
- `tests/test_opcode_reachability.ps1` PowerShell7 AST语法0错误；无新哈希或生成物断言。
- 唯一候选构建使用#414开放PR417正常整改入口，工具源`c9be5d38`，直接SourceDirectory读自己src；未执行main旧hash/local入口、未合并工具PR。
- r2 PlanOnly `%TEMP%/etgm418-plan-r2-99f4867b5b02468b8c0fdfc53892fa84`：388源/63PNG/18引用，compiler未调用；scratch DELETED。
- r2完整编译 `%TEMP%/etgm418-build-r2-5268f72fcfda44bf9d309843a3fc202a`：csc exit0/0错误/73条既有警告，child EXITED/drained=true、scratch/rsp/原始编译日志DELETED。只构建资格，不借#419/#420结果，不作为本次r3证据。
- 初版PlanOnly=`etgm418-plan-bc2f80b8e93947838f36f8ab0a3fc55a`、build=`etgm418-build-e515125225d24bba8b5e0f7b654c0d1f`保旧结果；旧DLL已被修后替代，不作为当前候选。单独清理该自有旧DLL的整条命令被策略拒绝，删除未执行，BLOCKED_BY_POLICY，不换方式重试。

## 本次r3修正与执行证据

- 产品只在报告入口就近加一次首次准入、Tick去动态loadedFloor条件；沿原superhotFloor与换层/断连/重绑reset，不添字段/helper/备用路径，不改通用readiness。主机本人失格仍仅撤自己的样本。
- 0xD6/0xD7迁为0xD8/0xD9，policy及opcode delta同步；revision仍154。产品两文件`+6/-5`、两个checker`+13/-6`，未新增产品防护或数值变化。
- 先增强既有源码checker，旧产品真实**2 FAIL / 7项**（动态loadedFloor与旧消息号）；应用最小修正后同一检查**7/7**。这是静态回归，不是游戏算法执行或原生复现。
- opcode实际**170/170 reachable、policy169/reasons0**；D8/D9各自真实dispatch可达，PS7 AST语法0错误，保持既有floor/session/origin单次边界，未扩原pose布局。
- 合法#414开放PR417入口重新PlanOnly：`%TEMP%/etgm418-plan-r3-f254636f94c1425887370c3cb323f02f`，388源/63PNG/18引用、compiler未调用、scratch DELETED。
- 本次完整候选：`%TEMP%/etgm418-build-r3-63fd3a2ac24f409784b4d2a0c1eb4bab`，同388源/63PNG/18引用，csc exit0/0错误/73条既有警告；child EXITED/drained=true，scratch/rsp/原始编译日志DELETED，仅保当前DLL/result。未执行游戏body/Harmony/Unity/Wwise，不部署、不借r2结果。
- 独立实际diff审查**静态ACCEPT**：核到首次未Ready报告不改seq/样本、后续主机失格不排已准入客机、本人失格零样本、换层/断连/重绑reset及D8/D9无冲突；未见可达P1/P2。仅针对四文件产品/checker diff，未运行checker/编译/原生，没有将文档或绿色文本当行为证明。

## 当前验收与后续

- [x] C1 `src/EtgMultiplayerSuperhot.cs:125`首次真实入层前不改seq/样本；`src/EtgMultiplayerSuperhot.cs:94`已准入席位不受主机动态loadedFloor牵连；连续倍率、roll归属与多表乘积由本次独立静态复核接受。
- [x] C2 `src/EtgMultiplayerSuperhot.cs:145`只写/清自身合成项；`src/EtgMultiplayerIdentity.cs:142`及`src/EtgMultiplayerSession.cs:863`保换层/断连/重绑reset、无本地重复来源；本次独立静态接受。
- [x] C3 `tests/test_superhot_static.py:61`静态回归先红后绿及opcode checker实际执行；#414入口TEMP-only PlanOnly/完整候选编译成功，仅构建资格。
- [ ] C4 正常原生四人移动/命中/碰撞/枪冷却与慢速连接行为；本轮不执行。

当前进度：已勾 3/4（本轮 +2）。C3本次重新执行成功但不算新增；C1/C2经本次独立修后静态接受恢复，旧末审失败及1/4阶段保留。上述是源码/构建子项，运行期`unverified`；协议154联机、151/152/153拒混连、发收相位、几何/冷却、正常死亡/救起/掉落/换层/离会与单多手表菜单联动均后续实机。不用传送/免伤/强杀造通过；本轮未用WINDOW、不补N/T。

未启动/停止游戏或Steam、未Unity/Wwise方法体执行、未部署/发行、不推main、不合并或关闭票。未改AGENTS/README规则、原版数值/资产/存档、不新增防护/try-catch/hash/身份回执。主树WIP阶段只读，转净后仅本票树编辑，他人Boss源码/测试不动。

本次修正提交`56170700`已安全检查并正常推原PR429，远端topic与本票分支一致；三个Issue/PR均open、未merged，无待推UNSYNCED，不推main。晚到main`c20a2471`仅新增#329专题，不改变本次源码/通道核验。独立最终文档回验确认四项字段整改完成、无文档阻断，未运行checker/编译/原生。

编译工具已清本次scratch，保r3当前DLL/result与必要轻量旧结果。实现/验证稀疏树已核绝对路径/祖先及子级重解析点0、活消费者0、依赖/未提交内容/远端tip后正常移除，目录不存在；源码/报告/分支保在开放PR，#414工具树未动，历史local/资产从未materialize。本次只为本段实际收尾记录重新开**仅docs**稀疏树，不重新编译，不将文档HEAD冒称新候选。

旧重复API页、旧DLL、此前只读轮TEMP及本次fresh请求副本删除均被策略拒绝，删除未执行，保BLOCKED_BY_POLICY、不换方式重试。r2 DLL不作当前候选，仅为末审失败对照；fresh目录必要输入为当前回读/静态红绿/轻量结果，其余重复请求仅因保护拒绝留存。清理不代产品验收，不旁路local规则、不统计回收量。
