# 独立限定核验

2026-11-12，#848。独立Opus只读verifier，12调查调用；没有运行命令或修改文件。

- **confirmed**：kind4/12/14的lostAdd1→liveRemove2→replay Add1/Remove2，依赖门在Mark前保留删除可修复，Add1恢复后Remove2才执行；重复不留下地面，晚于删除的新Add仍合法。
- 亲读原补丁、候选录制/Build/Handle/Apply/Mark/Settle、Wire及fixture、两份run原文和三份结果JSON；正110/0，修前110/24，full458源/63资源/18引用、compiler0/0诊断100warning。创建0–3/11例外和transform5–10原门保留；13没有新增行为测试。
- NativeAdapter wrappers及局部compiler stdout/stderr未独立亲读；完整compiler全文/response已清，100warning未逐条核。原生entry/storage桩仅表示调用顺序，不是shipping IL、地面或像素证据。
- 负控复制七源来自c53ab50d由main脚本/命令提供，verifier未读该脚本；runner副本baseline字段取父Git，1ba7082e不是复制source版本。原JSON不改写。
- candidate freeze和同基线应用/actualfile一致是main非编辑者执行证据，不是verifier执行Git。源输入或三方融合变动须重新检查当前组合，不借原候选full结论。
- wf-checker原BLOCKED/零执行保留。旧默认断言原样、窄入口未运行它们。未Unity/Steam/公网/像素/实机发生率/WINDOW/部署发行，不关父#9。
