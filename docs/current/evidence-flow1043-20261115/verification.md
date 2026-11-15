# #1043 隐藏入口验证

基线`a37bb35c`，产品`90d560f5`，首轮夹具`cc3d869c`、最终夹具`7edc5c94`；修复PR1045。合并武器PR1044得到`170ad9ed`，沿用其compat290、host14保持；本票无协议变化。未发行/部署/游戏，未用WINDOW，N/T不适用。#413原落坑复活3/6、历史失败与缺证保持。

PR1045已合入`1a9110d1`，Issue1043按4/4源码/离线关闭，明确源码已合入、实机未验。

## 范围与方法

Hell两个外层触发前缀拒联机客机普通入口，Cryo放行；Secret飞行/直接交互前缀拒客机直载，保Enter/Remain/Exit的原生Cryo流程；Fall转译过滤目标字段的两次读取，包含内部写入的tt_nakatomi，保midgamesave。没有取消整个Fall，也不修改普通伤害、同层房间转移或救援。删除“保存退出尚未裁定”的过期注释，已有离开会话/清理逻辑保持。

独立产品审查核原版PitRespawn、Boss导演和Cryo调用链，未发现新增阻断。同层TargetPitfallRoom/cell目标未被改动；直升机客机已有专用演出回放，不启动原版写tt_forge的导演。测试使用真实Harmony DLL，抽取完整产品安装器及原版触发、抓取、Cryo协程和Fall重新编译，执行真正前缀/转译。

## 执行记录

| TEMP直属输出 | 结果 | 证据边界 |
|---|---|---|
| `etgm-flow1043-full-r1` | 493源、0错误、102警告，工具/编译器退出0 | 当时HEAD为a37bb但含未提交产品两文件，非纯基线构建；后提交为90d560f5 |
| `etgm-flow1043-full-r2` | 493源、0错误、102警告，工具/编译器退出0 | 最终组合170ad9ed，含武器PR1044，沿用compat290 |
| `etgm-flow1043-entry-r1` | 编译0、测试0，252项0失败 | 原版方法/Harmony执行，非真实Unity触发 |
| `etgm-flow1043-entry-r2` | 编译0、测试0，260项0失败 | 补Cryo入口组合，按原生语义比较无目标空值 |

首轮10个负控均编译0、test exit1、runner exit0（识别预期业务拒绝），保原业务FAIL：missing-hell-entered、missing-hell-frame、missing-secret-flight、missing-secret-interact、missing-fall-transpiler、hell-cryo-blocked、pit-cryo-filtered、pit-first-read-only、pit-last-read-only、whole-fall-blocked。

静态审查追加client Cryo开启后先Flight/Interact再Remain组合，防止飞行先锁m_isLoading而堵保存退出。首轮missing-fall-transpiler/pit-first-read-only首个失败只比较了null和空字符串，不能作为危险跨层目标未过滤的证据；已修空值等价预期，旧结果保留。最终三个相关负控均编译0、test exit1、runner exit0：secret-cryo-allowed在错误直载断言失败；另两项都在真实`client/tt_sewer`的peer lock/cache/UI组合断言失败，非空值形式差异，不声称每个子条件均单独失败。

独立产品及最终夹具静态复核无新增阻断；确认完整Fall抽取、两读取的实际Harmony插入、内部Nakatomi与Cryo组合覆盖，保下述替身边界。4/4只限定源码/离线，不等于实机验收。

## 未覆盖与清理

仅抽取InstallFloorHooks中的本安装调用，不执行完整插件启动。Unity组件/碰撞、协程时间、loader、保存、base.Fall及FallDownCR/PitRespawn伤害/同层转移均为替身。测试中的0.5伤害与换房断言只证明真实Fall留下的缓存如何被替身消费；实际伤害、回坑、cell目标移动和Steam属于未实机边界，不宣称执行通过。

runner核TEMP绝对路径/祖先与重解析点、所有权和活跃消费者，结束清生成源码、复制依赖及EXE，完整编译清DLL/RSP；保轻量日志/result。活跃工作树保留为输入，不触碰local、正式插件、资源、存档/配置或.codegraph。
