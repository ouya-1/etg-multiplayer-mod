#requires -Version 7.0
# #642：0xDA 可踢物 Interact 音效的接线/范围断言（源码级，不编译产品、不启动游戏）。
#
# 这张票最容易做错的三件事，逐条钉住：
#   A. 把"主机自己踢"也广播出去 —— 主机的原生 PostEvent 本来就会响，再发一遍所有客机重复播。
#   B. 分不清 remote requester 与 hostPrimary actual emitter —— 票面 S1 的明文要求。
#   C. 按音名匹配 —— `FlippableCover` 用同一个 `Play_OBJ_table_flip_01`，是另一条 source。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/kickable-kick-audio-wiring' }
New-Item -ItemType Directory -Force -Path $run | Out-Null

function Read-Src([string]$name) { [IO.File]::ReadAllText((Join-Path $project ('src/' + $name))) }
$wire = Read-Src 'EtgMultiplayerKickableKickAudioWire.cs'
$audio = Read-Src 'EtgMultiplayerKickableKickAudio.cs'
$kickable = Read-Src 'EtgMultiplayerKickable.cs'
$mod = Read-Src 'EtgMultiplayerMod.cs'
$world = Read-Src 'EtgMultiplayerWorld.cs'
$policy = Read-Src 'EtgMultiplayerTransportPolicy.cs'

# 只看代码行（整行注释剥掉），避免把说明文字里的 API 名当成真实调用。
function Code-Only([string]$text) {
    @($text -split "`r?`n" | ForEach-Object {
        $t = $_.TrimStart()
        if ($t.StartsWith('//')) { '' } else { $_ }
    }) -join "`n"
}
$audioCode = Code-Only $audio
$kickableCode = Code-Only $kickable
$wireCode = Code-Only $wire

$failures = New-Object 'System.Collections.Generic.List[string]'
function Assert-True([bool]$condition, [string]$label) {
    if (-not $condition) { $failures.Add($label) }
}

# ---- 通道接线 ----
Assert-True ($wireCode.Contains('public const byte Message = 0xDA;')) 'wire declares 0xDA'
Assert-True ($mod.Contains('else if (type == KickableKickAudioWire.Message) { if (IsClient) HandleKickableKickAudio(data); }')) `
    'dispatch case present'
Assert-True ($mod.Contains('case KickableKickAudioWire.Message:') -and
    $mod.Contains('return KickableKickAudioWire.Validate(data, ProtocolRevision);')) 'validate case present'
Assert-True ($mod.Contains('TickKickableKickAudio();')) 'tick called'
Assert-True ($world.Contains('|| type == KickableKickAudioWire.Message')) 'world payload whitelisted'
Assert-True ($policy.Contains('Row(0xDA, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "KickableKickAudioWire.Message")')) `
    'policy row present on 0xDA'
# #572 占用了 0xD9，本通道绝不能用它。
Assert-True (-not $wireCode.Contains('0xD9')) 'channel does not squat 0xD9 (#572)'

# ---- A. 主机自己踢不广播 ----
Assert-True ($kickableCode.Contains('if (plugin.requestedKickable == __instance)')) `
    'only a remote-requested Interact is captured'
Assert-True (-not $kickableCode.Contains('? plugin.requestedKickSlot : 0')) `
    'no fallback that would broadcast host-local kicks'

# ---- B. requester 与 emitter 分清 ----
Assert-True ($kickableCode.Contains('int previousSlot = requestedKickSlot;') -and
    $kickableCode.Contains('requestedKickSlot = slot;')) 'requesting slot is tracked across the native call'
Assert-True ($kickableCode.Contains('plugin.CaptureKickableKickAudio(binding, plugin.requestedKickSlot);')) `
    'capture receives the requester slot'
Assert-True ($audioCode.Contains('record.requesterSlot = (byte)(requesterSlot < 0 ? 0 : requesterSlot);')) `
    'requester slot travels in the record'
# 声音落在 host primary 的位置，而不是请求者的位置。
Assert-True ($audioCode.Contains('if (!remotePlayers.TryGetValue(0, out host) || !host.hasPos)')) `
    'replay locates the host primary'
Assert-True ($audioCode.Contains('Vector3 at = host.netPos;')) 'replay uses the host primary position'
Assert-True (-not $audioCode.Contains('requesterSlot].netPos') -and -not $audioCode.Contains('[record.requesterSlot')) `
    'replay never places the sound at the requester'

# ---- C. 具名音名，不按名字族匹配 ----
Assert-True ($wireCode.Contains('public const string EventName = "Play_OBJ_table_flip_01";')) 'native event name pinned'
Assert-True ($audioCode.Contains('AkSoundEngine.PostEvent(KickableKickAudioWire.EventName, emitter);')) `
    'replay posts the pinned native name'
Assert-True (-not $audioCode.Contains('FlippableCover')) 'replay never touches the FlippableCover source'

# ---- 收端去重与不重跑玩法 ----
Assert-True ($audioCode.Contains('kickableKickAudioDuplicate++;')) 'duplicates are dropped'
foreach ($forbidden in @('Interact(', 'Kick(', 'Break()', 'DeregisterInteractable', 'RemoveFromRoomHierarchy')) {
    Assert-True (-not $audioCode.Contains($forbidden)) ('client does not re-run the interaction: ' + $forbidden)
}

$passed = $failures.Count -eq 0
[ordered]@{
    passed = $passed
    failures = @($failures)
    nativeUnityExecution = $false
    scope = 'wire + wiring/scope only; no product build, no game launch'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('KICKABLE-KICK-AUDIO-WIRING FAILED: ' + $failures.Count + ' checks')
}
Write-Output ('KICKABLE-KICK-AUDIO-WIRING PASS output=' + $run)
