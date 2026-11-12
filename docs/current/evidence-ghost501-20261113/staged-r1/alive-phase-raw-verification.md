# S5 Alive phase RAW反驳

独立Opus`verify-ghost501-alive-phase-raw`，6calls/3源码，未执行；仅“Publish跳过phase写入即永久Recovering”的推断refuted，不报告产品缺陷。

所列hostAlive/Recovered、本地healthy/nonGhost/nonDown/noSnapshot状态确不heal、不restoredAlive，Recovery232–267/309–313不立即写phase；但Lifecycle1215–1225沿既有本地恢复时钟，visualDone且nativeinvulnerableDone后置Alive，Tick1653–1669在IsClient早退前执行UpdateLocalRecovery，Reconnect70–89入口要求sessionStarted且无phase排除。RecoverySeconds实际0.75f，不是固定2秒；2f只是heal native无敌，RAW healfalse不触发。

因此“不立即Alive”不能升级为永久卡。具体历史状态可达、外层Tick及原生无敌结束时限未完整核，仍unverifiable；所有Alive回包立即同步未证明，不为全称另加产品改动。前scope有限恢复/FloorLoad结论保留，存档/Harmony/完整专用复活不冒通过。candidate/diff与停写来源main实际Git。
