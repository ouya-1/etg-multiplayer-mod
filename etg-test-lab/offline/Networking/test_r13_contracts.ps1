param([string]$OutputDirectory = '', [string]$CandidateManifest = '')

$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 for the source-backed offline contract; the csc child is .NET Framework.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if ($CandidateManifest) { throw "Installed-binary identity is not part of the offline R13 contract." }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $env:TEMP ('next-round\r13-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $env:TEMP 'next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# This is source-backed offline evidence, not installed-product identity.
$candidateId = 'current-source'
$protocol = 'observed-by-contract'; $recovery = 'observed-by-contract'; $provenance = 'current-source'
# Historical installed DLL/profile verification remains separate from this gate.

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
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    $stateMachine,
    (Join-Path $PSScriptRoot '../../contracts/revision-inputs/R13ContractTests.cs'),
    (Join-Path $PSScriptRoot '../../contracts/revision-inputs/R13ContractMain.cs')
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
($inputs -join [Environment]::NewLine) | Set-Content -LiteralPath (Join-Path $out 'input-paths.txt') -Encoding UTF8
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
    if ($line -match '^R13_CONTRACT_FAILURES (\d+)$') { $failures = [Math]::Max($failures, [int]$Matches[1]) }
}
Write-Host "R13_MANAGED checks=$(@($runLog | Where-Object { $_ -match '^PASS ' }).Count) failures=$failures"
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
                           ('Callback<' + 'P2PSessionRequest_t>'), ('Callback<' + 'P2PSessionConnectFail_t>'))) {
        if ($text['bridge'] -notmatch [Text.RegularExpressions.Regex]::Escape($pattern)) {
            $reasons.Add('missing-callback-registration:' + $pattern)
        }
    }
    # Create/join use typed slots on the same bridge; require registration and real dispatch.
    $bridge = $text['bridge']
    $slotRegisters = $bridge -cmatch 'CallResult<T>\.Create\s*\(\s*Complete\s*\)' -and
        $bridge -cmatch '\bresult\.Set\s*\(\s*call\s*\)\s*;' -and
        $bridge -cmatch '\bhandler\s*\(\s*value\s*,\s*io\s*\)'
    foreach ($route in @(
        @('LobbyCreated_t','steamPendingCreates','HandleSteamLobbyCreated','CreateLobby'),
        @('LobbyEnter_t','steamPendingJoins','HandleSteamLobbyEnter','JoinLobby')
    )) {
        $kind,$slot,$handler,$native = $route
        if (!$slotRegisters -or $bridge -cnotmatch "SteamLobbyCalls<$kind>\s+$slot\s*=\s*new SteamLobbyCalls<$kind>\(" -or
            $bridge -cnotmatch "(?s)\bresult\s*=\s*$slot\.Reserve\s*\(\s*delegate\s*\($kind\b[^}]*\b$handler\([^}]*\}\s*\);\s*SteamAPICall_t\s+call\s*=\s*SteamMatchmaking\.$native\([^;]*;\s*result\.Set\(\s*call\s*\)") {
            $reasons.Add('missing-callback-registration:CallResult<' + $kind + '>')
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
    heartbeat = (Resolve-EtgmSrc $project 'EtgMultiplayerModNetworkHeartbeat.cs')
    ports = (Resolve-EtgmSrc $project 'EtgMultiplayerChallengeRoomTransport.cs')
    pump = (Resolve-EtgmSrc $project 'EtgMultiplayerModReceivePump.cs')
    send = (Resolve-EtgmSrc $project 'EtgMultiplayerModSendCoalesce.cs')
    access = (Resolve-EtgmSrc $project 'EtgMultiplayerFoyerBossRush.cs')
}
$r133 = @{}
foreach ($name in $r133Files.Keys) {
    $r133[$name] = if ($name -in 'ports','send','pump') { [IO.File]::ReadAllText($r133Files[$name]) } else { Get-CodeOnly $r133Files[$name] }
}
foreach ($assembly in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function New-R13Syntax([string]$code) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$null,'',$null,[Threading.CancellationToken]::None)
}
function Get-R13Tokens($node) {
    if ($null -eq $node) { return '' }
    ($node.DescendantTokens() | ForEach-Object Text) -join ''
}
function Get-R13Method($tree,[string]$owner,[string]$name,[string]$params,[string]$interface='') {
    $matches = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq $owner -and
        $_.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
        (Get-R13Tokens $_.Parent.Parent.Name) -ceq 'EtgMultiplayer' -and
        (Get-R13Tokens $_.ParameterList) -ceq $params -and (Get-R13Tokens $_.ExplicitInterfaceSpecifier) -ceq $interface
    })
    if ($matches.Count -eq 1 -and $matches[0].Body -and !$matches[0].ContainsDiagnostics) { $matches[0] }
}
function Test-R13Forward($method,[string]$statement) {
    return $null -ne $method -and $method.Body.Statements.Count -eq 1 -and (Get-R13Tokens $method.Body.Statements[0]) -ceq $statement
}
function Test-R13Order($model,$block,[string[]]$calls) {
    if ($null -eq $block -or $block -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]) { return $false }
    $start = -1
    foreach ($expected in $calls) {
        $found = @($block.Statements | Where-Object { (Get-R13Tokens $_) -ceq $expected })
        if ($found.Count -ne 1 -or $found[0].SpanStart -le $start) { return $false }
        $flow = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$found[0])
        if (!$flow.Succeeded -or !$flow.StartPointIsReachable) { return $false }
        $start = $found[0].SpanStart
    }
    return $true
}
function Get-R13CallCount($method,[string]$target) {
    if ($null -eq $method) { return 0 }
    return @($method.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Get-R13Tokens $_.Expression) -ceq $target
    }).Count
}
$receiveGuard = 'if(!AuthorizeReceivedDatagram(p,received))returnfalse;'
$accountParams = '(IPortp,ReceivedPacketreceived,outlongreceivedTicks,outbyteinnerType)'
$deferredParams = '(IPortp,refReceivedPacketreceived,refintattempts)'
$steamGateParams = '(IPortp,PeerHandlefrom,byte[]data,intoffset,intcount)'
$steamDenialReason = 'steam-roster-denial-does-not-reject-before-dispatch'
# Find the actual fallback, not just an arbitrary if followed by two sends.
function Get-R13SendFallback($method) {
    if ($null -eq $method) { return }
    $condition = 'IsClient||!TeamEntryWire.AssociationTransportReady||pkt==null' +
        '||pkt.Length!=TeamEntryWire.AssignmentSize+17||pkt[4]!=MsgSlotAssign' +
        '||!TeamEntryWire.Valid(pkt,ProtocolRevision)||!peers.TryGetValue(to,outsource)' +
        '||source==null||!source.handle.Equals(to)||!source.associatedMeshes'
    foreach ($branch in $method.Body.Statements) {
        if ($branch -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or
            $branch.Else -or (Get-R13Tokens $branch.Condition) -cne $condition) { continue }
        $exit = $branch.Statement
        if ($exit -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $exit.Statements.Count -eq 1) { $exit = $exit.Statements[0] }
        if ($exit -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and
            (Get-R13Tokens $exit) -ceq 'returnTrySendTo(pkt,to);') { $branch }
    }
}
# Match the storage being written or exposed, not incidental reads such as
# table[to]. Cover escaped identifiers, nested lvalues and tuple assignment.
function Test-R13SendInputStorage($expression) {
    while ($null -ne $expression) {
        if ($expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
            return $expression.Identifier.ValueText -cin @('pkt','to')
        }
        if ($expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.TupleExpressionSyntax]) {
            foreach ($part in $expression.Arguments) {
                if (Test-R13SendInputStorage $part.Expression) { return $true }
            }
            return $false
        }
        if ($expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
            $expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
            $expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax]) {
            $expression = $expression.Expression
        } else { return $false }
    }
    return $false
}
function Get-R13SteamDeniedBranch($method) {
    if ($null -eq $method) { return }
    $branches = @($method.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        (Get-R13Tokens $_.Condition) -ceq '!p.Authorized(from,data,offset,count)'
    })
    if ($branches.Count -eq 1 -and !$branches[0].Else -and
        $branches[0].Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]) { $branches[0] }
}
function Get-R13ReceiveReasons([string]$source) {
    $tree = New-R13Syntax $source
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('R13ReceiveReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($tree))
    $model = $compilation.GetSemanticModel($tree)
    $account = Get-R13Method $tree DatagramReceiveFlow AccountReceivedDatagram $accountParams
    $drain = Get-R13Method $tree DatagramReceiveFlow DrainDeferredDatagram $deferredParams
    $pump = Get-R13Method $tree DatagramReceiveFlow PumpReceive '(IPortp)'
    $immediate = Get-R13Method $tree DatagramReceiveFlow HandleImmediateDatagram '(IPortp,ReceivedPacketreceived,longreceivedTicks,byteinnerType)'
    $steamGate = Get-R13Method $tree DatagramReceiveFlow SteamInboundStillAuthorized $steamGateParams
    $authorize = Get-R13Method $tree DatagramReceiveFlow AuthorizeReceivedDatagram '(IPortp,ReceivedPacketpacket)'
    $denied = Get-R13SteamDeniedBranch $steamGate
    # Reject an unauthorized Steam datagram, not just count it. The receive
    # paths both reach this exact helper through the unmodified packet port.
    if ($null -eq $denied -or $steamGate.Body.Statements.Count -ne 3 -or
        (Get-R13CallCount $steamGate 'p.Authorized') -ne 1 -or
        !(Test-R13Forward $authorize 'returnSteamInboundStillAuthorized(p,packet.peer,packet.buffer,packet.offset,packet.count);') -or
        !(Test-R13Order $model $steamGate.Body @('if(!p.IsSteam(from))returntrue;',(Get-R13Tokens $denied),'returntrue;')) -or
        $denied.Statement.Statements.Count -ne 3 -or
        !(Test-R13Order $model $denied.Statement @('pumpUnattributed++;','p.Unexpected();','returnfalse;'))) {
        $steamDenialReason
    }
    $loops = if ($pump) { @($pump.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.WhileStatementSyntax] -and
        (Get-R13Tokens $_.Condition) -ceq 'processed<MaxDatagramsPerFrame&&attempts<MaxDatagramsPerFrame'
    }) } else { @() }
    # A reachable authorization statement isn't enough: there must be no
    # affirmative Account return (or jump to it) before that statement.
    $accountSuccess = @(if ($account) { $account.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and (Get-R13Tokens $_) -cne 'returnfalse;'
    } })
    $jumps = @(@($account,$drain,$pump) | Where-Object { $null -ne $_ } | ForEach-Object { $_.Body.DescendantNodes() } |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GotoStatementSyntax] })
    if ($accountSuccess.Count -ne 1 -or $accountSuccess[0].Parent -ne $account.Body -or $jumps.Count -ne 0 -or
        !(Test-R13Order $model $account.Body @($receiveGuard,'receivedTicks=PacketReceivedTicks(p,received,p.Ticks);','returntrue;')) -or
        (Get-R13CallCount $account 'AuthorizeReceivedDatagram') -ne 1 -or (Get-R13CallCount $account 'p.HandlePacket') -ne 0 -or
        @($loops).Count -ne 1 -or
        !(Test-R13Order $model @($loops)[0].Statement @(
            'if(!AccountReceivedDatagram(p,received,outreceivedTicks,outinnerType))continue;',
            'if(!DeferOrDropDatagram(p,refreceived,receivedTicks,innerType,step==NativeReadStep.PacketPastSoft))break;',
            'if(received!=null)HandleImmediateDatagram(p,received,receivedTicks,innerType);'
        )) -or
        (Get-R13CallCount $pump 'AccountReceivedDatagram') -ne 1 -or (Get-R13CallCount $pump 'HandleImmediateDatagram') -ne 1 -or
        (Get-R13CallCount $pump 'p.HandlePacket') -ne 0 -or (Get-R13CallCount $immediate 'p.HandlePacket') -ne 1 -or
        !(Test-R13Order $model $immediate.Body @('p.HandlePacket(data,offset,count,received.peer);'))) {
        'native-datagram-dispatched-without-roster-authorization'
    }
    if (!(Test-R13Order $model $drain.Body @($receiveGuard,'p.HandlePacket(buffered,bufferedOffset,bufferedCount,bufferedFrom);')) -or
        (Get-R13CallCount $drain 'AuthorizeReceivedDatagram') -ne 1 -or (Get-R13CallCount $drain 'p.HandlePacket') -ne 1 -or
        (Get-R13CallCount $pump 'DrainDeferredDatagram') -ne 1) {
        'deferred-datagram-dispatched-without-roster-authorization'
    }
}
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
    if ($text['steam'] -cnotmatch 'ReadP2PPacket\(probe, \(uint\)MaxDatagramBytes, out read, out sender, channel\)' -or
        $text['steam'] -cnotmatch 'TryReadSteamPacket\(out steam, out sender, false, out packet\)' -or
        $text['steam'] -cnotmatch 'packet\.peer = HandleFor\(sender,\s*steam\.senderSteamId\);') {
        $reasons.Add('steam-adapter-does-not-publish-the-real-sender')
    }
    if ($text['steam'] -match 'synthetic = true') {
        $reasons.Add('steam-adapter-synthesizes-a-sender')
    }
    # the business layer keys on the handle, and every send goes through the selected transport
    if ($text['heartbeat'] -cnotmatch 'Dictionary<PeerHandle, Peer> peers\s*=\s*new Dictionary<PeerHandle, Peer>\(\)' -or
        $text['ports'] -cnotmatch 'SendCoalesceFlow\.IPort\.TryGetPeer\(PeerHandle handle, out Peer peer\)\s*\{\s*return peers\.TryGetValue\(handle, out peer\);') {
        $reasons.Add('business-peer-table-still-keys-on-an-endpoint')
    }
    $ports = New-R13Syntax $text['ports']
    $sendTo = Get-R13Method $ports EtgMultiplayerPlugin SendTo '(byte[]pkt,PeerHandleto)'
    $trySendTo = Get-R13Method $ports EtgMultiplayerPlugin TrySendTo '(byte[]pkt,PeerHandleto)'
    $sendPort = Get-R13Method $ports EtgMultiplayerPlugin Send '(PeerHandlehandle,TransportSendPolicypolicy,byte[]buffer,intoffset,intcount)' 'SendCoalesceFlow.IPort.'
    $sendTree = New-R13Syntax $text['send']
    $sendFlow = Get-R13Method $sendTree SendCoalesceFlow TrySendTo '(IPortport,byte[]pkt,PeerHandleto)'
    $sendModel = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('R13SendReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($sendTree)).GetSemanticModel($sendTree)
    $nodes = @(if ($sendTo) { $sendTo.Body.DescendantNodes() })
    $returns = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] } | ForEach-Object { Get-R13Tokens $_ })
    $sendPortModel=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('R13SendPortReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($ports)).GetSemanticModel($ports)
    # Reject unknown callees, including forwarding helpers with no "Send" in their
    # name. Only these reads/comparisons and the two canonical sends belong here.
    $allowedTargets = @('TrySendTo','TeamEntryWire.Valid','peers.TryGetValue','source.handle.Equals',
        'ReadParticipantId','BitConverter.ToUInt32','ReferenceEquals')
    $unexpectedCalls = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        (Get-R13Tokens $_.Expression) -cnotin $allowedTargets
    })
    # Call text alone does not prove that either send still has its original
    # inputs. Check the complete method, including statements before the guard.
    $inputWrites = @(foreach ($node in $nodes) {
        $target = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) { $node.Left }
            elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and
                $node.RefKindKeyword.ValueText -cin @('ref','out')) { $node.Expression }
            elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.RefExpressionSyntax]) { $node.Expression }
            elseif (($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -or
                $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax]) -and
                $node.OperatorToken.Text -cin @('++','--','&')) { $node.Operand }
        if (Test-R13SendInputStorage $target) { $node }
    })
    $fallback = @(Get-R13SendFallback $sendTo)
    $jumps = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GotoStatementSyntax] })
    # The fallback returns immediately. Only fallthrough can reach the normal
    # send and its final return; count and reachability alone cannot prove this.
    $guardedSend = $fallback.Count -eq 1 -and $jumps.Count -eq 0 -and $unexpectedCalls.Count -eq 0 -and $inputWrites.Count -eq 0 -and
        $returns.Count -eq 2 -and $returns[0] -ceq 'returnTrySendTo(pkt,to);' -and $returns[1] -ceq 'returnresult;' -and
        (Get-R13CallCount $sendTo 'TrySendTo') -eq 2 -and
        (Test-R13Order $sendPortModel $sendTo.Body @((Get-R13Tokens $fallback[0]),'SendResultresult=TrySendTo(pkt,to);','returnresult;')) -and
        @($sendTo.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and (Get-R13Tokens $_.Left) -ceq 'result' }).Count -eq 0
    if (!$guardedSend -or
        !(Test-R13Forward $trySendTo 'returnSendCoalesceFlow.TrySendTo(this,pkt,to);') -or
        !(Test-R13Forward $sendPort 'returnactiveTransport.TrySend(handle,policy,buffer,offset,count);') -or
        (Get-R13CallCount $sendFlow 'port.Send') -ne 1 -or
        !(Test-R13Order $sendModel $sendFlow.Body @('returnCompleteSendTo(port,pkt,to,policy,port.Send(to,policy,pkt,0,pkt.Length));'))) {
        $reasons.Add('send-path-does-not-use-the-selected-transport')
    }
    if (($text['plugin'] + $text['ports'] + $text['send'] + $text['heartbeat']) -match 'udpTransport\.TrySend\(') {
        $reasons.Add('send-path-still-sends-through-udp-directly')
    }
    # one transport per session: the Steam session selects Steam, and a bound session refuses a switch
    if ($text['bridge'] -cnotmatch 'if \(!UseSteamTransport\(\)\)' -or
        $text['heartbeat'] -cnotmatch '(?s)bool UseSteamTransport\(\).*?if \(sessionStarted \|\| hosting \|\| HasManualPeer\)\s*\{\s*LogBoth\("Transport switch to steam refused:[^;]+;\s*return false;') {
        $reasons.Add('session-does-not-bind-one-transport')
    }
    # Prove the live and deferred receive gates independently, before they can
    # dispatch to business code. The common port then reaches the Steam roster.
    foreach ($issue in Get-R13ReceiveReasons $text['pump']) { $reasons.Add($issue) }
    if ($text['ports'] -cnotmatch 'DatagramReceiveFlow\.IPort\.Authorized\(PeerHandle peer, byte\[\] data, int offset, int count\)\s*\{\s*return SteamPeerPacketAuthorized\(peer, data, offset, count\);' -or
        $text['bridge'] -cnotmatch 'TryGetSteamId\(peer, out id\)\s*&& SteamPacketAuthorized\(id, packet, offset, count\)' -or
        $text['bridge'] -cnotmatch 'TryPeerId\(peer, out legacyId\)\s*&& SteamPacketAuthorized\(legacyId\.m_SteamID, packet, offset, count\)') {
        $reasons.Add('steam-datagrams-are-not-gated-by-the-lobby-roster')
    }
    if ($text['access'] -cnotmatch 'return steamDirectory\.SteamPacketAuthorized\(member, packet, offset, count\);' -or
        $text['directory'] -cnotmatch '(?s)bool SteamPacketAuthorized\([^)]*\)\s*\{.*?if \(!RefreshSteamMembership\(\) \|\| !steamMembershipSnapshot\.TryGetValue\(member, out id\)\).*?if \(!port\.Removed\(id\)\) return ExpectedSteamLobbyMember\(member, id\);' -or
        $text['directory'] -cnotmatch 'return port\.Lobby\.ExpectedLobbyMember\(id, member == host\);') {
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
$mutated['steam'] = $r133['steam'] -replace 'packet\.peer = HandleFor\(sender,\s*steam\.senderSteamId\)', 'packet.peer = HandleFor(SteamUser.GetSteamID(), steam.senderSteamId)'
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
$mutated['ports'] = $r133['ports'] -replace 'activeTransport\.TrySend\(', 'udpTransport.TrySend('
if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['pump'] = $r133['pump'] -replace 'p\.Authorized\(from, data, offset, count\)', 'AlwaysAuthorized(from, data, offset, count)'
    if (@(Get-TransportWiringReasons $mutated).Count -eq 0) { $transportControl++ }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $originalPump = New-R13Syntax $r133['pump']
    $nativeOwner = Get-R13Method $originalPump DatagramReceiveFlow AccountReceivedDatagram $accountParams
    $deferredOwner = Get-R13Method $originalPump DatagramReceiveFlow DrainDeferredDatagram $deferredParams
    $gateOwner = Get-R13Method $originalPump DatagramReceiveFlow SteamInboundStillAuthorized $steamGateParams
    $denyBranch = Get-R13SteamDeniedBranch $gateOwner
    if ($null -eq $denyBranch -or !$denyBranch.Statement.Statements.Count) { throw 'Missing Steam denial mutation anchor' }
    $denyReturn = $denyBranch.Statement.Statements[-1]
    if ($denyReturn -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -or
        (Get-R13Tokens $denyReturn) -cne 'returnfalse;') { throw 'Missing terminal Steam denial return' }
    # Change only the boolean result in memory. The roster query, counters,
    # deferred/native gates and other source files must remain untouched.
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $denyValue = $denyReturn.Expression.Span
    $mutated['pump'] = $r133['pump'].Remove($denyValue.Start,$denyValue.Length).Insert($denyValue.Start,'true')
    $denyReasons = @(Get-TransportWiringReasons $mutated)
    if ($denyReasons.Count -ne 1 -or $denyReasons[0] -cne $steamDenialReason) { $transportControl++ }
    else { Write-Host 'R13_TRANSPORT_CONTROL steam-roster-denial-return rejected' }
    $nativeReason = 'native-datagram-dispatched-without-roster-authorization'
    $deferredReason = 'deferred-datagram-dispatched-without-roster-authorization'
    foreach ($case in @(
        @{ label='remove-native-roster-gate'; method=$nativeOwner; expected=$nativeReason; absent=$deferredReason },
        @{ label='remove-deferred-roster-gate'; method=$deferredOwner; expected=$deferredReason; absent=$nativeReason }
    )) {
        $method = $case.method
        $guard = @($method.Body.Statements | Where-Object { (Get-R13Tokens $_) -ceq $receiveGuard })
        if ($guard.Count -ne 1) { throw "Missing unique control anchor: $($case.label)" }
        foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
        $mutated['pump'] = $r133['pump'].Remove($guard[0].SpanStart,$guard[0].Span.Length)
        $mutantReasons = @(Get-TransportWiringReasons $mutated)
        if ($mutantReasons -cnotcontains $case.expected -or $mutantReasons -ccontains $case.absent) { $transportControl++ }
        else { Write-Host "R13_TRANSPORT_CONTROL $($case.label) rejected" }
    }
    $nativeGuard = @($nativeOwner.Body.Statements | Where-Object { (Get-R13Tokens $_) -ceq $receiveGuard })[0]
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['pump'] = $r133['pump'].Insert($nativeGuard.SpanStart,'if (p.Ready) return true; ')
    $earlyReasons = @(Get-TransportWiringReasons $mutated)
    if ($earlyReasons -cnotcontains $nativeReason -or $earlyReasons -ccontains $deferredReason) { $transportControl++ }
    else { Write-Host 'R13_TRANSPORT_CONTROL early-native-admission-bypasses-roster rejected' }

    # Preserve the original both-gates deletion control as well.
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['pump'] = $r133['pump'] -replace 'if \(!AuthorizeReceivedDatagram\(p, received\)\) return false;', 'if (false) return false;'
    $bothReasons = @(Get-TransportWiringReasons $mutated)
    if ($bothReasons -cnotcontains $nativeReason -or $bothReasons -cnotcontains $deferredReason) { $transportControl++ }

    foreach ($entry in @(
        @{ label='send-to-bypasses-try-send'; from='return TrySendTo(pkt, to);'; to='return default(SendResult);' },
        @{ label='associated-send-bypasses-try-send'; from='SendResult result = TrySendTo(pkt, to);'; to='SendResult result = default(SendResult);' },
        @{ label='associated-send-appends-active-transport'; from='SendResult result = TrySendTo(pkt, to);'; to='SendResult result = TrySendTo(pkt, to); activeTransport.TrySend(to, default(TransportSendPolicy), pkt, 0, pkt.Length);' },
        @{ label='fallback-send-adds-active-transport'; from='return TrySendTo(pkt, to);'; to='{ activeTransport.TrySend(to, default(TransportSendPolicy), pkt, 0, pkt == null ? 0 : pkt.Length); return TrySendTo(pkt, to); }' },
        @{ label='associated-send-appends-udp-transport'; from='SendResult result = TrySendTo(pkt, to);'; to='SendResult result = TrySendTo(pkt, to); udpTransport.TrySend(to, default(TransportSendPolicy), pkt, 0, pkt.Length);' },
        @{ label='associated-send-appends-broadcast-helper'; from='SendResult result = TrySendTo(pkt, to);'; to='SendResult result = TrySendTo(pkt, to); BroadcastPacket(pkt);' },
        @{ label='try-send-bypasses-coalesce-flow'; from='return SendCoalesceFlow.TrySendTo(this, pkt, to);'; to='return default(SendResult);' }
    )) {
        foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
        if ([regex]::Matches($r133['ports'],[regex]::Escape($entry.from)).Count -ne 1) { throw "Missing unique send control anchor: $($entry.label)" }
        $mutated['ports'] = $r133['ports'].Replace($entry.from,$entry.to)
        if (@(Get-TransportWiringReasons $mutated) -cnotcontains 'send-path-does-not-use-the-selected-transport') { $transportControl++ }
        else { Write-Host "R13_TRANSPORT_CONTROL $($entry.label) rejected" }
    }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    # Move, do not duplicate, the existing declaration: both send sites, both
    # returns and all marker bookkeeping survive this independent order mutant.
    $controlOwner = Get-R13Method (New-R13Syntax $r133['ports']) EtgMultiplayerPlugin SendTo '(byte[]pkt,PeerHandleto)'
    $controlFallback = @(Get-R13SendFallback $controlOwner)
    $controlSend = @($controlOwner.Body.Statements | Where-Object { (Get-R13Tokens $_) -ceq 'SendResultresult=TrySendTo(pkt,to);' })
    if ($controlFallback.Count -ne 1 -or $controlSend.Count -ne 1 -or
        $controlFallback[0].Span.End -gt $controlSend[0].SpanStart) { throw 'Missing or unordered normal-send movement anchors' }
    $span = $controlSend[0].Span
    $mutated['ports'] = $r133['ports'].Remove($span.Start,$span.Length).Insert(
        $controlFallback[0].SpanStart,$r133['ports'].Substring($span.Start,$span.Length) + ' ')
    $orderReasons = @(Get-TransportWiringReasons $mutated)
    if ($orderReasons.Count -ne 1 -or $orderReasons[0] -cne 'send-path-does-not-use-the-selected-transport') { $transportControl++ }
    else { Write-Host 'R13_TRANSPORT_CONTROL normal-send-before-fallback rejected' }
    # Independent of movement: insert only the destination rewrite into clean
    # source; leave both calls, the fallback condition and marker logic intact.
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['ports'] = $r133['ports'].Insert($controlFallback[0].SpanStart,'to = default(PeerHandle); ')
    $rewriteReasons = @(Get-TransportWiringReasons $mutated)
    if ($rewriteReasons.Count -ne 1 -or $rewriteReasons[0] -cne 'send-path-does-not-use-the-selected-transport') { $transportControl++ }
    else { Write-Host 'R13_TRANSPORT_CONTROL send-to-rewrites-destination rejected' }
    foreach ($name in $r133.Keys) { $mutated[$name] = $r133[$name] }
    $mutated['directory'] = $r133['directory'] -replace 'port\.Lobby\.ExpectedLobbyMember\(', 'AlwaysExpected('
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
    installedProductVerification='NOT_RUN'; provenance=$provenance
    infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    stateMachineBoundaryLeaks=$boundary.Count; steamWiringReasons=$steamReasons.Count
    steamGuardControlMissed=$steamControl; contractFailures=$failures} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8

Write-Host "R13_RESULT infra=$(if ($failures) {'FAIL'} else {'PASS'}) candidate=$candidateId protocol=$protocol recovery=$recovery failures=$failures run=$out"
if ($failures) { exit 1 }
