#requires -Version 7.0
# #274 offline gate: floor resource retention source invariants. No game launch, no build.
#
# Positive control: S1-S8 read the four product sources that own the floor cleanup and the two
# caches. Negative controls NC1-NC5 mutate a copy of those sources under <Out>/mutations/<id>/src
# and must be caught by the exact assertion ids frozen below.
#
# Frozen source-truth (c2b77c2): host ClearEnemies() at EtgMultiplayerFloors.cs:611 precedes
# hostFloorCounter = floor.generation (;614); client ClearEnemies() at :722 precedes
# myFloor = floor.generation (;735); ClearEnemies (EtgMultiplayerMod.cs:4620) calls
# ClearProjectileState (:4627) and ClearGoopState (:4708); ClearProjectileState (Projectiles:2157)
# and ClearGoopState (Goop:1738) clear the two frozen table lists; the two caches have exactly
# three references each and no clear/remove call anywhere in src/. OnBeforeLoadNextLevel
# (Mod.cs:7182-7187) reaches ClearEnemies through BeginHostFloor (the frozen plan text asserted
# ClearEnemies there, which does not exist; momus B1 correction: assert BeginHostFloor here, S1
# covers the ClearEnemies call).
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$frozenProjectileTables = @(
    'pendingProjectiles', 'removedProjectileIds', 'hostProjectileIds',
    'lateCreateProjectileIds', 'lateCreateProjectileOrder',
    'remoteProjectiles', 'remoteProjectileIds', 'hostProjectiles',
    'enemyBulletTemplates', 'descriptorCatalog'
)
$frozenGoopTables = @(
    'goopBatch', 'goopJournal', 'goopUnresolvedOpIds', 'goopUnresolvedAsks',
    'goopDefinitions', 'goopReceivedDefinitionKeys', 'goopRegisteredDefinitionKeys',
    'goopDefinitionIndex', 'goopDefinitionByName'
)
$sourceNames = [ordered]@{
    floors = 'EtgMultiplayerFloors.cs'
    mod = 'EtgMultiplayerMod.cs'
    projectiles = 'EtgMultiplayerProjectiles.cs'
    goop = 'EtgMultiplayerGoop.cs'
}

$Root = [IO.Path]::GetFullPath($Root)
$srcRoot = Join-Path $Root 'src'
foreach ($name in $sourceNames.Values) {
    $path = Join-Path $srcRoot $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "missing source: $path" }
}
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $Root 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Out must be under $buildRoot"
}
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh path; it already exists.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Out has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
$tests = @{}
foreach ($key in $sourceNames.Keys) {
    $tests[$key] = [IO.File]::ReadAllText((Join-Path $srcRoot $sourceNames[$key]))
}
$head = (& git -C $Root rev-parse HEAD 2>$null | Out-String).Trim()
$srcDiff = (& git -C $Root status --porcelain -- src 2>$null | Out-String).Trim()
$scriptSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
$inputs = @()
foreach ($key in $sourceNames.Keys) {
    $path = Join-Path $srcRoot $sourceNames[$key]
    $item = Get-Item -LiteralPath $path
    $inputs += [ordered]@{
        key = $key
        path = 'src/' + $sourceNames[$key]
        bytes = $item.Length
        sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
}

function Find-MatchingBrace {
    param([string]$Text, [int]$OpenIndex)
    $depth = 0
    $i = $OpenIndex
    $n = $Text.Length
    while ($i -lt $n) {
        $c = $Text[$i]
        if ($c -eq [char]34) {
            $verbatim = ($i -gt 0 -and $Text[$i - 1] -eq [char]64) -or
                ($i -gt 1 -and $Text[$i - 1] -eq [char]36 -and $Text[$i - 2] -eq [char]64)
            $i++
            while ($i -lt $n) {
                if ($verbatim) {
                    if ($Text[$i] -eq [char]34) {
                        if ($i + 1 -lt $n -and $Text[$i + 1] -eq [char]34) { $i += 2; continue }
                        $i++
                        break
                    }
                    $i++
                } else {
                    if ($Text[$i] -eq [char]92) { $i += 2; continue }
                    if ($Text[$i] -eq [char]34) { $i++; break }
                    $i++
                }
            }
            continue
        }
        if ($c -eq [char]39) {
            $i++
            while ($i -lt $n) {
                if ($Text[$i] -eq [char]92) { $i += 2; continue }
                if ($Text[$i] -eq [char]39) { $i++; break }
                $i++
            }
            continue
        }
        if ($c -eq [char]47 -and $i + 1 -lt $n) {
            if ($Text[$i + 1] -eq [char]47) {
                $nl = $Text.IndexOf([char]10, $i + 2)
                if ($nl -lt 0) { return -1 }
                $i = $nl + 1
                continue
            }
            if ($Text[$i + 1] -eq [char]42) {
                $end = $Text.IndexOf('*/', $i + 2, [StringComparison]::Ordinal)
                if ($end -lt 0) { return -1 }
                $i = $end + 2
                continue
            }
        }
        if ($c -eq [char]123) { $depth++; $i++; continue }
        if ($c -eq [char]125) {
            $depth--
            if ($depth -eq 0) { return $i }
            $i++
            continue
        }
        $i++
    }
    return -1
}

function Get-MethodBody {
    param([string]$Text, [string]$Pattern)
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "method pattern '$Pattern' matched $($found.Count) times" }
    $open = $Text.IndexOf([char]123, $found[0].Index)
    if ($open -lt 0) { throw "no body for '$Pattern'" }
    $close = Find-MatchingBrace -Text $Text -OpenIndex $open
    if ($close -lt 0) { throw "unbalanced body for '$Pattern'" }
    [pscustomobject]@{ Start = $open + 1; End = $close; Body = $Text.Substring($open + 1, $close - $open - 1) }
}

function Get-SourceStats {
    param([string]$SrcRoot)
    $files = @(Get-ChildItem -LiteralPath $SrcRoot -Filter '*.cs' -File -Recurse)
    $joined = ($files | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join ([char]10)
    [pscustomobject]@{
        files = $files.Count
        enemyRefs = ([regex]::Matches($joined, 'enemyTemplateCache')).Count
        goopRefs = ([regex]::Matches($joined, 'GoopDefinitionCache')).Count
        clearOrRemove = ([regex]::Matches($joined,
            '(enemyTemplateCache|GoopDefinitionCache)\s*\.\s*(Clear|Remove|RemoveAll)\s*\(')).Count
    }
}

function Add-Assertion {
    param($List, [string]$Id, [bool]$Ok, [string]$Detail)
    [void]$List.Add([pscustomobject]@{
        id = $Id
        status = $(if ($Ok) { 'PASS' } else { 'FAIL' })
        detail = $Detail
    })
}

function Invoke-Assertions {
    param([hashtable]$Texts, [string]$SrcRoot)
    $list = [System.Collections.Generic.List[object]]::new()

    try {
        $m = Get-MethodBody -Text $Texts.floors -Pattern 'void\s+BeginHostFloor\s*\('
        $clear = $m.Body.IndexOf('ClearEnemies();', [StringComparison]::Ordinal)
        $counter = [regex]::Match($m.Body, 'hostFloorCounter\s*=\s*floor\.generation')
        $ok = ($clear -ge 0) -and $counter.Success -and ($clear -lt $counter.Index)
        Add-Assertion $list 'S1' $ok ("BeginHostFloor: ClearEnemies(); at {0}, hostFloorCounter = floor.generation at {1}" -f $clear, $counter.Index)
    } catch {
        Add-Assertion $list 'S1' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $m = Get-MethodBody -Text $Texts.floors -Pattern 'void\s+AcceptFloorDescriptor\s*\('
        $clear = $m.Body.IndexOf('ClearEnemies();', [StringComparison]::Ordinal)
        $floorWrite = [regex]::Match($m.Body, 'myFloor\s*=\s*floor\.generation')
        $ok = ($clear -ge 0) -and $floorWrite.Success -and ($clear -lt $floorWrite.Index)
        Add-Assertion $list 'S2' $ok ("AcceptFloorDescriptor: ClearEnemies(); at {0}, myFloor = floor.generation at {1} (a session-reset myFloor = 0 branch precedes both and is not the floor write)" -f $clear, $floorWrite.Index)
    } catch {
        Add-Assertion $list 'S2' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $m = Get-MethodBody -Text $Texts.mod -Pattern 'void\s+ClearEnemies\s*\(\s*\)'
        $projectiles = $m.Body.IndexOf('ClearProjectileState();', [StringComparison]::Ordinal)
        $goop = $m.Body.IndexOf('ClearGoopState();', [StringComparison]::Ordinal)
        Add-Assertion $list 'S3' (($projectiles -ge 0) -and ($goop -ge 0)) ("ClearEnemies: ClearProjectileState(); at {0}, ClearGoopState(); at {1}" -f $projectiles, $goop)
    } catch {
        Add-Assertion $list 'S3' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $m = Get-MethodBody -Text $Texts.projectiles -Pattern 'private\s+void\s+ClearProjectileState\s*\('
        $missing = @($frozenProjectileTables | Where-Object { $m.Body.IndexOf(($_ + '.Clear();'), [StringComparison]::Ordinal) -lt 0 })
        $cacheRef = $m.Body.Contains('enemyTemplateCache')
        Add-Assertion $list 'S4' (($missing.Count -eq 0) -and (-not $cacheRef)) ("ClearProjectileState frozen 10 tables missing=[{0}] enemyTemplateCache-ref={1}" -f ($missing -join ','), $cacheRef)
    } catch {
        Add-Assertion $list 'S4' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $m = Get-MethodBody -Text $Texts.goop -Pattern 'private\s+void\s+ClearGoopState\s*\('
        $missing = @($frozenGoopTables | Where-Object { $m.Body.IndexOf(($_ + '.Clear();'), [StringComparison]::Ordinal) -lt 0 })
        $cacheRef = $m.Body.Contains('GoopDefinitionCache')
        Add-Assertion $list 'S5' (($missing.Count -eq 0) -and (-not $cacheRef)) ("ClearGoopState frozen 9 tables missing=[{0}] GoopDefinitionCache-ref={1}" -f ($missing -join ','), $cacheRef)
    } catch {
        Add-Assertion $list 'S5' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $stats = Get-SourceStats -SrcRoot $SrcRoot
        $ok = ($stats.enemyRefs -eq 3) -and ($stats.goopRefs -eq 3) -and ($stats.clearOrRemove -eq 0)
        Add-Assertion $list 'S6' $ok ("src files={0} enemyTemplateCache refs={1} GoopDefinitionCache refs={2} clear/remove calls={3}" -f $stats.files, $stats.enemyRefs, $stats.goopRefs, $stats.clearOrRemove)
    } catch {
        Add-Assertion $list 'S6' $false ("scan-error: " + $_.Exception.Message)
    }

    try {
        $loadNextBody = Get-MethodBody -Text $Texts.mod -Pattern 'void\s+OnBeforeLoadNextLevel\s*\('
        $customBody = Get-MethodBody -Text $Texts.floors -Pattern 'bool\s+LoadCustomLevelHook\s*\('
        $ok = $loadNextBody.Body.Contains('BeginHostFloor') -and $customBody.Body.Contains('BeginHostFloor')
        Add-Assertion $list 'S7' $ok ("OnBeforeLoadNextLevel->BeginHostFloor={0} LoadCustomLevelHook->BeginHostFloor={1} (ClearEnemies is covered by S1; the frozen plan text 'OnBeforeLoadNextLevel contains ClearEnemies' does not exist in src and momus B1 replaced it)" -f $loadNextBody.Body.Contains('BeginHostFloor'), $customBody.Body.Contains('BeginHostFloor'))
    } catch {
        Add-Assertion $list 'S7' $false ("parse-error: " + $_.Exception.Message)
    }

    try {
        $stats = Get-SourceStats -SrcRoot $SrcRoot
        Add-Assertion $list 'S8' ($stats.clearOrRemove -eq 0) ("src clear/remove calls on the two caches={0} (Clear|Remove|RemoveAll; src only, tests/GoopDefinitionTests.cs fixture excluded)" -f $stats.clearOrRemove)
    } catch {
        Add-Assertion $list 'S8' $false ("scan-error: " + $_.Exception.Message)
    }

    ,$list
}

function Remove-InMethodBody {
    param([string]$Text, [string]$Pattern, [string]$Literal)
    $m = Get-MethodBody -Text $Text -Pattern $Pattern
    $pos = $m.Body.IndexOf($Literal, [StringComparison]::Ordinal)
    if ($pos -lt 0) { throw "literal '$Literal' not found in body" }
    $Text.Remove($m.Start + $pos, $Literal.Length)
}

function Move-AssignmentBeforeClear {
    param([string]$Text)
    $m = Get-MethodBody -Text $Text -Pattern 'void\s+BeginHostFloor\s*\('
    $body = $m.Body
    $move = [regex]::Match($body, '(?m)^[ \t]*hostFloorCounter = floor\.generation;\s*\r?\n')
    $clear = [regex]::Match($body, '(?m)^[ \t]*ClearEnemies\(\);\s*\r?\n')
    if (-not $move.Success -or -not $clear.Success) { throw 'NC2 anchors missing' }
    $moveText = $move.Value
    $body2 = $body.Remove($move.Index, $move.Length)
    $insertAt = if ($move.Index -lt $clear.Index) { $clear.Index - $move.Length } else { $clear.Index }
    $body2 = $body2.Insert($insertAt, $moveText)
    $Text.Substring(0, $m.Start) + $body2 + $Text.Substring($m.End)
}

function Insert-InMethodBody {
    param([string]$Text, [string]$Pattern, [string]$Statement)
    $m = Get-MethodBody -Text $Text -Pattern $Pattern
    $prefix = ([char]13).ToString() + ([char]10).ToString() + '            '
    $Text.Insert($m.Start, $prefix + $Statement)
}

function Copy-MutationSources {
    param([string]$Dir, [hashtable]$Texts)
    foreach ($key in $sourceNames.Keys) {
        [IO.File]::WriteAllText((Join-Path $Dir $sourceNames[$key]), $Texts[$key])
    }
}

$baselineAssertions = Invoke-Assertions -Texts $tests -SrcRoot $srcRoot
$negativeControls = @()
$ncSpecs = @(
    [pscustomobject]@{ id = 'NC1'; expected = @('S1'); description = 'delete ClearEnemies(); from BeginHostFloor'
        mutate = { param($t) $t.floors = Remove-InMethodBody $t.floors 'void\s+BeginHostFloor\s*\(' 'ClearEnemies();'; $t } },
    [pscustomobject]@{ id = 'NC2'; expected = @('S1'); description = 'move hostFloorCounter = floor.generation before ClearEnemies();'
        mutate = { param($t) $t.floors = Move-AssignmentBeforeClear $t.floors; $t } },
    [pscustomobject]@{ id = 'NC3'; expected = @('S4', 'S6', 'S8'); description = 'add enemyTemplateCache.Clear(); in ClearProjectileState'
        mutate = { param($t) $t.projectiles = Insert-InMethodBody $t.projectiles 'private\s+void\s+ClearProjectileState\s*\(' 'enemyTemplateCache.Clear();'; $t } },
    [pscustomobject]@{ id = 'NC4'; expected = @('S5', 'S6', 'S8'); description = 'add GoopDefinitionCache.Clear(); in ClearGoopState'
        mutate = { param($t) $t.goop = Insert-InMethodBody $t.goop 'private\s+void\s+ClearGoopState\s*\(' 'GoopDefinitionCache.Clear();'; $t } },
    [pscustomobject]@{ id = 'NC5'; expected = @('S6', 'S8'); description = 'add enemyTemplateCache.Remove("x"); in ClearProjectileState'
        mutate = { param($t) $t.projectiles = Insert-InMethodBody $t.projectiles 'private\s+void\s+ClearProjectileState\s*\(' 'enemyTemplateCache.Remove("x");'; $t } }
)
foreach ($spec in $ncSpecs) {
    $mutated = $tests.Clone()
    $mutated = & $spec.mutate $mutated
    $mutDir = Join-Path $Out ('mutations/' + $spec.id + '/src')
    New-Item -ItemType Directory -Force -Path $mutDir | Out-Null
    Copy-MutationSources -Dir $mutDir -Texts $mutated
    $entry = [ordered]@{ id = $spec.id; expected = @($spec.expected); description = $spec.description }
    try {
        $assertions = Invoke-Assertions -Texts $mutated -SrcRoot $mutDir
        $failed = @($assertions | Where-Object { $_.status -eq 'FAIL' } | ForEach-Object { $_.id })
        $caught = @($spec.expected | Where-Object { $failed -notcontains $_ }).Count -eq 0
        $entry.detected = $failed
        $entry.caught = $caught
        $entry.detail = "detected=[$($failed -join ',')] expected=[$($spec.expected -join ',')]"
    } catch {
        $entry.detected = @()
        $entry.caught = $false
        $entry.detail = 'mutation-error: ' + $_.Exception.Message
    }
    $negativeControls += [pscustomobject]$entry
}

$positive = @($baselineAssertions | Where-Object { $_.status -ne 'PASS' }).Count -eq 0
$allCaught = @($negativeControls | Where-Object { -not $_.caught }).Count -eq 0
$verdict = if ($srcDiff.Length -ne 0) { 'FAIL_ENV' } elseif ($positive -and $allCaught) { 'PASS' } else { 'FAIL' }
$stopwatch.Stop()

$result = [ordered]@{
    schema = 1
    ticket = 274
    lane = '274-a1'
    mode = 'floor-resource-retention-static'
    generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    worktreeRoot = $Root
    head = $head
    srcDiffStatus = $srcDiff
    script = [ordered]@{ path = 'tests/test_floor_resource_retention.ps1'; bytes = (Get-Item -LiteralPath $PSCommandPath).Length; sha256 = $scriptSha }
    inputs = $inputs
    frozenTables = [ordered]@{ projectiles = $frozenProjectileTables; goop = $frozenGoopTables }
    assertions = $baselineAssertions
    negativeControls = $negativeControls
    verdict = $verdict
    durationMs = [math]::Round($stopwatch.Elapsed.TotalMilliseconds, 1)
}
$jsonPath = Join-Path $Out 'result.json'
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonPath -Encoding utf8

$log = [System.Collections.Generic.List[string]]::new()
[void]$log.Add("FLOOR-RESOURCE-RETENTION STATIC GATE verdict=$verdict head=$head srcDiff=[$srcDiff]")
[void]$log.Add("out=$Out scriptSha256=$scriptSha durationMs=$($result.durationMs)")
foreach ($assertion in $baselineAssertions) {
    [void]$log.Add(("{0} {1} {2}" -f $assertion.id, $assertion.status, $assertion.detail))
}
foreach ($nc in $negativeControls) {
    [void]$log.Add(("{0} caught={1} {2}" -f $nc.id, $nc.caught, $nc.detail))
}
[void]$log.Add("positive=$positive negativeControlsCaught=$(@($negativeControls | Where-Object { $_.caught }).Count)/$($negativeControls.Count)")
$logPath = Join-Path $Out 'test.log'
$log | Set-Content -LiteralPath $logPath -Encoding utf8

Write-Output ("floor-resource-retention static gate: {0} (assertions {1}/8, negative controls {2}/5, {3} ms) -> {4}" -f
    $verdict, @($baselineAssertions | Where-Object { $_.status -eq 'PASS' }).Count,
    @($negativeControls | Where-Object { $_.caught }).Count, $result.durationMs, $Out)
if ($verdict -ne 'PASS') { exit 1 }
exit 0
