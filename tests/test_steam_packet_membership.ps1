param(
    [Alias('SourceDirectory')][string]$Candidate = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '1c294063',
    [string]$OutputDirectory = '',
    [switch]$HistoricalMembership
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$candidateRoot = (Resolve-Path -LiteralPath $Candidate).Path
# Accept either a checkout or its src directory, including a nested source layout.
if ((Split-Path -Leaf $candidateRoot) -ieq 'src' -and
    !(Test-Path -LiteralPath (Join-Path $candidateRoot 'src') -PathType Container)) {
    $candidateRoot = Split-Path -Parent $candidateRoot
}
$sourceDir = Join-Path $candidateRoot 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
$build = [IO.Path]::GetTempPath().TrimEnd('\')
# Existing callers may still request a fresh direct child of build explicitly.
if ($OutputDirectory -and [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')) -ieq (Join-Path $project 'build')) {
    $build = Join-Path $project 'build'
}
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $build ('steam-packet-membership-' + [guid]::NewGuid().ToString('N'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $build -or (Test-Path -LiteralPath $output)) {
    throw 'FRESH_EXCLUSIVE_BUILD_CHILD_REQUIRED'
}
for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'REPARSE_ANCESTOR'
    }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 970; candidate = $candidateRoot; baseline = $Baseline; status = 'blocked'
    membership = if ($HistoricalMembership) { 'd91fc106' } else { 'worktree' }
    candidateRun = $null; baselineRun = $null; sameNormalEventAuthorizationResults = $false
    faultBoundary = $null
    cleanup = 'pending'; error = $null; native = $false; window = $false
    scope = @(
        '真实 IsActualSteamMember 两个重载、IsExpectedSteamMember、IsSteamControlPeer、SteamPacketAuthorized、SteamIsHostSide、OwnSteamId。',
        '真实 SteamLobbySession / SteamParticipantBindings；Steamworks、Unity 时钟和非进行中场景为夹具。',
        '每包按 Legacy adapter / Pump / HandlePacket 顺序模拟三次真实授权调用，不是实际完整收包泵。',
        'RefreshSteamRoster 取真实 prefix 和成员刷新；callback 取 lobby guard、成员更新与 RefreshSteamRoster，不执行 UI。',
        '历史端按旧整包入口，候选按真实入口 guard 与 PacketSession 投影，覆盖 Hello、离开和大厅控制，使用完整真实 FoyerLobbyRules。',
        'SDK 次数为离线计数，不是 native 耗时；未用 WINDOW。',
        'partial-prefix SDK 异常单列 observed：修前可能找到 ID 早返 allow，候选完整枚举失败清空后 deny；不纳正常事件等价，不作为性能负控失败。'
    )
}
Write-Output "STEAM_PACKET_MEMBERSHIP_OUTPUT $output"
Write-Output "STEAM_PACKET_SOURCES packet=worktree membership=$($result.membership) baseline=$Baseline"

try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    . (Join-Path $PSScriptRoot 'test_reconnect_wait.ps1') -B09Projection
    $index = New-TestInputIndex -SourceDirectory $sourceDir
    $ownerType = 'EtgMultiplayer.EtgMultiplayerPlugin'

    function Get-Node($tree, [string]$kind, [string]$name, [int]$parameters = -1) {
        $nodes = @($tree.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name -and
                ($parameters -lt 0 -or $_.ParameterList.Parameters.Count -eq $parameters)
        })
        if ($nodes.Count -ne 1) { throw "SOURCE_NODE_NOT_UNIQUE $kind $name $parameters" }
        return $nodes[0]
    }

    function Get-Field($tree, [string]$name) {
        $fields = @($tree.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'FieldDeclarationSyntax' -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
        })
        if ($fields.Count -ne 1) { throw "SOURCE_FIELD_NOT_UNIQUE $name" }
        return $fields[0].ToString()
    }

    foreach ($label in @('candidate', 'baseline')) {
        $trees = @{}
        $texts = @{}
        $names = @('SteamDirectory', 'SteamBridge', 'SteamLobby', 'SteamParticipantBindings', 'Transport',
            'LobbyRules', 'Mod', 'Identity', 'FoyerLobby', 'Protocol', 'ProjectileDescriptor')
        foreach ($name in $names) {
            $file = 'src/EtgMultiplayer' + $name + '.cs'
            # Optional diagnostic only: hold the #970 authorization code fixed,
            # keeping the current packet guards/rules. Never substitute it on failure.
            $revision = if ($label -eq 'baseline') { $Baseline }
                elseif ($HistoricalMembership -and $name -in 'SteamDirectory','SteamBridge','SteamLobby','SteamParticipantBindings','Transport') { 'd91fc106' }
            if (!$revision) {
                $text = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs"))
            } else {
                $lines = @(& git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $project show --no-textconv --no-ext-diff ($revision + ':' + $file))
                if ($LASTEXITCODE -ne 0) { throw "BASELINE_GIT_SHOW_FAILED $revision $file" }
                $text = $lines -join "`n"
            }
            $texts[$name] = $text
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
            if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "SOURCE_PARSE_FAILED $file" }
            $trees[$name] = $tree.GetRoot()
        }

        $pieces = [Collections.Generic.List[string]]::new()
        $pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using Steamworks; using UnityEngine; namespace EtgMultiplayer {')
        $pieces.Add((Get-Node $trees.SteamDirectory 'EnumDeclarationSyntax' 'SteamRoomVisibility').ToString())
        $budget = if ($label -eq 'candidate') { (Get-Field $trees.Protocol 'DatagramBudget') + (Get-Field $trees.Protocol 'MsgWorldEnvelope') }
        $pieces.Add('public static class WireProtocol { ' + (Get-Field $trees.Protocol 'Revision') + $budget + ' }')
        $pieces.Add('public static class ContentManifest { ' + (Get-Field $trees.ProjectileDescriptor 'HelloSize') + ' }')
        $pieces.Add('public partial class EtgMultiplayerPlugin {')
        $pieces.Add((Get-Field $trees.SteamDirectory 'steamParticipantBindings'))
        foreach ($field in @($trees.SteamDirectory.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'FieldDeclarationSyntax' -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText.StartsWith('steamMembership') }).Count -gt 0
        })) { $pieces.Add($field.ToString()) }
        foreach ($parameterCount in @(1, 2)) {
            $pieces.Add((Get-Node $trees.SteamDirectory 'MethodDeclarationSyntax' 'IsActualSteamMember' $parameterCount).ToString())
        }
        foreach ($name in @('IsExpectedSteamMember', 'IsSteamControlPeer', 'SteamPacketAuthorized')) {
            $pieces.Add((Get-Node $trees.SteamDirectory 'MethodDeclarationSyntax' $name).ToString())
        }
        foreach ($name in @('SteamIsHostSide', 'OwnSteamId')) {
            $pieces.Add((Get-Node $trees.SteamBridge 'MethodDeclarationSyntax' $name).ToString())
        }

        $refresh = Get-Node $trees.SteamBridge 'MethodDeclarationSyntax' 'RefreshSteamRoster'
        $prefix = [Collections.Generic.List[string]]::new()
        $boundaryFound = $false
        foreach ($statement in $refresh.Body.Statements) {
            if ($statement.ToString() -match '^steamRosterText\s*=') { $boundaryFound = $true; break }
            $prefix.Add($statement.ToString())
        }
        if (-not $boundaryFound) { throw 'REFRESH_PREFIX_BOUNDARY_NOT_FOUND' }
        if ($label -eq 'candidate' -and !$HistoricalMembership) {
            $refreshSnapshot = @($refresh.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                    $_.Expression.ToString() -ceq 'RefreshSteamMembership'
            })
            if ($refreshSnapshot.Count -ne 1) { throw 'MEMBERSHIP_REFRESH_NOT_UNIQUE' }
            # UI string initialization may precede the actual membership refresh.
            if (!(($prefix -join "`n").Contains($refreshSnapshot[0].ToString()))) {
                $prefix.Add($refreshSnapshot[0].ToString() + ';')
            }
        }
        $pieces.Add('private void RefreshSteamRoster() { ' + ($prefix -join "`n") + ' }')
        $callback = Get-Node $trees.SteamBridge 'MethodDeclarationSyntax' 'OnSteamLobbyChatUpdate'
        $refreshCalls = @($callback.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'ExpressionStatementSyntax' -and $_.ToString() -ceq 'RefreshSteamRoster();'
        })
        if ($callback.Body.Statements[0].GetType().Name -cne 'IfStatementSyntax' -or $refreshCalls.Count -ne 1) {
            throw 'CALLBACK_PROJECTION_SHAPE_CHANGED'
        }
        # Include production membership invalidations before the original refresh;
        # unrelated SDK/UI and dungeon work is outside this fixture.
        $updates = @($callback.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $_.SpanStart -lt $refreshCalls[0].SpanStart -and $_.ToString() -match 'SteamMembership'
        })
        $pieces.Add('private void OnSteamLobbyChatUpdate(LobbyChatUpdate_t update) { ' +
            $callback.Body.Statements[0].ToString() + "`n" + ($updates -join "`n") + "`n" + $refreshCalls[0].ToString() + ' }')

        $pieces.Add((Get-Field $trees.Mod 'Magic'))
        foreach ($name in @('MsgHello', 'ProtocolRevision')) { $pieces.Add((Get-Field $trees.Identity $name)) }
        foreach ($name in @('MsgLobbyReady', 'MsgLobbyState', 'MsgLobbyAck', 'MsgLobbyName',
            'MsgLobbyFoyerReady', 'MsgLobbyGameplayBegin', 'MsgLobbyKick')) {
            $pieces.Add((Get-Field $trees.FoyerLobby $name))
        }
        $control = 'MsgHello','MsgLobbyReady','MsgLobbyState','MsgLobbyAck','MsgLobbyName',
            'MsgLobbyFoyerReady','MsgLobbyGameplayBegin','MsgLobbyKick'
        if ($label -eq 'candidate') {
            foreach ($name in 'MsgLeaveSession','PacketSize','MsgWorldEnvelope') {
                $pieces.Add((Get-TestMember -Index $index -Id "F:$ownerType.$name").Source)
            }
            $pieces.Add((Get-TestMember -Index $index -TypeName $ownerType -Kind Method -Name CopyPacket).Source)
            $pieces.Add((Get-TestMember -Index $index -Id "T:$ownerType.CompletePacketScratch").Source)
            $pieces.Add('private static bool IsCompleteWorldEnvelopeRange(byte[] d,int i,int n){throw new Exception("unexpected world envelope");}')
            $pieces.Add((Get-B09PacketProjection $index @{ B01=$control + 'MsgLeaveSession' } -ControlSlice))
        }
        if ($label -eq 'candidate' -and !$HistoricalMembership) {
            foreach ($name in 'RefreshSteamMembership','ExpectedSteamLobbyMember','OwnSteamIdValue','SteamIdText') {
                $pieces.Add((Get-TestMember -Index $index -TypeName $ownerType -Kind Method -Name $name).Source)
            }
            foreach ($name in 'cachedOwnSteamIdText','cachedOwnSteamId','SteamMembershipRefreshSeconds','steamRosterAt') {
                $pieces.Add((Get-TestMember -Index $index -Id "F:$ownerType.$name").Source)
            }
            # The historical fixture provides whole datagrams; pass their exact range to
            # today's production authorizer on each of the original three calls.
            $pieces.Add(@'
private bool SteamPacketAuthorized(string from, byte[] data) {
    ulong id;
    return UInt64.TryParse(from, NumberStyles.None, CultureInfo.InvariantCulture, out id)
        && SteamPacketAuthorized(id, data, 0, data == null ? 0 : data.Length);
}
// The fixture has no active dungeon or in-progress run.
private bool MidRunJoinAllowedInCurrentScene() { return false; }
private int OccupiedRunSeats() { return 0; }
private static class Time {
    public static int frameCount { get { return UnityEngine.Time.frameCount; } set { UnityEngine.Time.frameCount=value; } }
    public static float unscaledTime { get { return frameCount; } }
}
'@)
        } elseif ($label -eq 'baseline') {
            # The fixed historical peer has only the whole-array switch.
            $complete = Get-Node $trees.Mod 'MethodDeclarationSyntax' 'IsCompletePacket' 1
            $projected = Select-B09Cases @{ Node=$complete } $control
            foreach ($name in $control) {
                $labels = @($projected.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] -and $_.Value.ToString() -ceq $name })
                if ($labels.Count -ne 1) { throw "PACKET_SECTION_NOT_UNIQUE $name" }
            }
            $pieces.Add($projected.ToString())
        }
        $pieces.Add('} }')
        $generated = Join-Path $output ($label + '-ProductMethods.cs')
        $scratch.Add($generated)
        [IO.File]::WriteAllText($generated, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
        $fixture = Join-Path $PSScriptRoot 'SteamPacketMembershipTests.cs'
        if ($label -eq 'candidate' -and !$HistoricalMembership) {
            # Match the SDK callback fields read by current membership invalidation.
            $text = [IO.File]::ReadAllText($fixture)
            $expanded = $text -creplace '(struct LobbyChatUpdate_t\s*\{)', '$1 public ulong m_ulSteamIDUserChanged;'
            $fixture = Join-Path $output 'candidate-Fixture.cs'
            $scratch.Add($fixture)
            [IO.File]::WriteAllText($fixture, $expanded, [Text.UTF8Encoding]::new($false))
        }
        $sources = @($generated, $fixture)
        foreach ($name in @('SteamLobby', 'SteamParticipantBindings', 'Transport', 'LobbyRules')) {
            $sourceCopy = Join-Path $output ($label + '-EtgMultiplayer' + $name + '.cs')
            $scratch.Add($sourceCopy)
            [IO.File]::WriteAllText($sourceCopy, $texts[$name], [Text.UTF8Encoding]::new($false))
            $sources += $sourceCopy
        }
        $exe = Join-Path $output ($label + '-SteamPacketMembershipTests.exe')
        $scratch.Add($exe)
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $compileLog = @(& $compiler -nologo -noconfig -langversion:5 -codepage:65001 -utf8output -target:exe -r:System.dll -r:System.Core.dll "-out:$exe" @sources 2>&1)
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllText((Join-Path $output ($label + '-compile.log')), ($compileLog -join "`n"))
        $run = [ordered]@{ compileExit = $compileExit; testExit = $null; checks = 0; failures = @(); authorization = @(); faultObservations = @(); sdkBudget = ''; refreshPrefixStatements = $prefix.Count }
        $result[$label + 'Run'] = $run
        if ($compileExit -ne 0) { throw "COMPILE_FAILED_NOT_NEGATIVE_EVIDENCE $label" }
        $lines = @(& $exe 2>&1)
        $run.testExit = $LASTEXITCODE
        [IO.File]::WriteAllText((Join-Path $output ($label + '-test.log')), ($lines -join "`n"))
        $rows = @($lines | Where-Object { $_ -cmatch '^CHECK\|.*\|(PASS|FAIL)$' })
        $run.checks = $rows.Count
        $run.failures = @($rows | Where-Object { $_ -cmatch '\|FAIL$' })
        $run.authorization = @($lines | Where-Object { $_ -cmatch '^AUTH\|' })
        $run.faultObservations = @($lines | Where-Object { $_ -cmatch '^OBSERVED\|' })
        $run.sdkBudget = @($lines | Where-Object { $_ -cmatch '^SDK_BUDGET ' }) -join "`n"
        Write-Output ($label + ' compileExit=' + $compileExit + ' testExit=' + $run.testExit + ' checks=' + $run.checks)
        Write-Output $run.sdkBudget
        $run.faultObservations | ForEach-Object { Write-Output $_ }
        $run.failures | ForEach-Object { Write-Output $_ }
    }
    $result.sameNormalEventAuthorizationResults = $result.candidateRun.authorization.Count -gt 0 -and
        ($result.candidateRun.authorization -join "`n") -ceq ($result.baselineRun.authorization -join "`n")
    $result.faultBoundary = [ordered]@{
        candidate = $result.candidateRun.faultObservations
        baseline = $result.baselineRun.faultObservations
        explanation = '基线命中 ID 可提前 allow；候选完整快照枚举失败清空后 deny。故障返回边界单列，不作为正常事件等价或 call-budget 负控失败。'
    }
    $candidateFaultDenied = $result.candidateRun.faultObservations.Count -eq 1 -and
        $result.candidateRun.faultObservations[0] -ceq 'OBSERVED|partial-prefix member lookup after SDK exception|deny'
    $candidatePassed = $result.candidateRun.testExit -eq 0 -and $result.candidateRun.failures.Count -eq 0
    $baselineBudgetOnly = $result.baselineRun.testExit -eq 1 -and $result.baselineRun.failures.Count -gt 0 -and
        @($result.baselineRun.failures | Where-Object { $_ -cnotmatch '^CHECK\|CALL_BUDGET ' }).Count -eq 0
    $sameChecks = $result.candidateRun.checks -gt 0 -and $result.candidateRun.checks -eq $result.baselineRun.checks
    $result.status = if ($candidatePassed -and $baselineBudgetOnly -and $sameChecks -and
        $candidateFaultDenied -and $result.sameNormalEventAuthorizationResults) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = 'failed'
} finally {
    try {
        if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'CLEANUP_OUTSIDE_OWN_BUILD' }
        for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
        }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OWNER_CHANGED' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_OUTSIDE_OWN_OUTPUT' }
            if ((Test-Path -LiteralPath $path) -and
                (((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner)) { throw 'SCRATCH_CHANGED' }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'completed'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
    }
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
}
Write-Output ('STEAM_PACKET_MEMBERSHIP ' + $result.status + ' sameNormalEventAuthorizationResults=' + $result.sameNormalEventAuthorizationResults + ' cleanup=' + $result.cleanup)
if ($result.error) { Write-Output $result.error }
if ($result.cleanup -eq 'blocked') { Write-Output ('CLEANUP_BLOCKED ' + $result.cleanupError) }
if ($result.status -ne 'passed' -or $result.cleanup -ne 'completed') { exit 1 }
exit 0
