# 三切片编译失败归因

2026-11-12，独立`verify-ghost473-slice-failures` / Opus / wf-verifier，**confirmed（切片闭包缺失）**；12调查调用/9源，主控从最终transcript获取，未重跑。

Cookie runner生成头92缺using HarmonyLib，fixture10–18已有自有AccessTools.Field stub；编译不引用0Harmony但不需为这四CS0103新增DLL/stub。Hero runner97同缺using，108已有0Harmony，所以“Hero缺DLL”被反驳。四错误对应473新增RestoreCoopPlayer四次AccessTools.Field调用，只有测试生成头需维护，不能称旧main已因新依赖失败。

Chest真正选EtgMultiplayerEnvironment.cs的HandleEnvironmentState：2593–2604旧water case2601引用DemonFaceWaterWire.EnvironmentKind，2603调用HandleDemonFaceWaterState(DemonFaceWaterWire.Read(packet))，对应三CS0103；真实Wire14–16/handler111–118在产品存在。runner122–143白名单未纳handler、211–212编译输入未纳WaterWire，fixture无边界替身。这是HEAD既有切片缺口，473没有改Environment/Water/Chest runner。Protocol整文件编译，不是所猜ValidateWorldProtocol/IsCurrentWorldPacket提取；不存在的EnvironmentState.cs交接名已纠正。

三raw日志compile1、runtime未达，checks0不等测试通过。完整460源成功仍checker来源，本核未亲读fullJSON或原文、不冒执行。只维护两生成头及Chest runner/fixture无关water边界，不改产品/guard/协议形状或删原断言；修后实际编译/CLR须独立checker。
