#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoCapture', 'NoRelay', 'NoReplay', 'WrongCostume', 'RandomSpin', 'NoPrefabCapture')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '54c6505939141e5557c2230a70271d14a336bb05',
    [string]$OutputDirectory = '',
    [switch]$PrepareOnly,
    [switch]$RunModel,
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PrepareOnly -and $RunModel) { throw 'Select PrepareOnly or RunModel, not both.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-628-' + $Variant.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ((Split-Path -Parent $OutputDirectory).TrimEnd('\') -ine $temp) { throw 'Output must be a direct child of TEMP.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
Write-Output ('ARMOR-DROP output=' + $OutputDirectory)
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse-Source([string]$content) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($content, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    return [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
}
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
function Read-Product([string]$name) {
    if ($Variant -eq 'Baseline') {
        $lines = @(& git -C $project show ($BaselineRevision + ':src/' + $name))
        if ($LASTEXITCODE -ne 0) { throw ('Cannot read baseline source: ' + $name) }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
}
function One-Method($root, [string]$name) {
    $methods = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($methods.Count -ne 1) { throw ('Method not unique: ' + $name) }
    return $methods[0]
}
function Replace-Node([string]$source, [string]$method, [string]$expression, [string]$replacement) {
    $body = One-Method (Parse-Source $source) $method
    $nodes = @($body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and (Compact $_) -ceq $expression
    })
    if ($nodes.Count -ne 1) { throw ('Mutation anchor not unique: ' + $method + ' ' + $expression) }
    return $source.Remove($nodes[0].Span.Start, $nodes[0].Span.Length).Insert($nodes[0].Span.Start, $replacement)
}
$runtime = ''
$wire = ''
if ($Variant -ne 'Baseline') {
    $runtime = Read-Product 'EtgMultiplayerPlayerArmorDrop.cs'
    $wire = Read-Product 'EtgMultiplayerPlayerArmorDropWire.cs'
}
switch ($Variant) {
    NoCapture {
        $runtime = Replace-Node $runtime 'PlayerArmorDropTrigger' 'plugin.SendWorldPacket(packet,plugin.manualPeer);' ';'
        $runtime = Replace-Node $runtime 'PlayerArmorDropTrigger' 'plugin.BroadcastWorldPacket(packet);' ';'
    }
    NoRelay {
        $runtime = Replace-Node $runtime 'HandlePlayerArmorDropUplink' 'BroadcastWorldPacket(PlayerArmorDropWire.Build(value,ProtocolRevision));' ';'
    }
    NoReplay {
        $runtime = Replace-Node $runtime 'HandlePlayerArmorDrop' 'ReplayPlayerArmorDrop(value);' ';'
    }
    WrongCostume {
        $method = One-Method (Parse-Source $runtime) 'ReplayPlayerArmorDrop'
        $choice = @($method.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and (Compact $_.Condition) -ceq 'value.Alternate'
        })
        if ($choice.Count -ne 1) { throw 'Costume choice not unique.' }
        $runtime = $runtime.Remove($choice[0].Span.Start, $choice[0].Span.Length).Insert($choice[0].Span.Start, 'marine.lostAllArmorVFX')
    }
    RandomSpin {
        $runtime = Replace-Node $runtime 'ReplayPlayerArmorDrop' 'debris.angularVelocity=value.Spin;' 'debris.angularVelocity = 0f;'
    }
    NoPrefabCapture {
        $method = One-Method (Parse-Source $runtime) 'PlayerArmorDropTranspiler'
        $store = @($method.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.YieldStatementSyntax] -and
            (Compact $_.Expression) -ceq 'newCodeInstruction(OpCodes.Stloc,prefab)'
        })
        if ($store.Count -ne 1) { throw 'Actual prefab capture not unique.' }
        $runtime = $runtime.Remove($store[0].Span.Start, $store[0].Span.Length).Insert(
            $store[0].Span.Start, 'yield return new CodeInstruction(OpCodes.Pop);')
    }
}
$runtimeRoot = Parse-Source $runtime
$wireRoot = Parse-Source $wire
$runtimeText = Compact $runtimeRoot
$wireText = Compact $wireRoot
$modText = Compact (Parse-Source (Read-Product 'EtgMultiplayerMod.cs'))
$worldText = Compact (Parse-Source (Read-Product 'EtgMultiplayerWorld.cs'))
$vitalsText = Compact (Parse-Source (Read-Product 'EtgMultiplayerVitals.cs'))
$protocolText = Compact (Parse-Source (Read-Product 'EtgMultiplayerProtocol.cs'))
$policyText = Compact (Parse-Source (Read-Product 'EtgMultiplayerTransportPolicy.cs'))
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{ name = $name; passed = $passed }) }
Check 'wire-event-thirty-two-byte-e1' ($wireText.Contains('publicconstbyteMessage=0xE1;') -and $wireText.Contains('publicconstintSize=32;'))
Check 'wire-boundary-once-before-trusted-read' ($wireText.Contains('packet.Length!=Size') -and $wireText.Contains('packet[5]>3') -and
    $wireText.Contains('packet[6]>1') -and $wireText.Contains('packet[7]!=revision') -and
    $wireText.Contains('BitConverter.ToUInt32(packet,8)==0') -and $wireText.Contains('float.IsNaN(value)||float.IsInfinity(value)') -and
    $wireText.Contains('BitConverter.ToSingle(packet,24)>=0f') -and $modText.Contains('returnPlayerArmorDropWire.Valid(data,ProtocolRevision);'))
Check 'transpiler-keeps-actual-prefab-and-stack-labels' ($runtimeText.Contains('OpCodes.Ldfld&&Equals(instruction.operand,prefabField)') -and
    $runtimeText.Contains('newCodeInstruction(OpCodes.Dup)') -and $runtimeText.Contains('newCodeInstruction(OpCodes.Stloc,prefab)') -and
    $runtimeText.Contains('loadPrefab.labels.AddRange(instruction.labels);') -and
    $runtimeText.Contains('newCodeInstruction(OpCodes.Ldarg_0)') -and $runtimeText.Contains('"PlayerArmorDropTrigger"'))
$captureText = ''
if ($Variant -ne 'Baseline') { $captureText = Compact (One-Method $runtimeRoot 'PlayerArmorDropTrigger') }
Check 'native-trigger-first-then-actual-world-pose-spin' ($captureText.Contains('{debris.Trigger(force,height,angularVelocityModifier);') -and
    $captureText.Contains('Vector3position=debris.transform.position;') -and $captureText.Contains('Height=height,Spin=debris.angularVelocity'))
Check 'capture-actual-selected-prefab-not-costume-or-vitals-guess' ($captureText.Contains('Alternate=prefab==marine.lostAllArmorAltVfx') -and
    $captureText.Contains('player!=GameManager.Instance.PrimaryPlayer') -and $captureText.Contains('player.characterIdentity!=PlayableCharacters.Soldier') -and
    -not $captureText.Contains('IsUsingAlternateCostume') -and -not $captureText.Contains('armorLost'))
Check 'actual-capture-uplink-or-host-broadcast' ($captureText.Contains('if(plugin.IsClient)plugin.SendWorldPacket(packet,plugin.manualPeer);') -and
    $captureText.Contains('elseplugin.BroadcastWorldPacket(packet);'))
$uplinkText = ''
$relayText = ''
$replayText = ''
if ($Variant -ne 'Baseline') {
    $uplinkText = Compact (One-Method $runtimeRoot 'HandlePlayerArmorDropUplink')
    $relayText = Compact (One-Method $runtimeRoot 'HandlePlayerArmorDrop')
    $replayText = Compact (One-Method $runtimeRoot 'ReplayPlayerArmorDrop')
}
Check 'client-sequence-bound-to-real-connection' ($uplinkText.Contains('value.Slot!=connection.assignedSlot') -and
    $uplinkText.Contains('value.Sequence-connection.armorDropSequence') -and $uplinkText.Contains('connection.armorDropSequence=value.Sequence;'))
Check 'host-mints-ordered-relay-not-client-sequence' ($uplinkText.Contains('value.Sequence=playerArmorDropSequence;') -and
    $uplinkText.Contains('BroadcastWorldPacket(PlayerArmorDropWire.Build(value,ProtocolRevision));'))
Check 'observer-watermark-own-echo-without-replay' ($relayText.Contains('value.Sequence-playerArmorDropSeenSequence') -and
    $relayText.Contains('playerArmorDropSeenSequence=value.Sequence;') -and $relayText.Contains('if(value.Slot!=mySlot)ReplayPlayerArmorDrop(value);'))
Check 'replay-resolves-original-marine-selected-resource' ($replayText.Contains('BraveResources.Load("PlayerMarine")') -and
    $replayText.Contains('value.Alternate?marine.lostAllArmorAltVfx:marine.lostAllArmorVFX') -and
    $replayText.Contains('SpawnManager.SpawnDebris(prefab,newVector3(value.X,value.Y,value.Z),Quaternion.identity)'))
Check 'replay-height-and-transmitted-spin-not-second-random' ($replayText.Contains('debris.Trigger(Vector3.zero,value.Height,0f);') -and
    $replayText.Contains('debris.angularVelocity=value.Spin;'))
Check 'install-and-reset-without-history-spawn' ($vitalsText.Contains('"OnLostArmor"') -and $vitalsText.Contains('"PlayerArmorDropTranspiler"') -and
    $vitalsText.Contains('hasPlayerArmorDropSequence=false;'))
Check 'world-whitelist-and-both-dispatches' ($worldText.Contains('||type==MsgPlayerArmorDrop') -and
    $worldText.Contains('HandlePlayerArmorDropUplink(packet,connection);') -and $modText.Contains('HandlePlayerArmorDrop(data);'))
Check 'reliable-event-policy-and-matching-candidate-version' ($policyText.Contains('Row(0xE1,ChannelId.Event,DeliveryKind.ReliableNoNagle,TransportPolicySource.Audited,"MsgPlayerArmorDrop")') -and
    $protocolText.Contains('publicconstbyteRevision=255;') -and $protocolText.Contains('publicconstintCompatibilityRevision=260;') -and
    $modText.Contains('publicconststringPluginVersion="0.260.0";'))
Check 'no-second-gameplay-chain-or-fixed-debris-killer' ($Variant -ne 'Baseline' -and -not ($runtimeText -match 'ForceBlank\(|OnLostArmor\(|ApplyDamage\(|AddComponent<|Destroy\(|StartCoroutine\(|catch\('))
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerArmorDropTests.cs'))
$fixtureRoot = Parse-Source $fixture
$sites = @($fixtureRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Check'
}).Count
$preparedPath = $null
$executablePath = $null
$compilerInvoked = $false
$clrProductExecuted = $false
$compileExitCode = $null
$modelExitCode = $null
$modelSummary = $null
$compilerCommand = @()
$modelCommand = @()
$executionError = $null
$cleanup = 'NotRequired'
$cleanupError = $null
$scratch = [Collections.Generic.List[string]]::new()
$modelEligible = $RunModel -and $Variant -notin @('Baseline', 'NoPrefabCapture')
$compileLog = Join-Path $OutputDirectory 'compile.log'
$modelLog = Join-Path $OutputDirectory 'model.log'
try {
    if (($PrepareOnly -or $modelEligible) -and $Variant -ne 'Baseline') {
        $transpiler = One-Method $runtimeRoot 'PlayerArmorDropTranspiler'
        $modeledRuntime = $runtime.Remove($transpiler.Span.Start, $transpiler.Span.Length)
        $modeledRoot = Parse-Source $modeledRuntime
        $prepared = "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n"
        $prepared += "namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; } }`n"
        foreach ($root in @($wireRoot, $modeledRoot, $fixtureRoot)) {
            foreach ($member in $root.Members) { $prepared += $member.ToFullString() + "`n" }
        }
        $null = Parse-Source $prepared
        $preparedPath = Join-Path $OutputDirectory 'PreparedPlayerArmorDrop.cs'
        $scratch.Add($preparedPath)
        [IO.File]::WriteAllText($preparedPath, $prepared, [Text.UTF8Encoding]::new($false))
    }
    if ($modelEligible) {
        $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
        $compiler = Join-Path $framework 'csc.exe'
        if (-not $BepInExCore) { throw 'RunModel requires explicit BepInExCore containing the actual 0Harmony.dll.' }
        $harmony = Join-Path ([IO.Path]::GetFullPath($BepInExCore)) '0Harmony.dll'
        foreach ($inputPath in @($compiler, $harmony, (Join-Path $framework 'System.dll'), (Join-Path $framework 'System.Core.dll'))) {
            if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw ('Missing model compiler/reference: ' + $inputPath) }
        }
        $executablePath = Join-Path $OutputDirectory 'PlayerArmorDropTests.exe'
        $scratch.Add($executablePath)
        $compilerArguments = @('/noconfig', '/nologo', '/langversion:5', '/target:exe', ('/out:' + $executablePath),
            ('/reference:' + $harmony), ('/reference:' + (Join-Path $framework 'System.dll')),
            ('/reference:' + (Join-Path $framework 'System.Core.dll')), $preparedPath)
        $compilerCommand = @($compiler) + $compilerArguments
        $compilerInvoked = $true
        $compileLines = @(& $compiler @compilerArguments 2>&1)
        $compileExitCode = $LASTEXITCODE
        $compileLines | Set-Content -LiteralPath $compileLog -Encoding utf8NoBOM
        if ($compileExitCode -eq 0) {
            $modelCommand = @($executablePath)
            $modelLines = @(& $executablePath 2>&1)
            $modelExitCode = $LASTEXITCODE
            $clrProductExecuted = $true
            $modelLines | Set-Content -LiteralPath $modelLog -Encoding utf8NoBOM
            $modelSummary = @($modelLines | Where-Object { $_ -match '^PLAYER-ARMOR-DROP checks=\d+ failures=\d+$' })
        }
    }
}
catch {
    $executionError = $_.Exception.Message
    $_.ToString() | Set-Content -LiteralPath (Join-Path $OutputDirectory 'execution-error.log') -Encoding utf8NoBOM
}
finally {
    if ($RunModel -and $scratch.Count) {
        $cleanup = 'Blocked'
        try {
            $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
            $ancestor = Get-Item -LiteralPath $OutputDirectory -Force
            while ($null -ne $ancestor) {
                if ($ancestor -isnot [IO.DirectoryInfo] -or ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw ('Cleanup ancestor is not a plain directory: ' + $ancestor.FullName)
                }
                $ancestor = $ancestor.Parent
            }
            $allItems = @((Get-Item -LiteralPath $OutputDirectory -Force)) + @(Get-ChildItem -LiteralPath $OutputDirectory -Recurse -Force)
            foreach ($item in $allItems) {
                if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $sid) {
                    throw ('Cleanup reparse/owner mismatch: ' + $item.FullName)
                }
                if ($item.FullName -ine $OutputDirectory -and ($item.PSIsContainer -or $item -isnot [IO.FileInfo])) {
                    throw ('Cleanup unexpected item type: ' + $item.FullName)
                }
            }
            $consumers = @(Get-CimInstance Win32_Process | Where-Object {
                $_.ProcessId -ne $PID -and $_.CommandLine -and
                $_.CommandLine.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0
            })
            if ($consumers.Count) { throw ('Cleanup active consumer PIDs: ' + (($consumers.ProcessId) -join ',')) }
            foreach ($path in $scratch) {
                if ((Split-Path -Parent $path) -ine $OutputDirectory) { throw ('Cleanup path outside output: ' + $path) }
                if ((Test-Path -LiteralPath $path) -and -not (Test-Path -LiteralPath $path -PathType Leaf)) {
                    throw ('Cleanup scratch is not a file: ' + $path)
                }
            }
            foreach ($path in $scratch) {
                if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
            }
            $cleanup = 'Cleaned'
        }
        catch { $cleanupError = $_.Exception.Message }
    }
}
$failed = @($rows | Where-Object { -not $_.passed })
$mode = if ($PrepareOnly) { 'PrepareOnly' } elseif ($modelEligible) { 'RunModel' } else { 'Static' }
$status = 'passed'
if ($failed.Count -or ($compilerInvoked -and $compileExitCode -ne 0) -or ($clrProductExecuted -and $modelExitCode -ne 0)) { $status = 'failed' }
if ($executionError -or $cleanup -eq 'Blocked' -or
    ($modelEligible -and -not $compilerInvoked) -or
    ($compileExitCode -eq 0 -and (-not $clrProductExecuted -or $modelSummary.Count -ne 1))) { $status = 'blocked' }
$note = 'Parse/AST only unless RunModel executes. Model uses real wire/capture/relay/replay with original fixture substitutes for Unity/network; transpiler is removed, never Harmony/actual IL proof. Reset is fixture state assignment, not the real Vitals reset chain. Baseline has no original product channel and is judged by the same static predicates; no empty baseline model is compiled. NoPrefabCapture remains STATIC/PREPARE only because its mutated transpiler is excluded from the model.'
$result = [ordered]@{
    mode = $mode
    runModelRequested = [bool]$RunModel
    status = $status
    variant = $Variant
    baselineRevision = $BaselineRevision
    sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    checks = $rows.Count
    failures = @($failed | ForEach-Object { $_.name })
    results = @($rows)
    fixtureCheckSites = $sites
    preparedSource = $preparedPath
    preparedSourceRetained = $preparedPath -and (Test-Path -LiteralPath $preparedPath -PathType Leaf)
    languageVersion = 'CSharp5'
    compilerInvoked = $compilerInvoked
    compilerCommand = $compilerCommand
    compileExitCode = $compileExitCode
    compileLog = $(if ($compilerInvoked) { $compileLog } else { $null })
    typeBindingExecuted = $compilerInvoked
    clrProductExecuted = $clrProductExecuted
    modelCommand = $modelCommand
    modelExitCode = $modelExitCode
    modelLog = $(if ($clrProductExecuted) { $modelLog } else { $null })
    modelSummary = $modelSummary
    executionError = $executionError
    cleanup = $cleanup
    cleanupError = $cleanupError
    scratchPaths = @($scratch)
    nativeExecuted = $false
    transpilerExecuted = $false
    windowUsed = $false
    note = $note
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
$summary = 'ARMOR-DROP-' + $Variant + ' mode=' + $mode + ' status=' + $status + ' checks=' + $rows.Count +
    ' failures=' + $failed.Count + ' fixtureSites=' + $sites + ' compileExit=' + $compileExitCode + ' modelExit=' + $modelExitCode +
    ' compiler=' + $compilerInvoked + ' CLR=' + $clrProductExecuted + ' native=false transpiler=false cleanup=' + $cleanup
$summary | Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.log') -Encoding utf8NoBOM
Write-Output $summary
if ($status -eq 'blocked') { exit 2 }
if ($status -eq 'failed') { exit 1 }
exit 0
