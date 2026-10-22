# 卡顿采集套件（STUTTER-CAPTURE-KIT）

> 用途：每次 native/实机观察 run 默认挂上的卡顿证据采集；方法来源 #289/#290/#291（取证见 build/stutter-kit/SOURCES-289-290-291.md，SHA256 d975ee17…）。
> 用户口径：不用减少弹幕/隐藏特效规避问题；诊断数据（instrumented）不得当作 FPS/产品验收。

## 0. 默认层（每次 run 必挂）
- 帧表：`ETGM_PROBE_FRAME_LEDGER=1`，输出 A/B `frame-times.tsv` + `frame-heap-ledger.csv`；统计 p50/p95/p99/max、>50ms/>100ms 帧数、GC 列（若语义未核则记 UNCOVERED，不硬报）。
- 分配计数：`ETGM_ALLOC_HOOKS=1`、`ETGM_ALLOC_INTERVAL=2`（仅诊断，标 instrumented）。
- 保存审计：跑前/跑后 save-audit（changed 必须 0；Analytics/ArchivedEvents 类差异记 ENV）。
- 相机：`-CameraView room`（用户口径；wrapper 硬编码 native 的旧夹具必须显式覆盖或记「不同视野不可直接比」）。

## 1. Very Sleepy 触发式外部采样（#289）
- 工具：Very Sleepy v0.91（已实采过；WPR/WPA 本机仍 BLOCKED：0xc5585011 + 非管理员 + 缺 WPA/Exporter）。
- 触发：**跳过前 120 帧**（加载/setup），之后**连续 3 帧 >50ms** 采 15s；采样对象=B 进程 pid。
- 无触发：记 **UNCOVERED(SLEEPY-NO-TRIGGER)**（不是"无卡顿"，只是触发条件未满足）；换场景/密度/距离窗再试，不重复同一失败。
- 已知限制：托管尾栈 unwind 不可信（只读首栈/权重行）；首窗可能漏采（先空转 15s 验证）。

## 2. 托管热点（#290 Simple Mono Profiler r11.2）
- 仅诊断窗启用；三阶段 dump（进入窗/窗中/退出），CSV 记录 calls/s、self/inclusive runtime、估算堆增量。
- 口径：Total allocation = mono_gc_get_used_size 正差（估算）；inclusive 含父子重复；Self runtime 为墙钟派生；不导出逐次分配树。
- 输出标 instrumented=true；不得用于 FPS/产品验收。

## 3. 原生分配回调（#291）
- 前置：mono_profiler_set_gc_root_(un)register_callback 缺失、Owlcat 面向 mono-2.0-bdwgc.dll ⇒ 不替换运行时、不默认可用。
- 正控先行：已知大小/类型分配、GC 前后累计不倒退还；正控不过 ⇒ BLOCKED(no-positive-control)，不写读数。
- 载体：Frida（如可装）；安装失败/权限不足记 BLOCKED 与错误原文。

## 4. 场景构造（敌人弹幕朝客机 B 聚集/掠过）
- 首选：BulletKing 24 发整组、**瞄准 B**（若夹具缺 -AimAt/-Target 参数，先提 tests-only 参数申请，禁改产品）。
- 备选：Gull/其他敌弹 aiming B、bashellisk-side-wave-pressure（高密度）。
- 必须记录：夹具 argv、密度、距离/时间窗（不可得记 UNCOVERED）、B 视角帧表、是否 instrumented。
- 每轮先 1 次诊断 run；无 >50ms 则换敌弹/密度/距离窗再试，并记录"为什么换"。

## 5. 收据与判定
- 每个 run 目录必须含：launch.json、A/B frame-times.tsv、frame-heap-ledger.csv、player.log、save-before/after、kit-summary.json（本套件生成的字段摘要）。
- 判定词：OBSERVED / UNCOVERED(原因) / INVALID(分类) / ENV；**不写"通过"**，不写"未卡顿"超出观测窗。
- 清理：run 目录保留轻量回执 + 结论；大目录按清理规则删除并留账。

## 6. 已知 BLOCKED
- WPR/WPA：0xc5585011、非管理员、缺 WPA/Exporter ⇒ 仅在用户可提供管理员终端时装。
- #290 插件需 BepInEx.Debug 载入（不部署产品）；#291 Frida 安装与 Mono 运行时版本绑定。
