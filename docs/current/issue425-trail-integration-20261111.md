# #425 活弹停尾整合

基线`31b26507`，原PR426 `1e3ca690`，产品候选`5901a49b`；后续`d0f0014f`、`dfe45728`补离线编译集和夹具边界，`b4c86632`迁移收敛用例到真实运动切片，产品未改。协议/角标**237 / 0.237.0**。最终相关离线检查通过，历史失败及原生缺证保留。

## 产品与测试范围

- 主机读取实际isStopping及停止阶段lifeTime/emit；普通0x30和出生组统一52B记录、22条上限，满包1160B。offset48承载lifeTime，边界一次检查有限/非负值。
- 客机在sprite早退前应用停止事实，不重播一秒Stop；反射重写flags时保留12|0x30及已有lifetime。池退役/重借仍沿原生，未改Presentation/死亡路径。
- Motion模型旧64B分配改Header+Record并断言68B；独立BinaryWriter期望追加非零lifetime，按1/2/22条比较原字段和新字段。三个新增case检查停止相位至终点、旧序列不重启、非法寿命值拒绝及普通尾不覆盖。
- 现役Motion/Reflection/Birth入口移除旧哈希和清理字节统计，保输入路径、抽取、编译和行为断言。Birth复算明确case-results-only，失败返回exit1；旧结果不回写。

## 实际检查

执行使用指定PowerShell 7、`-NoProfile -NonInteractive -WorkingDirectory C`，C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，TEMP=`C:/Users/17559/AppData/Local/Temp`。各项各轮只运行一次，无超时；执行前后Git确认对应候选不变且clean。

首轮`5901a49b`：

| 命令（相对C） | timeout / exit | 实际结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-425-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 425源/63资源/18引用，0错误73警告 |
| `python -I -B -X utf8 tests/test_projectile_trail_stop_static.py -v` | 120000ms / 0 | 7项源码检查 |
| `tests/test_projectile_creation.ps1 -Out C/build/trail425-creation-r1 -Case all` | 120000ms / 0 | compile0/test0，39/0，保爆炸tail回归 |
| `tests/test_projectile_motion.ps1 -Out C/build/trail425-motion-r1 -Case all` | 120000ms / 1 | CS0246缺RemoteProjectileCollision，模型未执行 |
| `tests/test_projectile_reflection_authority.ps1 -Source C/src -Out C/build/trail425-reflection-r1` | 120000ms / 1 | 同一CS0246，模型未执行 |
| `tests/test_birth_group_policy.ps1 -Out C/build/trail425-birth-r1` | 120000ms / 0 | compile0/test0，29项逐项PASS，另六UNCOVERED |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-425-badge-20261111-r1` | 120000ms / 0 | 42/0，画面未验 |

二轮`d0f0014f`只补两个runner对真实RemoteProjectileCollision的抽取；仅重跑Motion/Reflection，命令同上但输出改`-r2`，各120000ms。两项仍compile1/checks0：Motion新增暴露Apply/CaptureMeduzi、TickMeduzi、TickRemoteProjectilePresentation、PerfArms及Scratch六个CS0103；Reflection缺两个Meduzi名字。r1→r2未减少失败检查，一轮无进展，旧失败保留。

三轮`dfe45728`只补两fixture共12行边界：模型没有Meduzi/presentation注册项，相关调用为空；PerfArms=false只测正常writer，意外scratch调用抛错。真实停尾逻辑和断言未改。仍只重跑两项，输出`-r3`，各120000ms：

- Motion：compile0/test0、25/0；三新增case均实际PASS：`trail-stop-capture-wire-and-terminal`、`trail-stop-lifetime-boundary-rejects-invalid-values`、`ordinary-trail-keeps-native-length-and-emission`。
- Reflection：compile0/test1，16项中1项失败：`authoritative-reflection-frame-converges: velocity: actual=10 expected=-15`。其余15项通过。
- 独立诊断否证“本次停尾产品回归”归因：此legacy夹具的TickRemoteProjectiles为空，只有state.velocity被改为-15，未建立位置历史和真实运动步骤，所以刚体10不变；不能直接改期望或硬拷速度造绿。将同名用例迁到真实Motion管线，提供收包位置-.75、步长.05、初速10，保-15/伤害/碰撞/缩放断言，并检查历史已入队、原生步进模型到目标。
- 四轮`b4c86632`只重跑Motion/Reflection（命令同上，输出`-r4`，各120000ms），顶层/compile/test均0，实际**26/0与15/0**。独立执行方完整读两份test.log，同名收敛与三个停尾case逐项PASS；两套合计41与迁移前相同，覆盖依据是断言保留而非只看总数。真实收包/运动源参与，但反射后样本仍为构造，不执行原生反射请求/裁决。
- r2→r3失败检查从两项减至一项，有进展；不把r1/r2/r3失败改写成通过。

## 已完成静态核验与保留边界

独立源审有限确认普通0x30/出生组/反射字段链；独立测试审确认新增断言非恒真、两次夹具补齐不绕过stopping/lifetime/emit，以及收敛用例迁移保留原断言。最终r4执行证据经交接有限接受，未确认本范围必改点；不代表整体正确性或原生验收。

Motion固定局部协议135、Creation固定140只证明对应切片内部行为，不代main237准入；角标另查。模型不验证Meduzi、已注册presentation view、PerfArms候选B、真实Unity物理/尾迹几何或网络时序。Birth入口不自动以cases数组强制覆盖，本轮由执行方逐项核29项PASS；B22–B27六UNCOVERED仍为seal/首次key接线、deadline提交、真实handler重复/先seal、prepare失败副作用和pool/renderer恢复，不被offline PASS抵消。

原R1/R2维持**当前进度：已勾 0/2（本轮 +0）**，合入后按用户要求关闭对应功能票，不补勾。未实机、未用WINDOW，N/T不适用；未部署发行。

原主日志`C/build/issue425-{build,static,creation,motion,reflection,birth,badge}-r1.log`及`issue425-{motion,reflection}-r2/r3/r4.log`；各`trail425-*-rN`保原result、compile/test日志与源跨度。四轮已结束生成源码/EXE由入口自清或主控核绝对路径、所有权、重解析、进程和用途后清除。当前产品DLL暂留；local、旧拒绝根、正式插件/资源/存档配置及他人WIP未动。
