# #432 绿火共存整合

基线`25512aac`，原PR433 `17fd6102`，候选`be7b1469`。原绿火0x20与已合入星环冲突，保留stun=0x20，green迁到**0x40**，统一协议/角标**235 / 0.235.0**。OtherTint先判，后分别OR两个表现位；既有星环采集/跟随/创建/清理/prefix、染色与flash及flags传输没有改动。

原绿火实现保留：从Gun722取效果参数、普通红火解析不误用绿定义、当前flags驱动红绿活动、各色独立火星/火苗余数与停止、原生manual ground范围。普通红源无Goop的旧边界不在本票扩大；不重复ApplyEffect/伤害/点火。

## 实际检查

独立执行使用指定PowerShell 7 `-NoProfile -NonInteractive`，C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，clean `be7b1469`。以下命令路径相对C，每项实际一次、无超时。

| 命令 | timeout / 顶层exit | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-432-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 422源63资源18引用，0错误73警告 |
| `tests/test_green_fire_presentation.ps1 -OutputDirectory TEMP/etgm-432-candidate-20261111-r1` | 120000ms / 0 | compile0/test0，32项通过 |
| 同入口，`-Mutation green-stun-bit-collision -ExpectRegression -OutputDirectory TEMP/etgm-432-collision-20261111-r1` | 120000ms / 0 | compile0/test1，32项中17失败，符合负控 |
| `tests/test_enemy_stun_vfx.ps1 -OutputDirectory TEMP/etgm-432-stun-20261111-r1` | 120000ms / 0 | compile0/test0，原48项星环回归通过 |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-432-badge-20261111-r1` | 120000ms / 0 | 42项，版本一致；画面未验 |

32项包含原27项与五条新增共存断言：实际flags0x70、纯green0x50不建环、同时存在、stun结束只退环、green结束保同一ring且停止火粒子请求。负控只把green0x40改回0x20，实际17项失败包括四条位值、分别终止、绿火产生/余数/错峰/停止/ground范围。执行方直接读取全部failedCases归因，不仅依赖runner的泛化ExpectRegression；该runner本身不锁精确失败集合的限制保留。

绿火五个真实产品方法/状态类/常量配假Unity边界运行；Despawn计数、Destroy空操作只证明调用和账本，不证明真实对象消失。旧stun夹具明确无green：GetEffect返回null、未配置ground返回null、意外722查询抛出；48通过不代替green分支验收。资源722的原生身份沿用原票历史证据，本轮未重读资源或实机。

## 独立核验与交付

独立源审确认位不重叠、otherTint顺序、原星环不改、两色独立余数/分别停止及原生范围公式；测试审确认具体断言不是恒真。原roster冲突双保留旧stun/unjam与新增green分支，不运行该历史探针，也不宣称协同入口旧失败已修。完整产品编译不覆盖原生probe程序集。

保持**3/5（本轮+0）**，合入后按最新用户口径关闭直接功能票及原PR入口。保[历史原生记录](issue432-green-fire-r1-native-20261106.md)的直接722活动/余数读数、协同入口与自然结束缺证；R1其余视觉/粒子判据及R2未补勾。未实机、未用WINDOW，N/T不适用；未部署或发行。

主日志`C/build/issue432-{build,candidate,collision,stun,badge}-r1.log`；三个模型TEMP目录只剩result.json，入口自清生成源/程序且主控盘点确认。保当前完整候选和轻量结果；未触碰local、旧拒绝根、正式插件/资源/存档配置或他人WIP。执行结果由独立执行方直接读后交接，静态方未代跑。
