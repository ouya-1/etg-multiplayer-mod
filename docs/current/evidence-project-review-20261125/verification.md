# 联机项目审查验证

2026-11-26，第十六轮，基线`94f00329`；#47最终产品`b265c38e`、整合夹具`23abdf19`，PR1688已合`503b87b3`，compat373/plugin0.373.0、wire255。限定离线交付完成，整体Goal未完成。PowerShell7/NoProfile，无游戏/Unity/Wwise/Steam运行、部署或发行；未用WINDOW，N/T不适用。

主线实现，Kuhn独立工作树编写夹具，Kant独立静核，Helmholtz独立命令执行。前十五轮固定在[94f00329原记录](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/94f003294585d98367e195edbc15f2ad8283b766/docs/current/evidence-project-review-20261125/verification.md)，旧失败、已接受证据与清理拒绝不改写。

## 实际结果

| 子范围 | 当前结果 | 边界 |
|---|---|---|
| 独立后处理夹具 | 最终237/0；PrefabStrength237/5、NoEnd237/5、FrozenCenter237/2、ForgetOnPoseFloor237/6，四负控命中 | 实际三个产品源、真实Harmony挂钩、摘取原Start/LateUpdate/Intro/Fade/Nova/OnDestroy及UV方法在CLR执行；Unity对象/材质/相机/时钟/Pixelator与传输是模型 |
| 独立资源 | 重新只读三bundle；169 charge[4]与155 objectToSpawn绑定成立 | 实际序列化Prefab参数，不是运行时或像素观测；最终237夹具使用这份新JSON |
| 独立全量构建 | 636源/63PNG/18引用，0错48警、compiler0、scratch/DLL删除 | 只读游戏程序集作为编译引用，不代运行或像素验收 |
| Hello compat373 | 独立30/0，compile0/test0，生成物清 | 实际sender构造/host admission前缀和旧入口投影；不代全握手/Steam |
| 协议路由/策略 | 独立240/240、policy237行/237audited/reasons0，SelfTest20项成立 | 11parser、7policy、1路由删除、1live分类；新终点与状态均实际可达 |
| 相邻Event | 独立current41/0，baseline41/20预期失败齐 | UTF8环境重跑后成立；首baseline编码读取失败保留 |
| 相邻Reconnect | 独立45/0，compile0/test0 | 新模块外围清理stub不验证新模块本身 |

作者首226/0及三负控，补peer-floor终点回归后237/0与四负控；独立首226阶段不代最后237结果。原#47八条均未新增勾选，r5接受条款不重跑。

## 本轮失败与修正

- Kant静核发现peer pose的floor迟到会删除已收终点，之后旧状态可重建pass。已改为只清画面、保序号/终点到当前楼层或身份真正清理；补专用回归/负控，复核接受。修后独立全量636源构建通过；之前构建仅阶段结果。
- 首opcode已240/240可达，但policy缺0x2E的审计差异登记，退出1；已在候选checker补正确State登记，未放宽规则。
- 第二次checker从隔离工作树启动找不到非tracked Roslyn依赖，未执行。改用现役`-ParserDirectory`指向主仓现存依赖；不复制DLL、不把缺依赖算产品失败。
- 相邻Event首current41/0，baseline因子进程Console编码误解Git中文注释而编译失败。仅明确子进程UTF8环境后重跑；原baseline源码及断言未改，当前41/0/旧41/20成立。首失败仍留。
- 主线首次资源探索尝试解引用charge[0]空引用，失败未产快照；后按真实charge表空项读取，非空项为charge[4]。不是产品失败，也不将空项补成假Projectile。

## 证据输出

以下位于`C:/Users/admin/AppData/Local/Temp/`，只保轻量结果/日志。所有scratch由现役runner清理，不重试旧拒绝。

- 开场API快照与被动初读：`etgm-review16-20261126`。26open/1011comments、3milestones、0PR、8commits；`issue47.json`完整历史、`blackhole-resources.json`实际字段。
- 作者green `etgm-r16-black-hole-b96d99135e4742f9a53d194a5734a33f`；PrefabStrength `etgm-r16-black-hole-01f4dc432846442fbac3945ff359066c`；NoEnd `etgm-r16-black-hole-aaee8c41672844be9e5a982bf7ac6bd1`；FrozenCenter `etgm-r16-black-hole-1f5dfeb5b48444929b93cbd4f111998c`。均result.json/日志保、scratch清。
- 独立阶段build `issue4-candidate-build-9e87cf03d1c4459e898a07de5a79c1b1/result.json`；最终`issue4-candidate-build-77d41a81a882419e9e57117539fd5f50/result.json`绑定b265c38e，均636源0错48警、scratch/DLL清。
- 独立Hello `etgm-r16-hello-compat373-exec-9c055fee318642d48e24d704ae9e611b/result.json`，30/0、cleanup completed。
- 首opcode失败 `etgm-r16-opcode-exec-5a7455c1508b40ee8c5b512f5d4c6111`；首Event/通过Reconnect `etgm-r16-event-reconnect-exec-b7e039cc78514a9cad1169827cff55f4`；UTF8 Event通过与第二checker缺依赖 `etgm-r16-corrected-exec-1dd12d81662449a3b8f08ad46d89e640`。子目录各result/stdout/stderr，scratch均清。
- 最终opcode `etgm-r16-final-opcode-exec-2e59edaaa4f74572ad3379373f99e29f`，指定主仓ParserDirectory后exit0、240/240与policy237行reasons0；仅轻量日志保留。
- 作者最终237：green`etgm-r16-black-hole-5e83622b0c1442e280e685df00088938`；PrefabStrength`etgm-r16-black-hole-09ed44bfaae149aaba78b7a7edc647ce`；NoEnd`etgm-r16-black-hole-87ae9cd5d6d7442292b68197195b88f6`；FrozenCenter`etgm-r16-black-hole-20e0fa282ff54531ac0e75449c3032f4`；ForgetOnPoseFloor`etgm-r16-black-hole-3049f636733b4bc0a93c8fc25015429e`。
- 独立最终237：green`etgm-r16-black-hole-39bb3291d40447c7a23df258cca595e7`；PrefabStrength`etgm-r16-black-hole-28b7c204c0c645e284532f6788c3c3e1`；NoEnd`etgm-r16-black-hole-3c2128fe7680488994f01662fccded0a`；FrozenCenter`etgm-r16-black-hole-ce1375413f274decb246cac3d83bda05`；ForgetOnPoseFloor`etgm-r16-black-hole-61e558d96ff94101a72e87b8310b3ef1`。编译均0，green退出0、负控退出1/标签命中；scratch均清。
- 独立实际资源`etgm-r16-blackhole-assets-03608c4f80564637874b91b4955ab647.json`；作者实际资源`etgm-r16-blackhole-author-resource-e101a20cddd841339ef06524d9d58fab.json`。独立先前226阶段green`etgm-r16-black-hole-75ccacf6c7ee43658cba116cb319aae1`，三负控`d38be1bfb8be4eeda89a63dc3bc508b2`/`4a078fa5f451441aab1b5a1e65cb9e5a`/`6e9a25328b6240248985de60eb2d4614`（均同etgm-r16-black-hole-前缀），保阶段结果。

## 静核与交付边界

Kant源码/已安装程序集只读IL确认客机黑洞持续伤害/拉扯和吞弹主机上行缺口，详见[专题](../black-hole-presentation-20261126.md)，本轮表现PR不代修。主机自产黑洞及普通接触伤害不据此判失败。原r5仅A发起，不改旧原生接受条款。

#47/#373正文与≤300字结论已更新，分别0/8（+0）、0/22（+0）。PR1688合入后按当前规则行政关#47，明确源码已合入、实机未验，父票保持开放；未补勾、未改旧r5/失败。逐提交安全检查、明确路径提交及正常推送/PR合并，主仓合法快进，核HEAD=origin/main。

两工作树集成后clean，三工作者已关闭，核绝对TEMP路径/祖先后代无reparse/归属/无活跃消费者后移除。所有本轮CLR/构建scratch清理，只留资源JSON/结果/日志；无新增清理拒绝。没有删除后将未运行检查写成通过。

前十四轮16文件、前十三轮七根、前十二轮14文件、前十一轮八DLL及更早清理拒绝不重试。unitypy_site13当前依赖保；不触local/正式插件/资源/存档配置/.codegraph，不记回收量。
