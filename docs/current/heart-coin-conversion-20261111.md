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
