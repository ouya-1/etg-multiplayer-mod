# Issue #19：维护者安全取回与离线验证（2026-10-12）

## 主助手换会话记录

用户要求 A 收尾后记录 B 并暂停当前 Goal，不再派 Pi。A 已以
`089cdad17e1e3b44291a2834176879feee0e5619` 同步，[#20 已关闭](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20#issuecomment-252)。
本报告以下部分保留 Pi 交付时的范围和边界；保存报告不代表主助手已接受 B 的实现。

主助手独立核对 5 个待审文件 SHA256、R11 四个脚本来源身份、96/0 回执以及全部
11 轮结果散列，均匹配；没有重跑测试或完成 B 的源码安全审阅。当前结果以
`local/issue19-fetch-offline-20261012-r11-203939/result.json` 为准，
SHA256 `1F554E63BECBBBC8FFF82C80A303E02FC47CA247F14D24667132DCF80F857441`。
下文部分早期 R7/R10 命令和清理描述是历史记录，不取代 R11。

本次只将两份报告与交接文档同步；三个实现脚本、测试脚本和
`docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md` 的改动仍在本地未提交，
路径与身份见同名 JSON。下一会话应在原工作目录保留并审核这些文件，再明确路径提交，
不要重新创建一套实现，也不要执行未授权的真实网络或凭据验证。

本次只读盘点 11 轮共 434 普通文件 / 201,846 字节，11 个 junction 未跟随，
前后容量不变、删除 0。原 `APPLY_DISABLED_REVIEW_REQUIRED` 是当时门禁记录，未改写；
A 新入口不自动批准 B 的嵌套载荷/JSON/链接，不补录来源或为收尾绕过删除。
当前 R11 用于后续独立审阅，其余失败/轻量结果保留，重复微型载荷待单独用途审查，
不是永久保留承诺。完整接续见 [本次交接](SESSION_HANDOFF_20261012.md)。

## 结论与同步状态

**已实现维护者侧脚本及离线测试，待主助手审核同步。** 本轮不是继续重复评论 224 的审阅，
也不是菜单/上传端实现。#19 保持开放；没有执行 git add/commit/push/stash/reset/rebase。

- 开工评论：[#19 / 232](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/19#issuecomment-232)。
- 前置审阅：[#19 / 224](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/19#issuecomment-224)。
- 开工重读父子 AGENTS、README、当前文档，fetch 成功；实时读取 #19、#18、全部去重评论。
- 基线 HEAD/origin/main：`ce1b08115262fce7f1be7d54b0426a8476bc6b49`。
  该提交的 src 树：`251f2db1f90d5e980ecf38520a24a1de9f1717b0`。
  **这不是当前共享工作区产品源码无改动的声明**：主助手有 #17 产品/测试/状态文档改动，
  Pi A 有 #20 清理工具/测试/报告改动，均未触碰。本轮只测试下述自有 PS7 文件。
- PS7：`7.6.5`；本轮共 11 轮离线，最终 R11 **96 通过 / 0 失败**（含只读复核后修补与追加的输出根边界用例）。它们是离线合成用例，不是产品完成率。
- 另开一个只读复核 Pi（无改文件/无 git/无触网）独立挑错，未发现高危；中低项已在本轮同范围修补（见下节）。
- 未触网到飞书、未启动 Credential Manager/git credential 读取真实 App-B Secret，
  未取真实日志、未撤回真实消息、未改权限/轮换凭据、未部署/启动游戏、未复用 V47 授权。

## 精确交付范围

1. `docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md`：去除凭据回显、明文命令历史和手工绕过校验的范例；
   修正客机 opened、重连 mint、pid 推断角色的错误；保留两侧独立上传、载荷配对权威、只当前会话等决策。
2. `tools/fetch_diagnostic_log.ps1`：维护者入口。默认禁止网络；显式 `-AllowNetwork` 只是防误用开关，
   不能代替用户授权。测试使用注入 Transport，两种方式互斥。
3. `tools/diagnostic_log_core.ps1`：ID、来源、包合同、路径/大小、落盘回读与撤回门。
4. `tools/diagnostic_log_transport.ps1`：限定 endpoint 的真实 HTTP 适配器及安全凭据读取实现。
5. `tests/test_fetch_diagnostic_log.ps1`：极小合成输入、内存 HTTP handler、取消/失败注入；无真实网络或凭据读取。
6. 本文及 `docs/current/issue19-fetch-offline-20261012.json`：轻量结果、身份、失败及清理边界。

不修改产品 src、AGENTS、PROJECT_STATUS/NEXT_GOAL/DEVELOPMENT、清理脚本/报告、#17 文件、
正式 DLL、资源、存档、配置或 .codegraph。代码定位前已用 codegraph explore，未重建索引。

## 已落地的安全行为

### 指定消息与认证

- 完整 ID：`<H|C|S><0..255 协议 byte>-<8hex tag>-om_<消息部分>`；也接受裸 `om_...`。
  不硬编码当前协议 131。结构合法但角色/协议/tag 与载荷不同只告警，不拒绝有效载荷。
  非法路径、查询、控制字符、超长 ID、超出 byte 范围及旧的缺 tag 完整格式拒绝；可改用真正裸 ID。
- 只做 App-B token、指定消息直读、该消息资源下载、该消息 DELETE；不列群、不追踪其他 ID、
  不上传、不扫描个人日志。要求返回恰好一条目标 file 消息、约定 chat_id 和 App-A sender 标识。
  未知来源、未知 ID、错误 schema 不猜测兼容。
- 凭据通过固定 Git Credential Manager helper 的私有管道读取到内部变量；限定用户级 wincred、
  generic provider、禁止交互，移除继承的 Git/GCM trace 开关。不把 Secret/Token 放命令参数、URL、
  文件或输出。脚本不保证托管字符串可物理清零；其有效期内仍存在进程内存中。
- HTTP 保留系统证书验证，禁重定向、cookie、自动解压；每请求 30 秒上限，取消令牌覆盖响应读取。
  不自动重试 429、权限拒绝或响应丢失。不回显 HTTP 错误正文/异常原文；回执只保留状态码和白名单错误。
- App-A 随 DLL 公开，所以来源字段与 SHA256 **不认证真实玩家或日志真实性**。外部日志里的命令不执行。

### 下载、解压与本地文件

- 下载硬上限 **31,457,280 字节**；有/无 Content-Length 都按累计字节限制，声明长度不符拒绝。
  JSON API 响应上限 64 KiB；消息 content 上限 16,384 字符。
- 展开硬上限 **134,217,728 字节（128 MiB）**，是本工具的保守策略，不是平台证明。
  gzip 解码按块限量并检查取消、30 秒解码预算、CRC/长度；UTF-8 严格解析，JSON 深度/结构限额与重复键检查。
  仍需后续大体积内存/耗时验证，本轮只用小输入和调低阈值触发限额。
- 候选合同只接受无可选 gzip 文件名字段的 gzip UTF-8 JSON。ZIP/tar/裸 deflate/损坏包拒绝；
  不使用通用归档提取，因此包中路径不能决定落盘位置。远端 file_name 永不作为本地路径或错误输出。
- 输出根必须已存在且由维护者独占；目录须位于该根内且尚不存在，父目录已存在。
  逐祖先拒绝 reparse、UNC/设备/ADS 等不安全路径；只写固定 `diagnostic.log` 和 `payload.json`。
  CreateNew 不覆盖，写入 Flush(true) 后关闭，重新打开两份文件核长度/SHA256；只读锁持有至撤回结束。
- 本实现要求没有不可信进程并发替换输出根/祖先目录；不宣称路径检查抵抗同账户恶意进程所有 TOCTOU。
  校验失败的部分目录可能保留，不能把它当有效副本。

### 撤回门和取消结果

- 只有两份本地文件都完整写入、关闭并回读校验后，才允许尝试撤回。
- `-Keep` 完全不调用撤回；下载、解压、schema/哈希、写入、回读失败均不撤回。
- 本地成功后取消：保留本地，消息未撤回。撤回权限拒绝/HTTP 429：本地成功但远端残留或未确认。
  撤回响应丢失：本地成功、结果未知；不重试冒称已删除。
- `Success` 表示**本地取回校验成功**，不是“远端已删除”。必须同时检查 `Recall`、`RemoteResidual`、
  `RecallHttp`、`RecallCode` 和中文 `Summary`。`api-accepted` 也不证明平台附件全副本已删除。
- 这是维护者脚本的回执，不实现、不持久化游戏内“成功上传 ID”。上传取消后的孤立 file_key 等仍属上传侧未实现范围。

## 独立只读复核与同范围修补

复核 Pi（read-only，未改任何文件、未触网、未读真实日志/凭据、未跑测试）结论：撤回门状态机、
凭据路径、fail-closed 方向均正确，无“高”严重度缺陷。下列中低项已在本轮内同范围修补：

| 复核发现（严重度） | 修补 |
| --- | --- |
| gzip 单成员 trailer 校验与 .NET GZipStream 的多成员/尾随字节行为不一致（中） | 明确为“仅单成员、FLG=0、无尾随字节”合同并写入代码注释与附录A；多成员拼接与尾随字节显式拒绝并新增用例 |
| 路径安全测试只断言阶段，可能“因别的原因碰巧失败”（中） | 断言升级为具体错误码（`Assert-FailedBeforeRecall` 新增错误码参数，支持 `A\|B` 列表） |
| 小写/非规范前缀被整体拒绝，与提示词“前缀写错也要能取回”矛盾（中） | 角色字母改为大小写不敏感并规范化为大写；单词规化后仍不一致只告警；提示词改成“裸 ID 也接受、前缀语法非法则改发裸 ID” |
| JSON 结构上限（对象≤64 键/数组≤16）被同时施加到受信平台响应（中偏低） | 新增 `ConvertFrom-DiagnosticJson -TrustedPlatformResponse`（仅 transport 平台响应使用，深度32/键256/数256）；候选载荷仍走严格上限 |
| 解码阶段内存放大 4–8×，无独立内存上限（中偏低） | 不在本轮改代码；在附录A写明“上限限制传输与解压输出，不是峰值内存”，并在本报告列入待验证 |
| `@($null).Count` 使缺 items 被绕过（低） | 显式要求 `Data.items` 恰好一条字典，缺失/空均返回 `DIAG_MESSAGE_COUNT`，新增 empty/missing 两例 |
| gzip `FLG!=0` 注释比行为窄（低） | 注释改为“含名称/注释/EXTRA/HCRC 等可选字段” |
| 输入以裸 `git` 名从 PATH/当前目录解析（低） | 新增 `Resolve-DiagnosticGitExecutable`：仅绝对 `.exe` 且存在；候选来自 Get-Command 与 ProgramFiles/LOCALAPPDATA；已加入适配器闭包依赖表 |
| 撤回/传输错误码带行号，与白名单注释不一致（低） | 改为固定 `DIAG_TRANSPORT_FAILED` |
| 凭据进程 `Kill()` 不杀子进程树、可注入 `GIT_CONFIG_*`/`GIT_ASKPASS`（低） | 改 `Kill($true)`；启动前清除 `GIT_CONFIG_PARAMETERS`/`GIT_CONFIG_COUNT`/`GIT_CONFIG_KEY_*`/`GIT_CONFIG_VALUE_*`/`GIT_ASKPASS`/`SSH_ASKPASS` |
| `DIAG_LIMIT_CONFIGURATION` 阶段报成 `validate-id`（低） | 新增 `limits` 阶段 |

**收紧断言后额外暴露的真实缺陷（复核未发现）**：`Initialize-DiagnosticDecoder` 编译的 C# 静态方法
抛出的 `DIAG_GZIP_FORMAT`/`DIAG_GZIP_INTEGRITY`/结构上限码被 PowerShell 包装成
`MethodInvocationException`，原 catch 只看外层 `Message`，于是这些码全部退回 `DIAG_OPERATION_FAILED`
（阶段正确但对维护者不可区分）。修补：catch 沿 `InnerException` 链取首个恰好匹配白名单码的消息；
并给解压失败包一层稳定码 `DIAG_PACKAGE_DECODE_FAILED`（.NET 异常原文不进回执）。
该缺陷由 R8 的 4 个失败用例暴露，不是复核结论。

本轮不采纳/未做的复核建议：不改候选合同字段、不加权限、不轮换 Secret、不做真实网络 spike（均需单独授权）。

复核通知晚到后追加一轮：按其“测试缺失用例清单”第 4 项补 3 个输出根边界用例
（根不存在 / 根是文件 / 父目录缺失），均断言具体错误码并断言失败时不得创建目录、
不得静默建多级父目录；R11 96/96 通过。其余缺失用例仍列入“未验证”。

## 候选载荷合同与未决事项

**`etgm-diagnostic/1` 是本轮用于 fail-closed 实现/离线测试的候选合同，不是已部署上传协议。**
当前上传端没有生成它；#18 的历史文件/消息成功不等于符合此合同。未知旧包将拒绝且不撤回。
真实包格式须和后续上传端共同确认；字段扩展应显式升级合同，不能悄悄猜格式、删字段或修改包以绕过校验。

顶层只允许：

| 字段 | 候选约束 |
| --- | --- |
| schema | 字符串 `etgm-diagnostic/1` |
| role / protocol / tag | H/C/S；0..255 整数；8 位小写 hex（无会话 00000000） |
| scope | `current-session`，绝不接受 fallback-full |
| range | 只含 basis/start/end/original_bytes/truncated |
| range.basis | `explicit-boundary`，是发送方声明，不是读取端证明 |
| range.start/end | 非负 byte 偏移，半开区间，差等于保留日志 UTF-8 字节数 |
| range.original_bytes | 截尾前选定当前会话的字节数，不得小于保留数 |
| range.truncated | 布尔，与 original_bytes 大于保留数严格一致 |
| log / log_bytes / log_sha256 | 非空非纯空白 UTF-8 日志、无 NUL；准确长度及小写 SHA256 |

`tag=00000000` 或截尾均有明确告警；没边界不能把全文改称当前会话。
核心不读取本地 pid 文件，也无法证明发送方未夹带历史日志/frame-series/udp-ready。
只允许单日志载荷并不能认证采集范围；该约束必须由上传侧另行实现和验收。

尚需明确：无 tag、断连/离会如何界定“当前会话”；wire tag 跨 run 时怎样携带足够范围身份；
run/epoch/时间范围是否进入下一版载荷；30 MiB 超限上传截尾与非阻塞内容告知。
本轮未自行修改这些既定产品决策，也没有用“无 tag 取全文”兜底。

## 离线验证与失败记录

最终命令（输出目录必须新建，重复跑请更换目录；不需要游戏或真实 Secret）：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_fetch_diagnostic_log.ps1 -OutputDirectory local/issue19-fetch-offline-20261012-r10-205600
```

R11 96/96 覆盖：完整/裸/错误前缀（含小写角色前缀）、未来协议 142、无 tag 显式截尾、来源/多消息
（含空与缺失 items）/非法 ID；恶意 filename/file_key、ZIP 穿越、空/损坏/CRC/截断/gzip 名称字段/
多成员 gzip、无界解压风险的限额与 `DIAG_LIMIT_CONFIGURATION`；schema/重复键/类型/UTF-8/哈希/范围；
已有目录、根外/ADS/junction/根不存在/根是文件/父目录缺失（均断言具体错误码，且失败时不得创建目录）；
写入故障/回读篡改；
Keep、前置各阶段取消、落盘后取消、权限拒绝、429、响应丢失；流长度和入口默认禁网、
`-Transport`+`-AllowNetwork` 冲突；真实 HTTP 适配器通过**内存 handler**的请求构造、认证 JSON/头、
响应解析与脱敏，以及平台响应宽结构（40 元素数组/70 键对象）不被误拒；
凭据启动信息仅构造不启动进程，验证 trace 移除、git 绝对路径解析及 helper 开关不被继承。

| 轮次（local/ 下目录后缀） | 通过/失败 | 真实结果，不改写旧记录 |
| --- | --- | --- |
| r1-195710 | 68 / 1 | 截断夹具变 Object[]，错误停在 download；补 byte[] 强制转换 |
| r2-201400 | 77 / 2 | 空 gzip 夹具生成了零字节；跨入口 mock 错用 script 作用域；修夹具/闭包 |
| r3-202200 | 80 / 2 | 新增真实适配器内存 handler 后暴露辅助函数闭包不可见的实际缺陷 |
| r4-202800 | 80 / 2 | 定位同一缺陷为认证后 Read-DiagnosticResponseBytes CommandNotFound；不是新的通过 |
| r5-203100 | 82 / 0 | 私有依赖绑定到适配器动态模块后通过 |
| r6-204000 | 84 / 0 | 补安全存储 trace/结构限额测试后通过 |
| r7-204600 | 84 / 0 | 结果加入本次四个脚本 SHA256，最终回归通过 |
| r8-203800 | 89 / 4 | 收紧错误码断言后暴露 C# 解码器异常码被包装成 `DIAG_OPERATION_FAILED`；未改旧记录 |
| r9-204700 | 93 / 0 | 沿 InnerException 链取白名单码 + `DIAG_PACKAGE_DECODE_FAILED` 后通过 |
| r10-205600 | 93 / 0 | 收紧截断/CRC/ZIP 错误码断言后的冻结内容最终回归 |
| r11-203939 | 96 / 0 | 按复核缺失清单追加输出根边界：根不存在/根是文件/父目录缺失，均断言具体错误码且不得静默建目录 |

所有输入均为内存生成的极小中文合成文本/ID/消息/gzip/ZIP。故障注入不是实际磁盘满/断电实验。
早期中间脚本没有另存完整快照或源码哈希，不声称能逐字重放；保留各轮 result.json 和失败原因。
最终源码身份如下（R7 result.json 内四个脚本哈希与工作区一致）：

| 路径 | SHA256 |
| --- | --- |
| tools/fetch_diagnostic_log.ps1 | 7185E5211048CBC451FCC2C3DC0A9C6EAE5576C4AB3647C8FCB3464F8292A715 |
| tools/diagnostic_log_core.ps1 | 308E20B72CB115D5CC9BAF1A732FF6EF3EFB5FAD9194C2CD06BF3CC488DDF597 |
| tools/diagnostic_log_transport.ps1 | F4632A02B7CAD9A56B3CCA4CEA02F3399A50DDDEFE520B0B429D96B50253B4FF |
| tests/test_fetch_diagnostic_log.ps1 | CB518991F564983CCFB9FF8635A833C4A0C5271CFF31A81797E6DDE1EC3A27D1 |
| docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md | 29266655C62E5645B917A250311D9DBCDD34C143CE1EEB19999E423DD1570D8D |

R11 `result.json` SHA256：`1F554E63BECBBBC8FFF82C80A303E02FC47CA247F14D24667132DCF80F857441`
（R10 `D94CAD6282C03CFF5A7801FA695F42540183310F7560F4F1C32CFD4860C85280`，
R8 `D975626B074B6E7EAE5AF3E002EC0A3C9C4668EA235217F72F5AA42D06E99F74`，
R9 `92269D058B0F9ED4028EA9E13AE1E86622ED8DD8CB6D592C4DFC62E14E0BC4EA`）。

## 每轮清理与残留

预先声明输出均在已检查的仓库绝对根
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\`
下的 `issue19-fetch-offline-20261012-r*-*`。
每轮同步测试进程已经退出，收尾查询未发现其他仍运行的本测试 pwsh 进程。
每轮有一个仅指向本轮空 `link-target` 的测试 junction；核验目标未跨工作区，统计不跟随链接。
没有执行删除，也没有对链接发起递归清理。

当前 `tools/prune_local.ps1` 的 Apply 仍为 `APPLY_DISABLED_REVIEW_REQUIRED`。
本轮没有调用 Apply、没有另造删除脚本，也没有修改清理门禁；清理明确为 **BLOCKED**。
不为了装作清理完成而删除/篡改原 result.json。以下容量包括 result.json，都是清理前=后：

| 轮次 | 前/后字节 | 删除 |
| --- | ---: | ---: |
| R1 | 14,759 / 14,759 | 0 |
| R2 | 15,815 / 15,815 | 0 |
| R3 | 17,629 / 17,629 | 0 |
| R4 | 17,637 / 17,637 | 0 |
| R5 | 17,463 / 17,463 | 0 |
| R6 | 17,677 / 17,677 | 0 |
| R7 | 18,140 / 18,140 | 0 |
| R8 | 20,855 / 20,855 | 0 |
| R9 | 20,517 / 20,517 | 0 |
| R10 | 20,517 / 20,517 | 0 |
| R11 | 20,837 / 20,837 | 0 |
| 合计 | **201,846 / 201,846** | **0** |

各轮内部 result.json 的 cleanup 数字不含自身，所以比此表小；不是两种口径相互覆盖。
本批（R8–R11）开始前 local 合计 1,015,812,880 字节，R11 后 1,015,895,606 字节（+82,726，
均为本轮新目录与 result.json；local 另有大量他轮历史内容，未动）。
必要轻量证据为 result.json、本文/JSON、可再生输入脚本；旧轮成功 payload.json/diagnostic.log
和测试 junction 是门禁阻止清理的残留，不声称具有永久保留必要性。R7 文件供当前审核落盘/回读门；
后续门禁允许后仅经统一入口处理其允许范围，JSON/目录/链接如不在入口许可内仍不得绕过删除。

## 明确未验收与后续授权门

- 真实 Feishu token、指定消息结构/下载、跨应用撤回、附件留存：本轮均未调用。
  **App-B 能否撤回 App-A 消息仍需另授权的极小合成消息 spike。** 不自动加权限或换应用规避。
- **目标 Unity Mono TLS1.2/HttpWebRequest HTTPS 仍需另授权 spike**；本 PS7 HttpClient 测试不能证明它。
- Windows Credential Manager 的真实记录格式/现场 helper 可用性未实测；本轮只构造启动信息。
- 128 MiB 实际峰值内存、30 MiB 真边界、长耗时取消、进程强杀/断电、原生菜单/手柄/后台上传均未验收。
- 复核列出但本轮**未补**的用例：真实凭据子进程路径（假 git/非零退出/10s 超时/stdout 无 `password=`）、
  输出根在两次检查之间被替换、撤回**进行中**被取消、重复 `Dispose`、载荷对象 >64 键、
  `body.content` 长度边界、`Transport` 返回 `$null`/非对象——不得当作已验证。
  （复核缺失清单里的输出根不存在/根是文件/父目录缺失已在 R11 补齐；根为驱动器根/尾随点别名未补。）
- 内存放大只有估算（传输×~3、解压×2–3、JSON 阶段叠加，合计 4–8×），未在同负载下实测 RSS。
- 上传端合同、会话范围和告知尚未对接。两个 Secret 上线前轮换、App-A 读权限保持零，均由获授权维护者处理。

主助手下一步：审核这 **7 个明确路径**及本轮 source hash，串行运行仓库检查，
再用 `tools/sync_gitea.ps1` 以 `refs #19` 同步已审核路径；本报告不代替提交/推送成功回执，勿关闭 #19。
