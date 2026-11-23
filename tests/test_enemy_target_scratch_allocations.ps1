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

function CompileVersion([string]$name, [string]$text, [string[]]$scratchFields) {
    $members = @((GetMember $text 'IsRemoteTargetEligible'), (GetMember $text 'TickRemoteTargets'))
    $fieldText = $scratchFields -join "`n"
    $memberText = $members -join "`n"
    $definition = $template.Replace('__TEST_NAMESPACE__', "EnemyTargetScratch$name")
    $definition = $definition.Replace('// __PRODUCTION_FIELDS__', $fieldText)
    $definition = $definition.Replace('// __PRODUCTION_MEMBERS__', $memberText)
    Add-Type -Language CSharp -TypeDefinition $definition -ErrorAction Stop
}

$baselineLines = & git -C $project show 'origin/main:src/EtgMultiplayerTargets.cs'
if ($LASTEXITCODE -ne 0) { throw 'Could not read the origin/main baseline method' }
$baseline = $baselineLines -join "`n"
$candidate = [IO.File]::ReadAllText($sourcePath)
$scratchPattern = '(?m)^        private readonly (?:HashSet<int> remoteTargetScratchLive|List<int> remoteTargetScratchRetired) = new [^;]+;'
$candidateScratch = @([regex]::Matches($candidate, $scratchPattern) | ForEach-Object { $_.Value })
if ($candidateScratch.Count -ne 2) { throw "Expected two reusable scratch collections, found $($candidateScratch.Count)" }

CompileVersion 'Before' $baseline @()
CompileVersion 'After' $candidate $candidateScratch
$beforeType = 'EnemyTargetScratchBefore.EtgMultiplayerPlugin' -as [type]
$afterType = 'EnemyTargetScratchAfter.EtgMultiplayerPlugin' -as [type]
$measure = @($beforeType.GetMethod('MeasureAllocations'), $afterType.GetMethod('MeasureAllocations'))
foreach ($peerCount in @(0, 1, 3)) {
    $beforeBytes = [long]$measure[0].Invoke($null, [object[]]@($peerCount, 2048))
    $afterBytes = [long]$measure[1].Invoke($null, [object[]]@($peerCount, 2048))
    if ($beforeBytes -le $afterBytes) { throw "Expected lower steady-state allocation for $peerCount peers: $beforeBytes -> $afterBytes" }
    if ($afterBytes -ne 0) { throw "Candidate allocated $afterBytes bytes for $peerCount warmed peers" }
    "PASS peers=$peerCount baseline=$beforeBytes candidate=$afterBytes bytes/2048 ticks"
}
$null = $afterType.GetMethod('VerifyInvalidPeerRemoval').Invoke($null, [object[]]@())
'PASS invalid-floor and missing-position proxy removal'
