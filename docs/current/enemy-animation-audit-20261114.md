# 小怪动画全链审查（2026-11-14）

父票 [#928](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/928)。发现基线 b801cc46；独立修复分别基于该点、已接受 b6b1e24c 和 f0994aa6。主线已有 #932/#933/#936/#943 的源码，#944–#946 是已提交未合入候选，不以最新提交替代接纳。正式271未动；他人 codegraph.json/OFFLINE_FAST WIP不触。短 Goal/Status归合并会话，本专题只记本审查。

## 覆盖与诚实边界

- 已审查相关源与实际Mod/World接线片段：根身体快照/可见性/复制体绑定退役、武器/枪手、激光tell/BeamHold、Spectre、0x1D Coal眼睛、0xC4 Snake/Wolf上半身、0xC6 Dynamite vfx/spark、0xC3 Tarnisher/Toadie、0xD2通用子动画、死亡头盔/debris/碎片/爆炸/粒子、状态/形态/Keybullet与音频来源。
- 对照decompiled的tk2d Play/SetFrame/Update/事件、控制器及死亡生成合同；反编译源只读、不提交。
- 专用/通用子动画和死亡/状态审查报告已收束；身体/武器报告仍PARTIAL，状态/Form/Keybullet与C3正常停播候选继续独立反驳。不声称逐字读完Mod/World或全项目全部文件，不用文件/断言数量当完成率。
- Boss intro、敌弹0x30等由另一会话处理。首次宽review跑到移动中主区的挑战/钻头项，交其独立反驳，不列小怪成果、不重复改。

## 已交修复

| Issue / PR | 最小产品变化 | 真实离线证据 |
|---|---|---|
| #929 / #932 | D2编码复用已有小端writer，消除每记录11个临时GetBytes数组及包头1个 | 修前分配断言FAIL，修后97项PASS；单记录/36记录仅返回数组计量一致。不是整条传输零分配或实机帧收益 |
| #930 / #933 | C6零flags是合法全关闭状态，不再因spark关闭丢整包 | 修前真实FAIL；修后45检查、7变体、15接线PASS。第一次after旧测试针FAIL保，修针后重新完整局部验 |
| #931 / #936 | Coal/Dynamite同clip纠偏同步clipTime；诊断frame与实际lookup各如实记录 | 修前9cases/330checks三FAIL，修后9/344/0；C4冻结贴图不套此缺陷，收到frame不等实时播放帧 |
| #934/#935 / #943 | 零号碎片内部int/-1归属；状态sender cap60匹配原rx | #934两编译BLOCKED保，真实红后8checksPASS；#935旧预算桩FAIL保，真实预算595/4FAIL→600/0且9变体PASS。两产品只共享一次full |
| #937 / #944 | 根动画复用现有Seek，限流时间移到每具EnemyState | 原修前3cases/5checks/2FAIL→修后4/9/0；新增PingPong仅修后桩证据，原生Update续帧未验 |
| #938 / #945 | C3六表/水位/队列随楼层清，Toadie合法id0接受 | 修前38checks/29FAIL→38/0；完整ClearEnemies仅源码关联STATIC，对象所有权为边界桩 |
| #939 / #946 | GunHand枪/手描边分别入各自缓存，绑定一次查询 | 修前191项103FAIL→191/0；四组合/12Apply/4查询，完整Tick稳态仅静态 |

各已交票都有独立窄静态核验、固定命令执行、完整私有编译和待推index/HEAD安全检查，职责分开。#929–#935按各实际早期基线full为467源/63PNG/18依赖、100warnings/0errors；#937–#939在现役入口下各482源/63PNG/18依赖、101warnings/0error diagnostics。编译不代产品/原生通过。PR分支HEAD=各自远端已核；公共main由合并会话管理，不切/覆盖其工作区。#944–#946后续接纳，不承诺后台合并。

专题：[禁用状态](enemy-animation-disabled-state-20261114.md)、[专用播放头](enemy-animation-playback-head-20261114.md)、[零号与批容量](enemy-animation-status-shards-20261114.md)、根动画/C3/GunHand专题在各PR中。

## 仍开放，不用行政关票洗绿

- #940：原生碎片/死亡debris垂直Trigger力及additionalHeightBoost被丢，静态具体验证成立；实际资源参数、兼容协议和像素证据仍缺，不仓促占reserved/改公共版本，不撤#370可见归属接受。
- #941：确定无调用的旧爆炸消费者/清色helper、无读times/TTL退役已完成独核；实际8capture、600/9status、80wire、15grace及full全部exit0（103warnings/0errors）。三旧Scenario反射字段只作兼容，旧门不改PASS，待本票PR交付。
- #942：状态/Form不可靠变化消息恢复、稳态颜色/Flash、Keybullet时间与shadow、C3Playing/无clip待独立反驳。枪瞄准/手持续挂点、音频双来源、Freeze/Once仅缺证登记，不按名字声称全无实现或扩罕见guard。

## 基线与历史证据

实际基线D2 wire95、共享播放28、Coal pending6cases/314checks、分析器32tests均exit0；旧Pending桩Play漏同步头后由#931修，不拿原绿证明连续播放。#369 23/23、#370 11/11、#371 10/10保持；v7 Spectre两槽FAIL/max12及#194粒子散布缺证不改写。严格同seq收到值、播放头与像素分开。

本轮不做实机/Steam/异地四端/全流程，不部署或发行，未用WINDOW、不倒填N/T。各功能票合入后行政关闭仍注明实机未验，不当全功能通过；父#928继续开放。

## 输出与清理

已结束固定检查的自有TEMP生成源码/EXE/编译scratch/DLL均核绝对路径、祖先重解析点、owner与活跃消费者后清理；保全部修前BLOCKED/FAIL及修后轻量result.log/result.json，无清理BLOCKED。基线wire/playback生成物也已清，不重跑删除后未运行检查。当前活跃候选源码worktree用于PR/回退保留。local、正式插件、游戏资源、存档配置、.codegraph及他人产物未动；不统计回收字节。
