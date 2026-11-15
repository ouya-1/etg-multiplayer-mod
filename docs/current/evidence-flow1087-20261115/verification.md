# #1087：恢复时同角色高亮仍须创建玩家

基线`2fe41037`，产品`62c1b089`，测试`78c8e875`/`f6a6bcf0`，最终组合`7c43c295`包含已合菜单PR1084。PR1088；3/3仅源码/离线。主代理实现、Noether隔离编写夹具、Wegener执行、Parfit独立静核。未实机/部署/发行，未用WINDOW，N/T不适用。

## 修复与原版依据

Foyer.HandleCharacterSelect每帧更新CurrentSelectedCharacterFlag，只代表高亮。原SelectRecoveredCharacter在PrimaryPlayer为空时因同高亮早退，无法创建保存角色；低余额Eevee/Gunslinger也无法走普通收费确认。删除该早退，继续现有免重复收费恢复提交，且只有高亮不同时才输出纠正日志。原资格、alternate过滤、已有玩家/防重、正常5/7费用和主机枪手专项例外不变。

原生OnSelectedCharacter(0f, flag)在首次yield前加载并实例化角色、设置PrimaryPlayer和触发费用callback。现有包装临时清所选旗费用标记，首段结束即还原，所以本次不需要改费用机制。原#494验收不由本票改写。

## 实际验证

| 检查 | 实际结果 | 证据 |
|---|---|---|
| 真实产品/原版方法组合 | 45项/0失败，compile/test/runner均0 | character-r1.json |
| 重加同高亮早退 | 45项/12目标业务失败，compile0/test1/runner1 | negative-r1.json |
| 首轮完整编译 | 501源码、0错误、102警告，工具/编译退出0 | full-r1.json |
| 合菜单后的最终完整编译 | 501源码、0错误、102警告，工具/编译退出0 | full-r2.json |

命令：`tests/test_recovery_character_cost.ps1 -OutputDirectory <全新TEMP/etgm-resume494-*> -RoslynDirectory $PSHOME`。负控加`-NegativeControl same-selected-early-return`。runner对负控仍走普通失败出口，原`status=FAIL`保留；有效性来自编译成功、完整45项以及Eevee/Gunslinger/Pilot各四项具名创建/防重断言失败，不以非零退出本身判断。没有将失败结果改写PASS。

已纠正旧夹具`same-selected-client-character-retains-existing-noop`错误预期；旧历史结果保持。新用例检查三角色仅高亮无玩家、低余额不收费、yield前后重复不创建、费用标记复原、输入锁前后状态；另独立覆盖selecting但无玩家、已有玩家、无journal、空旗标、锁定/alternate、主菜单、不同高亮及正常5/7收费。

Parfit已独核产品与最终夹具：实际抽取四个产品方法及完整原版OnSelectedCharacter/HandleInputDelay/PlayerCharacterChanged/CanBeSelected/OnSelectedCharacterCallback，未用手抄业务判断替代。`f6a6bcf0`只改替身SetActive参数名以匹配原版具名参数，不是产品修复或失败重写。产品与夹具无静态阻断。

## 边界与清理

Unity prefab加载/实例化、原生协程调度、UI/摄像机/物理、先决条件查询和统计存储是明确端点替身。创建调用、费用callback及输入锁写入由原方法执行；首次MoveNext模型验证零延迟首段的费用顺序，CompleteCoroutines不证明0.33秒或Unity真实帧序。未执行完整高亮输入循环、楼层恢复/握手、Steam或真实玩家创建资源。

所有运行输出为全新TEMP直接子目录。runner核绝对路径/祖先/重解析点/所有权后删除本轮抽取CS与EXE，独立执行确认无生成物残留；完整编译未Retain并自清，仅留JSON/轻量日志。隔离树仍是活跃审计输入，既有tracked local未动。源码301，安装271与发行284未变。
