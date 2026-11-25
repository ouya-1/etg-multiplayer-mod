# 联机项目审查验证

2026-11-26，第十三轮。基线`5013d2a6`；实际[PR1684](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1684)已合`3cf64e3f`，产品组合`ccad5b8e`、夹具整合`54c8fed0`，compat370/plugin0.370.0、wire255。本轮离线交付完成，全项目审查未完成。

PowerShell7/NoProfile，所有执行限离线编译、托管替身及被动程序集/资源读取。不运行游戏、Unity、Wwise或Steam，不部署、不发行。静态审查、作者编译与独立行为执行分别记；未用WINDOW，N/T不适用。前十二轮结果固定在[5013d2a6原验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/5013d2a67b07dc53affbe494e97bf38e80d989d5/docs/current/evidence-project-review-20261125/verification.md)，旧失败和清理拒绝不改写。

## 实际结果

| 子范围 | 独立执行 | 限制与静核 |
|---|---|---|
| #251 同伴抚摸 | Curie实际产品44/0，三个有效负控44/1、44/3、44/1；被动IL3项成立，最终组合构建过 | 整文件产品经三端队列替身执行Request/Started/Stop/Ended及真实relay方法，Unity/Harmony为桩；不是原生输入或像素通过。Chandrasekhar静核曾发现延迟Started覆盖商店动画，已修；Curie最终只读核owner/跟随/退休/观察双枪未发现普通流程阻断 |
| #639 燃烧爆点 | Curie候选18/0，旧源12个预期缺口，8个有效负控分别4/1/1/1/1/1/1/1失败；wire39/0，所有负控先成功编译 | 真实LateUpdate火分支、产品capture/队列/codec/receive/replay及World包装执行；Harmony调度、SDK和粒子出口为桩。Nietzsche有限接受已具身份端点的退休与去重；recovery身份公告抑制而D7先到的丢失窗口保留，不宣称端到端永不丢 |
| #638 临时Cosmic | Curie129/0，7个有效负控均命中指定失败 | 实际portal Interact/temporary setter/LocalShaderName/ClearOverrideShader及产品材质链，含真实ApplyRemoteMetalSkin两种退出顺序、base shader改变和body/material替换。Kepler独立静核有限接受；GPU/真实纹理加载和像素未验 |
| #527 529旗帜 | Curie独立609/0，四负控StaleAnchor26、DoubleDepth16、NoRestatement4、NoCapture4失败均为预期；作者12负控成立；被动资源10项成立 | 真实BattleStandardItem及附着/深度方法提取至CLR，产品采集→wire→visual执行。Boyle静核接受最终body挂点、源局部姿态/深度残差和生命周期；真实引擎调度/像素未验 |
| 组合构建 | Curie现役PlanOnly通过；full619源/63PNG/18引用、0错48警，compiler0、cleanup DELETED，无保留DLL | `ccad5b8e`实际源，主仓现役build_review_candidate的AST规则。仅构建资格 |
| 协议 | opcode233/233可达，policy230行/reasons0，20个解析/路由/policy负控成立；Hello30/0 | 首次opcode默认Roslyn路径不存在未启动，指定现存parser后通过，原入口失败保留 |
| 相邻回归 | Poincare：Event Retirement41/0及原基线负控、Reconnect Identity45/0、Death Presentation43/0 | 新模块只补范围外stub，不改原断言。这些结果不验证新模块本身；Death不是像素验收 |

LifeOrb、FirstFloor、PlayerShotLease、OwnedPresentation现役旧runner含已取消身份门，未运行；WeaponPresentation另写local，未运行。MetalSkin旧fixture适配前除新增缺桩外还有既有接口缺失，编译失败保留；本轮Cosmic专用夹具已执行真实MetalSkin方法，不能把它替换为旧fixture全过。

## 有效负控与更正

- #639：旧State/发送前出队无去重不能代当前可靠事件。新测试覆盖逐目标拒收、两事件中健康目标继续、受阻目标不越序、同handle新Peer及正常returning复用同Peer；后者由主线程追实际Hello链发现，已补ClearSlot同时退休来源与目标。原32条上限仍在，超限不承诺无损。
- #638：普通玩家从未激活时不发空状态；恢复所有权不能一直保留最初base shader，也不能清Cosmic后让MetalSkin缓存还原旧Eevee。7负控分别去除普通空包门、采集、最终consumer、纹理、NoStencil分支、更新基础shader恢复、修正metal缓存。
- #527：早稿按source身体相对姿态不能满足当前最终帧jetpack挂点；改采真实root.parent相对姿态，消费每帧读当前body attach point。已计算过的Height不再二次进深度。never-active不发空包，真正终点立即发并按已有心跳重述。
- #251：初稿把AllEnemies当属性、等待Started未复查queuedAnimation、Stop发送一次即丢pending，均已修；Started又复查原ghost/inputstate。测试作者首版提取/依赖编译失败，后由主线接手整文件产品与排队替身；错误int→byte来自fixture的mySlot类型，产品组合已成功编译，不登记为产品编译缺陷。独立44/0覆盖主客互换及client→host→另一client、精确key、两中心距离、拒收Stop补发、迟到Started、queued/ghost/input/combat/roll、重复旧请求和退休。三个负控仅分别去输入transpiler、Stop心跳、queued门；编译失败不算负控。
- 共享接线初稿在EnsurePoseNamespace首次绑定清四模块，会误删先到合法事件/状态；已移除。实际身份退休沿AcceptIdentityAnnouncement→RemoveRemotePlayer，主机连接退休沿DiscardConnectionWork，再加会话/楼层全清。

## 可追溯输出

以下均在`C:/Users/admin/AppData/Local/Temp/`，保轻量result/日志，不提交游戏程序集、反编译文本或生成二进制：

- `etgm-r13-cosmic-independent-12d59f5986104fdf9c61746a4b0bc7be/result.json`：129项与7负控，scratch已清。
- 抚摸green `etgm-r13-pet-independent-1a825d36b1d54f88a4e4937c1a427a79`、input负控`etgm-r13-pet-independent-81d789b4c3f04c1ea5473d401049bdc3`、retry负控`etgm-r13-pet-independent-858d3227158544099ea66538e1b3c99c`、queued负控`etgm-r13-pet-independent-aee32bb02d854baaa0efd841a750ad98`，各有result/日志，scratch全清。
- `etgm-burn-pipeline-5ba6520907a34e44895794f203321e12/result.json`：18用例、旧源、8负控与wire39，scratch已清。此前一次错误输出前缀在建目录前被runner拒绝，没有编译/行为结果，不重试该路径。
- `issue4-candidate-build-5174dea2bb6c46e5858aa6bcde5ceff3/result.json`：PlanOnly；`issue4-candidate-build-ae379d1aeeae4e4abbbfa0531f7dd48c/result.json`：最终full。源码HEAD在报告为ccad5b8e。
- `etgm-r13-hello-independent-585369e577db4f9593ddff4ff501910d/result.json`：Hello30。
- 旗四独立负控结果根：`etgm-r13-banner-b5cc1fbcc7704fb38e1e9fdfd189c722`、`etgm-r13-banner-6aa26cfbe62943f495859fca1693e9f3`、`etgm-r13-banner-533a0b10614249878a4072da96f77159`、`etgm-r13-banner-6746c4cea755418b943f2f9671fce05c`。
- 旗独立正向`etgm-r13-banner-2497d8afadcb4634bf989b447aae238b/result.json`：609/0、cleanup passed。
- 相邻三套结果分别在下节event-after、reconnect-after、death-after根的`result.json`。

来源说明：[抚摸](../issue251-companion-petting-r13-source.md)、[爆点](../issue639-burn-burst-r13-source.md)、[Cosmic](../../../tests/PlayerCosmicSources.md)、[旗](../../../tests/PlayerBattleStandardSources.md)。作者结果和独立结果不混记。

## 清理拒绝与交付状态

本轮夹具适配worker清理以下七个TEMP直属根的请求被工具策略拒绝，shell没有启动；Remove-Item循环及其后复核均未执行。**整个七根列为拒绝范围，不重试、拆项或换工具删除：**

- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-event-before-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-event-after-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-reconnect-before-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-reconnect-after-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-death-before-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-death-after-20261126`
- `C:/Users/admin/AppData/Local/Temp/etgm-r13-fixture-adapters-metal-before-20261126`

event-after/reconnect-after仍有可再生源码副本、生成C#及EXE；death-after的runner此前已自清生成物，只留结果日志。其余失败/编译未完成根保其日志或副本。拒绝不是产品失败也不是证据需要永久保整套输出，当前仅因保护拒绝保留。第十二轮14份桌技文件、第十一轮八DLL及更早拒绝均未触碰；unitypy_site13仍为只读依赖。本轮六工作树已在源码集成、clean、worker终态、绝对路径/全祖先后代无reparse/owner/无消费者核后移除；不触local、正式插件、资源、存档配置或.codegraph。

当前#638/#527/#639正文各2/4（+2），#251原文字判据仍0/0（+0）。PR合入后四票均按“源码已合入、实机未验”行政关闭，各一条≤300字结论，R项不补勾；父#6/#9/#10/#13/#14/#15/#332仍open。明确路径提交、逐待推提交安全检查与正常同步，本轮无任何原生验收，整体Goal保持active。
