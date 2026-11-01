# #371 / #202 判据缺证分类与播放历史（2026-11-01）

## 范围与结论

从实时 main/origin `7239d986527e6f941ce70dfcbe8b5f3df2c874bd`（PR404）继续，只改 `tests/analyze_keybullet_visual.py` 与其回归测试。产品源码、协议、夹具、候选产品 DLL 和已结束双端窗口没有改变或重跑。

**接纳范围仅是判据工具的缺证分类，不是 Keybullet/Chance 形态材质验收。** 原两窗结果仍 `blocked / exit2 / errors30 / failures1146、85`，不覆盖；新判据复算变成 `failed / exit1 / errors0`，原语义失败及 11 条尾部失配全部保留。#371 保持 open，#202 清单未勾，无永久部署或 Release。

前一产品/尾段记录见 [黑化守卫与有限原生样本](issue371-keybullet-phantom-20261101.md)；本轮 [轻量身份](issue371-analyzer-evidence-20261101.json) 将原结果、执行、静态覆盖与实际应用分开。最终含说明修正/中文文档的候选另冻结核验，源 r3 身份不冒充最终提交。

## 判据边界

1. 只有三个字段**显式存在**且 `clip=- clipFrame=- playing=-` 才可能是启动缺证。本端同 `(guid, inst)` 在原始行序中此前必须既没有具名 clip，也没有已观测 `playing=1`；两种历史单调，`playing=0` 不复位。
2. A 另须 `formAdapter=keybullet` 且 state0/1/2。A state3、缺字段/非法 playing、具名播放后或已播放后未知仍全局 `blocked`。拒收细分保 `startupRejected`，原 `value-unknown:…:playing` 错误码不换名。
3. B 控制器仍被冻结，不用 B formState 认证相位。显式 pending 若命中同 GUID/相容真实 wire 的最近 A form3+playing1 样本、间隔 ≤500ms，就拒为 `b-pending-live-form3`；这是工具的保守搜索定义，**不是精确原生相位起止或可接受延迟证明**。
4. 启动行不删、不补0、不作合格相位样本。manifest 保原 source/ordinal/payload fields，完整身份另保在新诊断。稍后好行不能清空已有 errors 或洗掉坏行。
5. `wire=0` 合法。B `wire=-1` 是未绑定本端诊断，不将多个本地 inst 当共同实体冲突，也不借本地 inst 跨端配对/生成 matched。完整未绑定身份列于 `unboundClient`。内部 `_index` 仍含 -1 键；实际配对只用 A 非负真实 wire，不声称整张表已过滤 -1。
6. 额外未绑定行本身不单独降级；必须满足通用有效性门，缺真实对应样本记 missing 至少 partial，真实同 wire 多实例仍 blocked。只有 unknown B、没有真实对应不能 passed。
7. 连续相位 ≥2 样本、跨度 ≥100ms、alpha/height 容差与按时间首条配对/逐 B 坏行审查不降低。shadow、完整曲线、像素、正常战斗与四端不由本工具认证。

## 真实失败、修正与负控

| 范围 | 真实执行 | 处置与限制 |
| --- | --- | --- |
| r1 | 53 项，4 AssertionError、0 errors/skip；首门 exit1，后六门未跑 | B 两用例筛不存在的 tc2050；A 精确首行/字段形状错误；wire0 断言读取不存在的 manifest.fields.wire。原失败不改写。 |
| r2 | 新53/旧41绿；旧源同53有8 AssertionError；七门符合预期 | 只修四用例并加唯一 token 命中断言，analyzer 保 r1 字节。但 startup 静态 claim 被反驳，不接纳。 |
| r2 新反例 | control/A/B 三 CLI 各一次：均实际 passed/exit0；A/B 后未知被豁免 | 同正常实例先 tc100 playing1、clip未知，再 tc200 三连未知，前置到首具名行前。独立核验先局部成立/端到端 unverifiable；新增真实执行与不同 verifier 确认后，才判合成分析器缺陷。不是游戏产品缺陷。 |
| r3 | 新55/旧41绿；HEAD旧源同55有10 AssertionError；准确r2同55恰2新 AssertionError；八门符合预期 | 仅补每端每实例单调 playing_seen 与 A/B 两条新回归。负控 suite 仍 exit1，0 errors/skip；不把控制门通过改为原 suite 绿。 |

r1 manifest `5b372452ccd55a7934a614442946a8c5b4f8d17f52d813582639235a244470ce`，原执行 `30de82a2725b16071f8e3f2af972e27ed667455e0a702bfbc0d9f79c3e740db9`。

r2 manifest `38d40a4d50901ae75cf8832f551aa015ab82a683eb5d53c37fddd2279907d958`，原七门 `18bdf4c38fed7870d600d97360be7501a2ba02b05582212e30bf71d4e719c5b5`。反例输入 `6609dc1d641781ee65512f0fef9ec2ba03629c4beb884134e712e6aac4c28db0`、三 CLI 回执 `1436ba39c411bf504b99d19307886609b8a07cd95f15e7858ea82992a0597a4d`。

r3 manifest `a4ad0a0348bb54fd197ae2117f212391ee78010e98d7a14299b13c05fd34b2e6`，八门原回执 `401c0a499db2ff0ed13abf1a056028d8c61e423810e6fcdd5ffd0d77ba7482d6`。各门一次、120000ms，10:29:55→10:30:03；新55/旧41、两个负控、Git空白/仓库安全及两原gzip重算，无未执行门，候选/输入前后相同。

## 原窗口重算，原失败不洗白

每份完整原 gzip 只在内存读取，无解压源/另份大 stdout。r3 每窗保 28 条明确启动诊断和 8 条 B 未绑定诊断；原 30 errors 由限定分类移除后：

| 已结束观察窗 | 原结果（不变） | 新复算 | 原严格数组 |
| --- | --- | --- | --- |
| native-preimage-r1 | blocked/exit2/errors30/failures1146 | failed/exit1/errors0/failures1146 | failures/missing/cap/phases/pairs/shadowDiagnostic/groups 逐值相同 |
| native-fixed-r1 | blocked/exit2/errors30/failures85 | failed/exit1/errors0/failures85 | 同上，11 尾部失配不归零 |

两份新结果 source/currentdir 身份与原件不同，不能称完整文件逐字相同；严格数组相同是实际比较结论。尾段主机也退黑、同 TickCount 不是原子同时等既有分层仍保留，死亡终止相位、调用来源、逐包因果及可接受延迟尚未证明。

## 源身份、独立核验与应用

- r3 暂存 index tree：`0513f4e86bb128b81cf5286593c13dcb7d1ce4d2`。
- 原 Git binary patch SHA256：`55b43f4d83a76cf77525aea271871e54f378169c51f1d3602a22835cf6ef02a3`。
- analyzer：40,634 B / `4589ccf7ac027b089c78a354e8d51a15236b964d3852f9e74410f046854185e8`；test：40,871 B / `fd966c7c0efe9e1e4473fe9409bb13f1f05f643acbd3838638a141d7059b72da`。
- 独立 startup/pair 修复核验：`5135aaee5f19f6439874e0b6703fe12dbb4a3be0d9cb09d315e9c30ca6a13498`，8 Read/4文件，有限 confirmed。playing0 不复位/历史隔离有静态证明，不称两新测试动态覆盖所有排列。
- 未绑定身份核验：`34a30ab49bc9b8c99a8618c6ab4180ef6089251a2fa206fb9e171bea00cfbdff`，有限 confirmed，不代表整个工具正确。
- 真反例独立核验：`e185bfa62daa28c226ce6560c31a6068a21d9d70a0dd1cfd88188d9861f9e210`，依据精确输入/独立执行与固定脚本，非作者报告或53绿测。
- 原 binary 补丁即时复核后 `git apply --3way`，实际 3,574 tracked 磁盘/index/聚合同已测 r3，历史112 untracked未变。应用回执 `837ffb1f5df909784a116d04312e3c5e3e1c9fc3d5e4f89c2bfe8794f1128ddd`。

模块说明两处错误另独立确认：未绑定身份不在 manifest.payload，且额外未绑定不强制 partial；启动文案遗漏 playing1 历史。应用后仅更正 docstring，算法/test不再改。说明修正后 analyzer 40,956 B / `0e04fbf961796d45c233c268dddae1f9e4ff89ba7aa83472ba08dddf8306afc0`；最终候选需重新绑定并跑55回归/安全/文档门，不沿用旧 source SHA 冒充它通过。

## 每轮即时存储与退役

- r1 四轻量失败输出23,941 B保留，test-temp0B；失败不保整套临时副本。
- r2结束输出18,905,782 B，临时输入0B。分类核验结束后，两大重复新结果 **18,755,740→0 B**，回收18,755,740 B；check-r2剩150,042 B原执行/负控轻量结果。
- 31,732 B 退役计划保完整新分类明细、原30errors、严格数组 entries/SHA与原输入身份；严格数组全文仍在原 K 结果。独立逐原件字段门和CheckOnly各一次exit0；静态只条件式确认范围/保全，不认证NTFS排他/并发或全部消费者。
- 实际一次原生PS7退役回执 `5890de605c71437d0617f903e74a48ab1dcb3d1e2f46d570ae780369e6d7cd9f`；原K结果/gzip、r2轻量exec、反例输入与 r3 当前输入全部保留、未改历史manifest。旧r2完整新JSON原样回放退役，不删除后重跑旧检查冒成功。
- 反例三对输入/原结果271,427 B，仍供回归/独立核验；无临时运行源/解压缓存。
- r3结束输出18,930,804 B，test-temp0B；两新分类结果供最终边界核验，依赖结束后另限定退役，不因当前通过永久保留。
- 旧原生树170,107,048 B与SystemTemp旧残留/含local工作树仍 BLOCKED，不换方式删除。本轮未删除工作树，不改正式资源、插件、存档、配置或 `.codegraph`。

## 过程偏差与保留边界

准备代理返回的空工作树自动回收，种入门在intent/apply前拒绝exit1，未影响源码；改为活跃编辑者一次种入后直接编辑，失败原记录保留。r1/r2作者超调查预算、r2收尾引用失败，r3编辑者错误调用Bash后才用PS7完成种入，均披露，不称合规。说明 verifier 另有4额外搜索超指定4Read范围，只取有限结论，不借它扩正确性保证。

r3 checker八门原执行真实完成，但存储包装违反禁止Bash，首复合命令exit127且脚本已产原review；随后又重跑once守卫exit1。原review只作实际只读盘点，不记外层exit0，不删目录/换根重跑。反例checker外层ParserError和附加40字符patch身份/输入数误报也已撤回；身份以固定原binary SHA/真实回执为准。后续PASS不洗白这些过程失败。

本轮范围/失败在 #371 [评论10690](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371#issuecomment-10690)、[评论10691](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/371#issuecomment-10691) 已逐字回读。源/最终中文提交与PR/main实际同步另以收尾评论记录；当前文档不预填最终提交或接受后PASS。

## PR405 接纳后的实际收尾

上述“最终候选需另核”“r3 输出仍用于接受前核验”记录保留其当时状态，以下是随后实际完成的新证据，不改写原失败或原 manifest。

- 最终七路径 tree `5709866d44f3ffbb00a4ae0c8c3cf768dd4aac41`，最终四门各一次实际 exit0，新55项零失败/错误/跳过；原回执 `63917e6f8570e5551566320736124ee54345f2e1f035c01319f849dc2f72e95b`。原比较点未重新核 r3 源身份的历史子项仍 unverifiable；另一次准确当前源身份/说明外 AST/测试字节补核 `bc00cc7e2e62eb436c72311d2bbcdadf1d0b4c7e1a514b0bee615eb67fa02e30` 不回填过去时刻。
- 新预发布当前检查实际 exit0，全部3,576 tracked磁盘/index、原staged binary patch、七文件和冻结输入前后相同，回执 `b5364d427875587a2f3a2d9400565267b64c811d61fcf39470c4e3b5199ca141`。原11项纯控制回执报告passed，但没有捕获执行退出码，完整执行验收仍unverifiable，不重跑旧入口。
- [PR405](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/405) 已正常合并：source `4459c15f6ac98ed27130d814c7b163099608a297`，main `3b572c1e745cf2216402f768ff823730bd3d13b2`。唯一outgoing提交及实际merge安全检查均exit0；没有强推或force_merge，正文/目标仓库与分支逐项回读。
- 本地main安全快进后，实际HEAD=origin/main为上述merge；新接纳后核全部3,576 tracked与七deliverables/绑定输入前后字节相同，安全exit0，回执 `62fdfac593f307965f7a37dbf4e0b6985e2d6cc1ce725451096687d846160703`。快进复合命令末读未引号 `HEAD^{tree}` 有PS解析错误；之后只读引用核实际身份，未重复快进。两份代理别名转录含同call/uuid，主曾按名称误推重复执行，核原转录后撤回；不把名称当新的执行次数。

## 接纳后即时退役

两份r3重复重算JSON的接受前消费者用途已结束。准确计划 `ccc2319dc3260fa96f95a3dc6103f8fee578c686da03471e951b8194efd90cb0` 为31,562B，保完整新分类、原30errors、七严格数组entries/SHA和原输入身份。独立逐字段保真与指定PS7 CheckOnly各一次exit0；有限静态核验只确认这一准确计划的条件式范围/保全，不认证硬链接、排他句柄、并发原子性或所有消费者。

实际一次PS7退役 **18,755,740→0B**，回执 `fc05c07c1c0ec67b93f4102cf65ccd7960c60dc29f2ecb033ec6b6674dd62bb8`；check-r3剩175,064B必要原执行/负控证据，test-temp0B。与r2合计回收 **37,511,480B**。原K失败结果/完整gzip、当前源码、原执行和轻量分类身份保留；r3完整大输出回放退役，不再执行引用已删除输出的旧final-evidence/重算/once，也不修改历史manifest。旧runtime170,107,048B、SystemTemp及含local工作树保护仍BLOCKED，未换删除方式。

这次文档更新只记录已经发生的PR405接纳与清理；其自身提交/PR/main身份另以#371收尾评论实际回读，不预填。

## 后续产品工作

继续 #371 的实际终止相位/调用来源和影子/曲线/像素缺项、#213变形；#369 Spectre两槽FAIL、#370死亡/碎片和Boss #318/#332剩余轴按实时Issue推进。#21/#389暂缓，不恢复旧窗口、退役接纳检查、隔离研究或zcode。本判据合成回归与旧窗复算不能用于勾 #202 或关闭总票。
