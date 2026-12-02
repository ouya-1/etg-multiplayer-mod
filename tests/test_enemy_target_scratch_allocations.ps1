#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$sourcePath = Join-Path $project 'src/EtgMultiplayerTargets.cs'
$templatePath = Join-Path $PSScriptRoot 'EnemyTargetScratchAllocationTests.cs'
$template = [IO.File]::ReadAllText($templatePath)

function GetMember([string]$text, [string]$name) {
    $pattern = '(?ms)^        private [^\r\n;]*?\b' + [regex]::Escape($name) + '\b(?:\([^;{}]*?\))?\s*\{.*?^        \}'
    $matches = [regex]::Matches($text, $pattern)
    if ($matches.Count -ne 1) { throw "Missing or ambiguous production member: $name" }
    $matches[0].Value
}

function CompileVersion([string]$name, [string]$text) {
    $members = @((GetMember $text 'IsRemoteTargetEligible'), (GetMember $text 'TickRemoteTargets'))
    if ($text.Contains('private void AddTargetSelectionRoom(')) { $members += GetMember $text 'AddTargetSelectionRoom' }
    $scratchFields = [regex]::Matches($text,
        '(?m)^        private readonly [^;\r\n]*\b(?:remoteTargetScratchLive|remoteTargetScratchRetired|targetSelectionRooms) = new [^;]+;') |
        ForEach-Object { $_.Value }
    $fieldText = $scratchFields -join "`n"
    $memberText = $members -join "`n"
    $definition = $template.Replace('__TEST_NAMESPACE__', "EnemyTargetScratch$name")
    $definition = $definition.Replace('// __PRODUCTION_FIELDS__', $fieldText)
    $definition = $definition.Replace('// __PRODUCTION_MEMBERS__', $memberText)
    Add-Type -Language CSharp -TypeDefinition $definition -ErrorAction Stop
}

$baselineLines = & git -C $project show '31e4cd65:src/EtgMultiplayerTargets.cs'
if ($LASTEXITCODE -ne 0) { throw 'Could not read the Batch 1 baseline method' }
$baseline = $baselineLines -join "`n"
$candidate = [IO.File]::ReadAllText($sourcePath)
CompileVersion 'Before' $baseline
CompileVersion 'After' $candidate
$beforeType = 'EnemyTargetScratchBefore.EtgMultiplayerPlugin' -as [type]
$afterType = 'EnemyTargetScratchAfter.EtgMultiplayerPlugin' -as [type]
$measure = @($beforeType.GetMethod('MeasureAllocations'), $afterType.GetMethod('MeasureAllocations'))
foreach ($peerCount in @(0, 1, 3)) {
    $beforeBytes = [long]$measure[0].Invoke($null, [object[]]@($peerCount, 2048))
    $afterBytes = [long]$measure[1].Invoke($null, [object[]]@($peerCount, 2048))
    if ($afterBytes -ne 0) { throw "Candidate allocated $afterBytes bytes for $peerCount warmed peers" }
    "PASS peers=$peerCount baseline=$beforeBytes candidate=$afterBytes bytes/2048 ticks"
}
$null = $afterType.GetMethod('VerifyInvalidPeerRemoval').Invoke($null, [object[]]@())
$null = $afterType.GetMethod('VerifyMovementAndRoomRetirement').Invoke($null, [object[]]@())
'PASS proxy removal, movement/resize/roll and same/adjacent scope including owned-target retirement'
foreach ($moving in @($false, $true)) {
    $before = $beforeType.GetMethod('MeasureWork').Invoke($null, [object[]]@(2048, $moving))
    $after = $afterType.GetMethod('MeasureWork').Invoke($null, [object[]]@(2048, $moving))
    $moves = if ($moving) { 6144 } else { 0 }
    if (($before -join ',') -ne '6144,6144,0,0,245760' -or ($after -join ',') -ne "0,0,0,$moves,81920") {
        throw "Unexpected proxy or selector work: $before -> $after"
    }
    "PASS moving=$moving work=[Initialize,Reinitialize,ForceRegenerate,Position writes,selector calls] ticks=2048 before=$($before -join ',') after=$($after -join ',')"
}
