[CmdletBinding(DefaultParameterSetName = 'Directory')]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(ParameterSetName = 'Directory')][string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory, ParameterSetName = 'Revision')][string]$SourceRevision
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework C# compiler is required.' }
$revision = ''
if ($PSCmdlet.ParameterSetName -eq 'Revision') {
    $revision = & git -C $project rev-parse --verify ($SourceRevision + '^{commit}')
    if ($LASTEXITCODE -ne 0) { throw "Unknown product revision: $SourceRevision" }
    $revision = [string]$revision
    $source = $project
} else {
    $source = (Resolve-Path -LiteralPath $SourceDirectory).Path
}

function Read-Product([string]$Name) {
    if (-not $revision) { return [IO.File]::ReadAllText((Join-Path $source ('src/' + $Name))) }
    $lines = & git -C $project show ('{0}:src/{1}' -f $revision, $Name)
    if ($LASTEXITCODE -ne 0) { throw "Missing product source: $Name" }
    return $lines -join "`n"
}

function Read-Member([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Member not unique: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 0
    $state = 'code'
    for ($cursor = $brace; $cursor -lt $Text.Length; $cursor++) {
        $character = $Text[$cursor]
        $next = if ($cursor + 1 -lt $Text.Length) { $Text[$cursor + 1] } else { [char]0 }
        if ($state -eq 'line') { if ($character -eq "`n") { $state = 'code' }; continue }
        if ($state -eq 'block') { if ($character -eq '*' -and $next -eq '/') { $state = 'code'; $cursor++ }; continue }
        if ($state -eq 'string' -or $state -eq 'char') {
            if ($character -eq '\') { $cursor++; continue }
            if (($state -eq 'string' -and $character -eq '"') -or ($state -eq 'char' -and $character -eq "'")) { $state = 'code' }
            continue
        }
        if ($state -eq 'verbatim') {
            if ($character -eq '"') { if ($next -eq '"') { $cursor++ } else { $state = 'code' } }
            continue
        }
        if ($character -eq '/' -and $next -eq '/') { $state = 'line'; $cursor++; continue }
        if ($character -eq '/' -and $next -eq '*') { $state = 'block'; $cursor++; continue }
        if ($character -eq '@' -and $next -eq '"') { $state = 'verbatim'; $cursor++; continue }
        if ($character -eq '"') { $state = 'string'; continue }
        if ($character -eq "'") { $state = 'char'; continue }
        if ($character -eq '{') { $depth++ }
        if ($character -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $cursor - $start + 1) }
        }
    }
    throw "Unbalanced member: $Signature"
}

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse path: $cursor"
            }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$outputBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
Assert-NoReparse $outputBase
$output = Join-Path $outputBase ('npc-muncher-recovery-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$scratch = Join-Path $output 'scratch'
$null = New-Item -ItemType Directory -Path $scratch
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    issue = 1004
    sourceRevision = $(if ($revision) { $revision } else { 'working-tree' })
    sourceDirectory = $source
    fixtureDirectory = $PSScriptRoot
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $output
    status = 'NOT_RUN'
    compileExit = $null
    testExit = $null
    cleanup = 'NOT_RUN'
    nativeUnity = $false
    windowPairing = $false
    boundaries = @(
        'Product admission, exact-gun payment hooks, action/cycle hooks, contribution prepare/install/binding, reward origin/receipt and ValidateAuthorizedNpcResult execute.'
        'Actual NpcTradeLedger, pickup-state codec, recovery equipment codec and contribution codec execute. SourceRevision selects only product src; the fixture and native extraction are identical.'
        'Native TossPlayerEquippedGun, TossObjectIntoPot, HandleObjectPotToss, DoReward, GetItemForPlayer, GetRecipeItem and inventory removal bodies are extracted unchanged from DecompiledRoot. No installed game assembly executes.'
        'Unity objects, coroutine clock, visual/audio/physics effects, inventory ChangeGun/stat recalculation, resource database, recipe data and LootEngine allocation/grounding are fixtures.'
        'Service identity/lookup and host reservation replies are controlled fixtures. Actual CanUseLocalNpc, service geometry, network transport, host journal durability and process restart are not covered.'
        'Stock gun receipt mapping validates installed fixture guns and preserves their IDs; external/merged gun mapping and non-null recovery catalog adapters throw if reached. Full pickup codec core/size validation executes. No external-ID or Metronome behavior is claimed.'
        'Restart means new plugin/player/controller plus serialized ledger and contribution restore in the same test process. Storage is an in-memory serialized snapshot, not a real recovery save.'
        'Fixed recipes distinguish 101+202 => 501, 103+202 => 502 and reversed inputs; a fallback gun 599 cannot satisfy the expected result.'
        'No test condition is relaxed for SourceRevision. A baseline assertion failure exits nonzero; compilation/setup failure is reported separately.'
    )
}
$failure = $null
Write-Output "NPC_MUNCHER_RECOVERY_OUTPUT=$output"
try {
    $files = [Collections.Generic.List[string]]::new()
    foreach ($name in @('NpcTradeLedger.cs', 'NpcTradeWire.cs', 'EtgMultiplayerNpcGunPayment.cs',
        'EtgMultiplayerNpcGunActions.cs', 'EtgMultiplayerNpcMuncherCycles.cs',
        'EtgMultiplayerNpcContributions.cs', 'EtgMultiplayerNpcRewardOrigin.cs', 'EtgMultiplayerNpcRewardReceipt.cs')) {
        $path = Join-Path $scratch $name
        [IO.File]::WriteAllText($path, (Read-Product $name))
        $files.Add($path)
    }
    $members = [ordered]@{
        'EtgMultiplayerNpcTradeAdmission.cs' = @(
            'private sealed class NpcTradeAction', 'private bool NpcTradeActionCurrent(',
            'partial void AdmitAuthorizedNpcAction(', 'private void SubmitNpcTradeAction(',
            'private void SetNpcTradeAdmission(', 'partial void ResumeAuthorizedNpcAction(',
            'partial void WaitForNpcActionAuthority(', 'partial void AuthorizeNpcActionDebit(',
            'partial void RequireNpcPaymentAuthority(', 'partial void BindAuthorizedNpcContribution(',
            'partial void EnterNpcPaymentNativeScope(', 'partial void CompleteNpcPaymentNativeScope(',
            'partial void BindAuthorizedNpcOperation(', 'private void CancelNpcTradeAction(',
            'partial void AbandonAuthorizedNpcAction(', 'private void TickNpcTradeActions('
        )
        'EtgMultiplayerNpcTradeStorage.cs' = @(
            'private static void ValidateNpcTradeEquipment(', 'private static byte[] EncodeNpcTradeEquipment(',
            'private static RecoveryEquipment DecodeNpcTradeEquipment(', 'private Guid NpcAuthorityBranch(',
            'private void ValidateNpcTradeAssets(', 'private sealed class PreparedNpcTradeRestore',
            'private PreparedNpcTradeRestore PrepareLocalNpcTrades(', 'private void InstallLocalNpcTrades(',
            'private static void MergeNpcTradeLocalEvidence('
        )
        'EtgMultiplayerNpcTradeDelivery.cs' = @(
            'private RecoveryEquipment ValidateAuthorizedNpcResult(', 'partial void CaptureAuthorizedNpcResult('
        )
        'EtgMultiplayerNpcCheckpoint.cs' = @('private static bool HarmlessUnreservedNpcTrade(')
        'EtgMultiplayerPickupState.cs' = @(
            'private sealed class PickupState', 'private static byte[] EncodePickupState(', 'private static PickupState DecodePickupState(',
            'private static byte[] EncodePickupStateCore(', 'private static PickupState DecodePickupStateCore(',
            'private static bool TryMetronomeLayout(', 'private static bool TryMetronomeGun(', 'private static int PickupStateEncodedSize('
        )
        'EtgMultiplayerRecoveryState.cs' = @(
            'private sealed class RecoveryEquipment', 'private static void WriteRecoveryEquipment(', 'private static void ReadRecoveryEquipment('
        )
    }
    $adapter = [Text.StringBuilder]::new()
    $null = $adapter.AppendLine('using System; using System.IO; using System.Text; using System.Collections.Generic; using UnityEngine; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $members.Keys) {
        $text = Read-Product $name
        foreach ($signature in $members[$name]) { $null = $adapter.AppendLine((Read-Member $text $signature)) }
    }
    $pickupText = Read-Product 'EtgMultiplayerPickupState.cs'
    foreach ($name in @('MaxPickupStateBytes', 'PickupStateMinimum')) {
        $matches = [regex]::Matches($pickupText, ('private const int ' + $name + ' = [0-9]+;'))
        if ($matches.Count -ne 1) { throw "Missing codec constant: $name" }
        $null = $adapter.AppendLine($matches[0].Value)
    }
    $null = $adapter.AppendLine('}}')
    $path = Join-Path $scratch 'ProductMembers.cs'
    [IO.File]::WriteAllText($path, $adapter.ToString())
    $files.Add($path)
    $result.productMembers = $members

    $nativeMembers = [ordered]@{
        'GunInventory.cs' = @('public void DestroyCurrentGun()', 'public void RemoveGunFromInventory(Gun gun)', 'private Gun GetOwnedCopy(Gun w)')
        'GunberMuncherController.cs' = @(
            'public void TossPlayerEquippedGun(PlayerController player)',
            'public void TossObjectIntoPot(PlayerController player, tk2dBaseSprite spriteSource, Vector3 startPosition)',
            'private IEnumerator HandleObjectPotToss(PlayerController player, tk2dBaseSprite spriteSource, Vector3 startPosition)',
            'public IEnumerator DoReward(PlayerController player)', 'protected GameObject GetRecipeItem()',
            'protected GameObject GetItemForPlayer(PlayerController player)', 'private PickupObject.ItemQuality DetermineQualityToSpawn()'
        )
        'HutongGames.PlayMaker.Actions/MunchCurrentGun.cs' = @('public override void OnEnter()', 'public override void OnUpdate()')
        'HutongGames.PlayMaker.Actions/TossCurrentGunInPot.cs' = @('public override void OnEnter()', 'public override void OnUpdate()')
    }
    $native = [Text.StringBuilder]::new()
    $null = $native.AppendLine('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;')
    foreach ($name in $nativeMembers.Keys) {
        $type = [IO.Path]::GetFileNameWithoutExtension($name)
        $isAction = $name.StartsWith('HutongGames.')
        if ($isAction) { $null = $native.AppendLine('namespace HutongGames.PlayMaker.Actions {') }
        $null = $native.AppendLine("public partial class $type {")
        $text = [IO.File]::ReadAllText((Join-Path $decompiled $name))
        foreach ($signature in $nativeMembers[$name]) {
            $null = $native.AppendLine('[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]')
            $null = $native.AppendLine((Read-Member $text $signature))
        }
        $null = $native.AppendLine('}')
        if ($isAction) { $null = $native.AppendLine('}') }
    }
    $path = Join-Path $scratch 'NativeMembers.cs'
    [IO.File]::WriteAllText($path, $native.ToString())
    $files.Add($path)
    $result.nativeMembers = $nativeMembers
    $fixture = Join-Path $scratch 'NpcMuncherRecoveryTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcMuncherRecoveryTests.cs') -Destination $fixture
    $files.Add($fixture)
    $core = Join-Path $game 'BepInEx/core'
    foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination $scratch
    }
    $executable = Join-Path $scratch 'NpcMuncherRecoveryTests.exe'
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/target:exe', '/optimize-', ('/out:"{0}"' -f $executable),
        ('/reference:"{0}"' -f (Join-Path $scratch '0Harmony.dll')))
    $arguments += @($files | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $scratch -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $result.status = 'COMPILE_FAILED'
        throw "Fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -WorkingDirectory $scratch -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $result.testExit = $test.ExitCode
    $result.status = if ($test.ExitCode -eq 0) { 'PASSED' } elseif ($test.ExitCode -eq 1) { 'FAILED' } else { 'INFRA_FAILED' }
    Get-Content -LiteralPath (Join-Path $output 'run.log')
} catch {
    $failure = $_
    if ($result.status -eq 'NOT_RUN') { $result.status = 'ERROR' }
    $result.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        }
        $target = [IO.Path]::GetFullPath($scratch)
        $ownedOutput = [IO.Path]::GetFullPath($output)
        if ([IO.Path]::GetDirectoryName($target) -ne $ownedOutput -or [IO.Path]::GetFileName($target) -ne 'scratch' -or
            -not $ownedOutput.StartsWith($outputBase.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Cleanup outside this owned Temp output: $target"
        }
        Assert-NoReparse $target
        foreach ($item in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($item.FullName)" }
        }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_MUNCHER_RECOVERY_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($result.testExit -ne 0) { exit $result.testExit }
