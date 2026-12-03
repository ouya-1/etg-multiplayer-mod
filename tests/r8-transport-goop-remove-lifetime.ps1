param(
    [string]$SourceRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$ParserRoot = 'C:/Program Files/PowerShell/7',
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$BaselineRef = '',
    [switch]$NativeGeometry,
    [switch]$FirstFix,
    [ValidateSet('none','primitive','transform','points','position','force')][string]$ScopeNegativeControl = 'none',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
if (!$OutputRoot.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP.' }
if (Test-Path -LiteralPath $OutputRoot) { throw 'Output must be fresh.' }
for ($entry = Get-Item -LiteralPath (Split-Path $OutputRoot -Parent); $entry; $entry = $entry.Parent) {
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
}
New-Item -ItemType Directory -Path $OutputRoot | Out-Null
$owner = (Get-Acl -LiteralPath $OutputRoot).Owner
$generated = Join-Path $OutputRoot 'ProductMembers.cs'
$exe = Join-Path $OutputRoot 'GoopRemoveLifetime.exe'
$members = [ordered]@{
    'EtgMultiplayerGoop.cs' = @('GoopOp', 'GoopRecord', 'GoopRecordCell', 'GoopAppend', 'TickGoop',
        'BuildGoopOps', 'RemainingTicks', 'HandleGoopOps', 'ApplyGoopOp', 'GoopAgeReplayedOp',
        'IsGoopOpApplied', 'MarkGoopOpApplied', 'SettleGoopOp', 'GoopRepairSettled',
        'NoteGoopUnresolved', 'MinGoopUnresolved', 'RequestGoopReplay', 'RequestGoopBaseline', 'GoopCut',
        'hasAppliedGoopSequence', 'goopSnapshotRequired', 'GoopJournalCapacity',
        'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack', 'GoopUnresolvedCapacity',
        'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle',
        'GoopBaselinePhaseAwaitingParts', 'GoopBaselinePhaseAwaitingEnd',
        'GoopBaselinePhaseInstalling', 'GoopBaselinePhaseCommitting')
    'EtgMultiplayerGoopNativeAdapter.cs' = @('GoopNativeLens', 'goopLens', 'GoopNativeCells',
        'GoopNativeCellState', 'GoopReplayCellAdd', 'GoopReplayCellRemove', 'GoopReplayCellIgnite',
        'GoopReplayCellForceClear')
}
if ($NativeGeometry) {
    $members['EtgMultiplayerGoop.cs'] += @('PublishGoopBaselineCut', 'GoopAddPositionPrefix',
        'GoopAddPositionPostfix', 'GoopCellAuthorityHost', 'GoopCellCaptureGate',
        'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix', 'GoopForceClearPrefix',
        'GoopForceClearPostfix')
    $members['EtgMultiplayerGoopNativeAdapter.cs'] += @('GoopNativeAgeCells', 'GoopOpBox',
        'GoopOpCoversCell', 'MarkGoopCellDirty', 'GoopNativeAgeBoxCap')
}
Add-Type -Path (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.CSharp.dll')
$declarations = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$hasAddObserver = $false
$hasScopeFinalizers = $false
$hasReceiveQueue = $false
$typed = $false
foreach ($file in $members.Keys) {
    $text = if ($BaselineRef) {
        $content = & git -C (Split-Path $SourceRoot -Parent) show "${BaselineRef}:src/$file"
        if ($LASTEXITCODE) { throw "Cannot read baseline $file" }
        $content -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $SourceRoot $file)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax error: $file" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
    $identifiers = @($nodes | ForEach-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText
        } else { $_.Identifier.ValueText }
    })
    $names = $members[$file]
    if ($file -eq 'EtgMultiplayerGoop.cs') {
        $hasReceiveQueue = $identifiers -ccontains 'DrainReceivedGoopOps'
        if ($hasReceiveQueue) { $names += 'DrainReceivedGoopOps', 'pendingGoopOps', 'receivedGoopOps', 'GoopReceiveOpsPerFrame' }
        if ($identifiers -ccontains 'PendingGoopOp') { $names += 'PendingGoopOp' }
        if ($NativeGeometry -and $identifiers -ccontains 'goopBaselineTailPending') { $names += 'goopBaselineTailPending' }
    }
    if ($NativeGeometry -and $file -eq 'EtgMultiplayerGoop.cs') {
        if ($identifiers -ccontains 'goopPrimitiveChanged') { $names += 'goopPrimitiveChanged' }
        if ($identifiers -ccontains 'ShouldThrottleGoopCellRefresh') {
            $names += @('ShouldThrottleGoopCellRefresh', 'GoopCellRefreshKey', 'goopCellRefreshSentAt',
                'GoopCellRefreshCooldownSeconds')
            if ($identifiers -ccontains 'goopCellRefreshExpiry') { $names += 'goopCellRefreshExpiry' }
        }
        $hasAddObserver = $identifiers -ccontains 'GoopObserveAddTranspiler'
        $hasScopeFinalizers = $identifiers -ccontains 'GoopAddPositionScope'
        if ($hasScopeFinalizers) {
            $names += @('GoopPrimitiveScope', 'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopCirclePostfix',
                'GoopTransformScope', 'GoopTransformPrefix', 'GoopTransformCirclePrefix', 'GoopTransformExit',
                'GoopTransformKind', 'GoopTransformLinePostfix', 'GoopPublishAllowed', 'GoopAddPointsPrefix',
                'GoopAddPointsPostfix', 'GoopAddPointsFinalizer', 'GoopAddPositionScope', 'GoopForceClearScope',
                'ClearGoopCaptureScopes')
        }
        if ($hasAddObserver) {
            $names += @('GoopObserveAddTranspiler', 'GoopObserveAddCreation', 'GoopObserveAddRefresh',
                'GoopAddChanged', 'GoopAddObservation', 'goopAddObservation', 'GoopAddObservationHook')
        } elseif ($identifiers -ccontains 'GoopMGoopedCellsField') { $names += 'GoopMGoopedCellsField' }
    }
    if ($file -eq 'EtgMultiplayerGoopNativeAdapter.cs') {
        $typed = $identifiers -ccontains 'goopNativeAdapterReady'
        if ($typed) {
            $names = @($names | Where-Object { $_ -notin 'GoopNativeLens','goopLens' })
            $names += 'goopNativeAdapterReady','GoopCellComparer','GoopNativeLightCell'
        }
        if ($identifiers -ccontains 'ReadGoopLightFast') { $names += @('ReadGoopLightFast', 'GoopNativeLightCell') }
        if ($identifiers -ccontains 'GoopNativeCellExists') { $names += 'GoopNativeCellExists' }
        if ($identifiers -ccontains 'ReadGoopAddRefreshFast') {
            $names += @('ReadGoopAddRefreshFast', 'GoopNativeAddRefresh')
        }
        if ($hasAddObserver) {
            $names += 'GoopReadAddRefresh'
            $names += if ($typed) { 'GoopNativeAddRefresh' } else { 'BuildGoopAddRefreshReader' }
        }
        if ($hasScopeFinalizers) { $names += 'GoopNativeTryReadLight' }
    }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $names) {
        $matches = @($nodes | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($name -eq 'GoopNativeTryReadLight') {
            $matches = @($matches | Where-Object { $_.ParameterList.Parameters[0].Type.ToString() -ne 'DeadlyDeadlyGoopManager' })
        }
        if ($matches.Count -ne 1) { throw "Ambiguous/missing member $file $name" }
        $node = $matches[0]
        if ($FirstFix -and $name -eq 'GoopRecord') {
            $current = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
                [IO.File]::ReadAllText((Join-Path $SourceRoot $file)))
            $node = @($current.GetRoot().DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq 'GoopRecord'
            })[0]
        }
        if (!$seen.Add($node.FullSpan.Start)) { continue }
        $declarations.Add($node.ToFullString())
        $spans.Add([ordered]@{ file = $file; member = $name;
            line = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1 })
    }
}
$nativeImports = if ($NativeGeometry) { "using System.Reflection.Emit; using HarmonyLib;`n" } else { '' }
[IO.File]::WriteAllText($generated,
    "using System; using System.Collections.Generic; using System.Reflection; using System.Text; using UnityEngine;`n" +
    $nativeImports + "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($declarations -join "`n") + "`n} }`n")
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$fixturePaths = @((Join-Path $PSScriptRoot 'GoopOperationTests.cs'),
    (Join-Path $PSScriptRoot 'GoopInterleavedRemoveTests.cs'),
    (Join-Path $PSScriptRoot 'r8-transport-goop-remove-lifetime.cs'))
$extraReferences = @()
$entryClass = 'EtgMultiplayer.R8TransportRemoveLifetimeEntry'
$summaryPrefix = 'R8_GOOP_REMOVE_LIFETIME'
if ($NativeGeometry) {
    $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GoopOperationTests.cs'))
    $namespace = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixtureText).GetRoot().Members |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -eq 'EtgMultiplayer' })[0]
    $boundaryPlugin = Join-Path $OutputRoot 'PluginBoundaries.cs'
    $ageStub = @($namespace.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'GoopNativeAgeCells'
    })[0].ToString()
    $boundary = $namespace.ToFullString().Replace($ageStub, '').Replace('void LogBoth(string text) { }', 'void LogBoth(string text) { Console.WriteLine(text); }')
    if ($typed) {
        $boundary = [regex]::Replace($boundary, '(?ms)goopLens = new GoopNativeLens\s*\{.*?^\s*\};', 'goopNativeAdapterReady = true;')
        $boundary = $boundary.Replace('goopLens.supported', 'goopNativeAdapterReady')
    } else {
        $boundary = $boundary.Replace('GetField("Cells")', 'GetField("m_goopedCells", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)').Replace('typeof(DeadlyDeadlyGoopManager.CellData)', 'typeof(DeadlyDeadlyGoopManager.GoopPositionData)').Replace('GetField("onFire")', 'GetField("IsOnFire")')
    }
    [IO.File]::WriteAllText($boundaryPlugin, "using System; using System.Collections.Generic; using UnityEngine;`n" + $boundary)
    $nativePath = Join-Path $GameRoot 'multiplayer_mod/decompiled/DeadlyDeadlyGoopManager.cs'
    $nativeType = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($nativePath)).GetRoot().Members |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })[0]
    $nativeMembers = [Collections.Generic.List[string]]::new()
    foreach ($name in @('GOOP_GRID_SIZE', 'CHUNK_SIZE', 'SetDirty', 'AddGoopedPosition', 'RemoveGoopedPosition', 'RemoveGoopCircle',
        'AddGoopCircle', 'AddGoopRing', 'ForceClearGoopsInCell', 'ClearPerLevelData')) {
        $matches = @($nativeType.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($name -eq 'RemoveGoopedPosition') { $matches = @($matches | Where-Object { $_.ParameterList.Parameters[0].Type.ToString() -ceq 'IntVector2' }) }
        if ($matches.Count -ne 1) { throw "Native member ambiguous: $name" }
        $nativeText = $matches[0].ToFullString()
        if ($name -eq 'AddGoopedPosition') {
            $nativeText = $nativeText.Replace('out var value', 'out value')
            $position = $nativeText.IndexOf('{')
            $nativeText = $nativeText.Insert($position + 1, 'DeadlyDeadlyGoopManager value;')
        }
        if ($name -eq 'RemoveGoopedPosition') {
            $nativeText = $nativeText.Replace('out var value', 'out value').Replace('value: false', 'false')
            $position = $nativeText.IndexOf('{')
            $nativeText = $nativeText.Insert($position + 1, 'GoopPositionData value;')
        }
        if ($typed) { $nativeText = $nativeText.Replace('private void ', 'internal void ') }
        $nativeMembers.Add($nativeText)
        $spans.Add([ordered]@{ file = $nativePath; member = $name; languageAdaptation = 'out-var declarations hoisted for C#5 only' })
    }
    $nativeData = @($nativeType.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GoopPositionData'
    })[0]
    $nativeDataMembers = [Collections.Generic.List[string]]::new()
    foreach ($member in $nativeData.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { continue }
        $text = $member.ToFullString()
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]) {
            $text = $text.Replace('out var value', 'out value').Replace('value: true', 'true')
            $text = $text.Insert($text.IndexOf('{') + 1, 'GoopPositionData value;')
        }
        $nativeDataMembers.Add($text)
    }
    $nativeMembers.Add('public class GoopPositionData {' + ($nativeDataMembers -join "`n") + '}')
    $nativeGenerated = Join-Path $OutputRoot 'NativeMembers.cs'
    [IO.File]::WriteAllText($nativeGenerated, "using System; using System.Collections.Generic; using UnityEngine;`npublic partial class DeadlyDeadlyGoopManager {`n" +
        ($nativeMembers -join "`n") + "`n}")
    $extraReferences = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll' |
        ForEach-Object { '/r:' + (Join-Path $GameRoot "BepInEx/core/$_") })
    $fixturePaths = @($boundaryPlugin, $nativeGenerated,
        (Join-Path $PSScriptRoot 'r8-transport-goop-native-boundaries.cs'),
        (Join-Path $PSScriptRoot 'r8-transport-goop-causality.cs'),
        (Join-Path $PSScriptRoot 'GoopInterleavedRemoveTests.cs'),
        (Join-Path $SourceRoot 'EtgMultiplayerGoopCausality.cs'))
    $entryClass = 'EtgMultiplayer.R8GoopCausalityEntry'
    $summaryPrefix = 'R8_GOOP_CAUSALITY'
} elseif (!$BaselineRef) {
    throw 'Use NativeGeometry for the causal candidate; legacy boundary does not execute native success hooks.'
}
$arguments = @('/nologo', '/noconfig', '/langversion:5', '/define:GOOP_REMOVE_ORDER',
    '/target:exe', "/main:$entryClass",
    "/out:$exe", "/r:$framework/System.dll", "/r:$framework/System.Core.dll", $generated) +
    @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerGoopWire.cs' |
        ForEach-Object { Join-Path $SourceRoot $_ }) +
    $fixturePaths + $extraReferences
if ($hasAddObserver) { $arguments += '/define:GOOP_OBSERVED_ADD' }
if ($typed) { $arguments += '/define:GOOP_TYPED_ADAPTER' }
if ($hasScopeFinalizers) { $arguments += '/define:GOOP_DEPTH_FINALIZERS' }
if (!$hasReceiveQueue) { $arguments += '/define:GOOP_IMMEDIATE_RECEIVE' }
if ($ScopeNegativeControl -ne 'none' -and !$hasScopeFinalizers) { throw 'Scope controls require the current causal projection.' }
& $compiler @arguments > (Join-Path $OutputRoot 'compile.log') 2>&1
if ($LASTEXITCODE) { Get-Content (Join-Path $OutputRoot 'compile.log'); exit 2 }
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.ArgumentList.Add((Join-Path $GameRoot 'BepInEx/core'))
$start.ArgumentList.Add($ScopeNegativeControl)
$process = [Diagnostics.Process]::Start($start)
$stdout = $process.StandardOutput.ReadToEndAsync()
$stderr = $process.StandardError.ReadToEndAsync()
if (!$process.WaitForExit(30000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
$stdout.Wait(); $stderr.Wait()
[IO.File]::WriteAllText((Join-Path $OutputRoot 'run.stdout.log'), $stdout.Result)
[IO.File]::WriteAllText((Join-Path $OutputRoot 'run.stderr.log'), $stderr.Result)
$exitCode = $process.ExitCode
$process.Dispose()
$summary = @($stdout.Result -split "`r?`n" | Where-Object {
    $_ -match ('^' + $summaryPrefix + ' checks=\d+ failures=\d+ nativeUnityExecution=false$')
})
if ($summary.Count -ne 1) { throw 'Missing or ambiguous R8 summary.' }
$counts = [regex]::Match($summary[0], 'checks=(\d+) failures=(\d+)')
$checks = [int]$counts.Groups[1].Value
$failures = [int]$counts.Groups[2].Value
if ($checks -le 0 -or ($failures -eq 0 -and $exitCode -ne 0) -or
    ($failures -gt 0 -and $exitCode -ne 1)) { throw 'R8 summary and exit disagree.' }
$result = [ordered]@{ sourceRoot = $SourceRoot; baselineRef = $BaselineRef;
    members = @($spans); exitCode = $exitCode; checks = $checks; failures = $failures;
    nativeUnityExecution = $false; nativeGeometry = [bool]$NativeGeometry; firstFix = [bool]$FirstFix;
    scopeNegativeControl = $ScopeNegativeControl; summary = $summary }
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputRoot 'result.json')
for ($entry = Get-Item -LiteralPath $OutputRoot; $entry; $entry = $entry.Parent) {
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestor.' }
}
if ((Get-Acl -LiteralPath $OutputRoot).Owner -ne $owner) { throw 'Output ownership changed.' }
foreach ($path in (@($generated, $exe) + @($boundaryPlugin, $nativeGenerated) | Where-Object { $_ })) {
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint -or
        (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated file ownership/reparse changed.' }
    Remove-Item -LiteralPath $path -Force
}
$stdout.Result -split "`r?`n" | Where-Object { $_ -match ('^(FAIL |' + $summaryPrefix + ' )') }
Write-Output "R8 baseline=$BaselineRef exit=$exitCode output=$OutputRoot"
exit $exitCode
