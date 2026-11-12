# Legacy当前源码核验

`verify-legacy828-current-source`独立Opus，11调查calls/6源码，无shell/执行。`confirmed`只限源码语义，不是Steam运行验收。

候选C `ac3d889e0739ce3c1026f8c7257b7a6ca7765b5a`，base PR836 `de9cd89e`；identity/clean/原PR834同源为main实际Git交接，verifier读主控legacy828-current.diff，未自行Git。

- `src/EtgMultiplayerMod.cs:8156–8192`一次TryGet取得sendRow，直接传Channel/Delivery给activeTransport.TrySend，不调旧TransportPolicyFor。
- `src/EtgMultiplayerSteamTransport.cs:425–501`四case直接映射Delivery为SDK Unreliable/NoDelay/ReliableWithBuffering/Reliable，不读ReliableMode。0/1/3/2依赖main再次Context7核[官方EP2PSend](https://partner.steamgames.com/doc/api/ISteamNetworking#EP2PSend)，测试桩enum不是实际SDK数值执行证据。
- 437–465/480–501保channel、尺寸、整包或offset拷贝、SDK false/exception→Failed、成功→Sent。475–478确实新增undefined Delivery→bad-delivery/InvalidPacket/计数拒发，不能宣称所有非法policy行为不变；四合法模式与原SDK失败行为保留。这是翻译switch的default，不另加防护。
- SteamBridge2303–2310/2332–2337的probe独立构造NoNagle/NoDelay；Mod8238–8245的历史helper仅构造自身请求。Lobby350–376全局开关仅供这些helper，不覆盖生产。TransportPolicy180/182/195/391/410等State/Heartbeat/Bulk/DA/E1与发送一致，TryGet119–128不改Delivery。
- per-policy诊断在Transport61/536、Bridge1253。默认后端选择未在diff修改，Install/Selected分支31–70保留；本核未另读selector定义。
- SteamLegacyDeliveryTests137–154确实在false/true探针模式下测4Delivery×4Channel，并含table/probe/payload/SDK拒绝异常；这是静态结构，runner仅从diff读取、未审执行日志。

未广审network层、实际SDK枚举程序集、全部R13或runner全文；真实Steam重传/Nagle/HOL/应用完成仍未验。主控官方资料证明WithBuffering可攒MTU或约200ms，不代运行期测量。没有新增具体raw缺陷，编译/CLR结果另核。
