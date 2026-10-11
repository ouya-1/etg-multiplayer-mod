param(
    [string]$SourceDirectory = $PSScriptRoot,
    [string]$OutputRoot = (Join-Path $PSScriptRoot '../local/sync-implementation-20261009-084000'),
    [string]$Label = 'current'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$root = (Resolve-Path -LiteralPath $OutputRoot).Path
if ($Label -notmatch '^[a-zA-Z0-9-]+$') { throw 'Invalid label' }
$out = Join-Path $root ('readonly-launch-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
. (Join-Path $source 'ProbeRunRules.ps1')
. (Join-Path $source 'ProbeAuthorizedLive.ps1')
$runner = Join-Path $source 'run_real_play_probe.ps1'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Runner parse failed' }
$calls = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.CommandAst] -and
    $node.GetCommandName() -eq 'Assert-ProbeLaunchMode'
}, $true))
if ($calls.Count -ne 1) { throw 'Unique actual launch gate call missing' }
$call = [scriptblock]::Create($calls[0].Extent.Text)
$text = $ast.Extent.Text
$start = $text.IndexOf('    Write-Output "RUN $run"')
$end = $text.IndexOf('    foreach ($role in $roles) {', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Actual prelaunch block missing' }
$prelaunch = [scriptblock]::Create($text.Substring($start, $end - $start))
$cases = [Collections.Generic.List[object]]::new()
$script:resourceReached = 0
function New-Object { $script:resourceReached++; throw 'UNIT_RESOURCE_BOUNDARY_REACHED' }
try {
    foreach ($requested in @($false, $true)) {
        foreach ($authorized in @($false, $true)) {
            $LaunchGame = $requested; $UserAuthorizedLive = $authorized
            $RoleCount = 2
            $run = Join-Path $out "fixture-$requested-$authorized"
            $null = New-Item -ItemType Directory -Path $run
            foreach ($block in @('call', 'prelaunch')) {
                $script:resourceReached = 0; $errorText = ''
                try {
                    if ($block -eq 'call') { $null = & $call } else { $null = & $prelaunch }
                } catch { $errorText = $_.Exception.Message }
                $expected = if ($authorized -and -not $requested) { 'Authorization requires a live request.' }
                    elseif ($requested) { 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:*' } else { '' }
                $pass = $errorText -like $expected -and $script:resourceReached -eq 0
                $cases.Add([ordered]@{
                    name="$block-requested-$requested-authorized-$authorized"
                    pass=$pass; error=$errorText; resourceReached=$script:resourceReached
                })
            }
        }
    }
} finally { Remove-Item Function:New-Object }
$inputs = foreach ($path in @($runner, (Join-Path $source 'ProbeRunRules.ps1'),
        (Join-Path $source 'ProbeAuthorizedLive.ps1'), $PSCommandPath)) {
    Copy-Item -LiteralPath $path -Destination $out
    [ordered]@{path=$path; sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        frozen=(Join-Path $out (Split-Path $path -Leaf))}
}
$failed = @($cases | Where-Object { -not $_.pass }).Count
$result = [ordered]@{
    status=$(if ($failed) {'FAIL'} else {'PASS'}); checks=$cases.Count; failures=$failed
    launched=0; nativeUnityExecution=$false; formalSaveAccess=$false
    inputs=@($inputs); cases=@($cases.ToArray())
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$cases | ForEach-Object { "$(if ($_.pass) {'PASS'} else {'FAIL'}) $($_.name): $($_.error)" } |
    Tee-Object -FilePath (Join-Path $out 'raw.log') | Write-Output
Write-Output "READONLY-LAUNCH checks=$($cases.Count) failures=$failed out=$out"
if ($failed) { exit 1 }
