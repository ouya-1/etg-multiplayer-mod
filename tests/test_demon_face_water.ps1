param(
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = '',
    [string]$ManagedDirectory = '',
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (!$ManagedDirectory) { $ManagedDirectory = Join-Path $game 'EtG_Data/Managed' }
if (!$BepInExCore) { $BepInExCore = Join-Path $game 'BepInEx/core' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    else { Join-Path $tempRoot ('etgm-555-water-' + [Guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot -or (Test-Path -LiteralPath $root)) {
    throw 'Output must be a fresh direct TEMP child'
}
$scratch = Join-Path $root 'compile'
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
    Copy-Item -LiteralPath (Join-Path $BepInExCore $name) -Destination $scratch
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$environment = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnvironment.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($environment)
$cursePots = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerCursePots.cs')))
$chestCarry = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerChestCarrySource.cs')))
$protocol = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs')))
$mod = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs')))
$members = @(
    'EnvironmentState', 'ClientEnvironmentRequest', 'PendingEnvironmentRequest', 'HostEnvironmentQueue',
    'EnvironmentCursePot', 'EnvironmentChest', 'EnvironmentChestCarried',
    'MsgEnvironmentState', 'MsgEnvironmentAck', 'EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor',
    'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentTrap', 'EnvironmentDamaged', 'EnvironmentTriggered',
    'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset', 'EnvironmentAckApplied',
    'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy', 'EnvironmentRequestRetryInterval', 'EnvironmentRequestTotalTimeout',
    'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst', 'PendingEnvironmentSendsCapacity',
    'PendingHostRequestCapacity', 'PendingHostRequestPerConnection', 'HostEnvironmentRequestsPerFrame',
    'environmentStates', 'pendingEnvironmentRequests', 'pendingEnvironmentSends', 'environmentRequestCounter',
    'environmentSendTokens', 'environmentSendTokenAt', 'environmentSendsPaced', 'environmentRequestAcks',
    'environmentRequestUnknown', 'pendingHostEnvironmentRequests', 'pendingHostEnvironmentCount',
    'pendingHostEnvironmentCursor', 'environmentRequestsStale', 'environmentRequestsDeferred',
    'environmentRequestDuplicates', 'environmentAcksSent', 'environmentQueueRejects', 'environmentTerminalAtAdmission',
    'EnvironmentId', 'ComputeEnvironmentId', 'HandleEnvironmentRequest', 'TickHostEnvironmentRequests',
    'HostEnvironmentQueueFor', 'SendEnvironmentAck', 'PublishEnvironmentState', 'DispatchEnvironmentRequest',
    'IsTerminalEnvironmentRequest', 'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest',
    'TickEnvironmentSends', 'HandleEnvironmentAck', 'ClearPendingEnvironmentRequestsForObject'
)
$parts = foreach ($name in $members) {
    $memberTree = if ($name -eq 'EnvironmentCursePot') { $cursePots }
        elseif ($name -eq 'EnvironmentChestCarried') { $chestCarry } else { $tree }
    $matches = @($memberTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
        (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
    })
    if ($matches.Count -ne 1) { throw "Expected one product member: $name" }
    $matches[0].ToString()
}
$revision = $protocol.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
    $_.Identifier.ValueText -ceq 'Revision' -and
    $_.Parent.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Parent.Parent.Parent.Identifier.ValueText -eq 'WireProtocol'
}
$parts += 'private const byte ProtocolRevision = ' + $revision.Initializer.Value.ToString() + ';'
# Execute just the real Mod Environment shape return as a local contract, not the full receive dispatcher.
$shape = @($mod.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
    @($_.Labels | Where-Object { $_.ToString() -eq 'case MsgEnvironmentState:' }).Count -eq 1
})
if ($shape.Count -ne 1) { throw 'Expected one Mod Environment shape case' }
$parts += 'private static bool FixtureEnvironmentShape(byte[] data) {' + $shape[0].Statements.ToString() + '}'
$queue = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; ' +
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '} }'
$product = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerDemonFaceWater.cs'))
$variants = @(
    @{ name = 'none'; target = ''; anchor = ''; replacement = ''; expected = '' },
    @{ name = 'client-roll'; target = 'product'; anchor = '!plugin.sessionStarted || !plugin.IsClient';
        replacement = '!plugin.sessionStarted || plugin.IsClient'; expected = '^FAIL client-water-' },
    @{ name = 'drop-state'; target = 'product'; anchor = 'demonFaceWaterDrunk.SetValue(binding.Face, true);';
        replacement = ';'; expected = '^FAIL downlink-' },
    @{ name = 'drop-dispatch'; target = 'queue'; anchor = 'byte answer = ApplyDemonFaceWaterRequest(request.demonFaceWater);';
        replacement = 'byte answer = EnvironmentAckApplied;'; expected = '^FAIL host-drain-' },
    @{ name = 'drop-world'; target = 'product'; anchor = 'binding.Dungeon != GameManager.Instance.Dungeon || binding.Id != value.Id';
        replacement = 'binding.Id != value.Id'; expected = '^FAIL old-dungeon-' }
)
$runs = @()
$fatal = $null
try {
    foreach ($variant in $variants) {
        $texts = @{ product = $product; queue = $queue }
        if ($variant.anchor) {
            $text = $texts[$variant.target]
            if ([regex]::Matches($text, [regex]::Escape($variant.anchor)).Count -ne 1) { throw 'Mutation anchor not unique' }
            $texts[$variant.target] = $text.Replace($variant.anchor, $variant.replacement)
        }
        foreach ($kind in @('product', 'queue')) {
            [IO.File]::WriteAllText((Join-Path $scratch ($kind + '.cs')), $texts[$kind], [Text.UTF8Encoding]::new($false))
        }
        $exe = Join-Path $scratch ($variant.name + '.exe')
        $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
            "-out:$exe" "-r:$scratch\0Harmony.dll" "-r:$scratch\Mono.Cecil.dll" `
            "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
            (Join-Path $scratch 'product.cs') (Join-Path $scratch 'queue.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerDemonFaceWaterWire.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerTorchWire.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerTransactionLedger.cs') `
            (Join-Path $PSScriptRoot 'DemonFaceWaterTests.cs') 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.compile.log')), [string[]]$compile)
        $output = @()
        $runExit = $null
        if ($compileExit -eq 0) {
            $output = @(& $exe (Join-Path $ManagedDirectory 'Assembly-CSharp.dll') $SourceDirectory 2>&1 | ForEach-Object { "$_" })
            $runExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.run.log')), [string[]]$output)
        }
        $summary = [regex]::Match(($output -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
        $killed = $variant.anchor -and $compileExit -eq 0 -and $runExit -eq 1 -and $summary.Success `
            -and [int]$summary.Groups[2].Value -gt 0 -and $summary.Groups[3].Value -eq '0' `
            -and @($output | Where-Object { $_ -match $variant.expected }).Count -gt 0
        $runs += [ordered]@{ name = $variant.name; compileExit = $compileExit; runtimeExit = $runExit;
            checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 };
            failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null };
            unexpected = if ($summary.Success) { [int]$summary.Groups[3].Value } else { $null }; killed = [bool]$killed }
    }
}
catch { $fatal = $_.Exception.Message }
$passed = $null -eq $fatal -and $runs.Count -eq 5 -and $runs[0].compileExit -eq 0 `
    -and $runs[0].runtimeExit -eq 0 -and $runs[0].checks -gt 0 -and $runs[0].failures -eq 0 `
    -and $runs[0].unexpected -eq 0 -and @($runs | Select-Object -Skip 1 | Where-Object { !$_.killed }).Count -eq 0
$result = [ordered]@{ issue = 555; status = if ($passed) { 'PASS' } else { 'FAIL' }; fatalError = $fatal;
    sourceDirectory = $SourceDirectory; variants = $runs; extractedMembers = $members;
    nativeUnityExecution = $false; nativeLifecycleExecuted = $false; cleanup = 'Pending owner review of compile scratch';
    limits = 'Actual water sources, Torch wire, existing ledger and unmodified Roslyn environment members; local Mod Environment shape contract only, not the full dispatcher. Unrelated native routes throw at fake boundaries. Real Harmony on hand-written native fakes. Game IL read with Cecil only. Fake reward delay, no Unity/transport/loot/persistence/full-build execution.' }
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output ($result | ConvertTo-Json -Depth 6 -Compress)
Write-Output ('RESULT ' + (Join-Path $root 'result.json'))
if (!$passed) { exit 1 }
