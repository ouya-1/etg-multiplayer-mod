param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$NativeSourceRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod',
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetTempPath()) ('etg-hanging-interaction-' + [Guid]::NewGuid().ToString('N'))),
    [switch]$Mutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; run with -NoProfile.' }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$NativeSourceRoot = (Resolve-Path -LiteralPath $NativeSourceRoot).Path
if (![IO.Path]::IsPathFullyQualified($OutputRoot)) { throw 'OutputRoot must be absolute.' }
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (!$OutputRoot.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputRoot must be an exclusive absolute TEMP directory.' }
if (Test-Path -LiteralPath $OutputRoot) { throw 'OutputRoot already exists.' }
function Assert-PlainAncestors([string]$Path) {
    while ($Path) {
        if ((Test-Path -LiteralPath $Path) -and ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $Path"
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}
Assert-PlainAncestors $OutputRoot
$null = New-Item -ItemType Directory -Path $OutputRoot
$owner = (Get-Acl -LiteralPath $OutputRoot).Owner
Write-Output "OUTPUT $OutputRoot"

function Read-Member([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source member: $Signature" }
    $opening = $Source.IndexOf('{', $start)
    $depth = 0
    for ($position = $opening; $position -lt $Source.Length; $position++) {
        if ($Source[$position] -eq '{') { $depth++ }
        if ($Source[$position] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Source.Substring($start, $position - $start + 1) }
        }
    }
    throw "Unterminated source member: $Signature"
}

$environment = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerEnvironment.cs'))
$native = [IO.File]::ReadAllText((Join-Path $NativeSourceRoot 'decompiled/HangingObjectController.cs'))
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HangingInteractionTests.cs'))
$signatures = @(
    'private sealed class EnvironmentState', 'private sealed class ClientEnvironmentRequest',
    'private sealed class PendingEnvironmentRequest', 'private sealed class HostEnvironmentQueue',
    'private void HandleEnvironmentRequest(', 'private HostEnvironmentQueue HostEnvironmentQueueFor(',
    'private void TickHostEnvironmentRequests(', 'private void SendEnvironmentAck(',
    'private byte[] BuildEnvironmentTrapRequestPacket(', 'private bool IsTerminalEnvironmentRequest(',
    'private void DispatchEnvironmentRequest(', 'private void RefillEnvironmentSendTokens(',
    'private void RegisterEnvironmentRequest(', 'private void TickEnvironmentSends(',
    'private void TickEnvironmentRequests(', 'private void HandleEnvironmentAck(',
    'private void ClearPendingEnvironmentRequestsForObject(',
    'public static void HangingObjectTriggerPostfix(', 'public static void HangingObjectInteractPostfix(',
    'private void PublishHangingTriggered(', 'private bool CallHangingFall(',
    'private static HangingObjectController FindHanging(', 'private static BasicTrapController FindTrap(',
    'private void PublishEnvironmentState(', 'private void HandleEnvironmentState(',
    'private bool TryReplayEnvironmentState(', 'private void ClearEnvironmentState('
)
$members = foreach ($signature in $signatures) { Read-Member $environment $signature }
$constants = [regex]::Matches($environment, '(?m)^\s*private const [^;]+;') | ForEach-Object Value
$fixture = $fixture.Replace('/*ENVIRONMENT_MEMBERS*/', (($constants + $members) -join "`n"))
$hookStart = $environment.IndexOf('MethodInfo hangingTrigger =', [StringComparison]::Ordinal)
$hookEnd = $environment.IndexOf('MethodInfo trapTrigger =', $hookStart, [StringComparison]::Ordinal)
if ($hookStart -lt 0 -or $hookEnd -lt 0) { throw 'Missing hanging hook installation region.' }
$fixture = $fixture.Replace('/*HANGING_HOOK_INSTALLATION*/', $environment.Substring($hookStart, $hookEnd - $hookStart))
$nativeMembers = foreach ($entry in @(
    @('public void Interact(', 'Interact'), @('public void Trigger(', 'Trigger'),
    @('protected void TriggerFallInteracted(', 'TriggerFallInteracted'),
    @('protected void TriggerFallBroken(', 'TriggerFallBroken')
)) {
    (Read-Member $native $entry[0]).Replace($entry[0], $entry[0].Replace($entry[1], 'Native' + $entry[1]))
}
$nativeMembers += Read-Member $native 'public float GetDistanceToPoint('
$nativeMembers += Read-Member $native 'private void SubTriggerAnim('
$fixture = $fixture.Replace('/*NATIVE_ENTRIES*/', ($nativeMembers -join "`n"))
$fixture = $fixture.Replace('/*RETRY_CLASSIFIER*/', (Read-Member $environment 'private static int ClassifyEnvironmentRequest('))
$lifecycle = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerLifecycle.cs'))
$fixture = $fixture.Replace('/*COOP_POSITION*/', ((@(
    (Read-Member $lifecycle 'private bool CoopSlotConnected('),
    (Read-Member $lifecycle 'private bool TryCoopPosition(')
)) -join "`n"))
$sources = [ordered]@{
    'HangingInteractionTests.cs' = $fixture
    'EtgMultiplayerHangingInteraction.cs' = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerHangingInteraction.cs'))
    'EtgMultiplayerTransactionLedger.cs' = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerTransactionLedger.cs'))
}
$cases = @(@{ Name = 'baseline'; File = ''; From = ''; To = ''; Expected = ''; Scenario = '' })
if ($Mutations) {
    $cases += @(
        @{ Name = 'NoInteractPrefix'; File = 'HangingInteractionTests.cs'; From = 'prefix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPrefix")),'; To = ''; Expected = 'client manual interaction sends request before local fall'; Scenario = 'ManualRoundTrip' },
        @{ Name = 'NoHostDispatch'; File = 'HangingInteractionTests.cs'; From = 'byte answer = ApplyHangingInteractionRequest(request.packet, request.slot);'; To = 'byte answer = EnvironmentAckUnknown;'; Expected = 'host tick performs native entry then publication and applied ACK'; Scenario = 'ManualRoundTrip' },
        @{ Name = 'NoSubsidiaryPassThrough'; File = 'EtgMultiplayerHangingInteraction.cs'; From = '|| (bool)NativeHangingSubsidiary.GetValue(__instance)'; To = ''; Expected = 'client shared-chain animation enters subsidiary native fall without request'; Scenario = 'OriginalPathsAndSharedChain' }
    )
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$results = @()
$scratch = [Collections.Generic.List[string]]::new()
$cleanupError = $null
try {
foreach ($case in $cases) {
    $directory = Join-Path $OutputRoot $case.Name
    $null = New-Item -ItemType Directory -Path $directory
    $paths = foreach ($name in $sources.Keys) {
        $text = $sources[$name]
        if ($case.From -and $name -eq $case.File) {
            if ([regex]::Matches($text, [regex]::Escape($case.From)).Count -ne 1) { throw "Mutation anchor must occur once: $($case.Name)" }
            $text = $text.Replace($case.From, $case.To)
        }
        $path = Join-Path $directory $name
        [IO.File]::WriteAllText($path, $text)
        $scratch.Add($path)
        $path
    }
    $executable = Join-Path $directory 'HangingInteractionTests.exe'
    $scratch.Add($executable)
    $compile = & $compiler /nologo /utf8output /langversion:5 /main:EtgMultiplayer.EtgMultiplayerPlugin "/out:$executable" $paths 2>&1
    $compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $directory 'compile.log') -Encoding utf8
    if ($compileExit -ne 0) { $compile | Write-Output; throw "Compile failed: $($case.Name)" }
    if ($case.Expected) { $lines = & $executable ($case.Scenario) 2>&1 }
    else { $lines = & $executable 2>&1 }
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $directory 'result.log') -Encoding utf8
    $passed = if ($case.Expected) { $exit -ne 0 -and ($lines -join "`n").Contains('FAIL: ' + $case.Expected) } else { $exit -eq 0 }
    $results += [ordered]@{ name = $case.Name; passed = $passed; exitCode = $exit; expectedFailure = $case.Expected }
    Write-Output "$($case.Name) passed=$passed exit=$exit"
    $lines | Write-Output
    if (!$passed) { break }
}
} finally {
    try {
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and (
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($OutputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.Contains($OutputRoot)))
    })
    if ($active.Count) { throw 'Cleanup blocked: output still has active consumers.' }
    if ((Get-Acl -LiteralPath $OutputRoot).Owner -ne $owner) { throw 'Cleanup blocked: output ownership changed.' }
    foreach ($path in $scratch) {
        if (!(Test-Path -LiteralPath $path)) { continue }
        $resolved = (Resolve-Path -LiteralPath $path).Path
        if (!$resolved.StartsWith($OutputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup target escaped output.' }
        Assert-PlainAncestors $resolved
        Remove-Item -LiteralPath $resolved
    }
    Write-Output 'CLEANUP generated source and executables removed; compile logs and scenario results retained'
    } catch {
        $cleanupError = $_.Exception.Message
        Write-Output ('CLEANUP BLOCKED: ' + $cleanupError)
    }
}
[ordered]@{
    issue = 509; sourceRoot = $SourceRoot; nativeSourceRoot = $NativeSourceRoot
    nativeUnityExecution = $false; gameAssembliesLoaded = $false; windowPairing = $false
    boundary = 'Extracted production queue/send/tick/ACK/replay and native entry/distance bodies. Harmony dispatch, transport, object identity and Fall coroutine effects are models; no physics, damage, explosion, animation timing or pixels validated.'
    extractedMembers = $signatures + @('ClassifyEnvironmentRequest', 'CoopSlotConnected', 'TryCoopPosition')
    cleanup = $(if ($cleanupError) { 'BLOCKED' } else { 'Generated source and executables removed; compile logs and scenario results retained' })
    cleanupError = $cleanupError
    results = $results
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $OutputRoot 'result.json') -Encoding utf8
if (@($results | Where-Object { !$_.passed }).Count) { throw 'Hanging interaction checks failed; see result.json.' }
if ($cleanupError) { throw ('Hanging interaction cleanup blocked: ' + $cleanupError) }
Write-Output "PASS hanging-interaction evidence=$OutputRoot"
