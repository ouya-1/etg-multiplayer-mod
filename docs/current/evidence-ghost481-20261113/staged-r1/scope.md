# S1 当前候选检查范围

主控已于2026-11-12 fetch并分页读取96开放Issue/42开放PR，原PR484正文、0/0评论与Issue481全文/1/1评论及全部里程碑。开放PR head均非origin/main祖先。主线已接受PR876/fd7fd612，main wire255/compat263；264仅S1活跃候选。2026-11-13再次fetch仍fd7fd612，不用关闭数代表功能完成率。

W：独立editor正常no-ff/no-commit merge原PR484/97678fec，所有产品/配置/测试及文档24项stage后停写。C后继79e44505仅首枪doc收尾，src/tests/tools/资源输入与accepted fd7空diff。主检出三WIP保，没有整体stage或复用用户测试改动。

当前接受条件仅继承原S1静态/构建C1–C5，并对当前组合full、原完整源码合同、受影响Cookie/Hero/Chest/Boss/NumberTwo切片做有限检查；不新加实机/全流程验收，也不把旧5/5变成运行期验收。S4灰弹、S5整体生命周期、父总表及历史FAIL/缺证保。

R1已真实运行前八入口，Hero四fail后停止。旧hash/capture/脚本缺闭包入口NOTRUN；不会为了流程跑已知失效的历史capture或重跑没变化的旧负控。独立核与命令执行分开。后续只修改已核实差异，重跑受影响Hero和原先NOTRUN的三个入口；应用后若不同输入再核当前full，不以patch apply干净当编译通过。

清理只本轮已归档重复日志/再生输入，保活跃DLL与轻量失败原文。W含385tracked local，未force移除、未自造local删除或续删旧保护拒绝；历史引用不构成永久保留，当前仅待受控实际依赖评估。未正式部署/发行/WINDOW。
