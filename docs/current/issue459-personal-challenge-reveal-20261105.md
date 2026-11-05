# #459 挑战揭示：B，最小开放候选

基线 `5c6e46be`，协议151。refs #459；关联 #8/#14/#420，挑战房生命周期另归 #457，不把缺少随机组同步算成本票完成；[开放PR463](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/463)不合并。族矩阵位于 `fix/457-challenge-room-semantics` 分支的 `docs/current/challenge-modifier-semantics-20261105.md`。

## 1. 原版行为

[wiki实际索引](https://r.jina.ai/https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)写入房时短暂慢速便于读挑战。[官方raw](https://enterthegungeon.wiki.gg/wiki/Challenge_Mode?action=raw)直连403。`decompiled/ChallengeManager.cs:178`创建本端文字/图标，以INVARIANT时间位移、SFX、淡出及暂停显示；`:184`注册manager GO的0.1，`:241`/`:242`连续clear/register恢复，`:257`清源。

## 2. 单人假设

一块屏幕读提示可借全世界时间；原本地双人同屏没有另房独立战斗者。

## 3. 多人破坏点

一端揭示拖慢其他房；各端本地倍率又让步长/命中与主机分叉。跳整iterator会删文字、图标、声音、淡出和暂停显示。Clear删除整个源，不能靠事后Clear保住同源因子（`decompiled/BraveTime.cs:41`、`:65`）。

## 4. 候选（3项）

- B：保个人揭示，网络会话该iterator的Register和Clear都不写钟，离线原生；无需协议，但揭示不赠慢速安全窗口，仍可能受伤。
- A：主机共享揭示慢速；原演出忠实，但拖慢所有房且需事件/生命周期协议。
- D：跳揭示；省实现但删原提示，否决。

## 5. 推荐B

提示属于看它的人，不借其他人时间；只取消自身慢速，不承诺世界总倍率为1，其他Adrenaline/手表/Boss源仍按自身规则。本项不包括Don't Blink光锥或其他modifier的个人视野。

## 6. 最小影响面

`src/EtgMultiplayerChallengeReveal.cs:11`定位原iterator的MoveNext；`:19`只把两种clock调用operand换成同签名wrapper；`:37`/`:44`网络会话无Register也无Clear，离线原参数调用。`src/EtgMultiplayerRooms.cs:70`只接一行安装。产品新增51行＋接线1行；无状态、HashSet、timer、cleanup、try/catch、全局BraveTime补丁、guard/备用路径或新协议。原UI/选项/抽取/数值/资产/配置不改。

## 7. 静态/构建结果

- `tests/test_personal_challenge_reveal_static.py`真实运行6项通过：接线、签名、只改operand、网络no-op/离线实参、UI/无关source原路径、无新状态。是静态checker，不是执行原生UI。
- 使用未合入 **PR417 / #414** 的工具候选 `c9be5d38`：`tools/build_review_candidate.ps1 -PlanOnly -SourceDirectory <本票src> -OutputDirectory <独占TEMP>`通过；同入口全产品私有编译exit0、0错误、73警告，390源码/63PNG/18引用。不RetainCandidate，编译child已退出、输出读完、scratch/DLL已清，无共享build/插件写入。
- 独立只读复核确认接线到原生`<HandleNewChallengeAnnouncements>c__Iterator1.MoveNext`，真实IL有2处Register＋2处Clear、Dispose无时钟调用，原生/wrapper静态签名与call栈匹配；仅替operand、网络两调用均no-op、离线原参数，UI/SFX/INVARIANT路径不改。复核发现测试多行正则flag曾误入`msg`，已改`re.compile(..., re.MULTILINE)`并重跑6项，独立回读确认漏检解除。此为源码/程序集元数据资格，不是实际Harmony安装或UI效果验收。
- 无游戏/Unity/Steam/Wwise执行。main旧身份/哈希构建工具未运行，不把工具开放候选当main已合入。私有构建的临时response/log/DLL已由现役工具清除；本轮清两个轻量result.json目录的命令被策略拒绝、未执行，保持`BLOCKED_BY_POLICY`，不换方法重试。
- 独立执行核验者另跑checker，6/6、exit0；`git diff --check` exit0。只读回核两个构建报告的工具/候选路径、PlanOnly不执行编译、PrivateCompile exit0/drained/EXITED、0错误/73警告及cleanup=DELETED；没有再次编译，不把报告回核冒充新构建或原生验收。

## 8. 待实机与进度

离线选项开/关保持原0.1→1演出；网络主客进入挑战房，文字/图标/SFX/淡出/暂停显示完整；另一房正常战斗，揭示不写自身钟。叠Adrenaline/手表/Boss慢镜不清其源，正常停止/换层另验，不传送/强开门/强杀。未用WINDOW，无N/T实测，不倒填旧口径。

- [x] C1 目标/接线/仅operand替换经独立静态核验（源码＋真实IL，非原生效果）。
- [x] C2 定向静态checker与网络/离线同签名路径检查通过（非原生资格）。
- [x] C3 私有PlanOnly及全产品编译通过（仅构建资格）。
- [ ] C4 离线/真实联机演出、独立房与叠加源原生验证。

当前进度：已勾 3/4（本轮 +3）。未合入、运行期unverified；本票保持open，不合并/部署/发行。

## 收尾阻断

`%TEMP%/etgm-459-plan-fc427e7e176249be97f00de3018e8641`、`%TEMP%/etgm-459-compile-aa73abbaaa4c496b8c1e425300ebe38e`仅剩工具最小result，保留因清理命令被策略拒绝，不声称已删。自有`etgm-459-audit`完整checkout带历史tracked `local/` 和 `assets/`，不能用worktree remove绕过local专用入口；现役prune仍要求已取消的SHA门，记BLOCKED，不执行旧schema/补录/直接删。开放分支/PR是当前候选，工作树保留等待合法收尾；未触碰主工作树local、资源或他人进程。
