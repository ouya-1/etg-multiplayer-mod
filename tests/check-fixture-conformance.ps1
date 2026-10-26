#Requires -Version 7.0
param(
    [string]$Root = (Join-Path $PSScriptRoot 'fixtures'),
    [string]$ProductPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll'),
    [string[]]$Only = @(),
    # 0 = not pinned: the compile source count is taken from this run and every fixture must agree
    # on it. A frozen literal is deliberately NOT the default any more: 133 stayed frozen while
    # tests/run_real_play_probe.ps1 grew sources 133 -> 136 (clientBossIntro skeleton, Gunon hooks,
    # past fixture, boss-music/gull/goop/impact/projectile test files), so this gate reported FAIL
    # for every fixture - #89 and #92 included - while the compile itself was clean (exit 0,
    # errors=0, FIXTURE_INCLUDED=True). A tripwire that is permanently red stops being a tripwire.
    [int]$ExpectedSources = 0
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$targets = @(
    [pscustomobject]@{ name='gorgun'; path='boss-presentation-gorgun-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='ammoconda'; path='boss-presentation-ammoconda-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='beholster'; path='boss-presentation-beholster-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='bulletking'; path='boss-presentation-bulletking-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='gull'; path='boss-presentation-gull-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='dragun'; path='boss-presentation-dragun-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='highpriest'; path='boss-presentation-highpriest-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='treadnaught'; path='boss-presentation-treadnaught-room/run.ps1'; template=$false },
    [pscustomobject]@{ name='template'; path='boss-presentation-template/run.ps1'; template=$true }
)
if ($Only.Count -gt 0) { $targets = @($targets | Where-Object { $Only -contains $_.name }) }
if ($targets.Count -eq 0) { throw 'No fixtures selected' }
$build = Join-Path $project 'build'
$gateRoot = Join-Path $build ('fixture-conformance-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $gateRoot -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $gateRoot 'go') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $gateRoot 'compile') -Force | Out-Null
$rows = [Collections.Generic.List[object]]::new()
$assertions = [Collections.Generic.List[object]]::new()
# Every fixture compiles the same shared source set, so all of them must report one count.
$observedSources = [Collections.Generic.List[int]]::new()
function Add-A([string]$Token,[string]$Source,[bool]$Actual) { $assertions.Add([ordered]@{token=$Token;kind='boolean';expect=$true;actual=$Actual;source=$Source}) }
function Get-Keys([string]$Body) {
    $keys = [Collections.Generic.List[string]]::new()
    foreach($part in ($Body -split '[\r\n;]')) { if($part -match '([A-Za-z_][A-Za-z0-9_]*)\s*=') { $keys.Add($Matches[1]) } }
    return $keys
}
function Static-Check([string]$path) {
    $t = Get-Content -LiteralPath $path -Raw
    $pm = [regex]::Match($t,'(?ms)^param\((?<b>.*?)^\)')
    $am = [regex]::Match($t,'(?ms)^\$arguments\s*=\s*\[ordered\]@\{(?<b>.*?)^\}')
    $fm = [regex]::Match($t,'(?m)^\$preflightArgs\s*=\s*\[ordered\]@\{(?<b>[^\r\n]*)\}')
    if(-not $pm.Success -or -not $am.Success) { return [pscustomobject]@{param=@();args=@();pre=@();flags=@();save=$false;preflight=$false} }
    $params = @([regex]::Matches($pm.Groups['b'].Value,'\$([A-Za-z_][A-Za-z0-9_]*)')|%{$_.Groups[1].Value})
    $args = Get-Keys $am.Groups['b'].Value
    $pre = if($fm.Success){ Get-Keys $fm.Groups['b'].Value } else { @() }
    $argvBodies = @([regex]::Matches($t,'(?m)-Argv\s+@\((?<b>[^\r\n]*)\)')|%{$_.Groups['b'].Value})
    $argvLines = @(($t -split '\r?\n')|?{$_ -match '^\s*\$precheckArgv(\s*\+?=)'})
    $flags = @([regex]::Matches((($argvBodies+$argvLines) -join [Environment]::NewLine),"\'(-[A-Za-z][A-Za-z0-9]*)'")|%{$_.Groups[1].Value}|Select-Object -Unique)
    $save = $t -match '\$arguments\.SaveProtectionWaived\s*=\s*\$true'
    $freshMatch = [regex]::Match($t,'FreshHost\s*=\s*\$(true|false)')
    $fresh = $freshMatch.Success
    $freshValue = if($fresh){ $freshMatch.Groups[1].Value -eq 'true' } else { $null }
    return [pscustomobject]@{param=$params;args=$args;pre=$pre;flags=$flags;save=$save;preflight=$fm.Success;fresh=$fresh;freshValue=$freshValue}
}
function Find-StateLine([string]$path,[string]$pattern) {
    $lines = @(Get-Content -LiteralPath $path)
    for($i=0;$i -lt $lines.Count;$i++){ if($lines[$i] -match $pattern){ return ($i+1) } }
    return 0
}
function Src([string]$path,[string]$pattern) { return ($path + ':' + (Find-StateLine $path $pattern)) }
$routeWrappers = @(
    @{name='template';path='boss-presentation-template/run.ps1';shape='B'},
    @{name='gorgun';path='boss-presentation-gorgun-room/run.ps1';shape='A'},
    @{name='ammoconda';path='boss-presentation-ammoconda-room/run.ps1';shape='A'},
    @{name='beholster';path='boss-presentation-beholster-room/run.ps1';shape='A'},
    @{name='bulletking';path='boss-presentation-bulletking-room/run.ps1';shape='A'},
    @{name='gull';path='boss-presentation-gull-room/run.ps1';shape='B'},
    @{name='dragun';path='boss-presentation-dragun-room/run.ps1';shape='A'},
    @{name='highpriest';path='boss-presentation-highpriest-room/run.ps1';shape='A'},
    @{name='treadnaught';path='boss-presentation-treadnaught-room/run.ps1';shape='A'},
    @{name='advanced-dragun';path='boss-presentation-advanced-dragun-room/run.ps1';shape='B'}
)
foreach($rw in $routeWrappers){
    $full = Join-Path $Root $rw.path
    if(-not (Test-Path -LiteralPath $full -PathType Leaf)){ Add-A ("ROUTE_PLAN_SHAPE_" + $rw.name.ToUpperInvariant()) $full $false; continue }
    $t = Get-Content -LiteralPath $full -Raw
    $line = [regex]::Match($t,'(?m)^\s*RoutePlan\s*=.*$').Value
    $hasParam = $t -match '(?m)^\s*\[string\]\$RoutePlan\s*='
    $shapeA = ($line -match 'if\s*\(\$RoutePlan\)') -and ($line -match 'elseif\s*\(Test-Path[^\r\n]*route\.json')
    $shapeB = ($line -match 'IsNullOrWhiteSpace\(\$RoutePlan\)') -and ($line -match 'elseif\s*\(Test-Path[^\r\n]*route\.json')
    $shapeC = $line -match 'RoutePlan\s*=\s*\$\(if\s*\(Test-Path[^\r\n]*route\.json'
    $shape = if($shapeA){'A'} elseif($shapeB){'B'} elseif($shapeC){'C'} else {'UNKNOWN'}
    $argvBodies = @([regex]::Matches($t,'(?m)-Argv\s+@\((?<b>[^\r\n]*)\)')|%{$_.Groups['b'].Value})
    $argvHasRoutePlan = (($argvBodies -join ' ') -match "'-RoutePlan'")
    $consistent = ($hasParam -eq $argvHasRoutePlan)
    $actual = ($shape -eq $rw.shape) -and $consistent
    Add-A ("ROUTE_PLAN_SHAPE_" + $rw.name.ToUpperInvariant()) (Src $full 'RoutePlan =') $actual
}
function Compile-One([string]$wrapper,[string]$name) {
    $out = Join-Path (Join-Path $gateRoot 'compile') $name
    $log = Join-Path $gateRoot ($name + '-compile.log')
    & $wrapper -ProductPath $ProductPath -Out $out *>&1 | Tee-Object -FilePath $log | Out-Null
    $exit = $LASTEXITCODE
    $text = if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log -Raw}else{''}
    $sourceMatch = [regex]::Match($text,'COMPILE_ONLY_SOURCES=(\d+)')
    $count = if ($sourceMatch.Success) { [int]$sourceMatch.Groups[1].Value } else { -1 }
    # The runner already states its own denominator; use it instead of a frozen copy of the number.
    $denomMatch = [regex]::Match($text,'COMPILE_ONLY_DENOMINATORS sources=(\d+) fixturesRequested=(\d+) fixturesInSet=(\d+) checked=(\d+)')
    $denomOk = $false
    if ($denomMatch.Success) {
        $ds = [int]$denomMatch.Groups[1].Value
        $dreq = [int]$denomMatch.Groups[2].Value
        $din = [int]$denomMatch.Groups[3].Value
        $dchk = [int]$denomMatch.Groups[4].Value
        $denomOk = ($ds -eq $count) -and ($dreq -eq 1) -and ($din -eq 1) -and ($dchk -eq ($ds - 1))
    }
    $pinnedOk = if ($ExpectedSources -gt 0) { $count -eq $ExpectedSources } else { $true }
    $included = $text -match 'COMPILE_ONLY_FIXTURE_INCLUDED=True'
    $csc = $text -match 'COMPILE-ONLY NOT-LAUNCHED'
    return [pscustomobject]@{
        ok = ($count -gt 0 -and $denomOk -and $pinnedOk -and $included -and $csc -and -not ($text -match 'error CS'))
        sources = $count
    }
}
function Go-One([string]$wrapper,[string]$name) {
    $out = Join-Path (Join-Path $gateRoot 'go') ([IO.Path]::GetRandomFileName())
    $preview = Join-Path $gateRoot ([IO.Path]::GetRandomFileName() + '.txt')
    [IO.File]::WriteAllText($preview,("-BossRoomEntry boss-presentation-$name-room`ntransport=descend:warp-elevator`n-ProductPath -Out -Seconds -TimeoutSeconds -CameraView -LaunchGame -ObserveOnly -RoutePlan"),[Text.UTF8Encoding]::new($false))
    $st = Static-Check $wrapper
    & (Join-Path $project 'tools/go_precheck.ps1') -Out $out -Candidate $ProductPath -Wrapper $wrapper -Argv $st.flags -ArgvPreviewFile $preview -Json *> (Join-Path $gateRoot ([IO.Path]::GetRandomFileName() + '.log'))
    return ($LASTEXITCODE -eq 0)
}
$templateWrapper = $null
$templateGenerated = $null
if ($targets.name -contains 'template' -and $Root -eq (Join-Path $PSScriptRoot 'fixtures')) {
    $templateGenerated = Join-Path $Root 'boss-presentation-conformance-template-room'
    if (Test-Path -LiteralPath $templateGenerated) { Remove-Item -LiteralPath $templateGenerated -Recurse -Force }
    & (Join-Path $Root 'boss-presentation-template/new_fixture.ps1') -BossSlug conformance-template -Issue 86 -BossGuid 566ecca5f3b04945ac6ce1f26dedbf4f -TargetFloor 2 -ExpectedRoomName BashelliskRoom01 -BossType Bashellisk | Out-Null
    if (-not (Test-Path -LiteralPath (Join-Path $templateGenerated 'run.ps1'))) { throw 'template generation failed' }
    $templateWrapper = Join-Path $templateGenerated 'run.ps1'
}
$launchMode = $true
try {
    . (Join-Path $project 'tests/ProbeAuthorizedLive.ps1')
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true
} catch { $launchMode = $false }
foreach($target in $targets) {
    $wrapper = Join-Path $Root $target.path
    if(-not (Test-Path -LiteralPath $wrapper -PathType Leaf)) {
        $rows.Add([pscustomobject]@{fixture=$target.name;compile='SKIP(no-fixture:#95-blocked)';precheck='SKIP';launch='SKIP';keyset='SKIP';argv='SKIP';freshHost='SKIP'}); continue
    }
    $st = Static-Check $wrapper
    $keyset = ($st.pre.Count -gt 0 -and @($st.pre|?{$_ -ne 'CompileOnly' -and $st.args -notcontains $_}).Count -eq 0)
    $argv = ($st.flags.Count -gt 0 -and @($st.flags|?{$st.param -notcontains $_.TrimStart('-')}).Count -eq 0)
    $dynamicWrapper = if ($target.template -and $templateWrapper) { $templateWrapper } else { $wrapper }
    $compileResult = Compile-One $dynamicWrapper $target.name
    $compile = $compileResult.ok
    if ($compileResult.sources -gt 0) { $observedSources.Add($compileResult.sources) | Out-Null }
    $go = Go-One $dynamicWrapper $target.name
    $expectedFresh = $target.name -eq 'gull'
    $freshHost = if($st.fresh){ if($st.freshValue){'true'}else{'false'} } else {'MISSING'}
    $srcCompile = Src $wrapper 'preflightArgs|CompileOnly'
    $srcGo = Src $wrapper 'go_precheck'
    $srcLaunch = Src $wrapper 'SaveProtectionWaived'
    $srcKeyset = Src $wrapper 'preflightArgs'
    $srcArgv = Src $wrapper 'precheckArgv|-Argv'
    $srcFresh = Src $wrapper 'FreshHost'
    $rows.Add([pscustomobject]@{fixture=$target.name;compile=$(if($compile){'PASS'}else{'FAIL'});precheck=$(if($go){'PASS'}else{'FAIL'});launch=$(if($launchMode -and $st.save){'PASS'}else{'FAIL'});keyset=$(if($keyset){'PASS'}else{'FAIL'});argv=$(if($argv){'PASS'}else{'FAIL'});freshHost=('freshHost=' + $freshHost)})
    $u = $target.name.ToUpperInvariant()
    Add-A ("FIXTURE_" + $u + "_COMPILE_ONLY") $srcCompile $compile
    Add-A ("FIXTURE_" + $u + "_GO_PRECHECK") $srcGo $go
    Add-A ("FIXTURE_" + $u + "_LAUNCH_MODE") $srcLaunch ($launchMode -and $st.save)
    Add-A ("FIXTURE_" + $u + "_PREFLIGHT_KEYSET") $srcKeyset $keyset
    Add-A ("FIXTURE_" + $u + "_ARGV_PARAMS") $srcArgv $argv
    Add-A ("WRAPPER_" + $u + "_FRESH_HOST_DECLARED") $srcFresh $st.fresh
    Add-A ("WRAPPER_" + $u + "_FRESH_HOST_EXPECTED") $srcFresh ($st.freshValue -eq $expectedFresh)
}
$seedEntries = [Collections.Generic.List[object]]::new()
foreach ($target in $targets) {
    if ($target.template) { continue }
    $fixtureJson = Join-Path $Root ($target.path -replace 'run\.ps1$','fixture.json')
    if (-not (Test-Path -LiteralPath $fixtureJson -PathType Leaf)) { continue }
    $fixtureData = Get-Content -LiteralPath $fixtureJson -Raw | ConvertFrom-Json
    if ($null -ne $fixtureData.seed -and [int64]$fixtureData.seed -gt 0) {
        $seedEntries.Add([pscustomobject]@{ name=$target.name; seed=[int64]$fixtureData.seed; source=$fixtureJson })
    }
}
$seedValues = @($seedEntries | ForEach-Object { $_.seed })
Add-A 'BOSS_FIXTURE_SEED_UNIQUE' 'boss-presentation-*/fixture.json' (($seedValues | Select-Object -Unique).Count -eq $seedValues.Count)
$negativeSeeds = if ($seedValues.Count -gt 0) { @($seedValues[0], $seedValues[0]) } else { @(892748981,892748981) }
Add-A 'BOSS_FIXTURE_SEED_UNIQUE_NEGATIVE_CONTROL' 'synthetic-duplicate-seed' (((@($negativeSeeds | Select-Object -Unique)).Count) -ne $negativeSeeds.Count)
$baselineDeclared = $true
$baselineCount = 0
foreach ($target in $targets) {
    if ($target.template) { continue }
    $fixtureJson = Join-Path $Root ($target.path -replace 'run\.ps1$','fixture.json')
    if (-not (Test-Path -LiteralPath $fixtureJson -PathType Leaf)) { continue }
    $fixtureData = Get-Content -LiteralPath $fixtureJson -Raw | ConvertFrom-Json
    if ($null -eq $fixtureData.PSObject.Properties['seedBaseline']) { continue }
    $baselineCount++
    $wrapperText = Get-Content -LiteralPath (Join-Path $Root $target.path) -Raw
    $launchScoped = $wrapperText -match '(?s)if\s*\(\s*\$LaunchGame\s+-and[^\r\n]*seedBaseline'
    $hasThrow = $wrapperText -match 'INVALID\(fixture:seed-baseline-diverged\)'
    if (-not ($launchScoped -and $hasThrow)) { $baselineDeclared = $false }
}
Add-A 'FIXTURE_SEED_BASELINE_DECLARED' 'boss-presentation-*/run.ps1' ($baselineCount -gt 0 -and $baselineDeclared)
$negativeWrapper = 'if ($null -ne $config.PSObject.Properties[''seedBaseline'']) { throw ''INVALID(fixture:seed-baseline-diverged)'' }'
$negativeLaunchScoped = $negativeWrapper -match '(?s)if\s*\(\s*\$LaunchGame\s+-and[^\r\n]*seedBaseline'
Add-A 'FIXTURE_SEED_BASELINE_DECLARED_NEGATIVE_CONTROL' 'synthetic-no-launch-scope' (-not $negativeLaunchScoped)
$driverOk = $true
$driverCount = 0
foreach ($target in $targets) {
    if ($target.template) { continue }
    $fixtureJson = Join-Path $Root ($target.path -replace 'run\.ps1$','fixture.json')
    if (-not (Test-Path -LiteralPath $fixtureJson -PathType Leaf)) { continue }
    $fixtureData = Get-Content -LiteralPath $fixtureJson -Raw | ConvertFrom-Json
    if ($null -eq $fixtureData.PSObject.Properties['observationSeconds']) { continue }
    $expectedSeconds = [double]$fixtureData.observationSeconds
    $driverFiles = @($fixtureData.driverFiles | Where-Object { $_ -match '\.cs$' })
    if ($driverFiles.Count -eq 0) { $driverOk = $false; continue }
    foreach ($rel in $driverFiles) {
        $driverPath = Join-Path $project $rel
        if (-not (Test-Path -LiteralPath $driverPath -PathType Leaf)) { $driverOk = $false; continue }
        $driverText = Get-Content -LiteralPath $driverPath -Raw
        $seconds = [regex]::Matches($driverText, 'observationSeconds\s*=\s*(?<n>\d+(?:\.\d+)?)f')
        if ($seconds.Count -eq 0) { $driverOk = $false; continue }
        foreach ($m in $seconds) {
            $driverCount++
            if ([double]$m.Groups['n'].Value -ne $expectedSeconds) { $driverOk = $false }
        }
    }
}
Add-A 'DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE' 'boss-presentation-*/fixture.json + driverFiles' ($driverOk -and $driverCount -gt 0)
$negativeSeconds = [regex]::Match('observationSeconds = 121f', 'observationSeconds\s*=\s*(?<n>\d+)f')
Add-A 'DRIVER_IDENTITY_SECONDS_MATCH_FIXTURE_NEGATIVE_CONTROL' 'synthetic-mismatch-121-vs-120' ($negativeSeconds.Success -and ([double]$negativeSeconds.Groups['n'].Value -ne 120))
# The compile source count is not a frozen literal any more: it must simply be one number that
# every compiled fixture agrees on, and the runner's own denominators must be self-consistent.
$sourceSet = @($observedSources | Select-Object -Unique)
Add-A 'COMPILE_SOURCE_SET_STABLE' 'tests/run_real_play_probe.ps1 COMPILE_ONLY_SOURCES' ($observedSources.Count -gt 0 -and $sourceSet.Count -eq 1)
Add-A 'COMPILE_SOURCE_SET_STABLE_NEGATIVE_CONTROL' 'synthetic 136 vs 133' (@(@(136,133) | Select-Object -Unique).Count -ne 1)
if ($sourceSet.Count -eq 1) { Write-Output ('COMPILE_SOURCE_SET=' + $sourceSet[0] + ' fixtures=' + $observedSources.Count) }
if ($templateGenerated -and (Test-Path -LiteralPath $templateGenerated)) { Remove-Item -LiteralPath $templateGenerated -Recurse -Force }
$rows | Format-Table -AutoSize | Out-String -Width 220 | Write-Output
$json = [ordered]@{gate='check-fixture-conformance'; rows=$rows; assertions=$assertions; gateRoot=$gateRoot}
$json | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $gateRoot 'result.json')
$failed = @($rows | ?{ $_.compile -eq 'FAIL' -or $_.precheck -eq 'FAIL' -or $_.launch -eq 'FAIL' -or $_.keyset -eq 'FAIL' -or $_.argv -eq 'FAIL' })
$assertionFailures = @($assertions | ?{ ($_.token -like 'FIXTURE_SEED_BASELINE*' -or $_.token -like 'DRIVER_IDENTITY*' -or $_.token -like 'COMPILE_SOURCE_SET*') -and $_.actual -ne $_.expect })
Write-Output ('ASSERTIONS=' + $assertions.Count + ' ' + $(if($assertionFailures.Count -eq 0){'PASS(new-gates)'}else{'FAIL(new-gates)'}))
if($failed.Count -gt 0 -or $assertionFailures.Count -gt 0){ exit 1 }
exit 0
