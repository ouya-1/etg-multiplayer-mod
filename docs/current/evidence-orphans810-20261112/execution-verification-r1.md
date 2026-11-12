# #810 r1 原执行独立核

verify-orphans810-execution，请求Opus；12调查calls，只读，无shell/执行。亲读原checkertranscript命令31/36/41、结果33/38/43；不把静态核当自行运行。

confirmed：foyer六exit0、60/69/14+integration、outer0；full455/63/18、compiler0/outer0、100warnings仅count。diagnostics原r1 outerfailed exit1，内部三case输出candidate207/0/test0、baseline207/48/test1、no-log207/45/test1均statuspassed，不据此改变outer失败。

confirmed主控退出根因：transcript14原launcher18调用PS script、19捕获LASTEXITCODE、30exit；candidate诊断runner213-214最后no-log.exe留下预期1，227-230明确负控test1 accepted，277-278成功分支不exit0。只修launcher成功合同验证后suiteExit=0，保内部负控1、原r1failed，新Out r2只diagnostics复验。

unverifiable：原freeze27/64未亲读（主最初14/74、继而67/69误指，最终25/27及62/64校正未补读）；diagJSON过宽Grep被80行截断，只见部分accepted，未核全部JSON/具名FAIL名单；100warnings全文未核。主后置归档/转换/清理不在scope，原结论不倒写，不重启逃预算。后续需要另窄范围核具体未读输入/修后结果，不能把缺证记PASS。
