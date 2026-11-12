# 普通神龛反馈

关联 #706 / 原PR708；当前基线 **PR817/main 0536c82e**，compat261/wire255。进度 **1/4（本轮 +0）**；当前隔离编辑，不把旧有限S1或正在编辑当完整验收。

## 当前范围

只人工移植五具普通神龛Blood、Cleanse、Companion、Junk、FallenAngel的真实Granted远端接受声与实例光效，保Glass/Ammo/Peace-YV、实际身体缓存、已有真verdict/消费完成、原成本/收益/资格/价格/复用。Companion实际IsJunkShrine、按Junk覆盖，不改标记或Classify优先。FallenAngel实际Damage在前、Curse在后，仅就地遍历statMods判任一Curse，Rules注释同步，不另改权限或玩法。

共享单Spawn几何门扩展，原Advanced emitter先accept、缺body只延期VFX，原Killer自然退休；不新增helper/guard/运输字段或寿命。原六Case迁移当前事务fixture，保此前172Case；sameghost/null真实缓存继续pending，normal clearcache/replacement才能完成。已有其它神龛隔离Case只调整合法新增标准反馈及分类音频位，不删除断言/Case或把已接受行为判失败。

## 检查与边界

当前受检`a6ad67ad`已正常融合原PR708，十路径468增20删。r1实际独立执行整体 **FAILED/outer1**：完整455源/63资源/18引用编译0、0诊断/100警告，六AST20/18/15/13/13/12零失败；事务compile0/test1、178项1FAIL，名`glass-spent-repeat-local-and-nonglass-are-silent`。负控未启动。产品窄改动静审confirmed，不抵消运行失败。两处夹具问题已独立确认：新增本地Granted Glass碎裂零预期错误；三种非成功判决使用非法Spent flags。仅fixture5增3删修为scenario2碎裂1及合法flags/IsStateShape正检查。保[首轮结果](evidence-standard706-20261112/r1/result.json)，旧失败不洗。

修后受检`fa47dba7`、工具`8789917d`，r2仅事务178/0及首次七负控；各compile0/test1/178summary，NoJunk/FirstStatOnly/WrongStandardOwner/NoStandardAccept/RepeatStandardAudio/NoAudioResume/GhostNoRetry失败数7/3/6/5/2/2/4，指定与其它真实FAIL保留。正/负共八命令各一次、outer0，完整结果在[r2](evidence-standard706-20261112/r2/result.json)。两hunk与完整raw独立限定confirmed（10calls/4source）；fixedscript机制/outerexit0/前后clean仅主控与执行者来源、七快照纯变异未静审，不扩大为全产品正确。无pending合法非成功只证明静音no-op，不扩为pending转换。完整编译/六AST源码与脚本输入相对r1空diff，限定复用，不称r2重跑；不新增产品guard。原3e6候选旧20项AST/33负控、PlanOnly、六Case只Parse，原基线首次失败和越令诊断不洗；旧被拒TEMP不读取/复制或续删。

原S2完整基线/离线与R1/R2缺证保，实机声音/像素/挂点/运动/自然退休仍未验；不部署/发行、无WINDOW。已经 **PR821** 合入并关闭#706及原PR708，**1/4（本轮+0）**，不关父表。原失败/有限静态与运行边界不因关闭改变。已核路径/owner/reparse/消费者/依赖后，退役r1未执行及r2已执行的14份五源码负控副本、九份重复模型compile/test日志及旧#810 DLL。保原result/controls.json与Git完整r1/r2原文，当前#706产品DLL（r1源码与r2相同）和前版#700 DLL；不称r1负控曾运行，退役路径后续须再生，local/旧保护拒绝未触。
