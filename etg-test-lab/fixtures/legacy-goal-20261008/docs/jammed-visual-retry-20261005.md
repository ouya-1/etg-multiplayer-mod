# Jammed外观恢复：候选修复

对应LOG1005-03，**尚无当前版本实机验收**。用户参考链接`https://enterthegungeon.wiki.gg/wiki/The_Jammed`受访问挑战阻断，未读取正文，未将其作为已核验依据。

## 已证源码缺口

旧ApplyJammedMirror在精灵、材质或shader尚未就绪，或原生设置失败时，仍可能标记applied；相同敌人及相同Jammed值随后被直接跳过。实际方法离线反例为`FAIL: missing sprite remains pending`，证据`build/jammed-visual-20261005-011853-291-None`。这是可执行源码反例，不等于已证明用户截图那一刻的唯一根因。

当前实现以原生Jammed标记和实际材质共同确认应用，未成功则保留待恢复；按0.5秒复核已应用状态，能检测精灵／对象替换或材质漂移。原始shader在原生Become操作之前按实例和精灵归属保存，取消Jammed时恢复。自定义幻影shader保留，缺失和异常不伪装成功；纯外观重试不重复改变原生Jammed属性。未改变主机诅咒概率、权威状态或网络格式。

## 离线验证

`build/jammed-visual-20261005-013930-905-None`：29项通过。
同批8种变异从`013931-143-FalseSuccess`至`013932-186-NoTtl`，分别检验失败误提交、仅按值跳过、停止重试、跨实例shader基线污染、不恢复shader、未启用override、取消限频、未清过期条目，均匹配指定失败断言。

曾发现变异替换为空文本会改变else绑定，已改为保留控制结构并严格匹配目标错误；原先错误位置的失败不计有效检出。测试冻结实际产品方法，Unity／材质／原生属性由边界夹具替代，`nativeUnityExecution=false`。

源码SHA256：`src/EtgMultiplayerJammed.cs`为`33ABDB48633E4FD35F9F3449E7BBE991490E8550BA51C5283F9AB480F66C4DD3`。其后与台座候选一并编译到p100，当前DLL身份见[台座候选报告](pedestal-authority-20261005.md)，不能复用此前p99或正式hotfix身份。

## 未完成

正常流程需逐端核对权威Jammed标记与实际红黑材质、出生／对象替换／变身／死亡／重连，包含晚到材质及自定义shader。现有上传日志不足以证明所报告那只怪的材质故障路径；缺失诊断不能反证用户现象。实际帧率、渲染和偶发现象消失均未采集，不关闭任务。
