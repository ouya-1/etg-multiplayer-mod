# 当前首层准入源码核验

受检`2d0dec8133a74f35754d7f3f878b0097a0220993`，C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，基线PR822 `1f8f0f15e9d583c24ba67e47937daaca63bfcaef`。主控Git冻结及原13c0→current十二项局部依赖无差异是交接来源，verifier未运行Git。

verify-firstload815-current-source：**confirmed，仅当前10行谓词、直接控制流及所供diff**，7调查calls/4source。Identity474–480在旧Hello前置之后且分槽/写表之前，以UDP/sessionStarted/nonzero frozen mask/notBegun/无assigned connected/无assigned returning合取拒绝reason3；482–490旧重启/身份/活端点检查仍执行，496分槽、518–532写表、543–547清hold/广播在后。已有assigned只绕新门，不保证绕过原准入限制。

FirstLoadAdmissionTests180–190涵盖assigned与两个unassigned、Begun/人工mask0/Steam，202–204保旧身份/活端点；FoyerLobby88–97把lobbyHolds计入Connected，heldmask7有直接依据。LaterFloorNewSlot186人工mask0只证明该输入，不是任意未Begun后层可达性。

给定diff无freeze名单/CanBeginGameplay/期限/正常离开改动，但本次未重证完整生命周期；指定FoyerLobby/Session未定位两个生命周期字段定义后已按预算停止，不全仓扩搜。未读当前执行结果，旧核摘要不冒新结果。无新finding；不是完整产品正确性、编译/测试、Unity/真实Steam/完整握手、真实发生率或永久卡死证明。
