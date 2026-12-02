param([switch]$Timing)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\combat-profile-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('src/EtgMultiplayerCombatProfile.cs', 'src/EtgMultiplayerMod.cs',
    'src/EtgMultiplayerProfiler.cs', 'tests/CombatProfileTests.cs', 'tests/test_combat_profile.ps1')
$manifest = foreach ($file in $files) {
    $path = Join-Path $project $file
    $target = Join-Path $run $file
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $path -Destination $target
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = Join-Path $run 'src/EtgMultiplayerCombatProfile.cs'
$fixture = Join-Path $run 'tests/CombatProfileTests.cs'
$baseline = [IO.File]::ReadAllText($source)
function Compile-Run([string]$Name, [string]$Text, [string[]]$TestArgs = @()) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -utf8output -optimize+ "-out:$exe" $cs $fixture
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $output = @(& $exe @TestArgs)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($output -match '^COMBAT-PROFILE checks=')) { throw "Test did not finish: $Name" }
    return [pscustomobject]@{exit=$exit; output=$output -join "`n"}
}
$testArgs = if ($Timing) { @('--timing') } else { @() }
$result = Compile-Run 'baseline' $baseline $testArgs
if ($result.exit -ne 0) { throw $result.output }
Write-Host $result.output
$mutations = @(
    @('disabled-clock', 'if (profileEnabled) combatProfileMark', 'combatProfileMark', 'disabled has no clock or counters'),
    @('cursor', 'combatProfileMark = now;', '', 'exclusive interval cursor'),
    @('inflate-parent', 'combatProfileFrame[i] += ms;', 'combatProfileFrame[i] += ms; perfFramePluginMs += ms;', 'nested does not inflate parent'),
    @('overwrite-total', 'combatProfileTotal[i] += ms;', 'combatProfileTotal[i] = ms;', 'accumulate frames'),
    @('peak-min', 'ms > combatProfileMax[i]', 'ms < combatProfileMax[i]', 'peak identity'),
    @('frame-reset', 'Array.Clear(combatProfileFrame, 0, combatProfileFrame.Length);', '', 'frame reset'),
    @('window-reset', 'Array.Clear(combatProfileCount, 0, combatProfileCount.Length);', '', 'window reset all fields'),
    @('culture', 'CultureInfo.InvariantCulture', 'CultureInfo.CurrentCulture', 'window invariant format and identity'),
    @('quiet-reverts-to-legacy', 'bool detailed = verboseLogs || perfReportAlways;', 'bool detailed = true;', 'all nine parts retain fields and order on one line'),
    @('ignore-verbose', 'bool detailed = verboseLogs || perfReportAlways;', 'bool detailed = perfReportAlways;', 'verbose keeps legacy lines exactly'),
    @('ignore-perf', 'bool detailed = verboseLogs || perfReportAlways;', 'bool detailed = verboseLogs;', 'perf keeps legacy lines exactly')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.output.Contains("FAIL $($m[3])")) { throw "Mutation not caught: $($m[0])" }
    Write-Host "MUTATION REJECTED $($m[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerMod.cs'))
$profiler = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerProfiler.cs'))
$block = [regex]::Match($mod, '(?s)ProfileCombatBegin\(\);.*?ProfileMark\("combat"\);').Value
$expected = @('Core', 'ConsumablesHud', 'DeathSummary', 'Projectiles', 'PlayerShots', 'PlayerMeshes', 'Rockets', 'BossPresentation', 'Telegraphs')
$actual = @([regex]::Matches($block, 'ProfileCombatMark\(CombatProfilePart\.(\w+)\);') | ForEach-Object { $_.Groups[1].Value })
if (($actual -join ',') -ne ($expected -join ',')) { throw 'Combat interval order mismatch' }
foreach ($call in @('ClearCombatProfileFrame();', 'ResetCombatProfileWindow();', 'ReportCombatProfile();')) {
    if (-not $profiler.Contains($call)) { throw "Profiler lifecycle not wired: $call" }
}
$stalls = [regex]::Matches($profiler, '" combatParts:" \+ CombatProfileFrameDetails\(\)')
if ($stalls.Count -ne 2) { throw 'Burst and stall breakdown not wired' }
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=5} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Host "COMBAT-PROFILE $run"
