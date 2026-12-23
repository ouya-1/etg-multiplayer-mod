param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r1-inputs-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$destination = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $destination) { throw "Archive already exists: $destination" }
$null = New-Item -ItemType Directory -Path $destination
$rows = New-Object 'System.Collections.Generic.List[object]'
function Archive-Input([string]$Path, [string]$Relative, [string]$Kind) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return }
    $target = Join-Path $destination $Relative
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $Path -Destination $target
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    if ($hash -ne (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash) {
        throw "Archive copy mismatch: $Path"
    }
    $rows.Add([pscustomobject]@{ Kind=$Kind; Path=[IO.Path]::GetFullPath($Path); Archive=$Relative; SHA256=$hash })
}
. (Join-Path $PSScriptRoot 'test_input_index.ps1')
foreach ($file in Get-EtgmSourceFile (Join-Path $project 'src')) {
    Archive-Input $file.FullName ([IO.Path]::GetRelativePath($project, $file.FullName)) 'src'
}
# Only C# sources recurse; keep the original top-level script and test filters.
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.ps1') {
    Archive-Input $file.FullName "src\$($file.Name)" 'src'
}
foreach ($folder in @('etg-test-lab\probes', 'etg-test-lab\support', 'tools')) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project $folder) -File) {
        if ($file.Extension -in @('.cs', '.ps1')) {
            Archive-Input $file.FullName "$folder\$($file.Name)" $folder
        }
    }
}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'etg-test-lab\fixtures\assets') -File -Recurse) {
    Archive-Input $file.FullName $file.FullName.Substring($project.Length + 1) 'test-asset'
}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'etg-test-lab\fixtures\templates') -File) {
    Archive-Input $file.FullName $file.FullName.Substring($project.Length + 1) 'authoring-template'
}
Archive-Input (Join-Path $project 'etg-test-lab\probes\r1-fixture-sources.txt') 'etg-test-lab\probes\r1-fixture-sources.txt' 'test-compile-list'
foreach ($relative in @(
    'PROGRESS.md', 'PROJECT_STATUS.md',
    'docs\currency-enemy-goop-implementation-plan-2026-09-12.md',
    'docs\next-round-implementation-plan-2026-09-13.md',
    'docs\r1-test-dungeon-design-2026-09-13.md',
    'docs\r1-test-authoring.md', 'docs\r1-delivery-2026-09-13.md',
    'docs\r1-runner-safety-2026-09-13.md', 'docs\continue-after-r1-prompt-2026-09-13.md',
    'build\b10-round-summary.txt', 'build\manifests\round-manifest-20260913-002403.csv',
    'build\EtgMultiplayerMod.dll', 'build\EtgFourPlayerScenario.dll',
    'build\smoke-latest.log', 'build\plan-b0-counterexamples-20260912.log'
)) { Archive-Input (Join-Path $project $relative) $relative 'baseline' }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\plugins') -File -Filter '*.dll') {
    Archive-Input $file.FullName "installed\plugins\$($file.Name)" 'installed-plugin'
}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\config') -File) {
    Archive-Input $file.FullName "installed\config\$($file.Name)" 'installed-config'
}
$save = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
foreach ($file in Get-ChildItem -LiteralPath $save -File -Filter 'Slot*') {
    Archive-Input $file.FullName "formal-save\$($file.Name)" 'formal-save'
}
$rows | Export-Csv -LiteralPath (Join-Path $destination 'input-hashes.csv') -NoTypeInformation -Encoding UTF8
$baseline = Import-Csv -LiteralPath (Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv')
$comparison = foreach ($row in $baseline) {
    $path = Join-Path $game $row.RelativePath
    $hash = if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { 'MISSING' }
    [pscustomobject]@{ Kind=$row.Kind; Path=$row.RelativePath; Expected=$row.SHA256; Actual=$hash; Match=($hash -eq $row.SHA256) }
}
$comparison | Export-Csv -LiteralPath (Join-Path $destination 'baseline-comparison.csv') -NoTypeInformation -Encoding UTF8
@(Get-CimInstance Win32_Process -Filter "Name='EtG.exe'" |
    Select-Object ProcessId,CreationDate,ExecutablePath,CommandLine) |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $destination 'existing-processes.json') -Encoding UTF8
Write-Output "R1_INPUT_ARCHIVE $destination"
Write-Output "INPUTS $($rows.Count) MISMATCHES $(@($comparison | Where-Object { -not $_.Match }).Count)"
