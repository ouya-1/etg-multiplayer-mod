# 猎杀产品与夹具限定静态核

refs #492。actual W `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a1f16d66a66979260`，HEAD6943a9be30d3d9fb647825c4a8477bc34ef98c64/MERGEce33b14d2e74b0be88e68fde9b1838048282dc62、十stageSTOP与actualdiff由main提供。执行full465/CLR41/Cecil19/opcode/badge为main非编辑者，verifiers不执行命令。

## 产品

`verify-hunt492-product`：12调用/6源，只读限定confirmed，未发现推翻该有限claim的反例，不证明整项正确。

- 原AIActor.cs2968–2974先拒m_hasGivenRewards/IsTransmogrified、随后不筛host任务调用ProcessKill；原MonsterHuntProgress.cs108–118任务空/不匹配/满仍正常返回；W Mod1576–1577接postfix。
- W Hunt39–66无host任务过滤/增量，只排empty GUID，按当时slot/lastRx/PeerSendable固定handle/binding/packet；79–107检查本端binding、本人Contains→Force、资格分支外consume后ACK；ACK只删对应handle且两binding一致观众。原Hunt96–105保cap/Complete、Quest34–43精确GUID集合匹配。
- W World314–317/509–544/609–712既有world完整包→epoch/wire/floor入口，run包不因floor拒，client且source==manualPeer才走HandleWorldPacket；host走HandleClientWorldPacket714–732仅处理新增ACK，不经E5二次计数。Mod7140–7156已有≥8B前置门与Hunt validator接线。
- Hunt29–36/110–132：key不含floor、retry不增补晚加入，handle消失/binding变即移，0.35秒；Mod2029推进、3533–3539设epoch、8075–8076退出Refresh。只同key跨层，不扩所有恢复/重连永久唯一。
- actualdiff75–337含E5/E6 Run与Event policy、wire255/compat268；Protocol/Policy全文该agent未亲验。

实际Harmony安装/通知/保存、空雕像GUID原始资源、异常奖励全CFG与完整binding生命周期仍未独立重新证明；ACK绝非落盘。

## 夹具与维护

`verify-hunt492-fixture`首轮10调用/6源：当前有限claim confirmed；原PR逐行保留/仅版本维护因未提供原delta当时unverifiable，旧结论保。

- Tests110–127 wrapper直接调用actualHunt，产品Hunt39–66/79–132非fixture复刻；fixture6–47/52–114明确native completion/clock/owner/transport替身，184–315当前41Check。Force cap/completion测试效果来自替身。
- runner39–43完整Hunt/Protocol/Policy/ReliableStream+/noconfig与两引用，58保41合同，无切片/源写/hash；68–104清理独立、只删本EXE且阻断抛错，cleanup不代测试。
- fixture123–127手写null/<8/Magic边界，293长度负控不冒实际Mod入口执行；actualMod7140–7156静态有同前置门。
- Cecil33–34只ReadAssembly，39–110现19Check；95–98字符串共现不是Harmony安装证据，55–58不证明native cap全CFG；108–109的255/0.268.0与actualProtocol671–672/Mod104相符。

原三测试维护diff主控已另导出给窄补核（源候选未改）。补充1Read、累计11调用/6源，限定confirmed：maintenance.diff1–15仅Cecil176→255/0.176.0→0.268.0，16–28仅CLR176→255及Check名称，结合当前41/19支持无其它断言/阈值删改。runner33–136是正常freshTEMP/noconfig/引用/返回状态/清理维护，并非只版本变化；保原41合同与四完整源。导出来源仍mainGit，不升级独立全输入binding，原unverifiable报告不改。

真正Harmony/保存/GUI/native仍未验，2/4(+0)原N不勾；原CS0246/Plan拒绝/旧41-19-390与cleanupBLOCKED保。
