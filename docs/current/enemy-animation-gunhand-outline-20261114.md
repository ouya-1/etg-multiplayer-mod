# #939 GunHand 独立描边显隐（2026-11-14）

父审查 #928；发现基线 b801cc46，实际隔离实现/执行基线为已接受 b6b1e24c。

## 问题与最小实现

PrepareReplicaGunHands 原 factory 已为枪/手创建描边，却仅缓存本体renderer；节点active取两可见位OR，手可见/枪隐藏时枪描边未随枪关闭。只在绑定时把每个枪/手所属描边renderer分别纳入已有gunDrawn/handDrawn缓存，各查询一次，原Apply按两独立位切缓存不变。无新helper，不改父级/瞄准/攻击/AIShooter/版本。

## 实际检查

- 修前：191项，88 PASS / 103 FAIL，exit1，编译成功无warnings；真实本体/描边输出与一次查询计数失败，不是仅诊断字段。
- 修后：191 PASS / 0 FAIL，exit0，无warnings。2 controller、4组合、12次Apply、4次outline查询。
- 独立完整私有编译一次：482源码、63PNG、18依赖，compiler/runner0，101 warnings / 0 error diagnostics。
- 独立窄静态核验无阻断：factory先建outline；原生查询返回单数组或四槽空/非空混合，循环不串缓存；完整Tick只在未绑定时Prepare，稳态Apply无查询。
- diff检查首次因新增块CRLF产生trailing whitespace exit2；随后仅该块行尾与原LF统一，diff仍+17/-2，diff --check exit0。产品语义未变，不重跑已结束测试/编译，原格式失败保。

## 证据边界

runner截真实完整Stack/Prepare/Apply；factory/outline/Unity是明确桩。重复Apply证明该方法不重查，完整Tick稳态跳过仅静态核实。未显式执行单描边/全空数组或后续重建，不追加票面条件，不声称原生创建/材质/层级或像素验收。

仅源码/离线，不实机、部署或发行，未用 WINDOW，不倒填 N/T；保 #369/#370及所有既有接受/失败/缺证。

## 清理与交付

自有 TEMP 源码/EXE与编译scratch/DLL已核绝对路径、祖先重解析点、owner及活跃消费者后清理，无 BLOCKED；保全部修前失败和修后 result.log、编译 result.json。local、游戏资源、正式插件、存档配置、.codegraph及其它会话产物未动。自有提交PR供后续轮接纳，不保证后台融合。
