# 分立限定核验

2026-11-12，refs #868，候选基线6f8d344cea9d9e25156af6abebf403f3185a3958。编辑wf-editor/Sonnet、显式worktree；main非编辑者固定执行；三独立wf-verifier/Opus分别限定源码、旧夹具与原始结果、逐路径执行归属。静态结论不当测试执行或全产品通过。

## 首候选

原独立源核12calls/4sources，组合claim **refuted**：同拍成立，但历史枪mirror污染charge最新角迟滞状态，180→90带内反例使非零anchor.y翻转。原核亲读patch/build/r2结构result，未亲读raw。该结果不由后继成功改写。

## 修后产品 — limited confirmed

核验者 `verify-weapon868-fixed`，12calls/5sources，亲读完整候选patch、Mod/Session/Playout/Weapons及Primary测试。Mod 5407/5410–5427每draw清标志，同一shown选body/gun；Session541–552拒收仍在footer前，558–564/596–641先footer再Feed；Playout145–152同seq替换内容不改时刻，174–216离散同一state。Weapons1733–1855现有identity/resource/state/phase/operation门未后移；1875–1933同枪才用历史几何，两个镜像迟滞独立，placement成功后保存，charge仍latest实参；2433–2507初始化/retire保持。Primary109–144具名charge不是空断言。

明确残余：Weapons1889–1894/2358–2376/2241–2242 anchor仍parent历史gun object，world父位置/rotation仍受缓冲影响，不能声称全部VFX世界几何不变。UsesVfx=false不执行native spawn callbacks。

本核末三parallel raw响应无法绑定路径，**该核执行路径归属unverifiable**，没有据返回顺序判产品失败，也未超预算重读。下一独立窄核只解决归属，原本核限制不抹除。

## 旧夹具与结构执行 — limited confirmed

`verify-weapon868-evidence`，12calls/6sources，亲读patch/adapter/原两wrapper/HasPos/Room/Weapon fixtures。四旧fixture Check及原判据无删除/弱化；新增字段/FlagMetalSkin/无关cleanup stub不令房间/availability条件恒真；OVM ownerprefix NOTRUN。adapter61–80取原extraction、89原fixed define、90–96四compile/run缺一不通过。

亲读legacy-r2 haspos-run stdout49/0、room-run stdout290/0（Harmony stand-in）、fixed-r3 candidate-legacy-weapon stdout104/0；legacy-r2 result四子命令timeout30000/exit0/noTimeout；fullbuild-r2 resultC/src460/63PNG/18refs、compiler0/diag0/warnings100。只是结构级警告数，不冒全文警告。Monotonic14828/0+28/0仅main旧执行报告，未亲读raw；primary/charge由下一核。

**原wrapper static/mechanical diff、冻结值比较、接线、mutation门均未执行**，不只hash/旧140pin省略。旧legacy-r1编译5/11失败，行为NOTRUN保，不洗绿。

## 逐路径原文与退出码 — confirmed

`verify-weapon868-logpaths`，6次单独顺序Read、0源码、无parallel/替代缓存路径/命令执行。亲读fixed-r3 result.json各子命令及五raw：

- candidate-charge stdout 1/0，B True/-0.75→C True/-0.75，对应receipt88–97 exit0。
- baseline-charge stdout 1/0，同上述值，对应277–286 exit0。
- chargecontrol-charge stdout 1/1，B True/-0.75→C False/+0.75，对应317–326 exit1。
- candidate-primary stdout12/0，bodyA/gunA及bodyB/gunB、传送通过，对应68–75 exit0。
- baseline-primary stdout12/2，bodyA/gunB及传送失败，对应268–275 exit1。

三compile exit0/noTimeout，原基线10次git-show目标为6f8d，共享fixture路径相同；路径层归属confirmed，不从路径名冒fixture内容或算法独核。completefixture内容/单Weapons override的实现由main runner审查及产品核覆盖，路径核没读runner。native=false/raw均nativeSpawnCallbacks=NOTRUN。

## 来源与未验

上述执行者都是main非编辑者，不是verifier或editor。outer指定P7-NoProfile/NonInteractive-File/120000ms及exit0、candidate staged冻结/执行后未变/同基线3way交付为main Git来源。最终11项包括原样adapter，其内容与实际执行adapter通过git diff --no-index一致，原测试十项不变。核验者未亲读另存postchecks、不执行Git，不能称独立Git身份核验。

PARTIAL2/3：第二条完整接收/发射伤害缺证，不能由源码门未移动代整条通过。未执行SDK/完整Session dispatcher/原生owner/GunSoul/Superhot/伤害shot/VFXspawn/Wwise/pixels/Steam。没有实机、部署发行或WINDOW；全项目未完成。
