param([string]$Label = 'current')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$out = Join-Path $PSScriptRoot ('v47-gates-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite evidence: $out" }
$null = New-Item -ItemType Directory -Path $out
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    [ordered]@{ path=$file.FullName; size=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName).Hash }
}
$jobs = @(
    @{name='income'; script='test_recovery_journal_income.ps1'; mode='root'; extra=@()},
    @{name='equipment'; script='test_recovery_journal_income.ps1'; mode='root'; extra=@('-Equipment')},
    @{name='post'; script='test_recovery_journal_income.ps1'; mode='root'; extra=@('-PostInventory')},
    @{name='host'; script='test_recovery_journal_income.ps1'; mode='root'; extra=@('-HostContinuation')},
    @{name='nonce'; script='test_recovery_handshake.ps1'; mode='root'; extra=@()},
    @{name='completion'; script='test_recovery_completion.ps1'; mode='root'; extra=@()},
    @{name='layout'; script='test_recovery_layout_receipt.ps1'; mode='root'; extra=@()},
    @{name='environment'; script='test_environment_identity.ps1'; mode='root'; extra=@()},
    @{name='shot-lease'; script='test_player_shot_lease.ps1'; mode='out'; extra=@('-IdentityProbe')},
    @{name='shot-production'; script='test_player_shot_production.ps1'; mode='out'; extra=@()},
    @{name='shrine-transaction'; script='test_shrine_transactions.ps1'; mode='out'; extra=@()},
    @{name='shrine-identity'; script='test_shrine_identity.ps1'; mode='out'; extra=@()},
    @{name='floor'; script='test_floor_readiness_product.ps1'; mode='out'; extra=@('-RecoveryProbe','-DeadlineProbe')}
)
$report = [ordered]@{
    status='RUNNING'; started=(Get-Date).ToString('o'); nativeUnityExecution=$false
    productEdited=$false; script=(Identity $PSCommandPath); runs=@()
}
foreach ($job in $jobs) {
    $script = Join-Path $project ('tests\' + $job.script)
    $target = Join-Path $out $job.name
    $arguments = @('-NoProfile','-File',$script)
    if ($job.mode -eq 'root') {
        $null = New-Item -ItemType Directory -Path $target
        $arguments += @('-OutputRoot',$target,'-Label','v47')
    } else {
        $arguments += @('-Out',$target)
    }
    $arguments += $job.extra
    $log = Join-Path $out ($job.name + '.log')
    & $pwsh @arguments 2>&1 | Out-File -LiteralPath $log -Encoding utf8
    $code = $LASTEXITCODE
    $results = @(Get-ChildItem -LiteralPath $target -Filter result.json -File -Recurse |
        ForEach-Object { Identity $_.FullName })
    $report.runs += [ordered]@{
        name=$job.name; command=@($pwsh)+$arguments; exit=$code
        runner=(Identity $script); log=(Identity $log); results=$results
    }
    Write-Host ($job.name + ': exit=' + $code + ' results=' + $results.Count)
}
$report.finished = (Get-Date).ToString('o')
$failed = @($report.runs | Where-Object { $_.exit -ne 0 -or $_.results.Count -eq 0 })
$report.status = if ($failed.Count) { 'FAIL' } else { 'PASS_CURRENT_PRODUCT_CONTROLS' }
$report.failed = @($failed | ForEach-Object { $_.name })
$report | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host ("CURRENT_GATES status=" + $report.status + " out=" + $out)
if ($failed.Count) { exit 1 }
