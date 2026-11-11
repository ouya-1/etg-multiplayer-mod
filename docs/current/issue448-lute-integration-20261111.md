# #448 鲁特增益标主线整合

## 候选与范围

- 基线main `b36ddf7d509bf8665e6e0e4e92beec64116dcb72`（PR734），原PR449 `f02cce02d46f2394da234284ec2288c922f97395`。
- 冻结受检候选 `58a4b90d621bf757794e97c02f589b892e7f77c2`，C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。
- 只补kind1普通同伴实际 `m_luteOverheadVfx` 存在性、0x9E/flag32变化提前发送及同资源建/退；不改AI、伤害、属性、O-R1轨迹或#251。报文长度和容量不变，协议241/0.241.0。
- 三处冲突按双保处理：Destroy保幼龙归Boss的 `babyAnimations` 门并清鲁特引用；Protocol保全部主线历史、不回退158；Roster保绿火/眩晕/黑化解除/晶体及鲁特采样。末尾方法冲突保两个完整方法，未丢闭括号。
- 模型只就近补 `UnityEngine.MonoBehaviour : Object` 空类型和默认null的 `BabyDragunIdentity` 两字段：完整Proxy类和真实ApplyRecord带入主线幼龙依赖。没有复制换体实现、删除真实提前return或改行为断言；模型不覆盖幼龙换体。
- 当前进度：已勾 **3/4（本轮 +0）**。保票面已有S1/S2/R1；R2根生灭及orbital的既有部分证据保留，换层/失锚/租约/丢包及精确pose仍缺证。源码合入即行政关闭，不补R2，也不将旧窗口重新认证为本轮结果。

## 本轮实际检查

独立执行方在冻结C运行主控 `C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_448.ps1` 一次（外限600000ms）。实际shell为 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive`，工作目录C。T=`C:\Users\17559\AppData\Local\Temp`。

| 检查 | 精确入口与关键参数（均为PS7 -File） | 限时ms | 结果 |
|---|---|---:|---|
| 产品 | `C\tools\build_review_candidate.ps1 -RetainCandidate -OutputDirectory T\etgm-448-build-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；430源/63PNG/18引用，实际compile0、诊断0、73警告 |
| 鲁特模型 | `C\tests\test_companion_lute_buff.ps1 -OutputDirectory T\etgm-448-lute-20261111-r1` | 120000 | 顶层0、compile0/test0，45/0、failedCases空 |
| 探针 | `C\tools\build_review_candidate.ps1 -Target Probe -ProductPath T\etgm-448-build-20261111-r1\EtgMultiplayerMod.dll -OutputDirectory T\etgm-448-probe-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；144源/0资源/19引用，实际compile0、诊断0、161警告；未运行 |
| 角标 | `C\tests\test_version_badge.ps1 -Root C -Out T\etgm-448-badge-20261111-r1` | 120000 | exit0，42模型/0失败、另5接线检查，版本0.241.0；视觉未验 |

前后 `git -C C diff --check` 各一次、限120000ms、exit0；四检查各一次、无超时。受检HEAD前后58a4b90d，pending为空。实际receipt及完整原stdout/stderr在 `T\etgm-triage-20261110\checks-448-r1\checks.json` 与同根 `product/lute/probe/badge/diffcheck-before/diffcheck-after.log`，四独占输出各保result.json。原日志不复制入Git。

模型真实抽取14方法、2类、当前常量及完整CompanionsWire，测试发送/codec/应用/建退/重复/隐藏/父链。ResourceCache、SpawnVFX、Unity存活/父链和资源构建为模型，不等真实Unity、网络、tk2d附属渲染或像素。只编译游戏引用，不执行游戏方法。未重跑旧baseline45/27、资源7/0或历史原生窗；旧45/3误红及后续历史结果不改写。

## 独立静态与边界

- 产品核验12调用/6源：仅actor准入flag32；实际源字段采样，Refresh先于Send且变化置timer0；消费保存位、单实例创建和撤位Destroy；创建时WorldCenter+1.25/父根/HeightOffGround .2/AttachRenderer与原生GameActor对应。普通根退休保幼龙门，协议/版本及0x9E形状一致。未形成具体需修缺陷，不是整体无bug保证。
- 测试依赖独立确认MonoBehaviour只需类型表面；BabyDragunIdentity默认null只表示本模型未换体。后者根据主控实际Read转交精确条件判定，不冒称核验方亲读全部候选。
- 执行receipt由独立执行方产生并交静态核验方；静态结果不计测试通过。完整调度、真实附属渲染/VFX生命周期、双端时序及R2剩余场景未验。本轮不实机、不用WINDOW，N/T不适用；不部署或发行。

## 清理与同步

产品/探针入口清scratch，探针不留DLL；鲁特入口自清提取源/EXE。角标复制源/脚本/EXE在核绝对路径、祖先/重解析点、所有权和无活消费者后清理，保原result/log。当前full DLL保为候选输入，不触碰旧拒绝范围、local、正式插件、资源或存档配置。出站全部祖先在推送前安全审查，原PR历史不全库暂存、不回退其他主线实现。
