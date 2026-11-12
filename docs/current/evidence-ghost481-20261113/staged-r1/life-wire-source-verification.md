# S1 生命与速度线形静态核

2026-11-13，独立 wf-verifier / Opus，12次只读调用、暂存diff及5个产品文件，未执行Git、编译或测试。候选W为 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-ab7e417720955a128`；basefd7fd612、MERGE_HEAD97678fec、24stage/frozen为主控交接，相关diff与已读源码吻合，不冒亲核Git。

**confirmed（限定静态）**
- Lifecycle256–309、626–645限定原PrimaryPlayer，直接同PC倒地；785–845设置IsGhost/灰色/输入并保tilemap与MovementRestrictor接线。
- GhostForm24–45在健康Die prefix读取MovementSpeed、非战斗倍率与MovementModifiers再乘1.5，localDowned不重采；Lifecycle848–884只新死亡ordinal/episode写anchor/speed，同episode heartbeat不覆写。
- Protocol663–664 wire255/compat264；Vitals25/35/331–353组包124B（anchor112/116、speed120）；Lifecycle21/1488–1533组包256B/record60/speed+56，1543–1584读取相同字段并保复活类型+51<=5及header5<=1。
- Recovery37–60 copy/equal含speed，239–244与297–303 down重建/发布同步localGhostSpeed；97、143–144用实际inventory两枪getter。
- Lifecycle1114–1175保Hero→commit门→Cookie→Chest→Boss→普通分派，955、1028–1029保探索清理与恢复复位顺序。

**unverifiable / 不提升**
- 原生0HP、灰色显示、Die相对OnPreDeath真实先后、右向voluntary探测是否完全等价原生正常移动能力、Harmony实际安装。
- IsNetworkGhost/RestrictGhostMovement定义不在五文件，仅核接线，不是墙行为证明；外层admission/ValidateInner只diff见0x34尺寸变更，未完整审。
- 未读save序列化，不因无save diff称存档恢复全链已验。
- 只收到主控执行摘要，未读raw/命令，不能把full或源码合同当行为验收。Hero r1 compile0/test1、1434/4保FAILED；随后Chest/Boss/NumberTwo未运行。

本scope未发现已具体反驳成立的新RAW，静态有限确认不是全量正确或运行期PASS。原失败和缺证保持。
