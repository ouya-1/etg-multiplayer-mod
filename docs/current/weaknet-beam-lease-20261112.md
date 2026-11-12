# 活跃稳定光束刷新

2026-11-12，refs #849。基线 `1ba7082e`，隔离候选只改PlayerMeshes与两个窄测试。最新主线组合另核，不替换正式插件。

## 当前接收

已通过PR864合入main并关闭#849/旧856，3/3(+0)、实机未验；父#8/#373未因本票关闭。接受后主控核来源/绝对路径/owner/reparse/活进程与证据依赖，退役本轮重复compiler/test/result流、旧#840 DLL及已结束473r2重复compile/test日志；保Git轻量原文/原失败、当前#849/回退#848、活跃473 W/DLL和真实ParserRoot依赖，无回收字节统计。local/旧拒绝/正式资源/存档不动。

基线已接受PR861/main `dc0e3b42`，原PR856正常融合；受检`57ecd56a`，产品/完整六例fixture同原交付。当前非编辑各一次：完整458源/63PNG/18refs/compiler0/0diag100warnings（builder摘要），单侧compile/test0、7CS0649，六实际不同CASE均0FAIL、两child/outer0，无timeout、前后HEAD/status不变。源码/单侧适配与实际原文分立独立限定confirmed，见[当前结果](evidence-weaknet849-20261112/current-r1/result.json)和[原文核](evidence-weaknet849-20261112/current-r1/verification.md)。主控runner适配只去原Git负控取源/编译/运行并显式指当前fixture，五连续产品段/所有正断言/超时/自清保；原負8失败不重复。481PASS为循环断言非481场景。fixed只计六允许名行数，真实六种覆盖按fixture与日志逐名核，不冒Distinct门。3/3(+0)，实机未验；不代完整dispatcher/relay/具名枪准入。

## 条件与修复

主玩家beam已被Capture登记，ReadLocalPlayerMesh持续成功，但geometry/UV/颜色/材质等signature字段稳定超过750ms。原service一直同签名去重，收端完整frame却有750ms租约；首完整frame丢片250ms后清partial，稳定状态也没有再发机会。这是条件性源码缺陷，尚未证明具名原生枪会维持该signature这么久，不称所有光束均消失。

LocalPlayerMesh增加最近完整帧 **send attempt** 时刻；同签名只在250ms以内跳过，到期经原预算路径生成新seq完整帧，所有chunk尝试后记时。生产Send包装为void、Broadcast返回bool但此调用忽略其结果，故明确不是delivery时间；本地一次暂拒也由下次正常刷新补偿。没有改全部可靠或新ACK，没有混owner-incarnation/积压退休。

近期同签名去重、signature变化立即发送、frame/byte start预算、原子完整chunk、round-robin、End原1秒重复/tombstone、收端750ms完整/250ms固定partial TTL原样。

## 实际执行

编辑者停止写入后，主编排（非编辑者）冻结3个暂存文件，各执行一次。前后HEAD/暂存范围相同，无其他unstaged/untracked。没有将前轮wf-checker的哈希指令冲突BLOCKED改成通过，也不称本轮是checker执行。

- 真正Capture/Read/Service/Handle/Tick及wire依赖从实际源码连续段提取；原产品由 `git show 1ba7082e:src/EtgMultiplayerPlayerMeshes.cs` 获取，正负用相同完整fixture。
- 六例：stable、drop、wouldblock、change-budget、round-robin、end-ttl。候选compile0/test0，六例0失败；原产品compile0/test1，六例8失败（相关断言，不是8独立bug）。两侧7个编译warning。
- 正控481、负控197个PASS/FAIL输出行含真实接片循环。修复产生更多packet/sequence，所以循环断言量不同，**不是481个固定用例，也非正负同断言总数**。
- stable1400ms仍相同signature，多次新seq且remote不退役；首80vertex两片丢一片/一次WouldBlock显式桩，partial过期后稳定新完整frame恢复。变化立即发送、零budget/frame cap延期后完整恢复；2048vertex byte预算及32mesh framecap尾端下一tick服务；End/tombstone和停止刷新后的原TTL。
- 完整产品458源/63PNG/18refs，compiler0/0诊断、100warnings。编译与source基线同 `1ba7082e`；完整compiler原文/response已入口清理，仅结构结果，不冒称逐warning审计。
- 外层120000ms、局部每child30000ms、完整编译90秒。[原始命令与结果](evidence-weaknet849-20261112/result.json)含局部stdout/stderr及完整JSON。

独立Opus（12调用、3源码/测试文件）亲读补丁、真实mesh主链与fixture/runner、正负raw、局部compile原文与结果、完整buildJSON，限定confirmed。全dispatcher/relay省略，fixture Magic/ProtocolRevision231/MaxPeers3/DTO自声明、不是当前协议提取；同常量局部收发不证明完整准入。250ms是due门槛而非精确周期（样本可到300ms）；不保证任意饱和。应用同基线/文件一致核对由main执行，最新main组合另核。

## 限定与清理

Unity数组getter复制、平移transform、资源/catalog、arrival、SDK接受和visual创建都是边界桩；无native具体枪、真实Steam/公网/像素/实机发生率证据。250ms是服务足够headroom时的刷新周期；没有任意饱和或长断网仍可见保证。原End和TTL仍负责真正停止后的生命周期，不以取消TTL隐藏故障。

输入是实际暂存源码/测试/runner。生成slice/exe和负控重复完整source、完整DLL/scratch已按owner/reparse/进程终态清理，保轻量原文/候选。含tracked历史local的worktree暂保，不强删；不触正式资源、存档配置/.codegraph；不统计回收字节。

未部署、发行或WINDOW。本子票合入不等于父#8/#373的全部武器/异地四人体验终验。
