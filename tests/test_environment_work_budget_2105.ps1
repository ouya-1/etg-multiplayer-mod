#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $env:TEMP ('etgm-env-work-2105-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$members = Join-Path $out 'Product.cs'
& (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Out $members -Members @{
    'EtgMultiplayerEnvironment.cs' = @('DeferEnvironmentReplay','EnvironmentReplayEpisodeExhausted','EnvironmentReplayEpisodeClear',
        'DrainEnvironmentReplays','EnvironmentTableFlipEpisodeStart','EnvironmentTableFlipEpisodeExhausted','EnvironmentTableFlipEpisodeClear',
        'DrainPendingTableFlips','TickEnvironmentConvergence')
}
$exe = Join-Path $out 'EnvironmentWorkBudget2105.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 /optimize+ "/out:$exe" $members (Join-Path $PSScriptRoot 'EnvironmentWorkBudget2105Tests.cs')
if ($LASTEXITCODE) { throw 'Environment work fixture compilation failed' }
& $exe
if ($LASTEXITCODE) { throw 'Environment work fixture failed' }
Write-Output "ENVIRONMENT_WORK_EVIDENCE $out"
