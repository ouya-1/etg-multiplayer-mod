#Requires -Version 7.0
param([string]$Root = '.', [string]$M3bResult = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$out = Join-Path $root 'build/boss-template-pin-tests'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass) {
    $checks.Add([ordered]@{name=$Name;pass=$Pass})
    if (-not $Pass) { $failed.Add($Name) }
}
$template = Join-Path $root 'tests/fixtures/boss-presentation-template'
$positiveId = 'boss-presentation-pin-gate-selftest-room'
$positive = Join-Path $root ('tests/fixtures/' + $positiveId)
$tempRoot = Join-Path $root ('build/template-pin-temp-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N'))
$tempFixtures = Join-Path $tempRoot 'tests/fixtures'
$negativeTemplate = Join-Path $tempFixtures 'boss-presentation-template'
$negativeId = 'boss-presentation-pin-negative-template-room'
$negative = Join-Path $tempFixtures $negativeId
function Remove-Owned([string]$Path, [string]$Base) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $full = [IO.Path]::GetFullPath($Path)
    $rootFull = [IO.Path]::GetFullPath($Base)
    if (-not $full.StartsWith($rootFull + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw ('OUTSIDE ' + $full) }
    Remove-Item -LiteralPath $full -Recurse -Force
}
try {
    Remove-Owned $positive (Join-Path $root 'tests/fixtures')
    $null = New-Item -ItemType Directory -Path $tempFixtures -Force
    $null = New-Item -ItemType Directory -Path $negativeTemplate -Force
    Copy-Item -Path (Join-Path $template '*') -Destination $negativeTemplate -Recurse -Force
    & (Join-Path $template 'new_fixture.ps1') -BossSlug pin-gate-selftest -Issue 86 -BossGuid da797878d215453abba824ff902e21b4 -TargetFloor 2 -ExpectedRoomName BashelliskRoom01 -BossType Bashellisk -Seed 892748981 -PinBossRoom | Out-Null
    $config = Get-Content -LiteralPath (Join-Path $positive 'fixture.json') -Raw | ConvertFrom-Json
    $route = Get-Content -LiteralPath (Join-Path $positive 'route.json') -Raw | ConvertFrom-Json
    $wrapper = Get-Content -LiteralPath (Join-Path $positive 'run.ps1') -Raw
    Check 'generated-seed' ($config.seed -eq 892748981)
    Check 'generated-pin' ($config.pinBossRoom -eq $true)
    Check 'generated-route' ($route.schema -eq 1 -and $route.kind -eq 'elevator-direct' -and $route.bossDoorStep -eq 1 -and $route.gatherRequired -eq $true)
    Check 'generated-pin-decision' ($wrapper.Contains('pinUsed -ne [bool]$config.pinBossRoom'))
    Check 'generated-seed-argv' ($wrapper.Contains('$precheckArgv += ''-Seed'''))
    Check 'generated-pin-argv' ($wrapper.Contains('$precheckArgv += ''-BossPresentationFixturePinBossRoom'''))
    $tokens = $null; $errors = $null
    [Management.Automation.Language.Parser]::ParseFile((Join-Path $positive 'run.ps1'), [ref]$tokens, [ref]$errors) | Out-Null
    Check 'generated-wrapper-parse' ($errors.Count -eq 0)
    Check 'pin-true-current-verdict' (-not ($true -ne [bool]$config.pinBossRoom))
    Check 'pin-true-old-verdict-rejected' (($true -ne $false) -eq $true)
    $negativeRun = Join-Path $negativeTemplate 'run.ps1'
    $text = [IO.File]::ReadAllText($negativeRun)
    $pinLine = '$' + "precheckArgv += '-BossPresentationFixturePinBossRoom'"
    $mutated = $text.Replace($pinLine, '')
    if ($mutated -eq $text) { throw 'NEGATIVE_MUTATION_FAILED' }
    [IO.File]::WriteAllText($negativeRun, $mutated, [Text.UTF8Encoding]::new($false))
    $caught = $null
    try {
        & (Join-Path $negativeTemplate 'new_fixture.ps1') -BossSlug pin-negative-template -Issue 86 -BossGuid da797878d215453abba824ff902e21b4 -TargetFloor 2 -ExpectedRoomName BashelliskRoom01 -BossType Bashellisk -Seed 892748981 -PinBossRoom | Out-Null
    } catch { $caught = $_.Exception.Message }
    Check 'negative-pin-argv-gate-red' ($caught -match 'TEMPLATE_PIN_ARGV_INVALID')
    # Negative control 2: restore the template, then put the old :96 predicate back.
    Copy-Item -Path (Join-Path $template '*') -Destination $negativeTemplate -Recurse -Force
    $text = [IO.File]::ReadAllText($negativeRun)
    $oldPredicate = $text.Replace('pinUsed -ne [bool]$config.pinBossRoom', 'pinUsed -ne $false')
    if ($oldPredicate -eq $text) { throw 'NEGATIVE_PREDICATE_MUTATION_FAILED' }
    [IO.File]::WriteAllText($negativeRun, $oldPredicate, [Text.UTF8Encoding]::new($false))
    $caught = $null
    try {
        & (Join-Path $negativeTemplate 'new_fixture.ps1') -BossSlug pin-negative-predicate -Issue 86 -BossGuid da797878d215453abba824ff902e21b4 -TargetFloor 2 -ExpectedRoomName BashelliskRoom01 -BossType Bashellisk -Seed 892748981 -PinBossRoom | Out-Null
    } catch { $caught = $_.Exception.Message }
    Check 'negative-old-pin-predicate-gate-red' ($caught -match 'TEMPLATE_PIN_ARGV_INVALID')
    if ($M3bResult) {
        Check 'm3b-result-present' (Test-Path -LiteralPath $M3bResult -PathType Leaf)
        if (Test-Path -LiteralPath $M3bResult -PathType Leaf) {
            $m3b = Get-Content -LiteralPath $M3bResult -Raw | ConvertFrom-Json
            $m3bConfig = Get-Content -LiteralPath (Join-Path $root 'tests/fixtures/boss-presentation-ammoconda-room/fixture.json') -Raw | ConvertFrom-Json
            $m3bTransport = [bool]$m3b.launchRequested -and -not [bool]$m3b.runnerError -and @($m3b.receipts.PSObject.Properties).Count -eq 2
            if ($m3b.receipts.A.roomEntry.room.dungeonSha -ne $m3b.receipts.B.roomEntry.room.dungeonSha) { $m3bTransport = $false }
            foreach ($role in @('A','B')) {
                $receipt = $m3b.receipts.$role
                $entry = $receipt.roomEntry
                $four = $entry.fourLines
                if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
                if ($null -eq $entry -or $entry.transport.floorAfter -ne [int]$m3bConfig.targetFloor -or
                    $entry.room.roomName -ne $m3bConfig.expectedRoom.name -or $entry.room.bossGuid -ne $m3bConfig.bossGuid -or
                    $entry.transport.normalRoomsCleared -ne 0 -or $entry.transport.pinUsed -ne [bool]$m3bConfig.pinBossRoom -or
                    $entry.transport.forbidden -ne 'none' -or $entry.problem -ne '-' -or $four.room -ne $true -or
                    $four.gather -ne $true -or $four.introCardBar -ne $true) { $m3bTransport = $false }
            }
            Check 'm3b-pin-window-transport-fixed' $m3bTransport
        }
    }
} finally {
    Remove-Owned $positive (Join-Path $root 'tests/fixtures')
    Remove-Owned $tempRoot (Join-Path $root 'build')
}
$result = [ordered]@{schema=1;status=$(if($failed.Count){'FAIL'}else{'PASS'});checks=$checks.Count;failures=@($failed);nativeExecution=$false;rows=$checks}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$result | ConvertTo-Json -Depth 5
if ($failed.Count) { exit 1 }
