param([Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath((Join-Path $project $Out))
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path (Join-Path $Out 'before-src')
$owned = @('EtgMultiplayerFloors.cs','EtgMultiplayerBossRushFloors.cs','EtgMultiplayerFloorTransitionTrace.cs','BossRushRoutes.cs')
foreach ($name in $owned) {
    Copy-Item -LiteralPath (Join-Path $project ('src/' + $name)) -Destination (Join-Path $Out ('before-src/' + $name))
}
Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object {
    [ordered]@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'before-source-hashes.json') -Encoding utf8NoBOM
$audit = Join-Path $project 'local/sync-audit-20261009-000500'
$m = Get-Content -LiteralPath (Join-Path $audit 'mechanisms.json') -Raw | ConvertFrom-Json
$m.groups | Select-Object id,name,priority | Format-Table -AutoSize
$g = $m.groups | Where-Object { $_.id -eq 'floor-readiness' }
$g | Select-Object * -ExcludeProperty candidatePopulation | ConvertTo-Json -Depth 16 |
    Tee-Object -FilePath (Join-Path $Out 'audit-floor-mechanism.json')
foreach ($name in @('audit-validation.json','test-plan.json','timing-budget.json')) {
    $j = Get-Content -LiteralPath (Join-Path $audit $name) -Raw | ConvertFrom-Json
    Write-Output ($name + ' properties: ' + ($j.PSObject.Properties.Name -join ','))
}
foreach ($name in @('findings.jsonl','reviewed-coverage.jsonl')) {
    Get-Content -LiteralPath (Join-Path $audit $name) | ForEach-Object {
        if ($_ -match 'floor-descriptor|floor-readiness|floors_routes') { $_ }
    } | Tee-Object -FilePath (Join-Path $Out ($name + '.floor.txt'))
}
$identityPaths = @(
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerRecoveryReadiness.cs',
    'src/EtgMultiplayerGenerationAuthority.cs', 'src/EtgMultiplayerMod.cs',
    'decompiled/GameManager.cs', 'decompiled/ArkController.cs',
    '../EtG_Data/Managed/Assembly-CSharp.dll', '../EtG_Data/Managed/Assembly-CSharp-firstpass.dll',
    '../EtG_Data/Managed/UnityEngine.CoreModule.dll', '../BepInEx/core/0Harmony.dll',
    '../BepInEx/plugins/EtgMultiplayer/EtgMultiplayer.dll')
$identities = foreach ($rel in $identityPaths) {
    $path = [IO.Path]::GetFullPath((Join-Path $project $rel))
    if (Test-Path -LiteralPath $path) {
        [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path).Hash;length=(Get-Item -LiteralPath $path).Length}
    } else { [ordered]@{path=$path;missing=$true} }
}
$identities | ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $Out 'input-identities.json')
Write-Output ('FLOOR-READINESS-INPUTS evidence=' + $Out)
