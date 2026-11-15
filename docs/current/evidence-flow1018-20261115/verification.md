# Ark流程候选验证

关联#1018 / PR1023。产品恢复主机原生Ark选择，客机跟随唯一目的地；最终兼容号287、检查点格式13。源码/离线核验已完成，合入状态见Issue及专题；未启动游戏、未部署，未使用WINDOW，N/T不适用。

## 已执行编译

`full-build-r1.json`：独立执行实际游戏仓库`tools/build_review_candidate.ps1`，使用流程工作树`src`，489源、63资源、18引用，编译退出0、0错误、102警告。该轮在融合PR1019/1020之前，不能代随后组合候选编译。DLL、响应文件和编译临时目录由原工具清理，只保结果。

## 独立源码核验

- 原版Ark资格判断、Clockhair瞄准与目的地分支保留；宿主有效入口不再请求团队结算，真实胜利仍走已有终点前缀。客机在交互入口被拒绝。
- `ResetArkPlayer`对应原版单名存活玩家分支。factory恢复最终战装备、满血并取消随机枪，keep只恢复可见性及输入。正常路径在换层复活之前保留死活资格，加载尝试前消费一次动作；加载重试不重做。
- 独核追查销枪/移除枪、加枪、被动/主动卸除与拾取、属性重算、机器人护甲与回血的Harmony链，没有找到仍会拦住正常重置的产品钩子。`IsResettingPlayers`只贯穿原生重置操作，废弃掉落不建共享记录。此结论是静态审查，不是原生运行通过。
- 模式与动作分开：Clone保留原生Gunslinger模式；普通/BossRush/Clone描述符生产端、客户端加载及不重载hostresume均有模式落点。检查点往返保模式，续局不重播历史重置动作。
- 旧楼层journal在预加载阶段恢复装备后执行Ark动作；同层journal不重播。两处产品Capture调用都位于`PersistClientRecovery`门内，新楼层journal需要`lastFollowedFloor == myFloor`，不会在Accept至原生加载完成之间生成。倒地资格来自原journal vitals bit0，主机当前死亡仍按既有life判定。
- 最终journal commit在跨层预恢复已完成时不再次安装背包。ACK原会把旧血甲覆盖factory满血；候选只对本次确实执行factory的准备状态保留身体新血甲，并保真实死亡、复活及统计合并。没有改写旧journal或加入身份/哈希回执。

## 演出修订与回归

首轮演出独核发现五处实际缺口并退回：客机仍留Forge时因本机END_TIMES门无法登记Ark/激活星云；直接终点结算不清演出控制；时空坠落未隐藏同伴/orbital；长credits结束面板无消费者；星云关闭事件丢失destroy参数。首版编译通过不消除这些功能缺口，不能据此补勾。

产品`0edab52a`已修上述五项：host View驱动本地终界/星云临时激活；结算按清演出、重设结果控制锁、PauseRaw交接且拒迟到帧；保存/恢复同伴、环绕体及远端代理的原可见状态；捕获原生dfGUIManager.AddPrefab返回的两种结束面板；World追加destroy位区分Ark销毁与Lich保留。低画质的原云对象已销毁，清理只重建partial RT并回填原生持有者，避免二次调用原云销毁。独立静态复核无新增阻断；full-r2再次489源/0错误/102警告，通过后又正常融合PR1031等main，最终组合编译待跑。

路线首轮离线entry25/0、route121/0；11个选定负控均编译0后出现预期业务失败，`negative-*-r1.json`保留原FAIL。它们覆盖提前结算/客机权限、重置wire、Clone模式、加载失败重试、卸除和废弃掉落、恢复重置、ACK血甲与真实死亡、检查点模式。但独核指出route中的“required且applied恢复状态跳过重置”预期错误：已恢复背包、ACK未完成时接到下一层Ark，应执行当前动作一次。产品和此用例已退回修订，121/0不再作为最终候选充分证据；新增状态不通过重新安装旧journal解决。

修订后的route-r2为145/0；Applied未ACK跨Ark的factory/keep、重复描述符/失败重试、同层不重播均覆盖。四新增负控及三个受保血字段变化影响的负控均编译0后正常业务失败，见`negative-*-r2.json`。其它未改入口和负控保留r1，没有重复跑全部旧用例。独核跟到旧journal Renew和ACK发布，确认不会重装旧背包，保血标志只在完成发布、换会话或重启恢复等原清理点释放。

NPC检查点回归首轮在夹具编译阶段失败，8项缺声明依赖（IsLoadingLevel、healthHaver、结算/恢复门、CheckpointCapture），业务用例及变异未执行。`npc-checkpoint-r1.json`保留全部编译错误。适配后r2编译0错误、7警告；177项中3条旧格式硬编码失败（client v10/host v10/NPC v2组合），其余174通过，未执行变异。按当前client12/host13/NPC2修正后r3为178/0，28个内置变异均编译成功后被业务断言捕获，旧失败不改写。

原#1011完整Outcome消费回归27/0。新演出scene-r1因standalone编译缺System.dll引用而CS0012失败，业务检查未运行，记录保留；只补引用后r2为444/0。9个选定负控均编译0、业务退出1，runner验证预期失败后退出0；每组444检查，失败数分别Discovery5、Followers2、CompletePanel2、WorldDestroy2、SettlementPause8、LateFrame4、LocalGuns1、Warp1、Cleanup1。它们是有效负控，不把业务FAIL改写为PASS。

夹具使用真实codec、相关完整方法及保留关键分支的Tick投影；Unity对象/销毁、镜头/GUI、followers、暂停、枪渲染、纹理等为替身，不运行Harmony派发、Ark原生协程、GPU或Steam。独立夹具核验确认投影保留结算/加载/首次发现/客机应用/主机采样和退役顺序；结算状态由夹具设置，证明交还控制，不冒充完整终点链。恢复Applied通知/完成捕获也为替身，真实journal续接链只经源码独核。配置采样间隔不等实测延迟。

full-r3已包含PR1031等main及compat287，489源/0错误/102警告；随后融合两行Turbo恢复改动到`19c80abc`，最终full-r4仍489源/0错误/102警告，不回改此前结果。所有本轮TEMP入口只保轻量compile/test/result，生成源码、复制依赖、EXE/DLL及响应文件已由各runner清理；三个活跃隔离工作树保留为当前输入，未绕local清理规则。

上述验证不证明真实接包、Steam/异地四端、原生存档持久化、逐帧或像素演出。Eevee接力、地狱抓取/隐藏坑、普通捷径仍为本审计后续，未算进本票通过。
