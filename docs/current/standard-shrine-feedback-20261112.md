# 普通神龛反馈

关联 #706 / 原PR708；当前基线 **PR817/main 0536c82e**，compat261/wire255。进度 **1/4（本轮 +0）**；当前隔离编辑，不把旧有限S1或正在编辑当完整验收。

## 当前范围

只人工移植五具普通神龛Blood、Cleanse、Companion、Junk、FallenAngel的真实Granted远端接受声与实例光效，保Glass/Ammo/Peace-YV、实际身体缓存、已有真verdict/消费完成、原成本/收益/资格/价格/复用。Companion实际IsJunkShrine、按Junk覆盖，不改标记或Classify优先。FallenAngel实际Damage在前、Curse在后，仅就地遍历statMods判任一Curse，Rules注释同步，不另改权限或玩法。

共享单Spawn几何门扩展，原Advanced emitter先accept、缺body只延期VFX，原Killer自然退休；不新增helper/guard/运输字段或寿命。原六Case迁移当前事务fixture，保此前172Case；sameghost/null真实缓存继续pending，normal clearcache/replacement才能完成。已有其它神龛隔离Case只调整合法新增标准反馈及分类音频位，不删除断言/Case或把已接受行为判失败。

## 检查与边界

当前受检`a6ad67ad`已正常融合原PR708，十路径468增20删。r1实际独立执行整体 **FAILED/outer1**：完整455源/63资源/18引用编译0、0诊断/100警告，六AST20/18/15/13/13/12零失败；事务compile0/test1、178项1FAIL，名`glass-spent-repeat-local-and-nonglass-are-silent`。负控未启动。产品窄改动静审confirmed，不抵消运行失败；另有非法Spent flags使非成功包用例覆盖不足的raw疑点，独立反驳中。保[首轮结果](evidence-standard706-20261112/r1/result.json)，先核清夹具再限定复验，不机械重跑全部已绿套件。原3e6候选旧20项AST/33负控、PlanOnly、六Case只Parse，原基线首次失败和越令诊断不洗；旧被拒TEMP不读取/复制或续删。

原S2完整基线/离线与R1/R2缺证保，实机声音/像素/挂点/运动/自然退休仍未验；不部署/发行、无WINDOW。当前用户积压授权优先于旧票暂停口径，正常PR合入即关对应功能票与旧重复PR，1/4(+0)，不关父表。
