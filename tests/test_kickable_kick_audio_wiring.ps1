#requires -Version 7.0
# #642：0xDA 可踢物 Interact 音效的接线/范围断言（源码级，不编译产品、不启动游戏）。
#
# 这张票最容易做错的三件事，逐条钉住：
#   A. 只捕获"代远端踢"、漏掉"主机自己踢" —— 主机那一侧所有观测客机都少一声；
#      反过来也不能让主机消费自己发出的网络声（原生 PostEvent 已在主机本机响过一次）。
#   B. 分不清 remote requester 与 hostPrimary actual emitter —— 票面 S1 的明文要求。
#   C. 按音名匹配 —— `FlippableCover` 用同一个 `Play_OBJ_table_flip_01`，是另一条 source。
#
# 行为回归（两种 origin 都进捕获、主机不消费、收端仍按 host0 发射）在
# tests/test_kickable_kick_audio_origin.ps1 里用产品源切片实跑；本文件只管接线与范围。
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

# 从 anchor 所在行起做花括号配对，取整块（含缩进）。照产品源实际大括号取，不靠固定行号。
function Get-Block([string]$text, [string]$anchor) {
    $index = $text.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw ('MISSING_PRODUCT_MEMBER: ' + $anchor) }
    $lineStart = $text.LastIndexOf("`n", $index)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $open = $text.IndexOf('{', $index)
    if ($open -lt 0) { throw ('MISSING_BODY: ' + $anchor) }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq [char]'{') { $depth++ }
        elseif ($text[$i] -eq [char]'}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($lineStart, $i - $lineStart + 1) }
        }
    }
    throw ('UNBALANCED_PRODUCT_MEMBER: ' + $anchor)
}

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

# ---- A. 两种真实 origin 都进捕获，但主机不消费网络声 ----
# 只看主机分支：客机分支的 return false 仍保留（客机原生 Interact 不得执行）。
$hostBranch = Get-Block $kickableCode 'if (!plugin.IsClient)'
Assert-True ($hostBranch.Contains('CaptureKickableKickAudio')) 'host branch captures the kick'
Assert-True (-not $hostBranch.Contains('if (plugin.requestedKickable')) `
    'host capture is not gated to remote requests only (#642 missing host-local sound)'
$captureCalls = ([regex]::Matches($hostBranch, [regex]::Escape('CaptureKickableKickAudio('))).Count
Assert-True ($captureCalls -eq 1) 'host branch has exactly one capture call site'
Assert-True ($hostBranch.Contains('plugin.requestedKickable == __instance ? plugin.requestedKickSlot : 0')) `
    'host-local kick records slot 0, a remote request records its own slot'
Assert-True ($hostBranch.Contains('return true;')) 'host still lets the native Interact run'
Assert-True ($audioCode.Contains('if (!hosting || IsClient || !sessionStarted) return;')) `
    'capture is host-only'
Assert-True ($audioCode.Contains('private void HandleKickableKickAudio(byte[] data)') -and
    $audioCode.Contains('if (!IsClient) return;')) 'the host never consumes its own network audio'

# ---- B. requester 与 emitter 分清 ----
Assert-True ($kickableCode.Contains('int previousSlot = requestedKickSlot;') -and
    $kickableCode.Contains('requestedKickSlot = slot;')) 'requesting slot is tracked across the native call'
Assert-True ($kickableCode.Contains('plugin.CaptureKickableKickAudio(binding,')) `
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
    scope = 'wire + wiring/scope only; origin behaviour runs in test_kickable_kick_audio_origin.ps1; no product build, no game launch'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('KICKABLE-KICK-AUDIO-WIRING FAILED: ' + $failures.Count + ' checks')
}
Write-Output ('KICKABLE-KICK-AUDIO-WIRING PASS output=' + $run)
