#requires -Version 7
[CmdletBinding()]param([string]$Case,[string]$Out,[switch]$List)
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$catalog=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../probes/projectile-cases.json') | ConvertFrom-Json
if($catalog.schema -ne 1 -or @($catalog.cases | Where-Object {!$_.id}).Count -or @($catalog.cases.id|Select-Object -Unique).Count -ne $catalog.cases.Count){throw 'Invalid projectile case catalog.'}
if($List){$catalog.cases|Select-Object id,offlineCase;return}
$offline=@($catalog.cases | Where-Object offlineCase)
if(!$offline.Count -or @($offline.offlineCase | Select-Object -Unique).Count -ne $offline.Count){throw 'Missing or duplicate motion cases.'}
$entries=if($Case){$offline | Where-Object id -CEQ $Case}else{$offline}
if(!$entries){throw 'Unknown or native-only case.'}
$temp=([IO.Path]::GetFullPath([IO.Path]::GetTempPath())).TrimEnd('\','/')
if(!$Out){$Out=Join-Path $temp ('etgm-projectile-'+[guid]::NewGuid().ToString('N'))}
$Out=[IO.Path]::GetFullPath($Out)
if([IO.Path]::GetDirectoryName($Out) -ine $temp -or (Test-Path -LiteralPath $Out) -or $Out.StartsWith($project.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Use a new direct TEMP child outside the repository.'}
for($p=[IO.DirectoryInfo]::new($temp);$p;$p=$p.Parent){if($p.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse ancestor in TEMP.'}}
$null=New-Item -ItemType Directory -Path $Out -ErrorAction Stop
$savedTemp=$env:TEMP
$savedTmp=$env:TMP
$savedIsolation=$env:ETGM_TEST_TEMP_OUTPUT
$index=0
try {
    $env:ETGM_TEST_TEMP_OUTPUT='1'
    foreach($entry in $entries){
        $scratch=New-Item -ItemType Directory -Path (Join-Path $Out ('case-'+(++$index)))
        $env:TEMP=$env:TMP=$scratch.FullName
        $child=Join-Path $scratch.FullName 'motion'
        & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'test_projectile_motion.ps1') -Case $entry.offlineCase -Out $child
        if($LASTEXITCODE -ne 0){throw "Offline motion failed for $($entry.id): $LASTEXITCODE"}
        $result=Get-Content -Raw -LiteralPath (Join-Path $child 'result.json')|ConvertFrom-Json
        if($result.status -cne 'PASS_OFFLINE' -or $result.case -cne $entry.offlineCase -or $result.checks -ne 1 -or $result.cleanup.status -cne 'CLEANED'){
            throw "Independent motion case failed: $($entry.id)"
        }
        Write-Output "PASS $($entry.id) -> $($result.case)"
    }
} finally {
    $env:TEMP=$savedTemp
    $env:TMP=$savedTmp
    $env:ETGM_TEST_TEMP_OUTPUT=$savedIsolation
}
