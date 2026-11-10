# #434 晶体主线整合

基线`0dbc6188`，原PR435 `510f84a7`，实际检查候选`1d742dae`。合入Freeze/Cheese实际晶体实例与Attached/Debris/Gone生命周期，0xDE使用Event/ReliableNoNagle，协议/角标统一**236 / 0.236.0**。保留绿火0x40、星环0x20和0xFD增援接线，不改变冻结/奶酪伤害与原生随机选择。

## 合并范围

- 保原SpawnVFX调用参数与返回，EffectTick后捕获原实例；DestroyCrystals后继续采同一Debris，不让客机重随机或重做冻结/伤害。
- Mod安装、tick、公共清理、准入与客户端分派；World楼层允许表、Session重绑/换wire清理、transport policy登记均保留。
- roster纯追加274行晶体选项和采样，原green/stun/unjam保留。复用main唯一CrystalText，保新增CrystalField；本轮不编译/运行原生probe。
- 两处产品测试及一处API编译桩由固定162改用真实WireProtocol.Revision，保Revision-1拒绝负例；不把旧162自洽模型当236覆盖。

## 实际检查

独立执行在clean `1d742dae`完成，前后Git确认候选不变、暂存/未暂存/未跟踪为空。C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，TEMP=`C:/Users/17559/AppData/Local/Temp`。指定PowerShell 7、`-NoProfile -NonInteractive -WorkingDirectory C`；以下路径相对C，各项一次，无超时。

| 命令 | timeout / exit | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-434-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 424源、63资源、18引用；0错误73警告，完整产品编译 |
| `tests/test_status_crystals_product.ps1 -OutputDirectory TEMP/etgm-434-product-20261111-r1` | 120000ms / 0 | 模型compile0/test0，60/0；真实API compile0；Cecil只读4项 |
| `python -I -B -X utf8 tests/test_status_crystals_static.py` | 120000ms / 0 | 7/0，源码合同 |
| `tests/test_opcode_reachability.ps1 -SourceDirectory C/src -Detailed` | 120000ms / 0 | 184可达/0不可达，0xDE Event/ReliableNoNagle；183分类/1未分类、88登记差异，不是全表零差异 |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-434-badge-20261111-r1` | 120000ms / 0 | 42/0，画面未验 |

模型编译完整Crystals、CrystalsWire、Protocol、ReliableStream，Unity/Harmony边界是假对象；具体姿态/资源/身份/去重/终态/缺宿主/重连clear/畸形包/分片断言通过。真实API阶段只做符号编译，Cecil只读两族EffectTick的SpawnVFX形状与DestroyCrystals中Trigger先于Clear。产品runner自身`fullCandidateBuild=false`，完整编译来自独立第一项；两者不混写。

## 独立静态与边界

两个独立只读核验分别审产品链和测试/合并，未确认需要修复的具体缺陷。有限确认原调用保留、固定instance/递增sequence、Attached局部与Debris世界姿态、Gone清理、版本与合并保留；不把“未发现”写成整体无缺陷证明。

模型Receive人为串Validate/Handle，不证明真实Mod接包；假Harmony记录Patch及合成IL不是Unity安装。引擎桩空EffectTick/DestroyCrystals、手动脱附/触发、简化父变换不等真实引擎。API桩返回-1/false只用于编译。两条“不改native spawn”模型文案只检查hostCount=0，不能单独证明原生调用保留；该有限结论另靠源审。实际资源组件集合、本版真实Harmony实装、画面及网络未重验。

## 票面与清理

#434本来已经关闭且**5/5**：保[冻结R1](issue434-crystal-r1-native-20261106.md)、[奶酪R2](issue434-crystal-r2-native-20261106.md)的历史证据及旧失败。本轮仅原PR435主线整合，正文**当前进度：已勾 5/5（本轮 +0）**，不重新验收、不追加条件。未实机、未用WINDOW，N/T不适用；未部署或发行。

原主日志`C/build/issue434-{build,product,static,opcode,badge}-r1.log`和TEMP结果保留。完成后已核绝对路径、祖先/子项重解析、所有权、进程与用途，删除本轮模型EXE/API DLL，保原编译/测试日志和result。当前完整候选及必要前基线暂留；local、旧拒绝根、正式插件/资源/存档配置及他人WIP未动。
