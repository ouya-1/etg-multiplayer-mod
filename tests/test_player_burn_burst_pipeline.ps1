#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$PolicySourceDirectory,
    [string]$BaselineRevision = '5013d2a6',
    [switch]$SelfTest,
    [switch]$CompileOnly
)
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
if (-not $PolicySourceDirectory) { $PolicySourceDirectory = Join-Path $project 'src' }
$run = New-OfflineFixture $OutputDirectory 'etgm-burn-pipeline-'
$result = [ordered]@{
    issue = 639; status = 'running'; cleanup = 'pending'; runs = $run.Runs
    policyDirectory = $PolicySourceDirectory; source = $null
    boundary = 'Actual product capture/queue/codec/receive/replay, extracted native fire branch and world send wrappers. Fake Harmony dispatcher, Unity particle sink and SDK results. No game, Steam, Harmony runtime, pixel or WINDOW acceptance.'
}
$failure = $null
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'))
    try {
        $playerType = $assembly.MainModule.Types | Where-Object Name -eq 'PlayerController'
        $sites = @(foreach ($method in $playerType.Methods) {
            if (-not $method.HasBody) { continue }
            foreach ($instruction in $method.Body.Instructions) {
                if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                    $instruction.Operand.DeclaringType.FullName -eq 'GlobalSparksDoer' -and
                    $instruction.Operand.Name -eq 'DoRadialParticleBurst') {
                    [pscustomobject]@{ method = $method.Name; offset = $instruction.Offset }
                }
            }
        })
        if ($sites.Count -ne 1) { throw 'Expected one native PlayerController radial site.' }
        $result.source = $sites[0]
    } finally { $assembly.Dispose() }
    $nativeText = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/PlayerController.cs'))
    $nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeText)
    $nativeMethod = @($nativeTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $sites[0].method
    })
    if ($nativeMethod.Count -ne 1) { throw 'Native source method mismatch.' }
    $fireBranch = @($nativeMethod[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString().StartsWith('IsOnFire &&')
    })
    if ($fireBranch.Count -ne 1) { throw 'Native fire branch missing.' }
    $nativeFixture = @"
using UnityEngine;
public partial class PlayerController {
    private void $($sites[0].method)() {
        Color targetColor = new Color();
$($fireBranch[0].ToFullString())
    }
    public void RunBurnSource() {
        HarmonyLib.Harmony.Invoke("$($sites[0].method)", true, this);
        $($sites[0].method)();
        HarmonyLib.Harmony.Invoke("$($sites[0].method)", false);
    }
}
"@
    $nativePath = Join-Path $run.Scratch 'NativeBurnBranch.cs'
    [IO.File]::WriteAllText($nativePath, $nativeFixture)
    $worldTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWorld.cs')))
    $worldMembers = foreach ($name in @('WrapWithScope', 'WrapWorldPacket', 'WrapPoseForOrigin',
        'TrySendWorldPacketToPeer', 'BroadcastWorldPacket')) {
        $matches = @($worldTree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name
        })
        if ($matches.Count -ne 1) { throw "Missing world wrapper $name" }
        $matches[0].ToFullString()
    }
    $fixturePath = Join-Path $run.Scratch 'PlayerBurnBurstPipelineTests.cs'
    [IO.File]::WriteAllText($fixturePath, [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerBurnBurstPipelineTests.cs')).Replace(
        '__WORLD_MEMBERS__', ($worldMembers -join "`n")))
    $common = @('EtgMultiplayerTransport.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerPacketSlice.cs',
        'EtgMultiplayerGunSoulResetWire.cs') |
        ForEach-Object { Join-Path $project ('src/' + $_) }
    $productPath = Join-Path $project 'src/EtgMultiplayerPlayerBurnBurst.cs'
    $codecPath = Join-Path $project 'src/EtgMultiplayerPlayerBurnBurstWire.cs'
    $policyPath = Join-Path $PolicySourceDirectory 'EtgMultiplayerTransportPolicy.cs'
    $product = [IO.File]::ReadAllText($productPath)
    $cases = [ordered]@{ candidate = @{ source = $productPath; policy = $policyPath; failures = @() } }
    if ($SelfTest) {
        $baseline = & git -C $project show "${BaselineRevision}:src/EtgMultiplayerPlayerBurnBurst.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Baseline source unavailable.' }
        $baselinePolicy = & git -C $project show "${BaselineRevision}:src/EtgMultiplayerTransportPolicy.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Baseline policy unavailable.' }
        $baselinePath = Join-Path $run.Scratch 'BaselineBurn.cs'
        $baselinePolicyPath = Join-Path $run.Scratch 'BaselinePolicy.cs'
        [IO.File]::WriteAllText($baselinePath, ($baseline -join "`n"))
        [IO.File]::WriteAllText($baselinePolicyPath, ($baselinePolicy -join "`n"))
        $cases.baseline = @{ source = $baselinePath; policy = $baselinePolicyPath; failures = @(
            'owner-attribution', 'host-retry', 'client-retry', 'peer-gate', 'dedupe', 'ordered-events',
            'policy', 'slot-reuse', 'clear-session', 'clear-slot', 'reset-barrier', 'same-peer-binding-retire') }
        $mutations = [ordered]@{
            'dequeue-refusal' = @{ from = 'if (pending.targets.Count > 0) playerBurnBurstQueue.Enqueue(pending);';
                to = '';
                failures = @('host-retry', 'client-retry', 'peer-gate', 'ordered-events') }
            'no-dedupe' = @{ from = '&& unchecked((int)(record.eventId - seen.Value)) <= 0';
                to = '&& false'; failures = @('dedupe') }
            'slot-only' = @{ from = ' && seen.Key == binding'; to = ''; failures = @('slot-reuse') }
            'old-binding' = @{ from = ' || player.originBinding != currentEnvelopeBinding'; to = '';
                failures = @('slot-reuse') }
            'target-identity' = @{ from = ' || !ReferenceEquals(peer, pending.targets[index].Value)'; to = '';
                failures = @('target-reconnect') }
            'same-peer-retire' = @{ from = 'if (pending.targets[target].Value.assignedSlot == slot)';
                to = 'if (false)'; failures = @('same-peer-binding-retire') }
            'target-order' = @{ from = 'if (blockedTargets.Contains(target)) continue;'; to = '';
                failures = @('ordered-events') }
        }
        foreach ($label in $mutations.Keys) {
            $mutation = $mutations[$label]
            if ([regex]::Matches($product, [regex]::Escape($mutation.from)).Count -ne 1) {
                throw "Mutation target missing or ambiguous: $label"
            }
            $mutant = Join-Path $run.Scratch ($label + '.cs')
            [IO.File]::WriteAllText($mutant, $product.Replace($mutation.from, $mutation.to))
            $cases[$label] = @{ source = $mutant; policy = $policyPath; failures = $mutation.failures }
        }
        $cases['old-policy'] = @{ source = $productPath; policy = $baselinePolicyPath; failures = @('policy') }
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $flags = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-r:System.dll', '-r:System.Core.dll')
    foreach ($label in $cases.Keys) {
        $case = $cases[$label]
        $exe = Join-Path $run.Scratch ($label + '.exe')
        $compile = Invoke-OfflineFixtureProcess $run $compiler ($flags + @('-main:PlayerBurnBurstPipelineTests', ('-out:' + $exe),
            $fixturePath, $nativePath, $case.source, $codecPath, $case.policy) + $common) ($label + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        if ($CompileOnly) { continue }
        $fixtureArguments = if ($label -eq 'candidate') { @('--allocation') } else { @() }
        $check = Invoke-OfflineFixtureProcess $run $exe $fixtureArguments $label
        $actualFailures = @([regex]::Matches($check.Text, '(?m)^FAIL ([a-z-]+):') | ForEach-Object { $_.Groups[1].Value })
        if ($case.failures.Count -eq 0) {
            if ($check.ExitCode -ne 0) { throw $check.Text }
        } elseif ($check.ExitCode -ne 1 -or @(
            Compare-Object @($case.failures | Sort-Object) @($actualFailures | Sort-Object)).Count -ne 0) {
            throw "Unexpected negative-control result ($label): $($check.Text)"
        }
    }
    $wireExe = Join-Path $run.Scratch 'wire.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler ($flags + @('-main:PlayerBurnBurstWireTests', ('-out:' + $wireExe),
        (Join-Path $PSScriptRoot 'PlayerBurnBurstWireTests.cs'), $codecPath) + $common) 'wire-compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    if (-not $CompileOnly) {
        $check = Invoke-OfflineFixtureProcess $run $wireExe @() 'wire'
        if ($check.ExitCode -ne 0) { throw $check.Text }
    }
    $result.status = if ($CompileOnly) { 'compiled-not-run' } else { 'passed' }
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch {
        $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output ('BURN_PIPELINE ' + $result.status)
