#requires -Version 7.0
# #640/#647：0xD8 玩家道具一次性 poof 的接线/范围断言（源码级，不编译产品、不启动游戏）。
#
# 判据分两类：
#   A. 通道确实接上了（wire/dispatch/validate/whitelist/policy/tick 六处都在）。
#   B. 采集范围**确实只有**这两张票的原生来源。B 是这张票最容易出问题的地方：
#      同一种 `PlayEffectOnActor(attached:false, alreadyMiddleCenter:true)` 形状原生有 13 处，
#      其中 `BankBagItem.DropVFX` 也打在玩家身上。范围一旦放宽，这条通道就变成
#      "所有玩家 VFX"，票面判据随之失效。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/player-item-poof-wiring' }
New-Item -ItemType Directory -Force -Path $run | Out-Null

function Read-Src([string]$name) {
    [IO.File]::ReadAllText((Join-Path $project ('src/' + $name)))
}
$capture = Read-Src 'EtgMultiplayerPlayerItemPoof.cs'
$wire = Read-Src 'EtgMultiplayerPlayerItemPoofWire.cs'
$mod = Read-Src 'EtgMultiplayerMod.cs'
$world = Read-Src 'EtgMultiplayerWorld.cs'
$policy = Read-Src 'EtgMultiplayerTransportPolicy.cs'

$failures = New-Object 'System.Collections.Generic.List[string]'
function Assert-True([bool]$condition, [string]$label) {
    if (-not $condition) { $failures.Add($label) }
}

# 下面几条只看**代码行**（整行注释剥掉）。文件顶部的说明文字里本来就有
# `SpawnManager.SpawnVFX(prefab, pos)` 与若干原生 API 名，用整文件 Contains 判会恒真。
$codeLines = @($capture -split "`r?`n" | ForEach-Object {
    $trim = $_.TrimStart()
    if ($trim.StartsWith('//')) { '' } else { $_ }
}) -join "`n"


# ---- A. 六处接线 ----
Assert-True ($wire.Contains('public const byte Message = 0xD8;')) 'wire declares 0xD8'
Assert-True ($mod.Contains('InstallPlayerItemPoofHooks(h);')) 'hooks installed'
Assert-True ($mod.Contains('else if (type == PlayerItemPoofWire.Message) { if (IsClient) HandlePlayerItemPoof(data); }')) `
    'dispatch case present'
Assert-True ($mod.Contains('case PlayerItemPoofWire.Message:') -and
    $mod.Contains('return PlayerItemPoofWire.Validate(data, ProtocolRevision);')) 'validate case present'
Assert-True ($mod.Contains('TickPlayerItemPoof();')) 'tick called'
Assert-True ($world.Contains('|| type == PlayerItemPoofWire.Message')) 'world payload whitelisted'
Assert-True ($world.Contains('HandlePlayerItemPoofUplink(packet, connection);')) 'uplink branch present'
Assert-True ($policy.Contains('Row(0xD8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerItemPoofWire.Message")')) `
    'policy row present'

# ---- B. 采集范围只有 #640/#647 的两处来源 ----
$sourcesBlock = [regex]::Match($capture,
    'playerItemPoofSources\s*=\s*new Dictionary<Type, string\[\]>\s*\{(?<body>[\s\S]*?)\};')
Assert-True $sourcesBlock.Success 'source whitelist literal found'
if ($sourcesBlock.Success) {
    $body = $sourcesBlock.Groups['body'].Value
    $entries = [regex]::Matches($body, '\{\s*typeof\((?<type>[A-Za-z0-9_]+)\)\s*,\s*new\[\]\s*\{\s*"(?<field>[A-Za-z0-9_]+)"\s*\}\s*\}')
    Assert-True ($entries.Count -eq 2) ("source whitelist has exactly 2 entries, found " + $entries.Count)
    $pairs = @($entries | ForEach-Object { $_.Groups['type'].Value + '.' + $_.Groups['field'].Value } | Sort-Object)
    $want = @('BlinkPassiveItem.BlinkpoofVfx', 'ConsumableStealthItem.poofVfx')
    Assert-True (($pairs -join ',') -eq ($want -join ',')) ('source whitelist is exactly ' + ($want -join ',') + ', found ' + ($pairs -join ','))
    # 越界来源必须不在表里。
    foreach ($forbidden in @('BankBagItem', 'ThrownGunPassiveItem', 'BlackHoleDoer', 'StealthOnReloadPressed',
        'KthuliberProjectileController', 'InstantDamageOneEnemyProjectile', 'InstantlyDamageAllProjectile')) {
        Assert-True (-not $body.Contains($forbidden)) ('out-of-scope source excluded: ' + $forbidden)
    }
}

# 引用相等是判据，不是"名字像"。
Assert-True ($codeLines.Contains('if (value == null || !ReferenceEquals(value, effect)) continue;')) `
    'identity is reference equality'
# 找不到来源就计数丢弃，不回落、不猜。
Assert-True ($codeLines.Contains('playerItemPoofUnidentified++;')) 'unidentified capture is counted'

# 接收端只 SpawnVFX 一次，且不跑任何原生逻辑。
Assert-True ($codeLines.Contains('SpawnManager.SpawnVFX(prefab, new Vector3(record.x, record.y, record.z), Quaternion.identity)')) `
    'client replays via SpawnVFX'
foreach ($forbidden in @('DoEffect(', 'BreakStealth(', 'SetIsStealthed(', 'OnDidUnstealthyAction',
    'SetCapableOfStealing(', 'AddCollisionLayerIgnoreOverride', 'ForceStopDodgeRoll')) {
    Assert-True (-not $codeLines.Contains($forbidden)) ('client does not re-run native effect: ' + $forbidden)
}

# 调用形状判据：只接受 attached:false + alreadyMiddleCenter:true + 无 hitbox + 零偏移。
Assert-True ($codeLines.Contains('if (!attached && alreadyMiddleCenter && !useHitbox && offset == Vector3.zero)')) `
    'capture gate matches the poof call shape'

# 捕获端必须主机与客机都接（R1 判据是"主客互换"，不是只有主机操作者）。
Assert-True ($codeLines.Contains('if (!plugin.hosting && !plugin.IsClient) return;')) `
    'capture runs on both roles'
Assert-True ($codeLines.Contains('if (plugin.IsClient && plugin.mySlot <= 0) return;')) `
    'client capture requires an assigned slot'
Assert-True ($codeLines.Contains('SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);')) `
    'client sends the event to the host'
Assert-True ($codeLines.Contains('if (!BroadcastWorldPacket(data)) playerItemPoofSendNotConnected += records.Length;')) `
    'host relays a client event to the other clients'

# 只捕获本机自己那名玩家；收到的事件按 ownerSlot 去重。
Assert-True ($codeLines.Contains('|| !ReferenceEquals(gm.PrimaryPlayer, __instance)) return;')) `
    'capture is restricted to the local primary player'
Assert-True ($codeLines.Contains('playerItemPoofDuplicate++;')) 'duplicate events are dropped'

# 身份只用 PickupObjectId。**不能**用 PickupObjectDatabase.GetId 交叉校验：
# 那条实现是 Objects.IndexOf(obj)，而背包里放的是 Instantiate 出来的克隆，
# IndexOf 恒 -1，校验会恒失败、整条通道静默丢弃（独立核验 Q7 指出的正是这一点）。
Assert-True (-not $codeLines.Contains('PickupObjectDatabase.GetId(item)')) `
    'no IndexOf-based cross-check (it is always -1 for instantiated items)'
Assert-True ($codeLines.Contains('return item.PickupObjectId > 0 ? item.PickupObjectId : 0;')) `
    'identity is the serialized PickupObjectId'

# 接收端也过同一张白名单（包来自对端，不能当通用 prefab 入口）。
Assert-True ($codeLines.Contains('playerItemPoofSources.TryGetValue(template.GetType(), out allowed)') -and
    $codeLines.Contains('&& Array.IndexOf(allowed, field) >= 0')) 'receiver re-applies the source whitelist'

$passed = $failures.Count -eq 0
$result = [ordered]@{
    passed = $passed
    checks = 8 + 2 + 2 + 7 + 2 + 1 + 2
    failures = @($failures)
    nativeUnityExecution = $false
    scope = 'wire + capture-scope only; no product build, no game launch'
}
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('PLAYER-ITEM-POOF-WIRING FAILED: ' + $failures.Count + ' checks')
}
Write-Output ('PLAYER-ITEM-POOF-WIRING PASS output=' + $run)
