#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceDirectory = '',
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { $PSHOME }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$worldLootPath = Join-Path $source 'EtgMultiplayerWorldLoot.cs'
$fixturePath = Join-Path $PSScriptRoot 'RewardLootEligibilityTests.cs'
if (-not (Test-Path -LiteralPath $worldLootPath -PathType Leaf)) { throw 'WORLD_LOOT_SOURCE_MISSING' }
if (-not (Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw 'FIXTURE_MISSING' }

function Assert-PlainAncestors([string]$Path) {
    $cursor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}

function Get-MemberText([string]$Text, [string]$Name, [string]$Label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "SOURCE_SYNTAX_ERROR $Label" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $Name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains $Name)
    })
    if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${Label}:$Name" }
    return $nodes[0].ToFullString()
}

function Get-Projection([string]$Text, [string]$StateText, [string]$Label) {
    $projection = [Text.StringBuilder]::new("using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $members = @('personalRewardRolls', 'RollPersonalRewardState', 'RollPersonalRewardIdForTest', 'RolledForAnySlot', 'RollRewardPickupId')
    if ($Label -eq 'current') {
        $members = @('personalRewardRolls', 'personalSlotSeenPickups', 'CollectPersonalSlotOwnedIds', 'RollPersonalRewardState', 'RollPersonalRewardIdForTest', 'RolledForAnySlot', 'RollRewardPickupId')
    }
    foreach ($name in $members) {
        $null = $projection.AppendLine((Get-MemberText $Text $name $Label))
    }
    foreach ($name in @('PickupState', 'EquipmentKind')) {
        $null = $projection.AppendLine((Get-MemberText $StateText $name $Label))
    }
    $null = $projection.AppendLine('} }')
    return $projection.ToString()
}

function Assert-FreshOutput([string]$Path) {
    if (-not [IO.Path]::IsPathFullyQualified($Path)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName($full) -ine $tempRoot -or (Test-Path -LiteralPath $full)) {
        throw 'OUTPUT_MUST_BE_FRESH_DIRECT_TEMP_CHILD'
    }
    Assert-PlainAncestors $full
    return $full
}

$output = if ($OutputDirectory) {
    Assert-FreshOutput $OutputDirectory
} else {
    Assert-FreshOutput (Join-Path $tempRoot ('etgm712-loot-' + [guid]::NewGuid().ToString('N')))
}
$null = New-Item -ItemType Directory -Path $output
Assert-PlainAncestors $output
$outputOwner = (Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value
Write-Output "OUTPUT=$output"
$generated = [Collections.Generic.List[string]]::new()
$failed = $false
$legacyRevision = 'c79c9c9d415c288f0edcd3c9588e08f6ea9cb830'
$caseNames = @(
    'database-only-303-from-A', 'database-only-303-from-S', 'database-only-305', 'gun-table', 'passive-table', 'active-table',
    'gun-quality', 'passive-quality', 'active-quality', 'common-boundary', 'd-boundary', 's-boundary',
    'slot0', 'kind4', 'master-round', 'spice-copy', 'rat-elimentaler', 'rat-cheese', 'rat-sack', 'rat-boots', 'spice-candidate',
    'special-gun', 'special-passive', 'special-active', 'excluded-gun', 'excluded-passive', 'excluded-active',
    'encounter-prerequisites', 'zero-weight', 'negative-weight', 'additional-prerequisites',
    'eligible-entries', 'candidate-filters', 'dedup-exhaustion', 'cached-replay'
)
$expectedLegacyFailures = @(
    'database-only-303-from-A | DATABASE_ONLY_SELECTED', 'database-only-303-from-S | DATABASE_ONLY_SELECTED',
    'database-only-305 | DATABASE_ONLY_SELECTED', 'gun-table | WRONG_REWARD_TABLE',
    'passive-table | WRONG_REWARD_TABLE', 'active-table | WRONG_REWARD_TABLE',
    'gun-quality | QUALITY_PROBABILITY', 'passive-quality | QUALITY_PROBABILITY', 'active-quality | QUALITY_PROBABILITY',
    'common-boundary | QUALITY_PROBABILITY', 'd-boundary | QUALITY_PROBABILITY', 's-boundary | QUALITY_PROBABILITY',
    'rat-elimentaler | EXACT_COPY_TRAVERSED', 'rat-cheese | EXACT_COPY_CHANGED',
    'rat-sack | EXACT_COPY_CHANGED', 'rat-boots | EXACT_COPY_TRAVERSED',
    'encounter-prerequisites | ENCOUNTER_PREREQUISITE',
    'zero-weight | NONPOSITIVE_WEIGHT_SELECTED', 'negative-weight | NONPOSITIVE_WEIGHT_SELECTED',
    'additional-prerequisites | ADDITIONAL_PREREQUISITE_SELECTED',
    'eligible-entries | ELIGIBLE_ENTRY_LOST', 'candidate-filters | INVALID_CANDIDATE',
    'special-gun | SPECIAL_SOURCE_REPLACED', 'special-passive | SPECIAL_SOURCE_REPLACED',
    'special-active | SPECIAL_SOURCE_REPLACED', 'excluded-gun | SPECIAL_SOURCE_REPLACED',
    'excluded-passive | SPECIAL_SOURCE_REPLACED', 'excluded-active | SPECIAL_SOURCE_REPLACED'
)

try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $parser $name)
    }
    $currentText = [IO.File]::ReadAllText($worldLootPath)
    $currentState = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerPickupState.cs'))
    $legacyText = (& git -C $project show "${legacyRevision}:src/EtgMultiplayerWorldLoot.cs") -join "`n"
    if ($LASTEXITCODE -ne 0 -or -not $legacyText) { throw 'LEGACY_SOURCE_UNAVAILABLE' }
    $legacyState = (& git -C $project show "${legacyRevision}:src/EtgMultiplayerPickupState.cs") -join "`n"
    if ($LASTEXITCODE -ne 0 -or -not $legacyState) { throw 'LEGACY_STATE_UNAVAILABLE' }
    $currentProjection = Get-Projection $currentText $currentState 'current'
    $legacyProjection = Get-Projection $legacyText $legacyState 'legacy'
    $currentSource = Join-Path $output 'candidate-projection.cs'
    $legacySource = Join-Path $output 'legacy-projection.cs'
    $generated.Add($currentSource)
    $generated.Add($legacySource)
    [IO.File]::WriteAllText($currentSource, $currentProjection, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($legacySource, $legacyProjection, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = $fixturePath
    $candidateExe = Join-Path $output 'RewardLootEligibilityTests.candidate.exe'
    $legacyExe = Join-Path $output 'RewardLootEligibilityTests.legacy.exe'
    $rulesPath = Join-Path $source 'EtgMultiplayerPersonalLootDedupRules.cs'
    if (-not (Test-Path -LiteralPath $rulesPath -PathType Leaf)) { throw 'DEDUP_RULES_SOURCE_MISSING' }
    foreach ($entry in @(@($candidateExe, $currentSource, 'candidate'), @($legacyExe, $legacySource, 'legacy'))) {
        $exe = [string]$entry[0]
        $projection = [string]$entry[1]
        $label = [string]$entry[2]
        $generated.Add($exe)
        $sources = if ($label -eq 'candidate') { @($projection, $rulesPath, $fixture) } else { @($projection, $fixture) }
        $compile = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exe" /reference:System.dll /reference:System.Core.dll @sources 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $compile | ForEach-Object { Write-Output "UNEXPECTED_ERROR $label compile | $_" }
            throw "FIXTURE_COMPILE_FAILED_$label"
        }
        Write-Output "COMPILE $label PASS"
    }
    function Invoke-Fixture([string]$Label, [string]$Exe) {
        $lines = @(& $Exe 2>&1 | ForEach-Object { "$_" })
        $testExit = $LASTEXITCODE
        foreach ($line in $lines) { [Console]::WriteLine("$Label $line") }
        $summary = @($lines | Where-Object { $_ -match '^SUMMARY cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$' })
        if ($summary.Count -ne 1) { throw "UNEXPECTED_ERROR $Label missing summary" }
        $match = [regex]::Match($summary[0], '^SUMMARY cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$')
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ([^ ]+)(\s\||$)' })
        $failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
        $errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        $names = @($outcomes | ForEach-Object { ([regex]::Match($_, '^(?:PASS|FAIL|ERROR) ([^ ]+)')).Groups[1].Value })
        $differentNames = @(Compare-Object ($caseNames | Sort-Object) ($names | Sort-Object) -CaseSensitive)
        if (([int]$match.Groups[1].Value -ne $caseNames.Count) -or ($outcomes.Count -ne $caseNames.Count) -or
            ($errors.Count -ne [int]$match.Groups[3].Value) -or ($failures.Count -ne [int]$match.Groups[2].Value) -or
            ($differentNames.Count -ne 0)) {
            throw "$Label incomplete or inconsistent results"
        }
        if ($errors.Count -ne 0 -or $testExit -notin @(0, 1) -or
            ($testExit -eq 0 -and $failures.Count -ne 0) -or ($testExit -eq 1 -and $failures.Count -eq 0)) {
            throw "$Label unexpected runtime error or exit code"
        }
        return [pscustomobject]@{ ExitCode = $testExit; Failures = $failures }
    }
    $candidate = Invoke-Fixture 'CANDIDATE' $candidateExe
    $legacy = Invoke-Fixture 'LEGACY' $legacyExe
    if ($candidate.ExitCode -ne 0) {
        $failed = $true
        Write-Output 'FAIL runner | CANDIDATE_ASSERTIONS_FAILED'
    }
    $actualLegacyFailures = @($legacy.Failures | ForEach-Object {
        if ($_ -notmatch '^FAIL ([^ ]+) \| ([A-Z_]+) \| .+$') { throw 'MALFORMED_LEGACY_ASSERTION' }
        $Matches[1] + ' | ' + $Matches[2]
    })
    $differentFailures = @(Compare-Object ($expectedLegacyFailures | Sort-Object) ($actualLegacyFailures | Sort-Object) -CaseSensitive)
    if ($legacy.ExitCode -ne 1 -or $differentFailures.Count -ne 0) {
        $failed = $true
        Write-Output 'FAIL runner | LEGACY_NEGATIVE_CONTROL_NOT_PROVEN'
    } else {
        Write-Output "LEGACY_CONTROL EXPECTED_FAILURE exactAssertions=$($expectedLegacyFailures.Count) errors=0"
    }
} catch {
    $failed = $true
    Write-Output "UNEXPECTED_ERROR runner | $($_.Exception.Message)"
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'CLEANUP_ESCAPES_TEMP' }
        Assert-PlainAncestors $output
        if ((Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'OUTPUT_OWNER_CHANGED'
        }
        foreach ($path in $generated) {
            $full = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($full) -ine $output) { throw 'GENERATED_PATH_ESCAPES_OUTPUT' }
            if (Test-Path -LiteralPath $full) {
                $item = Get-Item -LiteralPath $full -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'GENERATED_ITEM_CHANGED_KIND' }
                if ((Get-Acl -LiteralPath $full).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                    throw 'GENERATED_OWNER_CHANGED'
                }
            }
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $process = $_
            $usesOutput = $process.ExecutablePath -and $process.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
            if ($process.CommandLine) {
                foreach ($path in $generated) {
                    if ($process.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $usesOutput = $true }
                }
            }
            $process.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        if (@(Get-ChildItem -LiteralPath $output -Force).Count -eq 0) { Remove-Item -LiteralPath $output }
        Write-Output 'CLEANUP REMOVED_GENERATED_SOURCE_EXE'
    } catch {
        $failed = $true
        Write-Output "UNEXPECTED_ERROR cleanup | $($_.Exception.Message)"
    }
}
if ($failed) { Write-Output 'SUMMARY runner=FAILED nativeUnity=false'; exit 1 }
Write-Output 'SUMMARY runner=PASS candidate=PASS legacy=EXPECTED_FAILURE nativeUnity=false'
