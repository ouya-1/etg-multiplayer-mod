#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$NativeSourceDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled',
    [string]$OutputDirectory = '',
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $NativeSourceDirectory).Path
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r12-downwell-native-'
$failure = $null
$cleanup = 'NOT_ATTEMPTED'
$variants = [ordered]@{}
$scope = 'Roslyn native method bodies with explicit managed Unity, scheduling, transport, asset lookup and renderer boundaries; no game, Unity, Steam, Wwise or pixel execution.'
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

    function Get-NativeFixtureSource([string]$Filename, [string]$TypeName, [hashtable]$Rename) {
        $path = Join-Path $nativeRoot $Filename
        $text = [IO.File]::ReadAllText($path)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $types = @($tree.GetRoot().Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq $TypeName
        })
        if ($types.Count -ne 1) { throw "Native class selection failed: $TypeName" }
        $pieces = [Collections.Generic.List[string]]::new()
        foreach ($member in $types[0].Members) {
            $body = $member.ToFullString()
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $Rename.ContainsKey($member.Identifier.ValueText)) {
                $name = $member.Identifier.ValueText
                $offset = $member.Identifier.Span.Start - $member.FullSpan.Start
                $body = $body.Remove($offset, $member.Identifier.Span.Length).Insert($offset, $Rename[$name])
                if ($name -eq 'OnDestroy') { $body = $body.Replace('protected override void NativeOnDestroy', 'private void NativeOnDestroy') }
                if ($name -eq 'Pickup') { $body = $body.Replace('public override void NativePickup', 'private void NativePickup') }
            }
            $pieces.Add($body)
        }
        foreach ($name in $Rename.Keys) {
            $matching = @($types[0].Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name
            })
            if ($matching.Count -ne 1) { throw "Native method selection failed: $TypeName.$name" }
        }
        ($tree.GetRoot().Usings.ToFullString()) + "`npublic partial class $TypeName : " + $types[0].BaseList.Types[0].ToString() + " {`n" + ($pieces -join "`n") + "`n}"
    }

    $nativeController = Get-NativeFixtureSource 'AfterImageTrailController.cs' 'AfterImageTrailController' @{
        SpawnNewShadow = 'NativeSpawnNewShadow'; LateUpdate = 'NativeLateUpdate'; OnDestroy = 'NativeOnDestroy'
    }
    $nativeBoots = Get-NativeFixtureSource 'DownwellBootsItem.cs' 'DownwellBootsItem' @{ Pickup = 'NativePickup' }
    $controllerPath = Join-Path $run.Scratch 'NativeAfterImageTrailController.cs'
    $bootsPath = Join-Path $run.Scratch 'NativeDownwellBootsItem.cs'
    [IO.File]::WriteAllText($controllerPath, $nativeController)
    [IO.File]::WriteAllText($bootsPath, $nativeBoots)

    $modPath = Join-Path $sourceRoot 'EtgMultiplayerMod.cs'
    $modText = [IO.File]::ReadAllText($modPath)
    $heartbeat = [regex]::Match($modText, '(?m)^\s*private const float GameplayHeartbeatInterval = ([^;]+);')
    if (-not $heartbeat.Success) { throw 'Current gameplay heartbeat constant not found.' }
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerDownwellAfterImageNativeTests.cs'))
    $fixture = $fixture.Replace('FIXTURE_HEARTBEAT', $heartbeat.Groups[1].Value)
    $fixturePath = Join-Path $run.Scratch 'PlayerDownwellAfterImageNativeTests.cs'
    [IO.File]::WriteAllText($fixturePath, $fixture)
    $productFiles = @('EtgMultiplayerPlayerDownwellAfterImage.cs', 'EtgMultiplayerPlayerDownwellAfterImageWire.cs',
        'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs')
    $inputs = @($fixturePath, $controllerPath, $bootsPath) + @($productFiles | ForEach-Object { Join-Path $sourceRoot $_ })
    $visualPath = Join-Path $sourceRoot 'PlayerDownwellAfterImageVisual.cs'
    $visualText = [IO.File]::ReadAllText($visualPath)
    $variants['candidate'] = @{ path = $visualPath; failure = '' }
    $variants['visual-depth-recalculated'] = @{
        text = $visualText.Replace('Sprite.ForceRotationRebuild();', 'Sprite.ForceRotationRebuild(); Sprite.UpdateZDepth();')
        failure = 'receive-independent-shadow-preserves-source-z-no-depth-recalc'
    }
    $terminalBranch = 'if ((frame.Flags & PlayerDownwellAfterImageWire.NativeDestroyed) != 0) { Clear(); return true; }'
    $variants['inactive-is-destroyed'] = @{
        text = $visualText.Replace($terminalBranch,
            $terminalBranch + ' if ((frame.Flags & PlayerDownwellAfterImageWire.Active) == 0) { Clear(); return true; }')
        failure = 'native-pool-inactive-hides-without-destroying'
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($variant in $variants.GetEnumerator()) {
        $visualInput = $variant.Value.path
        if ($variant.Value.failure) {
            if ($variant.Value.text -ceq $visualText) { throw "Negative control target absent: $($variant.Key)" }
            $visualInput = Join-Path $run.Scratch ($variant.Key + '.cs')
            [IO.File]::WriteAllText($visualInput, $variant.Value.text)
        }
        $exe = Join-Path $run.Scratch ($variant.Key + '.exe')
        $arguments = @('-nologo', '-noconfig', '-langversion:5', '-utf8output', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll") + $inputs + @($visualInput)
        $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments ($variant.Key + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        if ($CompileOnly) { continue }
        $test = Invoke-OfflineFixtureProcess $run $exe @() ($variant.Key + '-behavior')
        if ($variant.Value.failure) {
            if ($test.ExitCode -ne 1 -or $test.Text -notmatch ('(?m)^FAIL ' + [regex]::Escape($variant.Value.failure) + '\r?$') -or
                $test.Text -notmatch '(?m)^PLAYER_DOWNWELL_NATIVE checks=\d+ failures=\d+\r?$') {
                throw "Negative control did not reach intended behavior: $($variant.Key)"
            }
        } elseif ($test.ExitCode -ne 0 -or $test.Text -notmatch '(?m)^PLAYER_DOWNWELL_NATIVE checks=\d+ failures=0\r?$') {
            throw 'Native Downwell lifecycle fixture did not complete successfully.'
        }
        Write-Output (($test.Text -split '\r?\n' | Where-Object { $_ -like 'PLAYER_DOWNWELL_NATIVE *' }) -join '')
    }
} catch { $failure = $_ }
finally {
    try { Remove-OfflineFixtureScratch $run; $cleanup = 'REMOVED_SCRATCH' }
    catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
}
$sourceCommit = & git -C (Split-Path -Parent $sourceRoot) rev-parse HEAD
[ordered]@{
    sourceDirectory = $sourceRoot; sourceCommit = $sourceCommit; nativeSourceDirectory = $nativeRoot
    runs = $run.Runs.ToArray(); scope = $scope; cleanup = $cleanup
    result = if ($failure) { 'FAILED' } elseif ($CompileOnly) { 'COMPILE_ONLY; behavior NOT_RUN' } else { 'COMPLETED' }
    failure = if ($failure) { $failure.ToString() } else { $null }
    limits = 'Hook calls are connected explicitly; no Harmony install. BraveCache body selection, tk2d depth/build, material/GPU behavior, frame scheduling and manual envelope binding/delivery are fixture boundaries. Collection GUID and state values come from actual native shadow capture. No WINDOW.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
Write-Output "PLAYER_DOWNWELL_NATIVE_CLEANUP $cleanup"
Write-Output "PLAYER_DOWNWELL_NATIVE_EVIDENCE $($run.Output)"
if ($failure) { throw $failure }
