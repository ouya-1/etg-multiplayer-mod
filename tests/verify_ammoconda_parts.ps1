param([Parameter(Mandatory = $true)][string]$Run)
$ErrorActionPreference = 'Stop'
$roles = @('A', 'B', 'C', 'D')
$rows = @{}
$last = @{}
foreach ($role in $roles) {
    $path = Join-Path $Run "$role\ammoconda-parts.tsv"
    if (-not (Test-Path -LiteralPath $path)) { throw "AMMOCONDA-PARTS missing evidence on $role" }
    $rows[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")
    $last[$role] = @{}
    foreach ($row in $rows[$role]) {
        if ($row.phase -eq 'stable') { $last[$role][$row.part] = $row }
    }
    if ($last[$role].Count -lt 2) { throw "AMMOCONDA-PARTS incomplete stable body on $role" }
    $arena = Import-Csv -LiteralPath (Join-Path $Run "$role\bosscase-arena.tsv") -Delimiter "`t"
    if ($arena.case -ne 'ammoconda' -or $arena.roomMatch -ne '1' -or $arena.inRoom -ne '1' -or
        $arena.introSeen -ne '1' -or $arena.boardings -ne '1') {
        throw "AMMOCONDA-PARTS $role did not enter the native Ammoconda arena"
    }
}
$source = @{}
$motion = @($rows['A'] | Where-Object { $_.phase -eq 'motion' })
foreach ($row in $rows['A']) { $source["$($row.sequence):$($row.part)"] = $row }
if (@($motion.sequence | Sort-Object -Unique).Count -lt 200) {
    throw 'AMMOCONDA-PARTS fewer than 200 authority motion samples'
}
$xRange = $motion | Measure-Object -Property x -Minimum -Maximum
$yRange = $motion | Measure-Object -Property y -Minimum -Maximum
if ([Math]::Max(($xRange.Maximum - $xRange.Minimum), ($yRange.Maximum - $yRange.Minimum)) -lt 4) {
    throw 'AMMOCONDA-PARTS body did not move across at least four world units'
}
$summary = @()
foreach ($role in @('B', 'C', 'D')) {
    if ($last[$role].Count -ne $last['A'].Count) { throw "AMMOCONDA-PARTS $role has a different segment count" }
    $maxPosition = 0.0
    foreach ($part in $last['A'].Keys) {
        $expected = $last['A'][$part]
        $actual = $last[$role][$part]
        if ($null -eq $actual) { throw "AMMOCONDA-PARTS $role is missing part $part" }
        $distance = [Math]::Sqrt([Math]::Pow(([double]$actual.x - [double]$expected.x), 2) +
            [Math]::Pow(([double]$actual.y - [double]$expected.y), 2))
        $maxPosition = [Math]::Max($maxPosition, $distance)
        if ($distance -gt 0.0625) { throw "AMMOCONDA-PARTS $role part=$part stable position error=$distance exceeds one native pixel" }
        foreach ($field in @('sprite', 'visible', 'flipX', 'flipY')) {
            if ($actual.$field -ne $expected.$field) { throw "AMMOCONDA-PARTS $role part=$part differs in $field" }
        }
        foreach ($field in @('angle', 'sx', 'sy', 'height')) {
            if ([Math]::Abs([double]$actual.$field - [double]$expected.$field) -gt 0.01) {
                throw "AMMOCONDA-PARTS $role part=$part differs in $field"
            }
        }
    }
    $errors = New-Object System.Collections.Generic.List[double]
    foreach ($row in $rows[$role]) {
        if ($row.phase -ne 'motion') { continue }
        $expected = $source["$($row.sequence):$($row.part)"]
        if ($null -eq $expected) { continue }
        $distance = [Math]::Sqrt([Math]::Pow(([double]$row.dx - [double]$expected.dx), 2) +
            [Math]::Pow(([double]$row.dy - [double]$expected.dy), 2))
        $errors.Add($distance)
        foreach ($field in @('sprite', 'visible', 'flipX', 'flipY')) {
            if ($row.$field -ne $expected.$field) {
                throw "AMMOCONDA-PARTS $role frame=$($row.sequence) part=$($row.part) differs in $field"
            }
        }
        foreach ($field in @('angle', 'sx', 'sy', 'height')) {
            if ([Math]::Abs([double]$row.$field - [double]$expected.$field) -gt 0.01) {
                throw "AMMOCONDA-PARTS $role frame=$($row.sequence) part=$($row.part) differs in $field"
            }
        }
    }
    if ($errors.Count -lt 500) { throw "AMMOCONDA-PARTS $role has too few matching motion records ($($errors.Count))" }
    $errors.Sort()
    $p95 = $errors[[int][Math]::Ceiling($errors.Count * 0.95) - 1]
    $max = $errors[$errors.Count - 1]
    # The body pose shares the head's world interpolation, with no per-part lag.
    if ($max -gt 0.0625) {
        throw "AMMOCONDA-PARTS $role relative-motion error too large: p95=$p95 max=$max"
    }
    $summary += [pscustomobject]@{
        role = $role; parts = $last[$role].Count; samples = $errors.Count
        stableMaxError = $maxPosition; motionP95Error = $p95; motionMaxError = $max
    }
}
$summary | Export-Csv -LiteralPath (Join-Path $Run 'ammoconda-parts-summary.csv') -NoTypeInformation
$summary | Format-Table -AutoSize | Out-String | Write-Output
Write-Output 'AMMOCONDA-PARTS PASS native arena, moving animation frames, stable world-space segment poses'
