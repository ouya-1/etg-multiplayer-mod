# Boss route-plan validation and static fixture compliance (tests-only, no game launch).
# dot-sourced by run_real_play_probe.ps1 and by test_boss_route_plan.ps1.
Set-StrictMode -Version 2.0

function Test-BossJsonEqual {
    param($Left, $Right)
    if ($null -eq $Left -or $null -eq $Right) { return ($null -eq $Left -and $null -eq $Right) }
    if ($Left -is [System.Collections.IEnumerable] -and $Left -isnot [string]) {
        if ($Right -isnot [System.Collections.IEnumerable] -or $Right -is [string]) { return $false }
        $a = @($Left); $b = @($Right)
        if ($a.Count -ne $b.Count) { return $false }
        for ($i = 0; $i -lt $a.Count; $i++) {
            if (-not (Test-BossJsonEqual $a[$i] $b[$i])) { return $false }
        }
        return $true
    }
    if ($Left -is [pscustomobject]) {
        if ($Right -isnot [pscustomobject]) { return $false }
        $ln = @($Left.PSObject.Properties.Name | Sort-Object)
        $rn = @($Right.PSObject.Properties.Name | Sort-Object)
        if (($ln -join [char]0) -cne ($rn -join [char]0)) { return $false }
        foreach ($name in $ln) {
            if (-not (Test-BossJsonEqual $Left.$name $Right.$name)) { return $false }
        }
        return $true
    }
    return ([string]$Left -ceq [string]$Right)
}

function Get-BossJsonObject {
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Code)
    try { return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json) }
    catch { throw ("INVALID(route-plan-invalid:$Code)") }
}

function Get-BossRouteCodeLines {
    param([Parameter(Mandatory)][string]$Text)
    $lines = $Text -split "\r?\n"
    $inBlock = $false
    $result = [Collections.Generic.List[string]]::new()
    foreach ($line in $lines) {
        $out = [Text.StringBuilder]::new()
        $i = 0
        $inString = $false
        $escaped = $false
        while ($i -lt $line.Length) {
            $ch = $line[$i]
            if ($inBlock) {
                if ($ch -eq '*' -and $i + 1 -lt $line.Length -and $line[$i + 1] -eq '/') {
                    $inBlock = $false; $i += 2; continue
                }
                $i++; continue
            }
            if ($inString) {
                $out.Append($ch) | Out-Null
                if ($escaped) { $escaped = $false }
                elseif ($ch -eq '\') { $escaped = $true }
                elseif ($ch -eq '"') { $inString = $false }
                $i++; continue
            }
            if ($ch -eq '"') { $inString = $true; $out.Append($ch) | Out-Null; $i++; continue }
            if ($ch -eq '/' -and $i + 1 -lt $line.Length -and $line[$i + 1] -eq '/') { break }
            if ($ch -eq '/' -and $i + 1 -lt $line.Length -and $line[$i + 1] -eq '*') { $inBlock = $true; $i += 2; continue }
            $out.Append($ch) | Out-Null
            $i++
        }
        $result.Add($out.ToString())
    }
    return $result
}

function Get-BossDriverScan {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string[]]$DriverFiles
    )
    $patterns = @(
        @{ name = 'AIActor.Spawn'; regex = 'AIActor\s*\.\s*Spawn\s*\(' },
        @{ name = 'WarpToPoint'; regex = '\.\s*WarpToPoint\s*\(' },
        @{ name = 'Teleport'; regex = '(?<!Teleport)Teleport(?!CoopPlayers)\s*\(' }
    )
    $hits = [Collections.Generic.List[object]]::new()
    $checked = [Collections.Generic.List[object]]::new()
    foreach ($relative in @($DriverFiles)) {
        if ([string]::IsNullOrWhiteSpace($relative)) { throw 'INVALID(route-plan-invalid:driverFiles)' }
        $full = [IO.Path]::GetFullPath((Join-Path $RepoRoot $relative))
        if (-not $full.StartsWith([IO.Path]::GetFullPath($RepoRoot), [StringComparison]::OrdinalIgnoreCase)) {
            throw 'INVALID(route-plan-invalid:driverFiles)'
        }
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw 'INVALID(route-plan-invalid:driverFiles)' }
        $text = [IO.File]::ReadAllText($full)
        $codeLines = @(Get-BossRouteCodeLines -Text $text)
        $checked.Add([ordered]@{ path = $relative; lines = $codeLines.Count })
        for ($i = 0; $i -lt $codeLines.Count; $i++) {
            foreach ($pattern in $patterns) {
                if ([regex]::IsMatch($codeLines[$i], $pattern.regex)) {
                    $hits.Add([ordered]@{ file = $relative; line = ($i + 1); pattern = $pattern.name; text = $codeLines[$i].Trim() })
                }
            }
        }
    }
    return [pscustomobject]@{ checked = @($checked); hits = @($hits); clean = (@($hits).Count -eq 0) }
}

function Test-BossRoutePlanShape {
    param([Parameter(Mandatory)]$Route, [Parameter(Mandatory)][string]$TestId, [Parameter(Mandatory)][string]$BossGuid)
    if ($null -eq $Route) { throw 'INVALID(route-plan-invalid:route)' }
    if ([int]$Route.schema -ne 1) { throw 'INVALID(route-plan-invalid:schema)' }
    if ([string]$Route.id -cne $TestId) { throw 'INVALID(route-plan-invalid:id)' }
    $routeKind = [string]$Route.kind
    if ($routeKind -notin @('elevator-direct','elevator-then-chained','crest-door-secret-floor','past-scene')) { throw 'INVALID(route-plan-invalid:kind)' }
    $pastScene = $routeKind -eq 'past-scene'
    # #110: Past scenes are a family, not only Gunon's fs_bullet. The authoritative list is the
    # product's own PastSceneNames (src/World/EtgMultiplayerFloors.cs:101-102). Keeping the literal
    # fs_bullet here made every other Past-scene boss ticket unrunnable at the route gate.
    $pastScenes = @('fs_convict','fs_pilot','fs_guide','fs_soldier','fs_robot','fs_bullet','fs_coop')
    if ($pastScene -and $Route.PSObject.Properties['scene'] -and [string]$Route.scene -cnotin $pastScenes) { throw ('INVALID(route-plan-invalid:scene) scene=' + [string]$Route.scene) }
    if ($null -eq $Route.steps -or @($Route.steps).Count -lt 1) { throw 'INVALID(route-plan-invalid:steps)' }
    $validKinds = @('elevator','door','gate','level-load','boss-door','chest','portal','past-scene')
    $steps = @($Route.steps)
    for ($i = 0; $i -lt $steps.Count; $i++) {
        $step = $steps[$i]
        if ([int]$step.index -ne $i) { throw 'INVALID(route-plan-invalid:steps)' }
        if ([string]$step.kind -notin $validKinds) { throw 'INVALID(route-plan-invalid:stepKind)' }
        if ($null -eq $step.expect) { throw 'INVALID(route-plan-invalid:stepExpect)' }
        $hasFloor = $null -ne $step.expect.PSObject.Properties['floor']
        $hasTileset = $null -ne $step.expect.PSObject.Properties['tileset']
        $hasScene = $null -ne $step.expect.PSObject.Properties['scene']
        if (-not $hasFloor -and -not $hasTileset -and -not ($pastScene -and $hasScene) -and -not ($pastScene -and [string]$step.kind -eq 'boss-door')) { throw 'INVALID(route-plan-invalid:stepExpect)' }
        if ($hasFloor -and ([int]$step.expect.floor -lt 1 -or [int]$step.expect.floor -gt 8)) { throw 'INVALID(route-plan-invalid:stepFloor)' }
        if ($hasScene -and [string]$step.expect.scene -cnotin $pastScenes) { throw ('INVALID(route-plan-invalid:scene) scene=' + [string]$step.expect.scene) }
        if ($hasTileset -and [string]::IsNullOrWhiteSpace([string]$step.expect.tileset)) { throw 'INVALID(route-plan-invalid:targetTileset)' }
        $allow = $step.PSObject.Properties['allowRoomClears']
        if ($null -eq $allow -or $allow.Value -isnot [bool]) { throw 'INVALID(route-plan-invalid:allowRoomClears)' }
    }
    $last = $steps[$steps.Count - 1]
    if ([string]$last.kind -cne 'boss-door') { throw 'INVALID(route-plan-invalid:lastStep)' }
    if ([int]$Route.bossDoorStep -ne $last.index) { throw 'INVALID(route-plan-invalid:bossDoorStep)' }
    if ($Route.gatherRequired -isnot [bool] -or -not $Route.gatherRequired) { throw 'INVALID(route-plan-invalid:gatherRequired)' }
    if ([int]$Route.budgetSeconds -lt 60 -or [int]$Route.budgetSeconds -gt 3600) { throw 'INVALID(route-plan-invalid:budgetSeconds)' }
    if ($Route.saveAdvance -isnot [bool]) { throw 'INVALID(route-plan-invalid:saveAdvance)' }
    if ($null -ne $last.expect.PSObject.Properties['bossGuid'] -and [string]$last.expect.bossGuid -cne $BossGuid) { throw 'INVALID(route-plan-invalid:bossGuid)' }
    $tileset = if ($null -ne $Route.PSObject.Properties['targetTileset']) { [string]$Route.targetTileset } else { '' }
    if ($routeKind -eq 'crest-door-secret-floor' -and [string]::IsNullOrWhiteSpace($tileset)) { throw 'INVALID(route-plan-invalid:targetTileset)' }
    if ($tileset) {
        $validTilesets = @('GUNGEON','CASTLEGEON','SEWERGEON','CATHEDRALGEON','MINEGEON','CATACOMBGEON','FORGEGEON','HELLGEON','SPACEGEON','PHOBOSGEON','WESTGEON','OFFICEGEON','BELLYGEON','JUNGLEGEON','FINALGEON','RATGEON')
        if ($tileset -notin $validTilesets) { throw 'INVALID(route-plan-invalid:targetTileset)' }
    }
    if ($null -ne $Route.PSObject.Properties['multiActor'] -and $Route.multiActor -isnot [bool]) { throw 'INVALID(route-plan-invalid:multiActor)' }
    if ($Route.multiActor -eq $true) {
        $guids = @($Route.bossGuids)
        if ($guids.Count -lt 1 -or [string]$guids[0] -cne $BossGuid) { throw 'INVALID(route-plan-invalid:bossGuids)' }
        if (($guids | Sort-Object -Unique).Count -ne $guids.Count) { throw 'INVALID(route-plan-invalid:bossGuids)' }
    }
    if ($null -ne $Route.PSObject.Properties['saveAdvanceFiles']) {
        foreach ($entry in @($Route.saveAdvanceFiles)) {
            if ([string]::IsNullOrWhiteSpace([string]$entry.path) -or [string]::IsNullOrWhiteSpace([string]$entry.reason)) {
                throw 'INVALID(route-plan-invalid:saveAdvanceFiles)'
            }
        }
    }
}

# Seed baselines are evidence, not a guessed generator. Every row carries
# floor:seed:saveMode -> room/dungeonSha/source; unknown combinations fail closed unless pinBossRoom.
# 现场证据：5:892748981 fresh->FusebombRoom01，unlocked->DraGunRoom01；所以 saveMode 是键的一部分。
# seed 必须按 boss 唯一，禁止复制；BK 两候选本轮均 missed，不写入本表。
$script:BossSeedRoomBaselines = @{
    '1:892756900:fresh' = [pscustomobject]@{ room='GatlingGullRoom02'; dungeonSha='14EE4E60'; saveMode='fresh'; source='build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv' }
    '2:3:fresh' = [pscustomobject]@{ room='BeholsterRoom_AG&D_04'; dungeonSha='52C6F13C'; saveMode='fresh'; source='build/generation-probe-20261025-101217-389-f9ca07/seed-room.tsv' }
    '1:892756900:unlocked' = [pscustomobject]@{ room='GatlingGullRoom05'; dungeonSha='F0596608'; saveMode='unlocked'; source='build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv' }
    '2:892748981:unlocked' = [pscustomobject]@{ room='MeduziRoom01'; dungeonSha='27659FC7'; saveMode='unlocked'; source='build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv' }
    # 正式存档口径（unlocked）：窗口用的就是这份 SlotA.save，fresh 探针的映射不能用。
    '4:7:unlocked' = [pscustomobject]@{ room='DemonWallRoom01'; dungeonSha='7F5CA19F'; saveMode='unlocked'; source='build/generation-probe-20261107-024604-875-4ba6a2/seed-room.tsv' }
    '4:17:unlocked' = [pscustomobject]@{ room='DemonWallRoom01'; dungeonSha='AD2840A2'; saveMode='unlocked'; source='build/generation-probe-20261107-024604-875-4ba6a2/seed-room.tsv' }
    '4:23:unlocked' = [pscustomobject]@{ room='DemonWallRoom01'; dungeonSha='8B1EC5E0'; saveMode='unlocked'; source='build/generation-probe-20261107-024604-875-4ba6a2/seed-room.tsv' }
    '4:10:fresh' = [pscustomobject]@{ room='HighPriestRoom01'; dungeonSha='6BFBF703'; saveMode='fresh'; source='build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv' }
    '4:10:unlocked' = [pscustomobject]@{ room='HighPriestRoom01'; dungeonSha='9C8F5B5E'; saveMode='unlocked'; source='build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv' }
    '5:861003981:fresh' = [pscustomobject]@{ room='DraGunRoom01'; dungeonSha='848BD13E'; saveMode='fresh'; source='build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv' }
    '5:892748981:fresh' = [pscustomobject]@{ room='FusebombRoom01'; dungeonSha='313D769E'; saveMode='fresh'; source='build/generation-probe-20261025-090606-810-3a02ed/seed-room.tsv' }
    '5:892748981:unlocked' = [pscustomobject]@{ room='DraGunRoom01'; dungeonSha='2EF2BB14'; saveMode='unlocked'; source='build/generation-probe-20261025-090711-467-2ae506/seed-room.tsv' }
}

function Get-BossSeedRoomBaseline {
    param([int]$Floor, [int]$Seed, [string]$Mode = '')
    if ([string]::IsNullOrWhiteSpace($Mode)) { return $null }
    $modeKey = ([string]$Floor + ':' + [string]$Seed + ':' + $Mode)
    if ($script:BossSeedRoomBaselines.ContainsKey($modeKey)) { return $script:BossSeedRoomBaselines[$modeKey] }
    return $null
}

function Get-BossRoutePlan {
    param(
        [Parameter(Mandatory)][string]$FixturePath,
        [string]$RoutePlanPath = '',
        [Parameter(Mandatory)][string]$RepoRoot
    )
    $fixture = Get-BossJsonObject -Path $FixturePath -Code 'fixture'
    $testId = [string]$fixture.testId
    $bossGuid = [string]$fixture.bossGuid
    if ([string]::IsNullOrWhiteSpace($testId) -or [string]::IsNullOrWhiteSpace($bossGuid)) { throw 'INVALID(route-plan-invalid:fixture)' }
    $seed = 0
    if ($null -ne $fixture.PSObject.Properties['seed']) {
        if (-not [int]::TryParse([string]$fixture.seed, [ref]$seed) -or $seed -lt 0 -or $seed -gt 2147483647) {
            throw 'INVALID(fixture:seed-baseline-diverged) seed=unparsable'
        }
    }
    $pinBossRoom = $false
    if ($null -ne $fixture.PSObject.Properties['pinBossRoom'] -and $fixture.pinBossRoom -eq $true) { $pinBossRoom = $true }
    $expectedRoom = ''
    $expectedRoomPattern = ''
    if ($null -ne $fixture.PSObject.Properties['expectedRoom']) {
        if ($null -ne $fixture.expectedRoom.PSObject.Properties['name']) { $expectedRoom = [string]$fixture.expectedRoom.name }
        if ($null -ne $fixture.expectedRoom.PSObject.Properties['namePattern']) { $expectedRoomPattern = [string]$fixture.expectedRoom.namePattern }
    }
    $expectedLabel = if ($expectedRoom) { $expectedRoom } else { $expectedRoomPattern + '*' }
    $expectedDungeonSha = ''
    if ($null -ne $fixture.PSObject.Properties['seedBaseline'] -and $null -ne $fixture.seedBaseline.PSObject.Properties['dungeonSha']) {
        $expectedDungeonSha = [string]$fixture.seedBaseline.dungeonSha
    }
    $roomNameAccepted = {
        param([string]$Room)
        if ([string]::IsNullOrWhiteSpace($Room)) { return $false }
        if ($expectedRoom -and $Room -ceq $expectedRoom) { return $true }
        if ($expectedRoomPattern -and $Room.StartsWith($expectedRoomPattern, [StringComparison]::Ordinal)) { return $true }
        return $false
    }
    $seedBaseline = 'unset'
    $seedRoom = $null
    # routeKind is an OPTIONAL fixture property (only the Past-scene fixtures declare it). Reading it
    # unconditionally throws "The property 'routeKind' cannot be found on this object" under strict
    # mode for every other boss fixture, so their preflight can never run.
    $pastFixture = $null -ne $fixture.PSObject.Properties['routeKind'] -and [string]$fixture.routeKind -ceq 'past-scene'
    if ($seed -gt 0 -and -not $pastFixture) {
        $saveMode = ''
        if ($null -ne $fixture.PSObject.Properties['saveMode']) { $saveMode = [string]$fixture.saveMode }
        $seedRoom = Get-BossSeedRoomBaseline -Floor ([int]$fixture.targetFloor) -Seed $seed -Mode $saveMode
        $baselineRoom = if ($null -ne $seedRoom) { [string]$seedRoom.room } else { '' }
        $matches = if ($null -ne $seedRoom) { & $roomNameAccepted $baselineRoom } else { $false }
        if ($pinBossRoom) {
            $seedBaseline = if ($null -eq $seedRoom) { 'unknown' } elseif (-not $matches) { 'diverged' } else { 'matches' }
        } else {
            if ($null -eq $seedRoom) {
                throw ('INVALID(fixture:seed-baseline-diverged) seed=' + $seed + ' floor=' + $fixture.targetFloor +
                    ' expected=' + $expectedLabel + ' baseline=unknown')
            }
            if (-not $matches) {
                throw ('INVALID(fixture:seed-baseline-diverged) seed=' + $seed + ' floor=' + $fixture.targetFloor +
                    ' expected=' + $expectedLabel + ' baseline=' + $baselineRoom)
            }
            if ($expectedDungeonSha -and [string]$seedRoom.dungeonSha -ne $expectedDungeonSha) {
                throw ('INVALID(fixture:seed-baseline-diverged) seed=' + $seed + ' floor=' + $fixture.targetFloor +
                    ' expectedSha=' + $expectedDungeonSha + ' baselineSha=' + [string]$seedRoom.dungeonSha)
            }
            $seedBaseline = 'matches'
        }
    }
    if ($pastFixture) { $seedBaseline = 'not-applicable' }
    $driverFiles = @($fixture.driverFiles)
    if ($driverFiles.Count -eq 0) { throw 'INVALID(route-plan-invalid:driverFiles)' }
    $scan = Get-BossDriverScan -RepoRoot $RepoRoot -DriverFiles $driverFiles
    if (-not $scan.clean) {
        $first = $scan.hits[0]
        throw ("INVALID(fixture-noncompliant:direct-spawn) file=" + $first.file + " line=" + $first.line + " pattern=" + $first.pattern)
    }
    $routeProperty = $fixture.PSObject.Properties['route']
    $route = if ($null -ne $routeProperty) { $routeProperty.Value } else { $null }
    $legacy = ($null -eq $route)
    $fixtureTileset = if ($null -ne $route -and $null -ne $route.PSObject.Properties['targetTileset']) { [string]$route.targetTileset } else { '' }
    if (([int]$fixture.targetFloor -lt 1 -or [int]$fixture.targetFloor -gt 8) -and [string]::IsNullOrWhiteSpace($fixtureTileset) -and -not $pastFixture) {
        throw 'INVALID(route-plan-invalid:targetFloor)'
    }
    if ($legacy -and $RoutePlanPath) { throw 'INVALID(route-plan-invalid:routePlan)' }
    $required = $false
    if (-not $legacy) {
        Test-BossRoutePlanShape -Route $route -TestId $testId -BossGuid $bossGuid
        $steps = @($route.steps)
        $tileset = if ($null -ne $route.PSObject.Properties['targetTileset']) { [string]$route.targetTileset } else { '' }
        $required = ([int]$fixture.targetFloor -gt 5) -or ($steps.Count -gt 1) -or (-not [string]::IsNullOrWhiteSpace($tileset))
    }
    if ($required -and -not $RoutePlanPath) { throw 'INVALID(route-plan-missing)' }
    # R18：seedBaseline 取值域固定为 unset|unknown|diverged|matches，禁止塞 pin（pin 走 bossRoomSource）。
    # 声明值只在「算不出来（unknown）」时生效，且必须落在取值域内，否则红。
    $seedBaselineSource = if ($pinBossRoom) { 'computed' } else { 'computed' }
    $declaredSeedBaseline = ''
    if ($null -ne $route -and $null -ne $route.PSObject.Properties['seedBaseline']) {
        $declaredSeedBaseline = [string]$route.seedBaseline
        if ((@('unset','unknown','diverged','matches') -notcontains $declaredSeedBaseline) -and -not ($pastFixture -and $declaredSeedBaseline -eq 'not-applicable')) {
            throw ('INVALID(fixture:seed-baseline-vocabulary) value=' + $declaredSeedBaseline + ' allowed=unset|unknown|diverged|matches')
        }
        if ($seedBaseline -eq 'unknown') {
            $seedBaseline = $declaredSeedBaseline
            $seedBaselineSource = 'route.json'
        }
    }
    # 2026-11-01 revision: route-plan SHA receipts are retired. The plan file is still parsed and
    # compared by content; RoutePlanSha256 stays null for caller signature compatibility.
    if ($RoutePlanPath) {
        $plan = Get-BossJsonObject -Path $RoutePlanPath -Code 'routePlan'
        if (-not (Test-BossJsonEqual $route $plan)) { throw 'INVALID(route-plan-invalid:routePlan)' }
    }
    return [pscustomobject]@{
        Legacy = $legacy
        Required = $required
        Route = $route
        RoutePlanSha256 = $null
        DriverFiles = $driverFiles
        DriverScan = $scan
        FixturePath = $FixturePath
        Fixture = $fixture
        Seed = $seed
        PinBossRoom = $pinBossRoom
        SeedBaseline = $seedBaseline
        SeedBaselineSource = $seedBaselineSource
        SeedRoom = $seedRoom
    }
}

function Write-BossFixtureCompliance {
    param([Parameter(Mandatory)]$Plan, [Parameter(Mandatory)][string]$Path)
    $payload = [ordered]@{
        schema = 1
        testId = [string]$Plan.Fixture.testId
        routePlanSha256 = $Plan.RoutePlanSha256
        seed = [int]$Plan.Seed
        pinBossRoom = [bool]$Plan.PinBossRoom
        seedBaseline = [string]$Plan.SeedBaseline
        seedBaselineSource = [string]$Plan.SeedBaselineSource
        seedRoom = $Plan.SeedRoom
        driverFiles = @($Plan.DriverScan.checked)
        hits = @($Plan.DriverScan.hits)
        clean = [bool]$Plan.DriverScan.clean
    }
    $payload | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Path -Encoding UTF8
}

# Metadata-only snapshot (path/length/LastWriteTimeUtc). No content hash is computed or compared;
# a difference in these values is metadata drift, not proof that file contents changed.
function Get-BossSaveSnapshot {
    param([Parameter(Mandatory)][string]$Directory)
    if (-not (Test-Path -LiteralPath $Directory -PathType Container)) { return @() }
    $rows = [Collections.Generic.List[object]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Recurse -File -Force | Where-Object {
        $_.Name -like 'Slot*' -or $_.Name -like 'meta*'
    }) {
        $relative = $file.FullName.Substring($Directory.Length).TrimStart('\','/')
        $rows.Add([ordered]@{
            path = $relative
            bytes = $file.Length
            modifiedUtc = $file.LastWriteTimeUtc.ToString('o')
        })
    }
    return @($rows | Sort-Object path)
}

function Backup-BossSaveFiles {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$Destination, [Parameter(Mandatory)][string]$RunRoot)
    $null = New-Item -ItemType Directory -Path $Destination -Force
    $before = @(Get-BossSaveSnapshot -Directory $Directory)
    foreach ($row in $before) {
        $target = Join-Path $Destination $row.path
        $parent = Split-Path -Parent $target
        if ($parent) { $null = New-Item -ItemType Directory -Path $parent -Force }
        Copy-Item -LiteralPath (Join-Path $Directory $row.path) -Destination $target -Force
    }
    $manifest = [ordered]@{
        schema = 1
        source = $Directory
        destination = $Destination
        capturedAt = (Get-Date).ToString('o')
        files = @($before)
    }
    $manifestPath = Join-Path $RunRoot 'save-backup.json'
    $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    return $manifest
}

function Get-BossSaveMetadata {
    param($Row)
    if ($null -eq $Row) { return $null }
    return [ordered]@{ bytes = [int64]$Row.bytes; modifiedUtc = [string]$Row.modifiedUtc }
}

function Test-BossSaveMetadataEqual {
    param($Left, $Right)
    if ($null -eq $Left -or $null -eq $Right) { return ($null -eq $Left -and $null -eq $Right) }
    return ([int64]$Left.bytes -eq [int64]$Right.bytes) -and ([string]$Left.modifiedUtc -ceq [string]$Right.modifiedUtc)
}

# Metadata-only compare (length + LastWriteTimeUtc). A 'changed' row means these metadata values
# differ; it does not claim file contents are identical or different.
function Get-BossSaveAdvanceDiff {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)]$Manifest)
    $before = @{}
    foreach ($row in @($Manifest.files)) { $before[[string]$row.path] = $row }
    $after = @{}
    foreach ($row in @(Get-BossSaveSnapshot -Directory $Directory)) { $after[[string]$row.path] = $row }
    $diff = [Collections.Generic.List[object]]::new()
    foreach ($path in @($after.Keys | Sort-Object)) {
        if (-not $before.ContainsKey($path)) {
            $diff.Add([ordered]@{ path = $path; state = 'added'; before = $null; after = (Get-BossSaveMetadata $after[$path]) })
        }
        elseif (-not (Test-BossSaveMetadataEqual $before[$path] $after[$path])) {
            $diff.Add([ordered]@{ path = $path; state = 'changed'; before = (Get-BossSaveMetadata $before[$path]); after = (Get-BossSaveMetadata $after[$path]) })
        }
    }
    foreach ($path in @($before.Keys | Sort-Object)) {
        if (-not $after.ContainsKey($path)) {
            $diff.Add([ordered]@{ path = $path; state = 'removed'; before = (Get-BossSaveMetadata $before[$path]); after = $null })
        }
    }
    return @($diff)
}

function Get-BossExpectValue {
    param($Expect, [string]$Name)
    if ($null -eq $Expect) { return $null }
    if ($Expect -is [Collections.IDictionary]) {
        if ($Expect.Contains($Name)) { return $Expect[$Name] }
        return $null
    }
    $property = $Expect.PSObject.Properties[$Name]
    if ($null -ne $property) { return $property.Value }
    return $null
}

function Get-BossRouteReceiptProblem {
    param([Parameter(Mandatory)][string]$Role, [Parameter(Mandatory)]$Route, [Parameter(Mandatory)][object[]]$Rows)
    $steps = @($Route.steps)
    foreach ($step in $steps) {
        $row = $null
        foreach ($candidate in @($Rows)) {
            if ([int]$candidate.index -eq [int]$step.index -and [string]$candidate.role -ceq $Role) { $row = $candidate; break }
        }
        if ($null -eq $row) { return 'INVALID(route-step:' + [int]$step.index + ':missing-' + $Role + ')' }
        $expectedFloor = Get-BossExpectValue $step.expect 'floor'
        if ($null -ne $expectedFloor -and [int]$row.floor -ne [int]$expectedFloor) {
            return 'INVALID(route-step:' + [int]$step.index + ':floor-mismatch)'
        }
        $expectedTileset = Get-BossExpectValue $step.expect 'tileset'
        if ($null -ne $expectedTileset -and [string]$row.tileset -cne [string]$expectedTileset) {
            return 'INVALID(route-step:' + [int]$step.index + ':tileset-mismatch)'
        }
        $expectedRoom = Get-BossExpectValue $step.expect 'roomName'
        if ($null -ne $expectedRoom -and [string]$row.roomName -cne [string]$expectedRoom) {
            return 'INVALID(route-step:' + [int]$step.index + ':room-mismatch)'
        }
        $precondition = Get-BossExpectValue $row 'preconditionUnmet'
        if (-not [string]::IsNullOrWhiteSpace([string]$precondition)) {
            return 'INVALID(route-step:' + [int]$step.index + ':precondition-unmet:' + [string]$precondition + ')'
        }
    }
    $door = $null
    foreach ($candidate in @($Rows)) {
        if ([string]$candidate.role -ceq $Role -and [int]$candidate.index -eq [int]$Route.bossDoorStep) { $door = $candidate; break }
    }
    if ($null -eq $door -or [string]$door.kind -cne 'boss-door') { return 'INVALID(route-bossdoor-missing)' }
    if ($door.gather -ne $true) { return 'INVALID(route-gather-missing:' + $Role + ')' }
    if ($null -ne $door.PSObject.Properties['died'] -and $door.died -eq $true) {
        return 'INVALID(route-step:' + [int]$door.index + ':player-died)'
    }
    return ''
}

function Get-BossSaveAdvanceProblem {
    param([Parameter(Mandatory)][object[]]$Diff, [Parameter(Mandatory)][hashtable]$Allowed)
    foreach ($row in $Diff) {
        if (-not $Allowed.ContainsKey([string]$row.path)) { return 'INVALID(save-drift:' + [string]$row.path + ')' }
    }
    return ''
}
