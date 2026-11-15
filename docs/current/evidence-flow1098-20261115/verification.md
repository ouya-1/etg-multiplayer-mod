# #1098：幽灵恢复伤害保护预期

基线`5b3091eb`，产品`76537ab8`，最终验证`98f9d364`已融合NPC302和取消加入PR1095。PR1099；3/3仅本票源码/离线。主代理实现，Turing隔离编写共用completion夹具，Wegener执行，Parfit独立静核。未实机/部署/发行，未用WINDOW。

## 真实缺陷与修复

completion开始要求实际PreventAllDamage=true。旧Apply提前把预期nativeDamage改成保存的coopDamage（通常false）；新增ghost恢复段先运行ValidateCoopNative，实际保护到后面才写回，正常恢复就被拒绝。该链早于Clone新增资格代码，host checkpoint无journal receipt也失败。

删除提前赋值，向公共RestoreCoopPlayerNative传当前保护；恢复过程中保持true，尾部原计算按downed、保存保护及god mode统一写回。公共helper、普通救援、既有校验不变。原生PreventAllDamage为普通字段，材质/手/阴影/输入调用不隐式改变它。

## 实际执行

| 检查 | 结果 |
|---|---|
| 修前旧completion，#1085 r1 | 252项49失败，原JSON保留 |
| 最终completion | 主业务277项0失败，含新增保护30/0；五项独立合成观测仍oldAssertion=FAIL；整体PASS_OFFLINE_WITH_REPORTED_LIMITATIONS |
| old-damage-order负控 | 主业务277项62失败，compile0/test1/runner0；准确命中正常journal恢复的保护不一致；五项独立观测保留 |
| 最终完整编译 | 501源码/0错误/102警告，工具/编译退出0，无Retain，自清DELETED |

命令为`tests/test_recovery_completion.ps1 -OutputDirectory <全新TEMP>`，负控加`-NegativeControl old-damage-order`。没有运行Clone开关；此候选尚不包含Clone产品资格修复，不能代其验收。

旧252/49分解：8正常、24故障端点未到达、12退休端点未到达由保护顺序导致；另5项在普通字段/无退休回调的材质/动画/手部替身后强行递增epoch，要求每端点立即停止，超出实际组尾校验保证。旧结果不改；新run仍执行这五个原注入，且原立即停止断言均FAIL，不计主业务PASS：

| 注入点 | 实际继续调用 |
|---|---|
| down-collisions | body-reinitialize |
| down-flat-color | shadow |
| down-shader-flag | flat-color,shadow |
| down-animation-stop | input-state |
| revive-hand-render | shadow,input-state |

正负两轮五项均callbackReached=true、managedUnchanged=true、unpublished=true、replayed=false。observationFailures=0只表示这些额外约束无意外失败，不代表oldAssertion通过。没有添加公共guard、改生产校验或改stub让旧立即停止断言变绿。

## 范围与边界

完整执行Capture/Require/Apply/Publish completion、握手处理及共享RestoreCoopPlayerNative。覆盖journal/checkpoint、普通人/机器人/仅甲/已救起、保存保护/debug god/无旧coop owner；保护观测限于接入CompletionNative.Run的替身端点。成功不提前发布且重复ACK不重放，失败保留失败实例/不持久化/不重放。健康真实回调退休判据继续保留。

Unity身体/HealthHaver/材质/渲染/碰撞、准入、floor-ready、初次库存安装、传输和持久化是端点替身。保护字段前后故障注入不代表原生字段存在setter回调；最终字段前抛错的合成用例如实记录免伤仍在、输入已解除、租约失配，不据此增加理论防护。未插桩空端点、Unity内部、真实Steam/进程重启及全流程未验。Parfit已核产品/夹具及负控无本票阻断。

共用runner移除旧SHA/前后身份断言及默认local，使用PSHOME Roslyn。TEMP输出先核绝对路径/重解析点/所有权/活跃消费者，生成CS/EXE均清，保JSON/日志及无哈希位置元数据；旧失败留最小结果，活跃树及tracked local输入保。源码302，安装271与发行284未动。
