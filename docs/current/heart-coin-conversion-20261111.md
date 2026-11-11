# 满血红心转金币

2026-11-11，refs #766，基线5679a338。网络路径原本直接绕过HealthPickup.PrePickupLogic，满血联动既不允许认领，普通Pickup也不产币。

修复同时改资格与获授：正常非换血甲满血联动红心允许认领；applyingPickupGrant作用域内调用原生OnTrigger→PrePickupLogic，复用原版半心3–6/整心5–11随机范围、音效及清理。转换后返回，不再普通Pickup；已有对象和客机重建对象都共用此路径。

独立静态反驳及候选复核确认：碰触前缀在grant作用域放行，既有SpawnCurrency深度与Coin观察不因grant阻断。此为源码链确认，不是实际金币同步/钱包入账验收。

## 验证

由主会话执行，非独立checker；PowerShell7 -NoProfile，每命令120000ms。

- `tests/test_heart_coin_conversion.ps1 -NativeDirectory <main>/decompiled -OutputDirectory <TEMP>/etgm-coin-review-1aec/heart-r1/current`：编译0、运行0、14/0。
- 同夹具加 `-SourceDirectory <main>/src` 到 `.../before`：WorldLoot对基线diff为空，编译0、运行1、14/9，准确检出半/整心及重建路径；不是9个独立缺陷。
- `tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory .../full -CompileTimeoutSeconds 120`：442源0错误73警告。

测试提取2个产品方法及2个原生碰触方法。RNG、SpawnCurrency、Unity对象与ApplyPickupState为桩；未执行Harmony、真实币同步、钱包收入。普通受伤路径仅验证调用Pickup，不证明真实治疗量。

独立静态代理读到实现和三个result文件，未核run.log计数；14/0与14/9来源是主会话命令输出。独立执行角色因wf-checker旧强制哈希要求冲突仍BLOCKED。未实机、未部署、未发行；未用WINDOW。

## 最新主线组合

基线`be9410e9`（PR775），当前`6932e48c`正常merge#766/#769，产品无冲突、仅短状态冲突，协议251不变。未纳入PARTIAL #751。独立未编辑Sonnet执行固定`%TEMP%/etgm-triage-20261110/scripts/check_integrated_heart_meta.ps1 -ExpectedCommit 6932e48cd8277ac5623175f65d81eb55e8f6d9ef -BaselineCommit be9410e997900c39181f6664e1b45805cec66655`，指定PS7 `-NoProfile -NonInteractive`、外层600000ms，一次exit0。

full180000ms/compile150s，**443源/63PNG/18refs、0错误73警告**；heart current/before各120000ms，同当前fixture切真实2产品+2原生方法，current compile0/run0、14/0；before compile0/run1、14/9，均正常HEART-COINS终点。真实SpawnCurrency/RNG/Unity/钱包为桩，普通治疗仅调用边界；不声称真实币同步或Harmony。

本轮raw/命令/清理：`%TEMP%/etgm-triage-20261110/integrated-heart-meta-r1/{checks.json,product.log,heart-current.log,heart-before.log,cleanup.json}`；full `%TEMP%/etgm-integrated-heart-meta-build-r1/result.json`与保留DLL；heart `%TEMP%/etgm-heart-meta-heart-{current,before}-r1/{result.json,run.log}`。六个必要baseline源码由main从接受Git基线导出，main全文no-index核WorldLoot唯两修复hunk、Currency唯meta半径，其余4源空diff；这是main执行交接，非checker或verifier亲跑。生成8个CS/EXE在owner/reparse/consumer核后精确清，baseline验收后退役需重建。

独立Opus11calls/4源限定confirmed：配套资格/grant内原生OnTrigger后return、普通路径保留，以及当前三产品hunk/四raw结果和full回执。baseline来源main Gitshow/no-index交接，未独立亲跑；cleanup仅执行者报告未盘点，不当清理独立通过。旧checker BLOCKED和旧main来源不改写；原3/3（本轮+0），未实机/部署/发行/WINDOW。
