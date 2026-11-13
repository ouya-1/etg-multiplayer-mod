# 当前猎杀输出清理

refs #492。CLR入口已删本轮HuntProgressTests.exe；Cecil入口已删自编EXE/复制Mono.Cecil.dll；badge两轮自生source/EXE自清；完整build只保各自候选DLL和result，scratch自清。各入口状态不是独立现场核验。

main以指定P7/-NoProfile/-NonInteractive执行scratch `cleanup_hunt492_logs.ps1`，staged-r1与current-r1各exit0，退役已字面归档的当前CLR/Cecil/badge子日志，保result/raw/execution/aggregate、actualsource、真实ParserDirectory与私有candidateDLL。删除前核绝对TEMP或候选build父、已知本票根、owner、祖先/叶重解析点、已完成child结果与可取得消费者、无生成EXE残留。不可取得的进程字段不证明全机无consumer。

旧492TEMP/local清理BLOCKED、898本轮generated拒清、原音频r1/887拒绝范围不触；不强删trackedlocal W、不重试拒清。正式插件/资源/存档配置/.codegraph与用户WIP不动；无hash/回收字节统计。候选未接受前保staged及currentDLL、当前音频回退，不删除实际活跃输入。
