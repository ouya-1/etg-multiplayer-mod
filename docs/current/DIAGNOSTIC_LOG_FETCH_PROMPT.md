# 诊断日志取回与分析提示词

维护者用。玩家报 bug 并发来上传 ID 后，把本文的
[提示词正文](#提示词正文)整段复制给 agent，把 `<ID1>` / `<ID2>` 换成玩家给的 ID。

**两侧各自上传、各有一个 ID**（决策见 [#19](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/19) 的 D1/D2）。
最好是主机、客机各报一个 ID，共两个；只有一侧时也能分析，只是无法做两侧对比。

配套需求见 [#19](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/19)，
通道验证见 [#18](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/18)。

**注意**：取回脚本 `tools/fetch_diagnostic_log.ps1` 属于 #19 的待实现交付物。
脚本尚未落地时，用[附录 A](#附录-a手工取回脚本未落地时)手工取回。

## 使用步骤

1. 收集 ID：**主机侧一个、客机侧一个，共两个**。玩家发来的应是**完整字符串含前缀**，形如
   `H131-7f3a9c21-om_xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx` / `C131-7f3a9c21-om_...`
   （`H` 主机 / `C` 客机 / `S` 单机；协议号当前 `131`；8 位十六进制是会话 tag）。
   两侧 ID 的会话 tag 通常相同，可据此人工核对；无会话时为 `00000000`。
   只有一侧时也继续，但要在报告里说明无法做两侧对比。
2. 复制下面的「提示词正文」，替换 `<ID1>` / `<ID2>`，粘贴给 agent。
3. agent 会把日志取回到 `local/diag-<ID1>/`（多个 ID 则各自一个目录），
   并在报告里给出根因与证据。
   **取回成功后脚本会自动撤回对应的群消息**，群里不留存——落盘的本地副本即唯一副本，
   不要再删了去重取。
4. 分析结束后按 `AGENTS.md` 清理 `local/diag-*`。

---

## 提示词正文

> 以下整段可复制。`<ID1>` / `<ID2>` 需替换为玩家提供的真实 ID。

```text
你是 Enter the Gungeon 联机 mod 仓库（multiplayer_mod）的故障分析助手。
本任务只做日志取回与分析，不修改产品代码。

玩家报告了一个 bug，并发来诊断日志上传 ID（主机与客机各自独立上传，因此通常是两个）：

ID1：<ID1>
ID2：<ID2>

ID 格式为 `<角色><协议号>-<会话tag>-<message_id>`：`H` 主机 / `C` 客机 / `S` 单机，
协议号是 `WireProtocol.Revision`（当前 `131`），8 位十六进制是会话 tag
（无会话时为 `00000000`），最后是消息 ID。
玩家可能只发了裸 `om_...`，也可能前缀写错——两种都要能取回。

请按以下步骤完成取回与分析。

## 第一步：取回日志

在仓库根目录执行：

    pwsh -NoProfile -File tools/fetch_diagnostic_log.ps1 -Id <ID1> -OutDir local/diag-<ID1>
    pwsh -NoProfile -File tools/fetch_diagnostic_log.ps1 -Id <ID2> -OutDir local/diag-<ID2>

- `-Id` 同时接受带前缀（`H131-om_...`）与裸 `om_...` 两种形式。
- 凭据从 Windows Credential Manager 自动读取（git credential，host 为 etg-diag-log）。
  不要向用户索要 App Secret，也不要把它写进任何文件、命令或报告。
- 脚本在**下载、解压、校验、落盘全部成功后**会自动撤回对应的群消息（R10）。
  撤回后附件不可恢复，**落盘的本地副本就是唯一副本**，不要删掉它再去重取。
- 若下载或解压失败，脚本**不会**撤回（此时群里仍有原件，可重试）。
- 报告里要写明每个 ID 的撤回结果：已撤回 / 未撤回（残留）。
- 若脚本不存在或执行失败，按仓库文档
  docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md 的「附录 A」用开放平台 API 直接取回。

## 第二步：确认内容并配对两侧

- 列出每个日志文件的路径、大小、行数、首末时间戳。
- **校验前缀与载荷一致**：比对 ID 前缀里的角色/协议号/会话 tag 与载荷内记录的是否一致。
  不一致只告警，**不要**因此拒绝分析，但要写进报告。
- 角色与协议号可直接从 ID 前缀读出，**不必从日志推断哪侧是主机**。
- **两侧协议号不一致本身是线索**：握手会按协议号拒绝不匹配的 peer，
  同一局的正常配对两侧应一致；若不一致，说明日志可能来自不同会话，须作为发现报告。
- **按会话 tag 配对**：两侧日志都含同一行 `Wire session <8位十六进制> opened`
  （主机打印，客机接受同一个值）。比对两个 ID 的 tag 是否一致，确认它们来自同一局。
- **tag 会轮换**：一次游戏里可能出现多行 `Wire session`（重连会重新生成）。
  必须按**故障时刻附近**的那个 tag 配对，不要取第一行。
- ID 前缀里的会话 tag 仅供人工核对；**配对权威是日志内的 tag**——
  两侧若在不同时刻上传（中间发生过重连），前缀里的 tag 可能不同。
- **早期失败可能没有 tag**：连不上、握手未完成时日志里没有该行，
  此时退回时间戳 + 玩家名配对，并在报告中说明配对依据。
- 若只有一个 ID，明确告诉用户还缺哪一侧，以及缺的那一侧需要怎么补。
- 确认每个 ID 的群消息是否已撤回；未撤回的要报出残留。

## 第三步：分析

按顺序定位：

1. 先看日志尾部——崩溃与报错几乎总在最末。
2. 搜关键字：Exception、NullReference、Harmony patch failed、File log unavailable、
   UDP_READY、handshake、timeout、desync、mismatch、Disconnect。
3. 两侧对比：把主机与客机日志按时间戳对齐，找出「首次分叉点」——
   即两侧最后一次一致的那一行之后，各自走了哪条路。
4. 提取复现条件：地图/房间、Boss、道具、人数、连接方式（Steam P2P 或 IP 直连）、
   是否用 -etgm-listen 指定了端口。

## 第四步：输出结论

必须包含：

- 结论：根因；定位不到就明确写「未能定位」。
- 证据：文件:行号 + 原始日志行（照抄，不要转述）。
- 首次分叉点：主机侧与客机侧各自的原始行。
- 配对依据：两侧日志的会话 tag（或退回配对时的时间戳/玩家名依据）。
- 未验证边界：明确区分哪些是实测、哪些是推断。
- 下一步：需要补什么日志、什么复现步骤。

## 硬性要求

- 没有日志证据时不要猜根因。
- 不要把「未能定位」写成「已定位」。
- 不要把推断写成实测。
- 报告里不要出现任何 App Secret。
```

---

## 附录 A：手工取回（脚本未落地时）

前提：App-B 的 Secret 已存入 Credential Manager（见[附录 B](#附录-b凭据配置)）。

### 1. 取 Secret

```bash
printf 'protocol=https\nhost=etg-diag-log\nusername=app-b\n\n' \
  | git credential fill 2>/dev/null | sed -n 's/^password=//p'
```

### 2. 换 tenant_access_token

```bash
POST https://open.feishu.cn/open-apis/auth/v3/tenant_access_token/internal
Content-Type: application/json; charset=utf-8

{"app_id":"cli_aa463163fb395d25","app_secret":"<上一步取到的 Secret>"}
```

返回 `tenant_access_token`，有效期 7200 秒。

### 3. 按 ID 读消息

```bash
GET https://open.feishu.cn/open-apis/im/v1/messages/<ID>
Authorization: Bearer <tenant_access_token>
```

> 若 ID 带前缀（`H131-7f3a9c21-om_...`），先去掉前缀，只用 `om_...` 部分请求接口。

从 `data.items[0].body.content`（JSON 字符串，需二次解析）里取 `file_key` 与 `file_name`。
只读这一条消息即可，**不需要列群消息权限**。

### 4. 下载附件

```bash
GET https://open.feishu.cn/open-apis/im/v1/messages/<ID>/resources/<file_key>?type=file
Authorization: Bearer <tenant_access_token>
```

响应体是二进制，直接落盘为 `file_name`。

### 5. 解压

日志包为压缩文本流。按实际封装解压（`.gz` 用 `gzip -d`，裸 deflate 用
`python -c "import zlib,sys;sys.stdout.buffer.write(zlib.decompress(open(sys.argv[1],'rb').read(),-15))"`）。

### 6. 撤回消息（仅在上一步全部成功后）

```bash
DELETE https://open.feishu.cn/open-apis/im/v1/messages/<ID>
Authorization: Bearer <tenant_access_token>
```

仅在下载、解压、校验、落盘**全部成功后**执行；撤回后不可恢复。
若返回权限错误，说明跨应用撤回被拒（消息由 App-A 发送），
**记录返回码并上报，不要反复重试**。

### 常见错误

| 现象 | 原因 |
| --- | --- |
| `99991672` | 该应用缺少 `im:message:readonly` / `im:message.history:readonly` |
| `234006 The file size exceed the max value.` | 超过 30 MiB 上限，需分卷 |
| 中文乱码 | 请求体没有按 UTF-8 字节发送 |
| 列群消息报参数错 | `container_id_type` 要用 `chat`，不是 `chat_id` |
| 撤回报权限错误 | 消息由 App-A 发送，App-B 可能无权重撤回；记录返回码并上报，不要反复重试 |

---

## 附录 B：凭据配置

只存 App-B（读取端）的 Secret。**App-A（上传端）的 Secret 随 mod 分发，不在此处。**

App-B 需要 `im:message:readonly`（读消息，已实测）与**撤回（recall）权限**（R10，**未验证**）。
撤回权限的具体 scope 名称与「App-B 能否撤回 App-A 发出的消息」都需先实测确认，
不要先写入文档或代码。

写入：

```bash
printf 'protocol=https\nhost=etg-diag-log\nusername=app-b\npassword=<App-B Secret>\n\n' \
  | git credential approve
```

读取：

```bash
printf 'protocol=https\nhost=etg-diag-log\nusername=app-b\n\n' | git credential fill
```

撤销（轮换时先撤销再写入）：

```bash
printf 'protocol=https\nhost=etg-diag-log\nusername=app-b\n\n' | git credential reject
```

该机制与 `tools/gitea_api.ps1:49` 读取 Gitea 凭据的方式一致，无需额外 PowerShell 模块。

---

## 附录 C：日志格式速查

- 路径：`Enter the Gungeon/BepInEx/plugins/etgm_logs/`
- 主日志：`etgm_pid<pid>.log`，UTF-8，行格式 `HH:mm:ss.fff <消息>`（`AutoFlush`）。
  文件名带 pid，可直接区分主机与客机进程。
- `udp-ready-<pid>.txt`：端口探测结果，一次性，无分析价值。
- `frame-series-*.csv`：逐帧序列，仅在开启对应开关时产生。
- 角色判定：日志里主机侧标记 `host OPEN`，客机侧标记 `client -> <peer>`。
- 会话 tag：两侧共有的 `Wire session <8位十六进制> opened` 行，用于配对主机/客机日志。
  重连会重新生成，一次游戏可能有多行。
- 协议号：`WireProtocol.Revision`（`src/EtgMultiplayerProtocol.cs:497`），当前 `131`。
  上传 ID 的前缀带该值；两侧不一致说明日志可能不同局。
- ID 前缀里的会话 tag 仅供人工核对；**配对权威是日志内的 tag**。
