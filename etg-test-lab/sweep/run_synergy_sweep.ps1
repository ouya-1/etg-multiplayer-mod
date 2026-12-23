#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Specs = '',
    [ValidateSet('Golden12','DualWield','GunForme','Hovering','Reload','Beam','Transform','CoreMechanisms')]
    [string]$Suite = 'Golden12',
    [ValidateRange(0,99)][int]$ShardIndex = 0,
    [ValidateRange(1,100)][int]$ShardCount = 1,
    [string]$OutDir = '',
    [ValidateRange(1,3600)][int]$TimeoutSec = 180
)
$ErrorActionPreference = 'Stop'
if ($ShardIndex -ge $ShardCount) { throw "ShardIndex ($ShardIndex) must be < ShardCount ($ShardCount)." }
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$catalog = Join-Path $lab 'catalog\catalog.json'
$analyzer = Join-Path $PSScriptRoot 'analyze_synergy_sweep.py'
# Pin recipes whose real processor owner or full mandatory count is ambiguous in the catalog.
$canonicalRecipes = @{ 228 = '228:176:14'; 229 = '229:225:98'; 326 = '326:377:39'; 347 = '347:57:467:468' }
if (!$Specs) {
    if ($Suite -eq 'Golden12') {
        $Specs = '65:365:111,39:327:209,204:347:407,200:360:406,14:181:182,202:20:475,76:10:402,40:22:35,43:143:379,134:41:295,231:55:58,8:153:298'
    } else {
        $procMap = @{
            DualWield      = @('DualWieldSynergyProcessor')
            GunForme       = @('GunFormeSynergyProcessor')
            Hovering       = @('HoveringGunSynergyProcessor')
            Reload         = @('FireOnReloadSynergyProcessor')
            Beam           = @('FireSubBeamSynergyProcessor','ModifyBeamSynergyProcessor')
            Transform      = @('TransformGunSynergyProcessor')
            CoreMechanisms = @('DualWieldSynergyProcessor','GunFormeSynergyProcessor','HoveringGunSynergyProcessor','FireOnReloadSynergyProcessor','FireSubBeamSynergyProcessor','ModifyBeamSynergyProcessor')
        }
        $wanted = $procMap[$Suite]
        $catObj = Get-Content -Raw -LiteralPath $catalog | ConvertFrom-Json
        $gen = [Collections.Generic.List[string]]::new()
        $usedIdx = [Collections.Generic.HashSet[int]]::new()
        foreach ($s in $catObj.synergies) {
            if ($s.activationStatus -eq 'INACTIVE') { continue }
            $hit = $false
            foreach ($p in $s.linkedProcessorTypes) { if ($wanted -contains $p) { $hit = $true; break } }
            if (!$hit) { continue }
            $reqG = @($s.mandatoryGunIds); $reqI = @($s.mandatoryItemIds)
            $optG = @($s.optionalGunIds);  $optI = @($s.optionalItemIds)
            $pair = $null
            if ($reqG.Count -eq 2 -and $reqI.Count -eq 0) { $pair = @($reqG[0], $reqG[1]) }
            elseif ($reqG.Count -eq 1 -and $reqI.Count -eq 1) { $pair = @($reqG[0], $reqI[0]) }
            elseif ($reqG.Count -eq 1 -and $reqI.Count -eq 0 -and ($optG.Count -gt 0 -or $optI.Count -gt 0)) {
                $pickOptI = @($optI | Where-Object { $_ -ne 137 })
                $itemChoice = if ($pickOptI.Count -gt 0) { $pickOptI[0] } elseif ($optI.Count -gt 0) { $optI[0] } else { $null }
                if ($s.requiresAtLeastOneGunAndOneItem -and $null -ne $itemChoice) {
                    $pair = @($reqG[0], $itemChoice)
                } elseif ($optG.Count -gt 0) {
                    $pair = @($reqG[0], $optG[0])
                } else {
                    $pair = @($reqG[0], $itemChoice)
                }
            }
            elseif ($reqG.Count -eq 0 -and $reqI.Count -eq 1 -and $optG.Count -gt 0) { $pair = @($optG[0], $reqI[0]) }
            $idx = [int]$s.index
            if ($canonicalRecipes.ContainsKey($idx)) {
                if ($usedIdx.Add($idx)) { $gen.Add($canonicalRecipes[$idx]) }
                continue
            }
            if ($null -eq $pair -or $pair[0] -eq $pair[1]) { continue }
            $owners = @($s.linkedGunProcessorOwners)
            if ($owners.Count -gt 0 -and ($owners -notcontains $pair[0]) -and ($owners -contains $pair[1])) {
                $pair = @($pair[1], $pair[0])
            }
            if ($usedIdx.Add([int]$s.index)) { $gen.Add("$($s.index):$($pair[0]):$($pair[1])") }
        }
        $sliced = [Collections.Generic.List[string]]::new()
        for ($i = 0; $i -lt $gen.Count; $i++) {
            if (($i % $ShardCount) -eq $ShardIndex) { $sliced.Add($gen[$i]) }
        }
        if ($sliced.Count -eq 0) { throw "No specs selected for Suite=$Suite Shard=$ShardIndex/$ShardCount" }
        $Specs = $sliced -join ','
    }
}
$seen = [Collections.Generic.HashSet[int]]::new()
$specsArray = @(foreach ($s in $Specs.Split(',')) {
    $s = $s.Trim()
    if ($s -cne '347:57:467:468' -and $s -cnotmatch '\A(0|[1-9][0-9]*):(0|[1-9][0-9]*):(0|[1-9][0-9]*)\z') {
        throw "Invalid spec: $s"
    }
    $a = [int[]]$s.Split(':')
    # The gun driver casts the first ID to Gun. This pair has NO primary gun.
    if ($a[0] -eq 64) {
        Write-Output '{"status":"YELLOW","reason":"UNCOVERED: #64 requires passive pair #287+#352; no gun driver"}'
        exit 2
    }
    if ($canonicalRecipes.ContainsKey($a[0]) -and $s -cne $canonicalRecipes[$a[0]]) {
        throw "Use canonical recipe $($canonicalRecipes[$a[0]]) instead of $s"
    }
    if (!$seen.Add($a[0]) -or @($a[1..($a.Length-1)] | Select-Object -Unique).Count -ne $a.Length - 1) { throw "Invalid/duplicate: $s" }
    $s
})
$Specs = $specsArray -join ','
if (!$OutDir) {
    $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_synergy_sweep')
}
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of lab\runs.' }
$sets = @((Get-Command $launcher).Parameters['Scenario'].Attributes |
    Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] })
if (!$sets.Count -or $sets[0].ValidValues -notcontains 'synergy_sweep') {
    throw 'Integrate synergy_sweep into run_e2e_duo.ps1 first.'
}
foreach ($f in @($catalog, $analyzer)) {
    if (!(Test-Path -LiteralPath $f -PathType Leaf)) { throw "Missing $f" }
}
$python = (Get-Command python -CommandType Application).Source
$old = $env:ETG_LAB_SYNERGY_SPECS
try {
    $env:ETG_LAB_SYNERGY_SPECS = $Specs
    & pwsh -NoProfile -File $launcher -Scenario synergy_sweep -Mode headless -OutDir $OutDir -SkipCompare -TimeoutSec $TimeoutSec
    $launchCode = $LASTEXITCODE
} finally {
    $env:ETG_LAB_SYNERGY_SPECS = $old
}
$meta = Join-Path $OutDir 'run.json'
if (!(Test-Path -LiteralPath $meta -PathType Leaf)) {
    Write-Output '{"status":"YELLOW","error":"missing run.json"}'
    Write-Output 'RESIDUAL_ETG=UNKNOWN'
    exit 2
}
$m = Get-Content -Raw -LiteralPath $meta | ConvertFrom-Json
$manifest = @{ specs = $Specs; launcherExit = $launchCode } | ConvertTo-Json
$path = Join-Path $OutDir 'synergy_specs.json'
$stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes($manifest)
    $stream.Write($bytes, 0, $bytes.Length)
} finally { $stream.Dispose() }
& $python -I -S -B $analyzer --run-dir $OutDir --catalog $catalog
$code = $LASTEXITCODE
Write-Output ("OUT_DIR=" + $OutDir)
Write-Output ("RESIDUAL_ETG=" + ($m.residualEtgCount ?? 'UNKNOWN'))
exit $code
