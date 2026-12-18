param([string]$OutputDirectory = '', [string]$CandidateManifest = '')

$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework contract validation.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r13-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# ---- candidate identity: versioned input, not a hard-coded hash -----------
$frozenManifest = Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv'
$frozenHash = '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$buildHash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$deployedHash = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
$candidateId = $buildHash.Substring(0, 12)
$protocol = 'unknown'; $recovery = 'unknown'; $provenance = ''
if ($CandidateManifest) {
    $profile = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json
    if ($profile.productSha256 -and $profile.productSha256.ToUpper() -ne $buildHash) {
        throw "Candidate profile does not describe the built product: $CandidateManifest"
    }
    $protocol = [string]$profile.protocol
    $recovery = [string]$profile.recovery
    $candidateId = [string]$profile.candidateId
    $provenance = 'profile:' + (Split-Path -Leaf $CandidateManifest)
    foreach ($entry in @($profile.inputs)) {
        $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
        if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Profile path escapes workspace: $($entry.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Profile input missing: $($entry.path)" }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256.ToUpper()) {
            throw "Candidate input differs from its profile: $($entry.path)"
        }
    }
} elseif ($buildHash -ne $frozenHash) {
    throw "Unknown candidate $($buildHash.Substring(0,12)): supply -CandidateManifest for a non-frozen product (the frozen baseline is still verified by its own manifest)."
}

# R13's state machine must stay Unity-free and Steamworks-free: the offline suite has to
# compile the *same source* the product ships, or the closed layer is a copy, not the layer.
# Strip comments first: this file's own header deliberately names the patterns it forbids,
# and a naive scan would flag that documentation as a leak (the R12 guard learned this).
$stateMachine = Resolve-EtgmSrc $project 'EtgMultiplayerSteamLobby.cs'
$stateBody = [IO.File]::ReadAllText($stateMachine, (New-Object Text.UTF8Encoding($false)))
$stateBody = [Text.RegularExpressions.Regex]::Replace($stateBody, '/\*.*?\*/', ' ', 'Singleline')
$stateBody = [Text.RegularExpressions.Regex]::Replace($stateBody, '//[^\n]*', '')
$boundary = @()
foreach ($pattern in @('Steam' + 'works', 'Unity' + 'Engine', 'using ' + 'System.Net')) {
    if ($stateBody -match [Text.RegularExpressions.Regex]::Escape($pattern)) {
        $boundary += [pscustomobject]@{ file = 'EtgMultiplayerSteamLobby.cs'; pattern = $pattern }
    }
}
$boundary | Export-Csv -LiteralPath (Join-Path $out 'state-machine-boundary.csv') -NoTypeInformation -Encoding UTF8

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerTransport.cs'),
    $stateMachine,
    (Join-Path $PSScriptRoot 'R13ContractTests.cs'),
    (Join-Path $PSScriptRoot 'R13ContractMain.cs')
)
# Keep a copy of every guarded product file in the run directory: a later reader must be
# able to check which revision the guards actually read (PowerShell 5.1 decodes a BOM-less
# file as ANSI, so this script stays ASCII-only on purpose).
$guardedSources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerSteamBridge.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerSteamTransport.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerMenu.cs')
)
$inputs = @($sources) + $guardedSources + @($PSCommandPath)
if ($CandidateManifest) { $inputs += $CandidateManifest }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }
foreach ($source in $guardedSources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'R13Contracts.exe'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compiled = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$dll" @compiled 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "R13 contract compile failed: $out`n$compileLog" }

$runLog = & $dll $out 2>&1
$runLog | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding UTF8
$failures = 0
if ($LASTEXITCODE -ne 0) { $failures = 1 }
foreach ($line in $runLog) {
    if ($line -match '^R13_CONTRACT_FAILURES (\d+)$') { $failures = [int]$Matches[1] }
}
if ($boundary.Count -gt 0) { $failures++ }

# ---- R13 Steam wiring guard (plan 16.1/16.2) -------------------------------
# The lobby state machine is offline-testable, but the *real* Steamworks adapter and the
# menu/session entry points can only be inspected as source here. These guards read the
# product source (comments stripped first: the files deliberately name the calls they must
# not make) and the control below mutates the text in memory, so a guard that cannot see a
# defect cannot pass either.
$steamFiles = @{
    bridge = (Resolve-EtgmSrc $project 'EtgMultiplayerSteamBridge.cs')
    transport = (Resolve-EtgmSrc $project 'EtgMultiplayerSteamTransport.cs')
    menu = (Resolve-EtgmSrc $project 'EtgMultiplayerMenu.cs')
    plugin = (Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs')
}
function Get-CodeOnly([string]$path) {
    $body = [IO.File]::ReadAllText($path, (New-Object Text.UTF8Encoding($false)))
    $body = [Text.RegularExpressions.Regex]::Replace($body, '/\*.*?\*/', ' ', 'Singleline')
    return [Text.RegularExpressions.Regex]::Replace($body, '//[^\n]*', '')
}
$steam = @{}
foreach ($name in $steamFiles.Keys) { $steam[$name] = Get-CodeOnly $steamFiles[$name] }
function Get-SteamWiringReasons([hashtable]$text) {
    $reasons = New-Object System.Collections.Generic.List[string]
    # 16.1: the game owns the Steam runtime. No Init/Shutdown/Restart, no callback pump of ours,
    # and no second AppID baked into the mod.
    foreach ($pattern in @(('SteamAPI' + '.Init('), ('SteamAPI' + '.Shutdown('), ('RestartApp' + 'IfNecessary'),
                           ('RunCallbacks' + '('), 'steam_appid', '311690')) {
        if ($text['bridge'] -match [Text.RegularExpressions.Regex]::Escape($pattern) -or
            $text['transport'] -match [Text.RegularExpressions.Regex]::Escape($pattern)) {
            $reasons.Add('steam-runtime-owned-by-mod:' + $pattern)
        }
    }
    # 16.2: every callback family the plan names must actually be registered.
    foreach ($pattern in @(('Callback<' + 'GameLobbyJoinRequested_t>'), ('Callback<' + 'LobbyChatUpdate_t>'),
                           ('Callback<' + 'P2PSessionRequest_t>'), ('Callback<' + 'P2PSessionConnectFail_t>'),
                           ('CallResult<' + 'LobbyCreated_t>'), ('CallResult<' + 'LobbyEnter_t>'))) {
        if ($text['bridge'] -notmatch [Text.RegularExpressions.Regex]::Escape($pattern)) {
            $reasons.Add('missing-callback-registration:' + $pattern)
        }
    }
    # 16.3: the Steam transport must not fall back to IP silently, and it must use the tested policy.
    if ($text['transport'] -match [Text.RegularExpressions.Regex]::Escape('using ' + 'System.Net') -or
        $text['transport'] -match ('Udp' + 'Client')) {
        $reasons.Add('steam-transport-references-ip')
    }
    if ($text['transport'] -notmatch 'SteamTransportPolicy\.AcceptSendSize' -or
        $text['transport'] -notmatch 'SteamTransportPolicy\.AcceptIncomingSize' -or
        $text['transport'] -match '1200') {
        $reasons.Add('steam-transport-bypasses-datagram-policy')
    }
    if ($text['transport'] -notmatch 'ITransport') { $reasons.Add('steam-transport-not-an-ITransport') }
    # 16.2 item 1: menu keeps IP and adds Steam; the join box routes by the tested classifier.
    if ($text['menu'] -notmatch 'SteamJoinTargets\.Classify') { $reasons.Add('menu-does-not-route-join-targets') }
    if ($text['menu'] -notmatch 'BeginClientConnection') { $reasons.Add('menu-dropped-the-ip-connect-path') }
    if ($text['menu'] -notmatch 'StartHostSession') { $reasons.Add('menu-dropped-the-ip-host-path') }
    if ($text['menu'] -notmatch 'BeginSteamHostLobby|BeginSteamJoinLobby|SteamInviteFriends') {
        $reasons.Add('menu-has-no-steam-entry')
    }
    if ($text['menu'] -notmatch 'LeaveSteamLobby') { $reasons.Add('menu-leave-does-not-release-the-lobby') }
    # 16.2 items 4/5 (R13.2): a friend invited from outside the game arrives through
    # `+connect_lobby`, the room page must show the roster, and the in-game invite key must exist.
    if ($text['bridge'] -notmatch 'SteamCommandLine') { $reasons.Add('bridge-ignores-the-connect-lobby-argument') }
    # 2026-09-19：房间页名单换成了四格大厅（SteamLobbyBoardEntries），但“房间页必须
    # 能看到名单”这条精神不变；两个载体都认。
    if (($text['menu'] + $text['bridge']) -notmatch 'SteamRosterText|SteamLobbyBoardEntries') {
        $reasons.Add('menu-does-not-show-the-room-roster')
    }
    if ($text['plugin'] -notmatch 'cfgInviteKey') { $reasons.Add('plugin-has-no-in-game-invite-key') }
    # The Steam page overlap came from the address box sharing row numbers with the room rows.
    # The guard reads the assignment itself and demands the address-view gate, so that defect
    # cannot come back through a later edit that only looks reasonable.
    $addressGate = [Text.RegularExpressions.Regex]::Match($text['menu'],
        'networkAddressInput\.IsVisible\s*=\s*[^;]*;')
    if (-not $addressGate.Success -or $addressGate.Value -notmatch 'addressView') {
        $reasons.Add('menu-gates-the-address-box-on-anything-but-the-address-views')
    }
    # the plugin must tick the bridge, or the state machine never advances outside the menu tick
    if ($text['plugin'] -notmatch 'TickSteamBridge\(') { $reasons.Add('plugin-never-ticks-the-steam-bridge') }
    return $reasons.ToArray()
}
$steamReasons = @(Get-SteamWiringReasons $steam)
$steamReasons | ForEach-Object { Write-Host "R13_STEAM_GUARD $_" }
$steamControl = 0
$mutated = @{}
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['bridge'] = $steam['bridge'] + "`n        private void Leak() { " + 'SteamAPI' + ".Init(); }`n"
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['transport'] = $steam['transport'] -replace 'SteamTransportPolicy\.AcceptSendSize', 'AcceptAnything'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['menu'] = $steam['menu'] -replace 'SteamJoinTargets\.Classify', 'ClassifyLobby'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
# R13.2 controls: each new guard must be able to see its own defect, or it is decoration.
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['bridge'] = $steam['bridge'] -replace 'SteamCommandLine', 'StartupArgs'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['bridge'] = $steam['bridge'] -replace 'SteamLobbyBoardEntries|SteamRosterText', 'RosterFallback'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['menu'] = $steam['menu'] -replace 'addressView', '!choose'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
foreach ($name in $steam.Keys) { $mutated[$name] = $steam[$name] }
$mutated['plugin'] = $steam['plugin'] -replace 'cfgInviteKey', 'cfgPanelKeyX'
if (@(Get-SteamWiringReasons $mutated).Count -eq 0) { $steamControl++ }
Write-Host "R13_STEAM_GUARD control_missed=$steamControl reasons=$($steamReasons.Count)"
if ($steamReasons.Count -gt 0) { $failures++ }
if ($steamControl -gt 0) { $failures++ }
@($steamReasons | ForEach-Object { [pscustomobject]@{ reason = $_ } }) |
    Export-Csv -LiteralPath (Join-Path $out 'steam-wiring-reasons.csv') -NoTypeInformation -Encoding UTF8

# ---- R13.3 transport-neutral session guard (plan 16.3) ---------------------
# The session identity must stop being an IP address. These guards read the product source
# (comments stripped) and demand that (a) a received datagram carries a transport-neutral
# handle filled by the adapter that really read it, (b) the business layer keys on that
# handle instead of an endpoint, (c) exactly one transport is selected per session with no
# silent fallback to UDP, and (d) the Steam room actually opens the gameplay session over
# Steam P2P instead of dropping into the IP host path. The controls below mutate the text in
# memory, so a guard that cannot see its own defect cannot pass either.
$r133Files = @{
    transport = (Resolve-EtgmSrc $project 'EtgMultiplayerTransport.cs')
    udp = (Resolve-EtgmSrc $project 'EtgMultiplayerUdpTransport.cs')
    steam = (Resolve-EtgmSrc $project 'EtgMultiplayerSteamTransport.cs')
    plugin = (Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs')
    bridge = (Resolve-EtgmSrc $project 'EtgMultiplayerSteamBridge.cs')
    menu = (Resolve-EtgmSrc $project 'EtgMultiplayerMenu.cs')
    directory = (Resolve-EtgmSrc $project 'EtgMultiplayerSteamDirectory.cs')
}
$r133 = @{}
foreach ($name in $r133Files.Keys) { $r133[$name] = Get-CodeOnly $r133Files[$name] }
function Get-TransportWiringReasons([hashtable]$text) {
    $reasons = New-Object System.Collections.Generic.List[string]
    # 16.3: a received datagram carries the connection handle, not an address.
    if ($text['transport'] -notmatch 'public PeerHandle peer;') {
        $reasons.Add('received-packet-has-no-transport-neutral-sender')
    }
    # 计划 5.2：PendingBytes 已退出控制流契约（不再是"内核里有没有字节"的代理），接收换成四态。
    # 守卫必须跟着契约换向：旧版本盯的是 PendingBytes 还在，等于替旧契约站岗。
    if ($text['transport'] -match 'int PendingBytes') {
        $reasons.Add('transport-contract-still-exposes-pending-bytes')
    }
    if ($text['transport'] -notmatch 'ReceiveResult Receive\(') {
        $reasons.Add('transport-contract-has-no-four-state-receive')
    }
    # the adapter that really read the datagram owns filling it
    if ($text['udp'] -notmatch 'namespace EtgMultiplayer\s*\{\s*internal sealed class UdpTransport\s*:\s*ITransport,\s*IPacketRecycler,\s*IReceiveBacklogProbe' -or
        $text['udp'] -notmatch 'ReceiveFrom\(receiveBuffer, ref from\)' -or
        $text['udp'] -notmatch 'IPEndPoint sender = \(IPEndPoint\)from;' -or
        $text['udp'] -notmatch 'packet\.peer = HandleFor\(sender\)') {
        $reasons.Add('udp-adapter-does-not-publish-the-handle')
    }
    # the Steam adapter must publish the sender ReadP2PPacket returned, never a synthesized one
    if ($text['steam'] -notmatch 'out sender, channel' -or $text['steam'] -notmatch 'packet\.peer = HandleFor\(sender\)') {
        $reasons.Add('steam-adapter-does-not-publish-the-real-sender')
    }
    if ($text['steam'] -match 'synthetic = true') {
        $reasons.Add('steam-adapter-synthesizes-a-sender')
    }
    # the business layer keys on the handle, and every send goes through the selected transport
    if ($text['plugin'] -notmatch 'Dictionary<PeerHandle, Peer> peers') {
        $reasons.Add('business-peer-table-still-keys-on-an-endpoint')
    }
    if ($text['plugin'] -notmatch 'activeTransport\.TrySend\(') {
        $reasons.Add('send-path-does-not-use-the-selected-transport')
    }
    if ($text['plugin'] -match 'udpTransport\.TrySend\(') {
        $reasons.Add('send-path-still-sends-through-udp-directly')
    }
    # one transport per session: the Steam session selects Steam, and a bound session refuses a switch
    if ($text['plugin'] -notmatch 'UseSteamTransport\(\)' -or $text['plugin'] -notmatch 'Transport switch to steam refused') {
        $reasons.Add('session-does-not-bind-one-transport')
    }
    # the Steam roster gate runs before the business layer.  The gate is a chain:
    # the pump calls SteamPacketAuthorized(...) in the plugin partial, and that helper
    # (defined in EtgMultiplayerSteamDirectory.cs) reaches the roster through
    # IsExpectedSteamMember(...) -> steamLobby.ExpectedPeer(...).  Guarding only the
    # plugin partial pinned a helper name that the 2026-09-27 work moved one level down.
    if ($text['plugin'] -notmatch 'SteamPacketAuthorized\(') {
        $reasons.Add('steam-datagrams-are-not-gated-by-the-lobby-roster')
    }
    if ($text['directory'] -notmatch 'SteamPacketAuthorized\(' -or
        $text['directory'] -notmatch 'IsExpectedSteamMember\(' -or
        $text['directory'] -notmatch 'steamLobby\.ExpectedPeer\(') {
        $reasons.Add('the-steam-packet-gate-does-not-reach-the-lobby-roster')
    }
    # the Steam room opens a Steam gameplay session, not the IP host path
    if ($text['bridge'] -notmatch 'BeginSteamHostSession\(' -or $text['bridge'] -notmatch 'BeginSteamClientSession\(') {
        $reasons.Add('steam-room-does-not-open-a-steam-gameplay-session')
    }
    if ($text['bridge'] -match 'StartHostSession\("steam-lobby"\)') {
        $reasons.Add('steam-room-still-falls-into-the-ip-host-path')
    }
    # an invited friend is not in the network menu, so the Steam chain must enter the foyer itself
    if ($text['bridge'] -notmatch 'TickSteamClientEntry\(') {
        $reasons.Add('invited-client-is-never-taken-into-the-run')
    }
    # the IP entries select UDP explicitly
    if ($text['menu'] -notmatch 'UseUdpTransport\(\)') {
        $reasons.Add('ip-entries-do-not-select-the-udp-transport')
    }
    return $reasons.ToArray()
}
$transportReasons = @(Get-TransportWiringReasons $r133)
$transportReasons | ForEach-Object { Write-Host "R13_TRANSPORT_GUARD $_" }
$transportControl = 0
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['transport'] = $r133['transport'] -replace 'public PeerHandle peer;', 'public IPEndPoint peer;'
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['transport'] = $r133['transport'] -replace 'ReceiveResult Receive\(', 'bool TryReceive('
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['udp'] = $r133['udp'] -replace 'packet\.peer = HandleFor\(sender\)', 'packet.peer = default(PeerHandle)'
if (@(Get-TransportWiringReasons $mutated) -notcontains 'udp-adapter-does-not-publish-the-handle') { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['steam'] = $r133['steam'] -replace 'packet\.peer = HandleFor\(sender\)', 'packet.peer = HandleFor(SteamUser.GetSteamID())'
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['plugin'] = $r133['plugin'] -replace 'activeTransport\.TrySend\(', 'udpTransport.TrySend('
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['plugin'] = $r133['plugin'] -replace 'SteamPacketAuthorized\(', 'AlwaysAuthorized('
    if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['directory'] = $r133['directory'] -replace 'steamLobby\.ExpectedPeer\(', 'AlwaysExpected('
    if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['bridge'] = $r133['bridge'] -replace 'BeginSteamHostSession\(', 'StartHostSession("steam-lobby")'
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['bridge'] = $r133['bridge'] -replace 'TickSteamClientEntry\(', 'Noop('
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['menu'] = $r133['menu'] -replace 'UseUdpTransport\(\)', 'UseAnyTransport()'
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
Write-Host "R13_TRANSPORT_GUARD control_missed=$transportControl reasons=$($transportReasons.Count)"
if ($transportReasons.Count -gt 0) { $failures++ }
if ($transportControl -gt 0) { $failures++ }
@($transportReasons | ForEach-Object { [pscustomobject]@{ reason = $_ } }) |
    Export-Csv -LiteralPath (Join-Path $out 'transport-wiring-reasons.csv') -NoTypeInformation -Encoding UTF8

[pscustomobject]@{schema=1; batch='R13'; candidateId=$candidateId; protocol=$protocol; recovery=$recovery
    productSha256=$buildHash; deployedSha256=$deployedHash; provenance=$provenance
    infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    stateMachineBoundaryLeaks=$boundary.Count; steamWiringReasons=$steamReasons.Count
    steamGuardControlMissed=$steamControl; contractFailures=$failures} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8

Write-Host "R13_RESULT infra=$(if ($failures) {'FAIL'} else {'PASS'}) candidate=$candidateId protocol=$protocol recovery=$recovery failures=$failures run=$out"
if ($failures) { exit 1 }
