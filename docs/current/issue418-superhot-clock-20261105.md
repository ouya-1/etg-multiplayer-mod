# #418 全楼层手表钟：开放候选

日期：2026-11-05。refs #418 #8 #13 #14；基线`f6d04783`、分支`fix/418-superhot-clock`、独占稀疏树`../etgm-418-audit`。只实现A全楼层合格席位max的手表合成项，不扩全时钟/径向慢速/Boss框架。协议**154 / 0.154.0**：开放PR424已用152、PR426已用153，本票不混用、不包含或合并其内容。正式下载仍151，未发行/部署。

## 原版与规则

wiki [Super Hot Watch](https://enterthegungeon.fandom.com/wiki/Super_Hot_Watch)只作覆盖面；wiki的1/60与源码0.01冲突，以`decompiled/SuperhotItem.cs:22`为准。

`decompiled/SuperhotItem.cs:10`原资格为已拾取、非加载、允许AllInput/OnlyMovement、未坠落且活着；`:13`真实Velocity/MovementSpeed连续夹取，`:14`本地双人已max且无房间过滤，`:23`只有该持有者roll把自己的项置1。`:27`按每物品source Set，`decompiled/BraveTime.cs:85`各source相乘，`:96`写全局时钟。

**A全局共享**：同层已进入、当前连接、存活/未落坑且可移动输入的席位移动比max。每有效手表保`.01→1`，持有者roll只使自己的项1，多表仍乘积；两静止表`.0001`。不选同房max：同房不能隔离全局时钟，却增加房间判定。非持有者roll只通过实际移动比，稍动不等于完全正常速。规则已自主确定，无用户拍板。

## 最小实际实现

- `src/EtgMultiplayerSuperhot.cs:27`仅手表Update中原生Set调用替同栈代理，保base.Update/原active/掉落/Destroy；`:45`仅sessionStarted接管，监听/等待阶段继续原生。网络只清该手表的旧本地source，不删除其他倍率。
- `src/EtgMultiplayerSuperhot.cs:56`从真实PrimaryPlayer一次采集资格/移动比/roll/有效PickedUp+Owner手表数。客机复用`ClientFloorEstablished()`区分楼层已确立与本端资格：本人落坑/NoInput仅上报零样本，不撤仍适用的主机项，OnlyMovement不被通用readiness误挡。
- 主机枚举已连接/loadedFloor相符的Peer，无同房条件，max后按非roll持有者表数乘积。客机只读主机项；其他Boss/挑战/hit-stop来源不重复乘入。
- 两条新24字节消息`0xD6`上报、`0xD7`主机状态，复用现役floor/session/origin。保持原87字节pose、38字节武器和17字节room footprint原样，不私占尾部。上报字段：`+6 roll/+7 revision/+8 seq/+12 ratio/+16 count/+22 floor`；状态`+8 seq/+12合成倍率`。
- 同现有非缩放cfgSendRateHz周期重发，资格撤销也发送零样本，不依赖pose成功。边界只检形/finite/range/count一次，handler直接读类型字段；序号沿现役wrap比较，不新增ACK/TTL/身份回执。
- `src/EtgMultiplayerSuperhot.cs:144`使用独立child GameObject网络source，不能复用plugin.gameObject（Boss已有Clear）。结束仅清此来源。ClearEnemies、ClearPeerState、client DropConnection与重绑ResetRemotePoseState接清理；ReleasePeerOrigin三行清保席重连样本/水位，避免复用旧Peer压新进程seq。

## 实际静态与构建证据

实现/命令执行/独立只读审查分开；审查者没有执行checker或编译。初版7/7文本checker和编译0错误真实，但独立审查发现两处P1：pendingStartSeen误将本端落坑清全队钟，hosting提前接管而session未开不计算。初版不接受，旧结果保留；修后改楼层确立采样与一致session gate，独立定向静态ACCEPT，不代算法或原生通过。

- `tests/test_superhot_static.py -v`修后**7/7**，只源码契约，不实际运行游戏算法。
- 专属opcode入口初次在稀疏树缺Roslyn引用；只读main入口指向此src后，D6/D7有dispatch但审计delta漏登记而失败。仅本票测试新增D6/D7集合及可选ParserDirectory（默认原样），显式复用已有parser引用、不复制/编译工具。修后**170/170 reachable、policy169、reasons0**；既有失败不改写。
- `tests/test_opcode_reachability.ps1` PowerShell7 AST语法0错误；无新哈希或生成物断言。
- 唯一候选构建使用#414开放PR417正常整改入口，工具源`c9be5d38`，直接SourceDirectory读自己src；未执行main旧hash/local入口、未合并工具PR。
- 修后PlanOnly `%TEMP%/etgm418-plan-r2-99f4867b5b02468b8c0fdfc53892fa84`：388源/63PNG/18引用，compiler未调用；scratch DELETED。
- 修后完整编译 `%TEMP%/etgm418-build-r2-5268f72fcfda44bf9d309843a3fc202a`：csc exit0/0错误/73条既有警告，child EXITED/drained=true、scratch/rsp/原始编译日志DELETED。只构建资格，不借#419/#420结果。
- 初版PlanOnly=`etgm418-plan-bc2f80b8e93947838f36f8ab0a3fc55a`、build=`etgm418-build-e515125225d24bba8b5e0f7b654c0d1f`保旧结果；旧DLL已被修后替代，不作为当前候选。单独清理该自有旧DLL的整条命令被策略拒绝，删除未执行，BLOCKED_BY_POLICY，不换方式重试。

## 验收与后续

- [x] C1 参与集合、连续倍率、roll归属与多表乘积实际源码，独立静态复核。
- [x] C2 主机合成、客机应用/清理、无本地重复来源与真实生命周期接线；限定静态接受。
- [x] C3 TEMP-only PlanOnly、完整候选编译与相关checker实际执行。
- [ ] C4 正常原生四人移动/命中/碰撞/枪冷却与慢速连接行为；本轮不执行。

当前进度：已勾 3/4（本轮 +3）。上述是源码/构建子项，运行期`unverified`；协议154联机、151/152/153拒混连、发收相位、几何/冷却、正常死亡/救起/掉落/换层/离会与单多手表菜单联动均后续实机。不用传送/免伤/强杀造通过；本轮未用WINDOW、不补N/T。

未启动/停止游戏或Steam、未Unity/Wwise方法体执行、未部署/发行、不推main、不合并或关闭票。未改AGENTS/README规则、原版数值/资产/存档、不新增防护/try-catch/hash/身份回执。主树WIP阶段只读，转净后仅本票树编辑，他人Boss源码/测试不动。

编译工具已清自己scratch，保当前DLL/result与必要轻量旧结果；历史TEMP重复API页删除被策略拒绝，保BLOCKED_BY_POLICY、不绕过。稀疏树未materialize历史local/资产，结束检查绝对路径/祖先重解析/消费者与依赖后仅移除本票树，不旁路local规则、不统计回收量。
