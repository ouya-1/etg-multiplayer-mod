# #695 当前构建客机卡顿诊断

## 当前结论

2026-11-07，用户已明确允许空闲后本机双开；只改变本会话“不双开”限制，其余不干扰、存档保护、唯一私有编译入口、不合并/部署/发布边界不变。

**当前进度：已勾 2/4（本轮 +1，仅M1）**。协议155首层静止主/客固定帧表已取得；没有证明玩家151战斗卡顿的根因，没有产品优化或改后改善。M3仍只保留原“工具缺口明确”分支，不把量具写表遇到GC当产品成因收口。未用WINDOW，N/T不适用；各端按自己的精确连续帧窗分析，不是same-tick双端配对。

- [x] M1 当前构建同场景主/客固定窗口帧表已采样、可复算。依据r20真实role/场景/相机/帧范围、完整3120行与独立复核；预热120后取3000。
- [ ] M2 每帧heap、gc0/1/2与Update/LateUpdate/render段账有据，残差按实标注。仍缺完整段级heap锚点，现有量具只能报告净used heap及局部残差。
- [x] M3 至少一条长帧→段→调用点证据链成立，或明确无法归因的工具缺口。仅后者已满足；恢复六方法未解释本轮长帧，产品具体调用点及真实分配栈仍缺。
- [ ] M4 证据指向的单点修复完成同法复测与可见行为回归。无产品改动，不勾。

## 基线与候选

- 自有分支 `fix/695-client-stutter`，开放PR [#698](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/698)，关联 [#695](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/695)。运行时工作区HEAD为 `005efe09`；当时tests增量尚未提交，该字段不是tests内容身份认证。
- 跑前main `35f8c27c`，收尾fetch为 `2f53fc14`；后者只新增他票文档，核当前src与本票私有155产品参照无差异。`src/EtgMultiplayerProtocol.cs` Revision=155，未替换正式插件。
- 产品输入 `%TEMP%/etgm695-build-20261107-84ae775d-c9be5d38/EtgMultiplayerMod.dll`；完整产品397源/18引用/63PNG的已完成私有编译仍保留。旧发行151日志不是155改前基线。
- r20原生bundle为 `%TEMP%/etgm695-pair-bundle-20261107-r20-84ae775d`；r21/r22均用r21同一bundle。最终r23只消除单行碰撞wrapper并重新私有编译；原生r20–r22对应带wrapper版本，不声称最终r23已原生复跑。
- 最终源码候选通过本次Git提交/PR辨认，不新增SHA256、逐字节或patch身份回执。安全检查/分支推送与main同步分开；本票不推main、不合并、不发Release、不关票。

## 首层固定测量合同

独占目录 `build/issue695-pair-floor1-20261107-r20-84ae775d`，后续r21/r22均另建目录；每轮启动前实查无他人EtG，只管理当轮A/B与采集helper。曾遇他票游戏时只读命令行核归属，等其自然退出，未控制或读取其游戏日志。

- A正常产品autohost、B实际UDP loopback连接；不是Steam P2P。原生菜单选 `PlayerRogue`（实际identity=Pilot），双方正常走前厅入口，由产品集合/楼层交易进入首层；不Warp、强门、spawn原生AI、改血、免伤、减弹幕/特效/同步频率。
- 首层真实sessionStarted、NativeFloorReady及各端floor1成立，截图完成/drain后双端Barrier；测量边界重新设置60fps/vSync0。此前Awake的vSync0确被原生改成1，不能仅凭启动配置宣称目标生效。
- 固定 `tt_castle` / `Gungeon Entrance`，玩家 `(174.5,21,21.5)`、原生相机 `(175.25,21.625,-10)`、size=8.4375、health=3、960×540、默认D3D；两端起止实际JSON一致。边界快照不证明逐帧全部属性不变；原生静止无输入、无场景驱动及各端无loading提供限定场景证据。
- 每端记录连续3120帧，排除前120后取3000，不选Top20、不补帧、不缩分母。mean算术平均，p50/p95/p99为排序第ceil(q*n)项；严格>50、>100。每端实际first/last与表行逐一绑定。
- `frame-times.tsv`用相邻probe Late入口ticks；恢复表用稍后的相邻recovery Late mark。两表同frame不等于同一时钟区间，小差值来自边界不同，不是3000/3120导致。归因必须使用真实ticks，不能硬拼标签。
- r20 recovery开启、phase关闭；r21 recovery和phase开启；r22只关recovery，保持phase和同一bundle/场景/帧率/帧数。r21/r22为独立启动的观察器配置对照，不是同进程配对因果试验，不能归为产品改善。

## 本轮帧表

以下统一来自 `tools/analyze_frame_timing_pair.py` 对实际 `frame-times.tsv` 的3000帧复算；与recovery表的小差值不混用。三代GC分别报告，不相加；heap是有符号净used变化，不是申请字节。

|窗口/角色|mean ms|p50|p95|p99|max|>50/>100|gc0/1/2|
|---|---:|---:|---:|---:|---:|---|---|
|r20 主机A|16.587542|16.592|19.073|21.010|91.607|1/0|1/1/1|
|r20 客机B|16.591020|16.580|18.018|24.177|90.332|1/0|1/1/1|
|r21 主机A|16.587363|16.574|19.130|20.899|90.191|1/0|1/1/1|
|r21 客机B|16.596298|16.579|18.094|24.381|80.910|1/0|1/1/1|
|r22 主机A|16.605957|16.570|19.242|21.009|77.338|2/0|2/2/2|
|r22 客机B|16.589279|16.575|18.088|24.377|90.063|1/0|1/1/1|

r20 A实际7425..10544、B5386..8505，各3120完整行、loading0；A净heap +42,881,024B、B +19,607,552B，容量各自不变。仅r20的局部长帧A8378净heap -125,902,848B、B6869 -120,668,160B且三代各1，均为frame-times相邻行差；recovery边界的B值另为-120,672,256B，不混用。这只支持同区间GC/回收，不证明谁制造了累计分配。r20/r21的recovery closed、dropped/offThread/activeSpan均0；r21/r22 phase closed、4patch/0failed、drop0。每轮拥有者终结无failure。

## 长帧归因到了哪里

1. **恢复保存候选未解释长帧**：r20 B在3000帧内TickClientRecovery入口3000，Persist/Capture/Encode各97；Capture mean3.7682ms、Persist3.8093ms；Write/Pack=0（变化比较成功no-op不等写盘）。90ms长帧恢复根span只有约0.0004ms，无Persist/Capture/write。局部捕获仍约每0.5s发生，当前只是成本观察，不据此猜缓存、线程或降低保存频率。
2. **量具写表区间实测遇GC**：r21 B frame6498的recovery wall80.918ms，前一Late observer writer区间74.4454ms，gc0/1/2各1，observer区间净heap -120,692,736B；恢复根span0.0003ms、没有保存子调用。phase同窗probeLate74.513ms、mod1.193ms。`RealPlayRecoveryTrace.MarkLate/DrainSpans`拼接字符串写表有实际观察成本，writer区间不是全部Harmony成本，不能把扣observer后的帧时间当产品改善。
3. **关量具不消除长帧**：r22 B仍90.063ms，phase modUpdate74.395ms、probeLate0.059ms；frame-times该帧三代GC各1/净heap -121,692,160B。phase旧GC列在该行是0，说明其GC端点语义不足，不能用它否掉frame-times真实回收。A两长帧则落在render/present及其它区间。结论仅 `OBSERVED(GC长帧可落不同执行段)`，产品具体分配调用点仍 `UNCOVERED`，不宣布ENV是主因。
4. **完整堆账缺口保持**：phase只有Late单点heap和插件Update差，缺完整Update/Late/render的heap/三代锚点。旧FrameLedger只覆盖插件Update后至Late的部分账，含Time.unscaledTime/realtime/Stopwatch混时钟排序、负值截零与字段错位，不能直接接入冒充闭合。本轮不修无关旧ledger，不新增第三套重型量具。

## 入口修正与旧失败

本轮只改tests/tool，不改src：新增FrameTimingPair/lightRecording、预编译窗口输入、真实起止扁平收据；普通Run/PassiveClient原分支保留。碰撞导航复用已有FullRun的ContainsPixel、玩家实际碰撞宽及原生ghost例外，只在frameTimingPair分流；普通CombatMoveTo分支不改。phase复用默认关闭现有量具，仅pair按ETGM_PHASE_TRACE启用；结束解绑回调/关闭，不默认开启。

|窗口|原结论（保留）|有限原因|
|---|---|---|
|r15|FAIL，入口60s超时，无固定窗口|漏挂碰撞，A卡前厅NPC旁|
|r16|FAIL，入口60s超时，无固定窗口|简易障碍AABB把整片Facewalls禁行|
|r17|FAIL，入口60s超时，无固定窗口|未经证明的y26直线走位反复回退，不沿用|
|r18|FAIL，入口60s超时，无固定窗口|只排墙AABB仍被真实墙角困住|
|r19|FAIL；已进首层/各3120行|JsonUtility未输出嵌套start/end；runner真实拒绝，不补造状态|
|r20/r21/r22|RECORDED，非产品PASS|完整固定窗；原生/观察器/独立启动边界如上|

r10/r11单B烟测FAIL、r12全nonclient启动黑屏RECORDED，以及前轮151/S0/构建阻塞原结论均保留在不可变Git `005efe09:docs/current/issue695-client-stutter-20261107.md`；此页替换为当前摘要，不改旧证据、不复制另一套历史。151脱敏结果仍见 `issue695-real151-summary.json`，仅来源于用户指定今日日志，不能代155同场景数据。

## 验证与复算

- 最终r23：pair16项实际AST+13源码契约、passive24+20、预编译输入9、builder23静态+10 PlanOnly/输入控制；8个新固定窗合成测试、17个恢复分析与9个151分析用例通过。缺产品输入负例的FAIL是被测拒绝，不是成功编译。
- 仅指定 `tools/build_review_candidate.ps1` 做PlanOnly→Probe完整私有编译：141源/19引用/0资源，exit0/0错/160警告，EXITED/drained、scratch DELETED。最终r23直接绑定已有碰撞回调无多余wrapper；静态语义一致，但没有重跑原生。
- 独立审查核r20完整role/场景/帧表，准许仅M1；核r21 phase时序与完整3120行、r21/r22实际观察器配置。曾误报单窗口/尺寸/帧分母、基于中途未完成快照的结论已撤回，不作为产品缺陷或验收。独立静态不代替实际测量，量具开关与不同时间启动不能混为因果改善。
- 轻量可复算结果见 `issue695-pair-recording-20261107.json`，原始帧/span/phase/截图仅本地。新分析器对实际r20/r21/r22均OBSERVED；r15–r19缺正常收据仍拒绝。

```powershell
python -I -B -X utf8 tools/analyze_frame_timing_pair.py '<本轮完整pair目录>' --output '<新轻量结果.json>'
python -I -B -X utf8 tools/analyze_recovery_trace.py '<实际B目录>' --client-state client --start-frame <firstFrame> --end-frame <lastFrame> --warmup 120 --frames 3000 --output '<新恢复结果.json>'
```

## 清理与下一步

本轮拟清r15–r22 runtime inputs/BepInEx/测试save/helper、r16–r19被替代bundle与新pair复制测试副本；保r20/r21/r23 active/reference bundle、产品和最小帧/phase/span/图像/失败结果。**整条清理命令在进程创建前被策略拒绝**，其中核验、复制源证据和删除均未执行；拟清对象暂留 `BLOCKED(cleanup-policy)`，未重试/换工具。此前拒绝路径也不碰。私有构建scratch由指定入口已经删除，不把其他副本声称已清。未触碰他人目录、正式插件/资源/存档配置或local/.codegraph。

下一步不是继续猜优化：在保持内容不变的真实战斗/产品复制体负载下采固定窗，最小补缺少的段级heap/GC锚点及产品长帧调用实例证据；恢复诊断关态作性能基线，重诊断另记观察成本。未得到唯一被测成因前不修改保存/缓存/线程/同步结构。原卡顿定位与修复目标尚未完成。
