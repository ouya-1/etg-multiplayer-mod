# 小怪动画全链审查（2026-11-14）

父票 [#928](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/928)。审查基线 `origin/main b801cc46`（wire255 / compat275），独立工作树；主区正在合并的280候选不当已接受基线。主区未提交 `codegraph.json` 与两份 OFFLINE_FAST 文件未触碰。短 Goal / Status 由主线合并会话维护，本专题按范围更新。

## 范围与责任

- 身体快照收发、复制体绑定/退役、武器挂点、激光 tell / BeamHold、专用子部件与 Spectre 专线：独立只读审查进行中。
- 0x1D Coal `eyes`、0xC4 Snake/Wolf上半身、0xC6 Dynamite `vfx`/`spark`、0xD2 通用子动画：对照原生 tk2d 的 Play / SetFrame / UpdateAnimation / ProcessEvents；专用链独核已给出具体反例。
- 死亡附属、碎片/粒子、形态/状态/材质、帧事件与脚本音频：独立只读审查进行中。
- Boss intro、敌弹0x30、币终态等归其它会话，交叉发现转交，不竞争修改。首次宽范围review跑到主区挑战/钻头候选，未列本任务成果；已交主线会话反驳核验，不按其未核发现改小怪代码。

## 当前明确子票

| Issue | 具体问题 / 限定修复 | 检查与边界 |
|---|---|---|
| [#929](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/929) | 0xD2 Build 每记录11个 GetBytes 临时数组（包头另1个）；复用已有 ProjectileWire 小端 writer，字段/偏移/符号/采样不改 | 修前新分配检查已真实 FAIL：1000个单记录包编码448000、只分配返回数组64000，第96检查；不是编译失败。修后97项exit0：records1编码/单输出均64000，records36均1184000。完整编译467源/63PNG/18依赖，exit0、100warnings、0errors；独立静态核验未发现阻断问题：原offset/宽度/负short二补码保留，计量区间外暖机与同长度输出数组对照有效；只消除编码临时数组，不声称传输零分配或实机帧收益 |
| [#930](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/930) | C6 正常入场 spark.enabled=false 发零flags，Validate/ReadRecord却拒零，连同vfx整包丢；零是合法布尔组合 | 独立静态确认；尚未实现/执行，不计通过 |
| [#931](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/931) | 1D/C6同clip纠偏只SetFrame、不改clipTime，下次Update回旧头；诊断漏frame/假resolved，Pending桩Play漏同步头 | 独立原生源码契约确认；尚未实现/执行。C4冻结逐包贴图不套此缺陷 |

## 已实际执行的基线回归

- D2 wire：95项通过，exit0。
- 共享播放分支：28项通过，exit0。只证明当前桩与分支，不证明原生连续播放或像素。
- Coal pending：6 cases / 314 checks / failed0，编译与测试exit0；生成exe/依赖已由runner清掉，仅result.log保留。桩漏同步CurrentFrame仍待#931修正，不用此绿覆盖该契约缺口。
- 子动画分析器：32 tests，exit0。保原v7 FAIL及其历史口径，不重算旧实机结果换绿。

## 保留的验收和未验边界

#369/#370/#371 已接受/关闭记录保留，原v7 Spectre两槽FAIL/max12及#194粒子散布残差缺证不改写。旧严格同seq收到值、实时播放头和像素是不同证据；当前修复不补造过去未记录的实际应用帧或时序。本轮不做实机、正式部署或发行，未用 WINDOW，不倒填 N/T。

## 输出与清理

本轮离线输出均为明确命名的自有 TEMP 子目录；不触 local、正式插件、资源、存档配置、.codegraph 或其它会话产物。#929命令checker已清修前exe/桩及空目录，保完整stdout/stderr/exit/清理轻量result.log。基线wire/playback的可再生生成物待本轮统一核所有权/祖先重解析点/活跃消费者后清理；未清之前不声称清完。
