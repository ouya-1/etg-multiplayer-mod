# S1 应用后当前组合执行

2026-11-13，refs #481，主控非产品/夹具编辑执行。实际C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，受检commit `825bd9171ffccbda681a1c59c38eb562efe3b844`。原已测W暂存补丁应用前未变，binary3way应用src/tests与原候选`22f33efa`一致；提交应用`4099e10b`后正常merge原候选保PR484/97678fec祖先，合并无产品/fixture新增diff。随后主控Git比对原候选至当前的src/tests/tools/build/资源输入空diff；这归主控实际执行来源，不冒独立static核验者Git。

固定真实命令：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -File C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_ghost481_current.ps1 -ExpectedCommit 825bd9171ffccbda681a1c59c38eb562efe3b844`。tool timeout600000ms，完整wrapper180000ms/compiler150秒、badge120000ms；两入口各一次，无timeout，outer0。

当前full真实461源/63PNG/18refs，compiler0/0诊断错误/100warnings，仅builder结构摘要、非逐条警告审计；保私有DLL，编译scratch已入口清。Badge compile/test0、42条CLR Check/0失败、5接线检查，versionRule0.264.0、passed=true，另1条CS0649夹具警告；生成源/exe已入口清，原文保。候选前后clean/frozen=true，未修改源/测试/配置。

W-r1的full/五源码合同/Cookie80/0及W-r2 Hero1434/0、Chest137/0、Boss78/0、NumberTwo62/0(common54subset)复用仅因实际输入相同，不在本轮重跑。旧r1 Hero1434/4、旧checker BLOCKED零执行与未执行hash/capture入口原记录保。static/Cecil/fake Harmony不证明Unity、原生ghost移动/碰撞/材质、真实Steam或全生命周期；未实机/部署/发行/WINDOW。

本轮输出预登记：aggregate=`C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\ghost481-current-r1`；build=`C:\Users\17559\AppData\Local\Temp\etgm-ghost481-build-current-r1`；badge=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110\build\ghost481-badge-current-r1`。归档原文后再退役重复生成物，保当前S1/回退Weapon DLL、活跃W/轻量失败/真实依赖；含385tracked local的W不force移除，不续删旧拒绝。
