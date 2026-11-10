# #456 眩晕星环整合

基线`55508c5a`，原PR460 `5fbeb3fd`；产品整合`2e6a71a2`，夹具兼容后`6b94243f`。统一协议/角标为**234 / 0.234.0**，不退回原独立160候选。

原`m_extantStunVFX`对象决定0x20位，不拿计时器推断；客机用原PlayEffectOnActor参数创建VFX_Stun、逐拍跟顶部、清位/退场时Despawn。已登记客机敌人的本地Stun让位给权威表现，其他调用保留。公共HandleEnemyRemove在Bury之后、各终态分支及摘表前按真实id清环，保留原Lich/Past/其他终态流程。

## 当前实际检查

独立执行使用指定PowerShell 7 `-NoProfile -NonInteractive`，C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`，clean `6b94243f`，七条命令各一次无超时。

| 命令（相对C） | timeout / 顶层exit | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-456-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 422源63资源18引用，0错误73警告 |
| `tests/test_enemy_stun_vfx.ps1 -OutputDirectory TEMP/etgm-456-candidate-20261111-r1` | 120000ms / 0 | compile0/test0，48项，0失败 |
| 同上，`-Mutation omit-removal-ring-drop -ExpectRegression`，目录中candidate换removal | 120000ms / 0 | compile0/test1，48项中5失败 |
| 同上，`-Mutation timer-instead-of-object -ExpectRegression`，目录中candidate换timer | 120000ms / 0 | compile0/test1，48项中12失败 |
| 同上，`-Mutation omit-client-stun-prefix -ExpectRegression`，目录中candidate换prefix | 120000ms / 0 | compile0/test1，48项中2失败 |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-456-badge-20261111-r1` | 120000ms / 0 | 42项，版本一致；非画面验收 |
| `python -I -B -X utf8 tests/test_cube_charge_static.py -v` | 120000ms / 0 | 4项通过；旧233固定值改为不低于233，保原位/钩子判据 |

负控runner本身只要求非零test退出及失败summary，**不锁精确红集**；编译失败会抛且没有有效summary，不能冒充负控。本轮执行方直接读四组result的全部failedCases，确认不是同一个无关失败：

- removal五项均为公共清理：无描述符grace前清环、延迟replay后注册、grace到期、silent早退、streamed早退。
- timer十二项为timer-only、immune无对象、对象存在但timer=false、otherTint、发送id0、客机建环/附着/顶部/重复/跟随、销毁对象终态、本地命中不添第二圈。
- prefix两项仅为登记副本Stun让位、正常本地命中不添第二圈。

真实编译包含完整Status/Protocol/ReliableStream及实际Mod移除/静默退休/lookup/admission切片。Unity、GameActor摆位、Stun、Spawn池、Harmony分派、传输及死亡replay/grace为明示模型，不当原生调用或网络实测。

## 独立核验与边界

源审核真实对象采位、原创建参数、顶部保Z、Despawn和公共清环位置；grace用例在调用会清环的fake死亡replay**之前**就核环与注册已清，不靠后续桩误绿。新增Lich空恢复/Past返回false仅补其它终态边界，不代表那些功能被本票验证。协议检查由原固定160改实际报文版本与PluginVersion一致，旧151拒绝仍保留。静态方未执行测试，运行结果由独立执行方交接。

保持**3/4（本轮+0）**，合入后按用户最新要求关闭直接功能Issue与原PR入口。本轮未实机；已有R1及R2正常计时结束的历史证据保留，R2死亡/移除、换层/会话复位、客机本地命中三分支仍缺证，不因离线通过补勾。历史错误4/4及后来更正不回写。未用WINDOW，N/T不适用；未部署或发行。

日志`C/build/issue456-{build,candidate,removal,timer,prefix,badge,cube}-r1.log`；四模型TEMP目录只剩result.json，生成源/程序由原入口清除且主控盘点确认。保当前完整候选DLL、原结果和必要日志；未触碰local、旧拒绝目录、游戏资源/配置或他人WIP。
