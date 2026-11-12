# #555 当前移植编号核验

原PR556尚未应用时，`verify-demon555-kind-collision`独立只读原diff及当前三个源文件，结论 **confirmed，仅原样移植的条件性冲突**，不是已合入产品缺陷，也不是未来融合候选通过。

当前读取C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。原diff=`C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\demon555-original-source.diff`。当前CursePots.cs:10与原diff:168都占kind13，非状态值/请求值混淆。

- Environment.cs:1178–1183、2579–2585在共同guard后按kind13直接走CursePot并return；水status5进入CursePots:125–132后因必须EnvironmentAlive0被拒。水request6/byte26=0符合CursePot基本形状，可能被当占用请求而不到水处理。
- 无论route顺序，原diff:347–348对所有kind13附加水Valid，都会拒绝CursePot的state0（CursePots:88/153、Environment:2554–2565）。水Valid仅request6/client1–3或state5/slot0，原diff:189–192；CursePot active请求byte26=1也违反水尾26..39全零，见CursePots:63–65及原diff:196。

初期目标身份缺口保持其当时unverifiable；随后主控Git报告C464b7a00全clean、566d9e68至该HEAD源码/测试/工具/构建输入空diff，只有docs，补齐归因。verifier未运行Git/测试，来源是主控执行交接，不是独立执行日志。其未找新号或审其他kind。

主控随后读取全src环境常量表：CursePot13、Torch14；编辑决定水kind15并另核占用，compat262/wire255。这只是待验证实现方案；实际冻结候选的源码、完整编译、族隔离和正负控须另行检查，不把该冲突核当新组合通过。未用WINDOW，未实机。
