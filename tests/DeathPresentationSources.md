# #1217 死亡呈现候选交接

基线 `03d04cbc`，分支 `fix/death-presentation-20261117`。仅编辑工作者自检；独立执行/静态审查、合并其他票后的组合编译、Issue/PR由主控制完成。未推送、未API写、未部署、未运行游戏、未用WINDOW。票面不在本工作者补勾。

## 实现与来源

- 玩家姿态由91扩为96字节，尾部91为hollow/无甲/飞船/downed/替换服装位，92..95为本人死亡轮次。收取位置在已通过原pose gate的`IngestWeaponFooter`；复用包内floor。武器和footprint原偏移不动，footprint只解析74..90；`IsCompletePacket`仍严格校验总长。compat317、插件0.317.0，wire255不变，旧端由既有握手兼容门隔离。
- hollow来自`PlayerController.IsDarkSoulsHollow`，远端只写自身材质`_SpecialFlags.z`，不调用`HandleDarkSoulsHollowTransition`或玩法链。保其他分量、原z，材质替换/取魂恢复；身体替换/离局由既有`ReleasePresentation`清退。
- 只读原生`decompiled/PlayerController.cs:4379`确认残影参数：50ms、300ms、位移>0.05、蓝色(0,0.44140625,0.55859375,1)、DownwellAfterImage、发光0。`AfterImageTrailController`不依赖PlayerController，但其`CreateInactiveShadow`把阴影挂全局VFX，`OnDestroy`仅base调用，不销毁池。因明确的换体/离局回收要求，复用仓库`PlayerShotAfterImage`现有调度、池和OnDestroy，不保留另一个HollowAfterImage类。
- `CreateHollow`在自有根保存禁用的原生配置组件；原生LateUpdate不运行。阴影均挂该根，池仅属于当前source。取魂/隐藏停止发射并等剩余300ms淡出，空池自毁；换体/离局立即销毁根及其材料。旧弹体Create/Stop与参数读取保留，只把source类型提升为实际API的tk2dBaseSprite。
- 尸体选库：本地原TimefallCorpseLibrary/UseArmorlessAnim；远端从创建身体时的prefab保存TimefallCorpseLibrary，按同样的发送端事实选库/终帧。无甲不从异步vitals护甲推断。life先到时等待同floor、同deaths且downed的pose，避免当前episode先冻结旧甲/旧姿态；pose先到则等原life。没有修改Lifecycle、GhostForm、Session、Reconnect或RecoveryCompletion。
- 保留缺库/缺clip/空帧时原body fallback。临时fallback只标记是否已有死亡终帧；资源到达后原对象原锚点原地换终帧，不永久隐藏或重建锚点。正常终帧仍按episode冻结。

## 自检结果

| 检查 | 结果 | TEMP轻量记录目录 |
|---|---|---|
| 最终完整产品编译 | 527源、63PNG、18引用、0错103警告 | `issue1217-delivery-build-fa7d93dc7d8541e99c652cff1ac54b8e` |
| 专用当前行为 | 43检查、0失败0异常 | `issue1217-delivery-current-d334ffdc4db747c8b9bdf01cb56d8725` |
| 真实旧版03d04cbc | 33检查、17失败0异常 | `issue1217-delivery-baseline-00cd7034df9b4758a51e569a7b7b86c2` |
| 现有弹体残影用例 | 35检查、0失败 | `issue1217-adjacent-final-a302e42124b64ef789cd3bfc6627b471` |
| 现有RoomAdmission WireCases窄切片 | 31检查、2旧契约失败 | 同上，原92/100尾长拒绝断言保留；其余29通过 |

专用测试编译并执行当前完整GhostCorpses/HollowPresentation/PlayerShotAfterImage；抽取真实ApplyPresentation/ReleasePresentation、包构造与完整包验证中pose分支。武器方法只执行真实新增呈现调用切片，不执行整套武器收发。材质、shader、sprite、资源、时间与销毁是透明端点替身，不执行Unity渲染、原生回调、真实资源加载、完整网络调度或像素验收。prefab选库接线以完整产品编译/静态审查核验，不把夹具手动资源当游戏资产一致性证据。

真实旧版没有hollow池，因此10项后续残影观察没有执行；没有把这些记为旧版通过。旧版33项只表示实际执行量，不与43项相抵计算功能完成率。新脚本固定检查当前43、旧版33/17及失败名。

原生`UseArmorlessAnim`判据来自只读`PlayerController.cs:904`，含ArmorlessAnimations、Armor==0与OverrideAnimationLibrary==null；发送的是原getter事实。飞船具体资源与两端像素仍未实机验证。

## 原失败保留

- 首轮专用42/0及旧版32/19对应撤回的缺帧return-null候选，不替代最终fallback版本；原目录`issue1217-current-cc16f56aacd1416e822c8a0279909ef4`、`issue1217-baseline-e069f5a2e6c6418da5b7e9fc0ae5d8d4`保留。
- 原相邻脚本`test_player_shot_afterimage.ps1 -BaselineOnly`编译失败：旧stub缺3参数Color和base.scale。目录`issue1217-projectile-afterimage-a5bc399e2cd2441d898762e1de7a3812`。产品颜色改显式alpha1，新专用适配器仅把原stub的scale声明提升到基类；原测试源未改。
- 新相邻适配器首轮漏System.Core引用，编译失败，目录`issue1217-adjacent-5edce58f0e6b41bb93bd310682aec4d7`；补实际引用后35/0。未把编译失败当行为负控。
- `test_room_admission.ps1`旧入口仍写SHA记录，未运行；新适配器只执行原WireCases，保两项旧断言失败。新专用测试对当前96字节包、95/97拒绝、present/absent footprint带尾段均执行真实pose验证分支。

## 独立复验命令

在隔离worktree根，以PowerShell 7 `-NoProfile`运行；每个Out必须是新的TEMP直接子目录。

```powershell
./tests/test_death_presentation.ps1 -Out "$env:TEMP/issue1217-review-current"
./tests/test_death_presentation.ps1 -Control Baseline -BaselineRevision 03d04cbc -Out "$env:TEMP/issue1217-review-baseline"
./tests/test_death_presentation_adjacent.ps1 -Out "$env:TEMP/issue1217-review-adjacent"
& 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/tools/build_review_candidate.ps1' -SourceDirectory "$PWD/src" -OutputDirectory "$env:TEMP/issue1217-review-build"
```

每轮生成源码/EXE和完整编译临时目录已由各自入口核对路径、祖先/重解析点、所有者、活跃进程后删除；保上述编译日志、行为日志与result作交接输入。未触碰local、正式插件、资源、存档或.codegraph。CodeGraph无可调用工具/命令，使用rg定位源码；游戏父AGENTS不存在。后续主控制组合基线为用户指定`e9bb7890`，本编辑分支不擅自合并其他票。
