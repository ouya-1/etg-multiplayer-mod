# 幽灵退出材质RAW独立反驳

2026-11-13，独立Opus核，10调用、4源码+1diff，无编译/测试。结论：**正常单队友退出推论refuted；整体材质残留unverifiable，不报告产品缺陷，不增加防御代码**。

Session884–900 RemoveRemotePlayer虽然先删除peer记录，但同时删除ghost，899用已有实参slot调用ReleasePresentation，900才Destroy。有效slot在PlayerPresentation383–389先恢复保存x再移除presentation，不经orphan重新查slot，反驳正常退出因此漏恢复的推论。

Mod5478–5516 orphan条件下PeerSlotForKey确返回-1，局部不恢复描述成立；整体DropConnection/Clear路径Session918–919/943–944先清peer后ClearGhosts，Mod6197–6221也跳逐槽恢复，但同时销毁所有ghost并清remotePresentations。未建立被改材料仍存活、复用或影响新身体的实际消费者链，不能据局部短路断言产品残留/像素异常。

保存x、恢复函数及释放接线diff已读；候选基线fd7/MERGE97678与24stage来自主控，未执行Git。此RAW不阻塞本轮限定源码合入，不扩材质生命周期验收或理论guard；shader/tk2d/像素仍未验。原颜色首核限定反证记录保留，不将局部分支说成已修。
