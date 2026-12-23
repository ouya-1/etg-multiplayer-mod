#requires -Version 7.0
# Static gate for product-native launchers (task-24).
# Reads the launcher's $splat key set and the runner's param() block, then reports
# missingKeys (required key absent from the launcher), extraKeys (launcher key the runner does not
# declare), duplicateKeys, the three authorization flags, and (with -DryRun) the four preflight
# checks. It never launches the game and never compiles.
param(
    [Parameter(Mandatory = $true)][string]$Launcher,
    [Parameter(Mandatory = $true)][string]$Runner,
    [string]$OutputDirectory = '',
    [string]$Candidate = '',
    [string]$ExpectedCandidateSha256 = '',
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$required = @(
    'LaunchGame', 'UserAuthorizedLive', 'SaveProtectionWaived', 'ProductPath', 'OutputDirectory',
    'ProjectileInstance', 'ProjectileInstanceArena', 'ProjectileObservation', 'ProjectileSeconds',
    'TimeoutSeconds', 'ProbeProfile', 'TeammateCapture', 'BossPresentationCases',
    'BossPresentationRepeats', 'CameraView'
)
$launcherPath = (Resolve-Path -LiteralPath $Launcher).Path
$runnerPath = (Resolve-Path -LiteralPath $Runner).Path
$launcherText = Get-Content -LiteralPath $launcherPath -Raw
$ast = [System.Management.Automation.Language.Parser]::ParseFile($runnerPath, [ref]$null, [ref]$null)
$runnerParams = @($ast.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })

$block = [regex]::Match($launcherText, '(?s)\$splat\s*=\s*@\{(?<body>.*?)\n\}')
if (-not $block.Success) { throw 'launcher has no $splat = @{ ... } block' }
$keys = @([regex]::Matches($block.Groups['body'].Value, '(?m)^\s*([A-Za-z][A-Za-z0-9]*)\s*=') | ForEach-Object { $_.Groups[1].Value })
$duplicates = @($keys | Group-Object | Where-Object { $_.Count -gt 1 } | ForEach-Object { $_.Name })
$missing = @($required | Where-Object { $keys -notcontains $_ })
$extra = @($keys | Where-Object { $runnerParams -notcontains $_ })
$flag = {
    param([string]$name)
    return [bool]([regex]::IsMatch($launcherText, ('(?m)^\s*' + $name + '\s*=\s*\$true')))
}
$launchGame = & $flag 'LaunchGame'
$userAuthorizedLive = & $flag 'UserAuthorizedLive'
$saveProtectionWaived = & $flag 'SaveProtectionWaived'
$outAbs = $null
$outExists = $null
$candidateSha = $null
$etgProcesses = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
if ($OutputDirectory) {
    if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { throw 'OutputDirectory must be absolute.' }
    $outAbs = [IO.Path]::GetFullPath($OutputDirectory)
    $outExists = Test-Path -LiteralPath $outAbs
}
if ($Candidate) {
    if (Test-Path -LiteralPath $Candidate -PathType Leaf) {
        $candidateSha = (Get-FileHash -LiteralPath $Candidate -Algorithm SHA256).Hash
    } else {
        $candidateSha = 'MISSING'
    }
}
$shaMismatch = $false
if ($ExpectedCandidateSha256 -and $candidateSha -and $candidateSha -ne 'MISSING') {
    $shaMismatch = $candidateSha -ne $ExpectedCandidateSha256
}
$result = [ordered]@{
    launcherSha = (Get-FileHash -LiteralPath $launcherPath -Algorithm SHA256).Hash
    runnerSha = (Get-FileHash -LiteralPath $runnerPath -Algorithm SHA256).Hash
    splatKeys = @($keys)
    missingKeys = @($missing)
    extraKeys = @($extra)
    duplicateKeys = @($duplicates)
    launchGame = $launchGame
    userAuthorizedLive = $userAuthorizedLive
    saveProtectionWaived = $saveProtectionWaived
    outputDirectory = $(if ($outAbs) { $outAbs } else { '' })
    outputExists = $outExists
    candidateSha256 = $(if ($candidateSha) { $candidateSha } else { '' })
    etgProcesses = $etgProcesses
}
if ($DryRun) {
    $result | ConvertTo-Json -Compress
}
$ok = ($missing.Count -eq 0) -and ($extra.Count -eq 0) -and ($duplicates.Count -eq 0) -and
    $launchGame -and $userAuthorizedLive -and $saveProtectionWaived -and ($etgProcesses -eq 0) -and
    ($null -eq $outExists -or -not $outExists) -and ($candidateSha -ne 'MISSING') -and (-not $shaMismatch)
if (-not $ok) { exit 1 }
exit 0
