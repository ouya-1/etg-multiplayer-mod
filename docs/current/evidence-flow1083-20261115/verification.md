# #1083：个人菜单与原生选角/选枪输入

基线`9b1abece`，产品候选`6f65bbf3`，PR1084。最终测试输入`801e552a`已融合NPC PR1082和武器PR1080，源码compat301/wire255；安装271及发行284未变。主代理实现、Pascal隔离编写夹具、Wegener执行、Bohr独立静核，未实机/部署/发行，未用WINDOW，N/T不适用。

## 行为与限定

- 两个真实iterator的IsPaused getter接已有PersonalPauseInputActive：Foyer.HandleCharacterSelect在菜单后不选角；GameUIRoot.HandleMetalGearGunSelect进入原生退出及收尾。
- 轮盘保原选枪提交、短按quick equip及倍率来源配对，只清metal gear输入键，保个人菜单、恢复和结算输入键；不引入全局暂停。
- Foyer原生pauseMenuWasJustOpen继续抑制关闭后第一次确认。个人菜单真正关闭后，现有隐藏postfix与下一帧InvariantUpdate清输入，不由轮盘误关。
- 原#419/#420的3/4与实机缺证保持，普通图鉴误胜利属于已合#1011。未证实的图鉴关闭永久锁不改。

## 执行结果

所有输出为全新TEMP直接子目录；附带JSON只保最小结果。

| 检查 | 输入/输出轮次 | 实际结果 |
|---|---|---|
| 完整编译 | `6f65bbf3`，full-r1 | 501源、0错误、102警告，工具/编译退出0 |
| 完整编译 | `fa7acdcf`，full-r2 | 501源、0错误、102警告，工具/编译退出0；不代后续weapon组合 |
| 最终完整编译 | `801e552a`，full-r3 | 501源、0错误、102警告，工具/编译退出0，含weapon301组合 |
| pause源码契约 | `8f1758c0`，pause-static-r1 | 16/16，退出0，静态检查 |
| 旧输入hooks | `8f1758c0`，pause-input-hooks-r1 | 正控14/0；Hover/Click/advance各14项4个预期业务失败，整体runner0 |
| gun select源码契约 | `fa7acdcf`，gun-select-static-r1 | 7/7，退出0，静态检查 |
| 完整原协程与产品安装 | `fa7acdcf`，menu-r1 | 180/0；五负控各准确命中一个业务FAIL |
| 修订完整原协程与产品安装 | `801e552a`，menu-r2 | 208/0，编译/测试/runner退出0 |
| 修订六负控 | `801e552a`，menu-neg-*-r2 | missing-foyer 4/1、missing-wheel 70/1、world-pause 63/1、missing-time-hook 72/1、early-menu-unlock 10/1、wheel-hides-menu 75/1；每组编译0/测试1/runner0，精确目标FAIL |

命令为`tests/test_personal_menu_input.ps1 -OutputDirectory <新TEMP>`，负控用`-NegativeControl`对应上述名称；旧回归入口为`test_personal_pause_static.py`、`test_personal_pause_input_hooks.py`、`test_personal_gun_select_static.py`。完整编译用现役`build_review_candidate.ps1 -SourceDirectory <本树/src> -OutputDirectory <新TEMP>`，未RetainCandidate。

## 首轮局限与修订

保留menu-r1原180/0，不将其扩张为最终证明。独核发现：只查输入键不能检出wheel误调用HidePauseMenu（隐藏postfix当帧尚不清锁）；Flush替身重建ActiveActions也额外清了原生不会清的动作。修订四处直接断言菜单可见/仍活动/无关闭帧，新增wheel-hides-menu对照；Flush仅记调用，按键释放由用例显式设置。安装顺序调为产品的GunSelect→PersonalPause。r2重新执行受到这些改动影响的正控与全部六负控。

## 静核与证据边界

原程序集IL：Foyer的IL_02d4、wheel的IL_0340各有一次暂停getter。两个wheel转译分别改时间倍率调用与暂停getter，操作不重叠且签名/标签保留。首次展开内部yield之后可能读取一次方向，但下一轮先退出，不推进最终换枪量；测试据最终选择判定，不宣称所有时机零读取。

Bohr已复核`801e552a`四处菜单状态断言、Flush端点及新增负控，原产品及修订夹具无静态阻断。#1083为3/3，仅本票源码/离线验收；PR合入后按用户口径关闭，实机未验。

runner抽取完整产品两个partial与原生两个协程，使用实际Harmony安装生成的MoveNext，只去具名参数标签以适配C#5。Foyer.OnSelectedCharacter、GameManager暂停/InvariantUpdate、返回按钮调用壳、UI渲染/动画、输入设备、Player动作/ChangeGun/quick equip及倍率写入均为端点替身。协程由夹具逐次推进，折叠子协程由替身即时消耗；不代Unity帧序/像素/真实按键/实例创建/Steam或全流程。测试保其它输入键，但未运行完整恢复/结算服务。少于两把枪的原生早退未列入本票用例。

每轮生成CS/EXE/依赖DLL在核绝对路径、祖先/重解析点、所有权及活跃消费者后清理。TEMP保最小JSON与轻量编译/测试/执行器日志，仓库仅收JSON和本说明；活跃审计工作树及既有tracked local输入仍有用途，未触碰正式插件/资源/存档/配置或.codegraph。
