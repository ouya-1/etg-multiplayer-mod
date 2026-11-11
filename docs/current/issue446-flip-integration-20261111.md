# #446 同伴源翻转主线整合

## 候选与范围

- 基线PR735 main `91af62074bd57a79429c68f41e834253be8cbf51`，原PR447 `c1aebfa9a108b2b25900098e9cdb7678f0453f5e`。
- 冻结受检候选 `8ddb87f8645f3717692b02b7c563180d354044b9`，C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。
- 产品唯一差异为删除DriveCompanionFollower按direction.x覆写proxy.flip的六行。位置推进、源clip/frame/FlagFlip、ApplyFrame早退前写sprite.FlipX、orbital/hover及协议241/0.241.0不变。不修O-R1轨迹/#251。
- Roster双保knight与绿火/眩晕/晶体/鲁特；重复CrystalText保main实现，保共享CompanionOwner。没有丢旧探针。
- 模型补MonoBehaviour、默认null幼龙身份、无CompanionController的GetComponent、实际Lute FieldInfo及timer。仅类型绑定所需的VFX资源/Spawn/Destroy/附件端口抛NotSupported，误走即失败，不假测鲁特；实际CompanionMotion已在完整CompanionsWire，不复制算法。原147行为断言保留。
- 当前进度：已勾 **4/4（本轮 +0）**。保已有验收和历史失败；本轮不实机，源码合入后按用户要求行政关闭。旧原生记录不作为本轮重新认证，源样本保持不等于实时同Tick方向。

## 实际检查

独立执行方在冻结C运行 `C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_446.ps1` 一次，外限600000ms。所有PS入口使用指定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -File`，工作目录C。T=`C:\Users\17559\AppData\Local\Temp`。

| 检查 | 实际入口与参数 | 限时ms | 结果 |
|---|---|---:|---|
| 产品 | `C\tools\build_review_candidate.ps1 -RetainCandidate -OutputDirectory T\etgm-446-build-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；430源/63PNG/18引用，compile0、诊断0、73警告 |
| 翻转 | `C\tests\test_companion_source_flip.ps1 -OutputDirectory T\etgm-446-flip-20261111-r1` | 120000 | 顶层0、compile0/test0、147/0，failedCases空 |
| 鲁特回归 | `C\tests\test_companion_lute_buff.ps1 -OutputDirectory T\etgm-446-lute-20261111-r1` | 120000 | 顶层0、compile0/test0、45/0，本轮实际重跑，不沿用#448 |
| 探针 | `C\tools\build_review_candidate.ps1 -Target Probe -ProductPath T\etgm-446-build-20261111-r1\EtgMultiplayerMod.dll -OutputDirectory T\etgm-446-probe-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；144源/0资源/19引用，compile0、诊断0、161警告；只编未运行 |

前后 `git -C C diff --check` 各一次、限120000ms、exit0；全部检查各一次，无超时，HEAD前后8ddb87f8/pending空。主控另核已提交 `git diff 91af6207 8ddb87f8 -- src` 仅六行删除，工作区src/tests diff及porcelain空，候选不是HEAD叠未提交差异。

精确参数/开始时刻/退出码/原stdout与stderr在 `T\etgm-triage-20261110\checks-446-r1\checks.json` 及同根 `product/flip/lute/probe/diffcheck-before/diffcheck-after.log`；四独占输出各保result.json。旧baseline147/9、资源9/0、原生窗口及主菜单失败未重跑/改写。角标未再跑，版本源码本轮未变。

## 独立核验与边界

- 产品独立6调用/1源：原覆写可将源false在本地向左追赶时改true；删后保最后收到的FlipX。ApplyFrame仍先写FlipX后同frame早退，位置/帧推进不变；orbital/hover独立分派，lastFacingX没有源码读取消费者。静态依据亲读旧源和主控精确已提交删除回执，不冒称核验方执行Git。
- 测试独立5调用/3源确认兼容表面不伪造Lute覆盖；完整Wire提供CompanionMotion由主控声明转交与核验方亲读编译入口支持，原“需要另helper源”疑点反驳。执行由独立执行方产生并交核验方，未形成需修具体缺陷；不是整体无bug保证。
- Flip模型的资源、构建、锚点、可见/退休边界是假对象；鲁特单独45项也不是Unity/网络/像素验收。未执行游戏方法、探针、Steam、WINDOW、部署或发行，N/T不适用。

## 清理

产品/探针入口清scratch，探针不留DLL；Flip/Lute入口自清EXE与提取源。结束后再核三输出绝对路径、祖先/后代重解析点、所有权、result依赖及活消费者，已无生成源/程序集可退役；原结果/日志及当前full DLL保留。旧拒绝范围和local不动。每个出站祖先正常安全检查，不提交生成二进制或用户WIP。
