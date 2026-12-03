param([string]$OutputDirectory = '', [string]$SourceDirectory = '',
    [string]$ManagedDirectory = '', [string]$BepInExCore = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (!$ManagedDirectory) { $ManagedDirectory = Join-Path $game 'EtG_Data/Managed' }
if (!$BepInExCore) { $BepInExCore = Join-Path $game 'BepInEx/core' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    else { Join-Path $tempRoot ('etgm560-torch-clr-' + [Guid]::NewGuid().ToString('N')) }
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
$protocol = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs')))
$separateMembers = @{
    EnvironmentCursePot = 'EtgMultiplayerCursePots.cs'
    EnvironmentHangingRequest = 'EtgMultiplayerHangingInteraction.cs'
    BigShotgunEnvironmentKind = 'EtgMultiplayerBigShotgun.cs'
}
$memberTrees = @{}
foreach ($file in ($separateMembers.Values | Select-Object -Unique)) {
    $memberTrees[$file] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Join-Path $SourceDirectory $file)))
}
$members = @(
    'EnvironmentState', 'ClientEnvironmentRequest', 'PendingEnvironmentRequest', 'HostEnvironmentQueue',
    'EnvironmentCursePot', 'EnvironmentChest', 'EnvironmentHangingRequest', 'BigShotgunEnvironmentKind',
    'resolvingEnvironmentTrap', 'TrapIndexRefreshSeconds', 'TryApplyQueuedEnvironmentTrapRequest',
    'MsgEnvironmentAck', 'EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject',
    'EnvironmentTableSpawn', 'EnvironmentTrap', 'EnvironmentDamaged', 'EnvironmentFlipRequest', 'EnvironmentTrapRequest',
    'EnvironmentFlipDirectionOffset', 'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy',
    'EnvironmentRequestRetryInterval', 'EnvironmentRequestTotalTimeout', 'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst', 'PendingEnvironmentSendsCapacity',
    'PendingHostRequestCapacity', 'PendingHostRequestPerConnection', 'HostEnvironmentRequestsPerFrame',
    'environmentStates', 'pendingEnvironmentRequests', 'pendingEnvironmentSends', 'environmentRequestCounter',
    'environmentSendTokens', 'environmentSendTokenAt', 'environmentSendsPaced', 'environmentRequestAcks',
    'environmentRequestUnknown', 'pendingHostEnvironmentRequests', 'pendingHostEnvironmentCount',
    'pendingHostEnvironmentCursor', 'environmentRequestsStale', 'environmentRequestsDeferred',
    'environmentRequestDuplicates', 'environmentAcksSent', 'environmentQueueRejects', 'environmentTerminalAtAdmission',
    'EnvironmentId', 'ComputeEnvironmentId', 'HandleEnvironmentRequest', 'TickHostEnvironmentRequests',
    'HostEnvironmentQueueFor', 'SendEnvironmentAck', 'DispatchEnvironmentRequest', 'IsTerminalEnvironmentRequest',
    'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'HandleEnvironmentAck'
)
$parts = foreach ($name in $members) {
    $memberTree = if ($separateMembers.ContainsKey($name)) { $memberTrees[$separateMembers[$name]] } else { $tree }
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
$queue = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; ' +
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '} }'
$product = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerTorch.cs'))
$variants = @(
    @{ name = 'none'; target = ''; anchor = ''; replacement = ''; expected = '' },
    @{ name = 'client-native'; target = 'product'; anchor = 'if (!plugin.IsClient) return !IsShadowProjectile(projectile);';
        replacement = 'if (plugin.IsClient) return true;'; expected = '^FAIL client-' },
    @{ name = 'drop-dispatch'; target = 'queue'; anchor = 'byte answer = ApplyTorchRequest(request.torch);';
        replacement = 'byte answer = EnvironmentAckApplied;'; expected = '^FAIL host-' },
    @{ name = 'drop-cell'; target = 'product'; anchor = 'torch.Cell.cellVisualData.lightObject.SetActive(lit);';
        replacement = ';'; expected = '^FAIL visual-cell-' },
    @{ name = 'allow-relight'; target = 'product'; anchor = '!lit && torch.canBeRelit && fire';
        replacement = '!lit && fire'; expected = '^FAIL sconce-' },
    @{ name = 'drop-order'; target = 'product'; anchor = 'if (torchStates.TryGetValue(value.Id, out previous) && unchecked((int)(value.Revision - previous.Revision)) <= 0) return;';
        replacement = ''; expected = '^FAIL downlink-old-state' },
    @{ name = 'drop-deploy'; target = 'product'; anchor = 'if (torch.deployGoop)';
        replacement = 'if (false)'; expected = '^FAIL e1-host-deploy-' },
    @{ name = 'drop-ignite'; target = 'product'; anchor = 'if (torch.igniteGoop)';
        replacement = 'if (false)'; expected = '^FAIL e1-host-ignite-' },
    @{ name = 'drop-goop-only-hit'; target = 'product'; anchor = ' && !(triggerHit && torch.m_isLit && (torch.deployGoop || torch.igniteGoop))';
        replacement = ''; expected = '^FAIL e1-client-ordinary-lit-hit-' },
    @{ name = 'drop-beam-flag'; target = 'product'; anchor = ' | (triggerHit ? 0 : TorchWire.BeamHitFlag)';
        replacement = ''; expected = '^FAIL beam-water-request-flag$' },
    @{ name = 'beam-trigger-effects'; target = 'product'; anchor = 'if (lit && !beamHit)';
        replacement = 'if (lit)'; expected = '^FAIL beam-water-host-no-trigger-effects$' },
    @{ name = 'drop-beam-lit-state'; target = 'product'; anchor = 'return torch.m_isLit ? douses : relights;';
        replacement = 'return douses || relights;'; expected = '^FAIL beam-fire-lit-does-not-dispatch$' },
    @{ name = 'accept-nonlocal'; target = 'product'; anchor = 'if (projectile.Owner && projectile.Owner == GameManager.Instance.PrimaryPlayer)';
        replacement = ''; expected = '^FAIL e1-client-invalid-and-nonlocal-hits-' }
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
$runs = @(); $fatal = $null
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
            (Join-Path $SourceDirectory 'EtgMultiplayerTorchWire.cs') (Join-Path $SourceDirectory 'EtgMultiplayerDemonFaceWaterWire.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerRatTrapdoorWire.cs') (Join-Path $SourceDirectory 'EtgMultiplayerRatMazeWire.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerCrestWire.cs') (Join-Path $SourceDirectory 'EtgMultiplayerCrestOfferingWire.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs') `
            (Join-Path $SourceDirectory 'EtgMultiplayerTransactionLedger.cs') `
            (Join-Path $PSScriptRoot 'TorchStateTests.cs') 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.compile.log')), [string[]]$compile)
        $output = @(); $runExit = $null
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
$passed = !$fatal -and $runs.Count -eq $variants.Count -and $runs[0].runtimeExit -eq 0 -and $runs[0].checks -gt 0 `
    -and $runs[0].failures -eq 0 -and $runs[0].unexpected -eq 0 `
    -and @($runs | Select-Object -Skip 1 | Where-Object { !$_.killed }).Count -eq 0
$result = [ordered]@{ issue = 560; status = if ($passed) { 'PASS' } else { 'FAIL' }; fatalError = $fatal;
    sourceDirectory = $SourceDirectory; variants = $runs; extractedMembers = $members; cleanup = 'Pending owner cleanup';
    nativeUnityExecution = $false; limits = 'Actual Torch sources and existing Environment/Ledger slice, real Harmony on hand-written native fakes; Cecil read-only. No Unity, real transport, native particle/animation lifetime, or full build.' }
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output ($result | ConvertTo-Json -Depth 6 -Compress)
Write-Output ('RESULT ' + (Join-Path $root 'result.json'))
if (!$passed) { exit 1 }
