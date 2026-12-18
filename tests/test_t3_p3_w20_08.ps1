#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$flowPath = Join-Path $root 'src/World/EtgMultiplayerPitSweep.cs'
$hostPath = Join-Path $root 'src/World/EtgMultiplayerHiddenFloorEntry.cs'
$flow = [IO.File]::ReadAllText($flowPath)
$hostSource = [IO.File]::ReadAllText($hostPath)
if ($flow -match '\bpartial class EtgMultiplayerPlugin\b' -or
    $flow -notmatch '\binternal sealed class PitSweepFlow\b' -or
    $hostSource -notmatch 'readonly EtgMultiplayer.PitSweepFlow Flow') {
    throw 'The flow does not have independent per-plugin ownership.'
}
function Assert-Ordered([string]$method, [string[]]$fragments) {
    $start = $flow.IndexOf(' ' + $method + '(Port ', [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing method $method" }
    $end = $flow.IndexOf(([string][char]10 + '        }'), $start, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Missing method end $method" }
    $cursor = $start
    foreach ($fragment in $fragments) {
        $cursor = $flow.IndexOf($fragment, $cursor, [StringComparison]::Ordinal)
        if ($cursor -lt 0 -or $cursor -ge $end) { throw "$method missing or out of order: $fragment" }
        $cursor += $fragment.Length
    }
}
Assert-Ordered 'TryCommitPitSweepOnce' @('pitSweepInProgress) return','IsPitSweepCommitted(port, epoch, floorGen)) return','IsFloorTransitionApplicableForPitSweep(port, floor, targetScene)) return','lastPitSweepEpoch = epoch','IsPickupExcludedFromSweep(port, entry)','SelectPitSweepRecipient','EnqueuePitSweepCarryover','pitSweepInProgress = false')
Assert-Ordered 'IsPickupExcludedFromSweep' @('EntryClaimed','EntryHasRainbowGroup','IsUnpaidShopPickup','EquipmentKind','return false')
Assert-Ordered 'TryDeliverPitSweepCarryoverEntry' @('>= PitSweepDeferredPerFrame','entry.targetParticipantId','IsRemoteSlotHealthyForImmediateSweep(port, peer.assignedSlot)','CommitDirectHostPickup','return false')
Assert-Ordered 'TryFindNearestSafeFloorCell' @('safe = start','pitBfsQueue.Clear','CellType.FLOOR','!cd.isOccupied','return true','return false')
Assert-Ordered 'ClearPitSweepSessionState' @('lastPitSweepFloor = -1','pitSweepInProgress = false','pitSweepCarryoverLedger.ClearAll','pendingFloorSweepReport.Clear','ResetPitSweepFloorState(port, false)')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($path in @($flowPath, $hostPath)) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parse, $path)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
}
Write-Output 'PASS W20-08 C#5 parse, floor/pickup exclusions, commitment/carryover, absent safe cell and session reset ordering.'

$ErrorActionPreference='Stop'
$rows=[IO.File]::ReadAllLines((Join-Path $root 'build/product-compile.rsp'))
$par=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$ts=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$rs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($row in $rows){
 $v=$row.Trim('"')
 if($v.EndsWith('.cs') -and [IO.File]::Exists($v)){
  $ts.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($v),$par,$v))
 } elseif($v.StartsWith('-r:')){
  $rs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($v.Substring(3)))
 }
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PitSweepVerification',$ts,$rs,$opt)
$errs=@(foreach($t in $ts){if($t.FilePath -match 'EtgMultiplayer(PitSweep|HiddenFloorEntry)\.cs$'){ $c.GetSemanticModel($t).GetDiagnostics() | Where-Object Severity -eq Error }})
if($errs.Count){throw (($errs | ForEach-Object ToString) -join [Environment]::NewLine)}
'PASS: modified files compile semantically against the C#5 product sources and references'
