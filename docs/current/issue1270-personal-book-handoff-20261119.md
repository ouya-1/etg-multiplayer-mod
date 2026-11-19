# #1270 个人菜单、死亡暂停与清层交接

基线 `b5bcfcd8`（PR1269），隔离分支 `fix/personal-book-handoff-20261119`。
当前进度：已勾 3/3（本轮 +3），仅源码/离线条件。PR1271已合入main，Issue按源码合入关闭、实机未验；专属Book1159/0与9负控、菜单636/0与加载/清层2负控、静态17及最终542源编译通过，实际IL/源码独立静核有限接受。[证据](evidence-five-sync-20261119/book/verification-r2-8b8b5580.md)。原两份INFRA保留。未部署、未用WINDOW；下文待执行描述为当时实现记录。

## 实现

- 从现有 `InstallPersonalPauseHooks` 接入 `PersonalBook`，未修改 Lifecycle/Mod/Protocol/Floors 或共享网络。
- `PauseRaw` 后缀在原生倍率、禁退、镜头和 UI 原因建立之后，结束旧普通书并移交个人菜单；随后同次 `DoGameOver` 原生调用可以建立死亡页。已有死亡书不在普通书终结范围。
- 个人菜单先走 `HidePauseMenu`，保持现有个人 UI reason 释放，再立即清原持锁玩家的 `etgm_personal_pause` 和个人状态；保留真正暂停、禁退、他源锁及倍率。普通手动退出仍保留次帧 Flush/解锁。
- `ClearPerLevelData` 前缀在原生根引用清空前完成同一书终结，再释放个人菜单。网络 Foyer 直接开书也纳入，不要求个人菜单 active，不增加 peer readiness 条件。

## 同步终结依据

先停该书 `AmmonomiconController` 的全部协程（打开/翻页/queuedUnlock/关闭），以及对应 `AmmonomiconInstanceManager` 的书签序列。清打开、解锁处理、排队翻页标志，调用原生 `ForceTerminateClosing()`。

随后直接取得原生 `HandleCloseAmmonomicon(false)`，只调用一次 `MoveNext()`。原生 `m_isClosing=false` 使 `AmmonomiconController.cs:615` 的动画循环不进入，立即执行 `:624` 后的页面 Disable、书签 Close、相机/GUI 关闭及状态尾段。内部 `HandleCloseMotion` 的两个循环同样因 closing=false 跳过，恢复缓存 Y 位置。产品没有 while 推进、没有等待帧、没有修改普通 Close 路径，也不依赖未消费的 doDestroy 参数。

打断翻页后恢复四个已引用页面的普通 shader，并补清原生尾段未清的 impending 引用，避免下次开书继续使用过渡材质或旧目标。页面仍由原生缓存持有，Disable 关闭页面输入/渲染与根对象，原生 Dispose/OnDestroy 仍拥有最终资源释放；未销毁重建书或重跑 Precache/Start。

## 解锁卡片

只在 `HandleQueuedUnlocks_CR.MoveNext` 的原生 `Object.Instantiate(Object,Vector3,Quaternion)` 调用点替换为登记包装，原分配只执行一次，所有者取该迭代器中的书引用。登记准确临时根，无全场景搜索。

交接时先结束旧协程，再将自有卡片根失活并销毁。**取消展示不调用 AcknowledgeKnownTrackable**，已显示但未确认和未显示条目均留原队列；正常输入已确认的条目保持确认。根立即失活阻止原卡片 Update 在书关闭或清层后补确认/访问旧根。自然销毁的记录在下次创建或终结时移除。

## 待独立执行

入口 `tests/test_personal_book_handoff.ps1`，参数 `-SourceDirectory <本树/src> -OutputDirectory <全新TEMP直接子目录>`；默认读取主仓 decompiled。候选和每个负控分别使用新输出目录。

专属夹具提取完整原生 PauseRaw/DoGameOver、三个公开书入口、OpenInternal、开关书/翻页/queuedUnlock 协程、书签协程和 PageRenderer.Disable，并运行真实 Harmony。引擎调度、资源、缓存加载、GUI/输入端点仍是替身，不能冒充 Unity 生命周期或像素证据。调度器每步只推进一次 MoveNext，不空跑等待。

覆盖 host/client/lobby/manual peer 下菜单、打开、已开、双向翻页、排队翻页、书签出现、未确认/已确认解锁卡片、正在关闭的死亡/清层交接；检查同次死亡页、旧协程无写回、他源锁/倍率、原生禁退、页面缓存保留、卡片归属和未确认队列。另保离线、Foyer 直接书、已存在死亡页和普通关闭动画边界。

负控：missing-raw-handoff、missing-level-book、old-coroutines、old-bookmarks、opening-stays、closing-stays、queued-turn-stays、untracked-card、confirm-cancelled-card。每项要求精确命中对应业务失败；编译失败不算负控成功。

旧菜单入口 `tests/test_personal_menu_input.ps1` 加载完整 PersonalBook 产品类，但新增原生依赖使用明确端点，仅保旧菜单回归兼容；生命周期结论必须来自专属夹具。`tests/test_personal_pause_static.py` 同步公共交接函数位置。

## 首轮执行失败与夹具修正

独立执行者对 `236672bc` 的原失败保留：Book 编译 0，21 条 PASS 后 `HandleOpenAmmonomicon.MoveNext` 越界，属于 INFRA；旧 Menu 编译 0，安装 Book Harmony 时 InvalidProgramException，0 条业务检查；Book 九负控和 Menu 两加载/清层负控未跑，静态 17 项通过。原证据位于集成树 `evidence-five-sync-20261119/book/verification-236672bc.md`，本工作者未改写。

本次仅修夹具：

- Book 删除 `frames.Count * 0.1f` 的总时长替身，改为提取原生 `GetAnimationLength`：逐帧累加 `frameTime * GLOBAL_ANIMATION_SCALE`，与开书中的累计帧阈值一致。原乘法和浮点逐项加法的舍入差可使最后一次阈值先于伪造总时长，导致多取一帧。保留 24 个开帧，满足原生短动画 `[0,9)` 与 `[23,Count)` 两段；scale 默认 1 与原生字段一致，frameTime=0.1 是夹具数据，不冒充资源值。新增长/短动画及非均匀 frameTime、scale=0.5 的完成用例。
- Menu 删除合成的 `foreach/yield` queuedUnlock 端点，改为提取完整原生 `HandleQueuedUnlocks_CR`，与 Book 专属夹具使用相同迭代器形态及分配调用点；资源/卡片行为仍为端点。旧端点源码已有实例字段读写，因此不把“缺 owner”当成已证实根因；新增安装前的真实生成 owner 字段检查。原 foreach 产生的 finally/迭代器控制流与原生 for 不同，改用原方法消除该夹具差异，保留完整产品安装及业务逻辑；精确 InvalidProgram IL 归因及修正效果仍待独立执行，不能仅凭改源码报通过。

本次修正 **未编译、未执行测试**；产品源码未变。完整产品编译和独立静核仍按主控分派。未使用 WINDOW，未生成运行产物，未触碰已拒清理的旧输出。
