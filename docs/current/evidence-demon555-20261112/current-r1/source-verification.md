# 当前水奖励源码核验

受检W=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a16e4b8425723bf2d`，`2652963daee6bc2c3f34c3ae8ea36d80f6b37e50`，基线PR824 `f9ce0e98`。身份、全clean/index空、无后写来自主控Git检查；verifier未执行Git或测试。

`verify-demon555-current-product`：**核心静态接线confirmed；真实原生入口/执行等复合主张仍unverifiable**。12次调查调用/6源码文件，读当前与原diff后按预算结束，无可报告raw defect。

- DemonFaceWaterWire:16为kind15、35–45形状校验；CursePots:10为13。Mod:7480–7483保Torch.Valid并新增water.Valid；Protocol:659–660为wire255/compat262，Mod:98为0.262.0。
- Environment:1185–1201保CursePot提前route/Torch slot并加water slot；1266–1295两类并存Busy admission；389–443保Torch过期Unknown/Apply并新增water；2593–2630保专用state route；3517–3535保0.75慢tick/TickTorches并追加water。
- DemonFaceWater:24–51仅安装Start/HandleTrigger/HitWithWater，transpiler只替换MethodInfo相等的Call/Callvirt；55–75非会话/非client调原Hit，client走既有Dispatch、不在本分支本地Hit。95–108仅匹配当前Dungeon/id、已饮终态或调用一次原Hit；111–137客机登记终态并置bit，不调用Hit。
- Start绑定未新增Clear；同Dungeon清state后慢tick从保留原bit重建终态，不在该路径重roll；换Dungeon由tick移除。位代表已饮，不代表奖励生成。
- Environment:2568–2590 publisher创建零填充40B、slot0/status5/kind15/revision1，未带胸/血/方向字段；结合runtime86–92在原id正/坐标有限前提满足water.Valid。3645–3650按terminalTrigger/status5重发，3748清state而非binding。
- 两diff只列五产品路径，Pickups/WorldLoot未改，未删除现役Torch/CursePot支路。

未独立读实际DemonFaceController原生IL，不能据本核确认原调用点、原已饮位和每物一次随机奖励、离屏协程或真实奖励完成。TorchWire常量定义未在六文件预算内读，14仅按主控上下文，不将注释冒常量证明。ProtocolRevision别名及Host收包→IsCompletePacket→HandleEnvironmentRequest完整上游未定位，不称全接收链已核。实际IL/局部shape/具名模型结果需执行证据链另行核；当前静态不是编译或测试通过。未实机、部署、发行或WINDOW。
