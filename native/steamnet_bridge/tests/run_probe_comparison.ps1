#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Probe,
    [Parameter(Mandatory)][string]$SteamRuntime,
    [Parameter(Mandatory)][string]$BaselineBridge,
    [Parameter(Mandatory)][string]$CandidateBridge,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$Probe = (Resolve-Path -LiteralPath $Probe).Path
$SteamRuntime = (Resolve-Path -LiteralPath $SteamRuntime).Path
$BaselineBridge = (Resolve-Path -LiteralPath $BaselineBridge).Path
$CandidateBridge = (Resolve-Path -LiteralPath $CandidateBridge).Path
$appIdPath = Join-Path (Split-Path -Parent $SteamRuntime) 'steam_appid.txt'
if ((Get-Content -LiteralPath $appIdPath -Raw).Trim() -cne '480') { throw 'Use a separate AppID 480 test runtime.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a fresh output directory.' }
$out = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$matrix = @('control', 'baseline', 'candidate', 'candidate', 'baseline', 'control')
$runs = for ($index = 0; $index -lt $matrix.Count; $index++) {
    $arm = $matrix[$index]
    $bridge = switch ($arm) {
        'control' { '--directory-only' }
        'baseline' { $BaselineBridge }
        'candidate' { $CandidateBridge }
    }
    $expectedBuild = if ($arm -eq 'baseline') { '2026112704' } else { '2026120301' }
    $log = Join-Path $out ('{0:D2}-{1}.log' -f ($index + 1), $arm)
    $start = [Diagnostics.ProcessStartInfo]::new($Probe)
    foreach ($argument in @($bridge, $SteamRuntime, '0', '--expect-app-id', '480')) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timeout = !$process.WaitForExit(120000)
        if ($timeout) { $process.Kill(); $process.WaitForExit() }
        $text = $stdout.Result
        [IO.File]::WriteAllText($log, $text + "`n" + $stderr.Result)
        $summary = [regex]::Match($text, '(?m)^== summary: (\d+) checks, (\d+) failed\s*$')
        $lobby = [regex]::Match($text, '(?m)^\s+\[(PASS|FAIL)\] the lobby is found through the filtered directory\s+attempts=(\d+) lastCount=(-?\d+)')
        $rightArm = if ($arm -eq 'control') {
            $text -match '\[PASS\] no bridge module loaded during directory control' -and $text -notmatch '== bridge module'
        } else {
            $text -match "(?m)abiVersion / buildId\s+= 5 / $expectedBuild\s*\r?$" -and
                $text -match '\[PASS\] N06 forward receiver' -and $text -match '\[PASS\] N06 reverse receiver'
        }
        $checks = if ($summary.Success) { [int]$summary.Groups[1].Value }
        $failed = if ($summary.Success) { [int]$summary.Groups[2].Value }
        $passed = !$timeout -and $process.ExitCode -eq 0 -and $summary.Success -and $failed -eq 0 -and
            $rightArm -and $text -match 'app id via .* = 480' -and $lobby.Groups[1].Value -ceq 'PASS' -and
            $text -match '\[PASS\] directory tag was written' -and $text -match '\[PASS\] directory negative control'
        Write-Host "$arm checks=$checks failed=$failed directory=$($lobby.Groups[1].Value) attempts=$($lobby.Groups[2].Value) exit=$($process.ExitCode) $log"
        [ordered]@{
            arm = $arm; checks = $checks; failed = $failed; exitCode = $process.ExitCode; timeout = $timeout
            expectedArm = $rightArm; directory = $lobby.Groups[1].Value; passed = $passed; log = $log
        }
    } finally { $process.Dispose() }
}
ConvertTo-Json -InputObject @($runs) -Depth 3 | Set-Content -LiteralPath (Join-Path $out 'results.json')
if (@($runs | Where-Object { !$_.passed }).Count) { throw "Some probe arms failed; see $out/results.json" }
