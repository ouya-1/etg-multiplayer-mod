# #318 蛇王黑化血条补证（2026-11-01）

## 范围和基线

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318) 与 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。从PR408之后的main继续，复用现役 `boss-presentation-ammoconda-room` 原生二层蛇王房和已有A-only Force前提；本轮增加默认关闭的只读血条量具，不重做已接受的节段通道。

当前分支 `test/318-bossbar-readonly-20261101`；源码/测试候选提交 `7a9556e0`。文档收尾和PR编号另在实际同步后记录，不把后续文档提交当原生候选。

## 实际执行

1. r1/r2的编译、测试及量具问题保持失败记录。修正真实enemyStates字典键、boxed Color32、合法负实例，消费者记录错frame身份后不因status=missing降级，重复实例异常可正常写JSON。
2. r3离线52项血条回归、54项旧节段回归、21项真实类型形状和完整产品/探针编译等已通过。这只验证量具与分类契约，不是血条原生/像素验收。
3. 血条第一次新双端窗口 `build/issue332-boss-current-20261101/native-forced-r1` 已结束，wrapper运行层 `NATIVE_OBSERVED_REVIEW_REQUIRED`。A/B均终结；保存豁免不代表隔离成立，也无正式插件永久部署。
4. 原生日志A307条、B289条漏 `selectedBar`、`controllers`、`wireFrame` 三嵌套键，共596条必填形状失败。实际分类exit1/failed保留；不是没有采样，也不据此判断产品HP/UI失效。

## 当前修正

- 用只服务当前DTO的普通JSON写出代 `JsonUtility.ToJson`；支持现有int/string/对象/数组，保字段和字符串转义。没有旧serializer备用分支。
- 新增真实DTO/方法切片回归 `tests/test_bashellisk_bar_json.ps1`，继续执行52/54项回归、真实编译与新双端。
- 按用户2026-11-01规则，当前checker、shared runner、参数自检、FullRun分类/回归、Boss路线和必要存档备份入口取消测试哈希计算/比较。候选用commit/PR，不再生成patch/manifest/inventory身份回执或回收统计；必要备份、owned进程管理和真实功能判据保留。

## 结果边界

- 未新增血条产品子项验收。票正文已更新：#318 `0/6（本轮+0）`、#332 `0/32（本轮+0）`，两票保持open。
- 原生有1.5秒填充动画；不由FillAmount与HP比例短时不等判bug，不把`end-of-frame`当LateUpdate执行证明，不按序号/近TickCount配A/B同刻。
- 工具的 `productAcceptance` / `pixelAcceptance` / `issueClosureEligible`仍false。原样本分类failed不被后续好样本或工具通过覆盖。
- 路线编辑者超出parser-only范围，自行四次运行route测试并删本轮system-temp输出；该自测不作为独立checker证据。调度通知显示20工具调用，编辑者自述15调用，两者未调和，不据其自述记独立验证。

## 每轮清理

第一次血条窗口已删本轮复制的BepInEx core/cache/patcher、两端复制插件、生成探针辅助程序、重复编译输入及Boss截图。**清理失误：原计划保留的A/B0200、0400也被删，未实现四图保留**；保A/B原日志、原failed分类/运行终态、原index、失败时观察器和必要存档配置。完整窗口原样回放已退役，不补造图片或将不可复查图记作通过。未触碰正式插件/资源、local、旧保护拒绝或其它任务文件，不统计回收字节。

## 候选7a9556e0的新结果

- 独立固定16项检查全部exit0：血条52项、真实JSON方法15项、旧节段54项、参数自检6项、路线26项、真实路线记录器13项/3负控、Goal128项、必要备份、存档元数据75项、运行判据138项、FullRun80项、现役fixture编译/自检及完整产品/探针编译。另从同提交抽取的可丢弃输入执行93项/5变异均检出。这些只是量具/工具/编译证据，不作产品验收。
- 新双端 `native-json-r2` 于18:00:42–18:02:57结束，wrapper为 `NATIVE_OBSERVED_REVIEW_REQUIRED`，真实exit0，两端owned进程均disposed。必要Slot/云配置备份在本轮support目录，不永久部署插件。
- 新真实JSON：A288、B270条，非法JSON/必填均0；每端实际出现selectedBar/wireFrame对象和controllers数组。A有102条、B有103条选中原生血条读数，真实同wire25、黑化标志1、登记为主controller单条段；原生日志A1215/B878可复查。
- 完整分类仍 **exit1/failed**：A68、B48条未登记，合116条 `HEALTH_NOT_REGISTERED`。不删除早期记录、不用后续好样本洗掉失败；存在可用登记样本不等整相位已验收。原生1.5秒填充动画、样本相位与原生LateUpdate执行边界仍保留。
- 已独立确认产品死亡材质捕获异常：A/player.log10580–10604的两栈在产品`BashelliskDeathResources`/`Sampler`/`Capture`，同wire25在remaining8秒时结束捕获。`samples=2`在采样前递增，不等成功发送两帧；不是夹具取材质异常，也不据此判像素缺失或原生死亡协程停止。后续单范围修产品材质目录/legacy匹配，不靠新guard或备用路径。
- 新窗口及离线临时源、程序集、缓存与重复输入已清理，保原日志、分类、执行结果和必要备份。**同一清理表达式也误删native-json-r2计划保留的四图**；主清理前确实查看A/B0200且画面可见条，但原图现不可复查，不能记正式像素验收，索引中的已删项不是现存图片。没有为补图重复旧窗。
- #318正文0/6、#332正文0/32，本轮+0；不关闭两票。量具JSON与当前无哈希入口检查点可提交，但血条产品完整验收及死亡材质缺口继续。

## 尚未覆盖

新窗口未验证真实Steam/异地四端、正常未增血难度、完整黑化血条生命周期或性能。取消哈希后的recovery/fault辅助路径没有新实机执行；组合静态核验只确认已读子项，完整辅助消费链仍未核验，不把保留Assert调用当恢复功能通过。
