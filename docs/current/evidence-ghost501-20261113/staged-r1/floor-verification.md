# S5 换层/离线/全灭限定核

独立Opus`verify-ghost501-floor-current`，10calls/5source+当前cached diff，停读、无命令。

限定confirmed：Lifecycle540–542保Hero→Clone→GunSoul，1129–1175保全部专用路由先于普通FloorLoad落点旁路；1703–1747保专用清理及Ordinary重置，host所有nonAlive写revivedDeaths/reviveFloor、清anchor/speed/progress/rescuer/episode/recovery/commit，SetLifePhase376–389派生downedfalse。普通未倒地不走heal、staleghost healfalse。HostContinuation354–359仅补downphase，income/NPC保持。Session884–907清理限定槽位与相关救援，本patch无新增身份/life删除或heal。显式leave与timeout保席直接调用保，完整nested身份helper链未核。

GhostCorpses43–64/Minimap65–81阻client槽0本地points，远端门保；portrait554早于556–561清body，Suppress575–594隐藏/停运动但不改IsGhost/血。wipe loading/recovery/槽0门保持；Mod只diff两行settlement入口。

0x60 Build1505–1515写hostFloorCounter到header+12，字段也是各life.anchorFloor。Handle1564–1565新下界拒整份旧楼层包，1615–1618之后才应用life/revision/同楼层Chestmode；只保当前字段和调用，不保原旧楼层life仍可应用的旧行为。Chest失败fixture实际input由另核读；不能把本static门确认洗成Chestpassed。

完整timeouthelper/真实phase/原生/执行仍unverifiable。W17stage/base7f929a/MERGE30c0bd/diff关联main实际Git来源，非本核Git。未读r1 raw，13入口及ChestFAIL仅主控报告；未执行四入口不补绿。