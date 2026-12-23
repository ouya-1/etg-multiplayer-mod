[CmdletBinding()]
param(
    [switch]$PostFix,
    [switch]$PreFix,
    [string]$OutputDirectory = '',
    [string]$BridgeSource = '',
    [string]$SdkDirectory = '',
    [string]$Compiler = '',
    [string]$ProbeSource = '',
    [switch]$NegativeControl,
    [string]$Baseline = 'dea93db3'
)
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$bridgeRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $project 'etg-test-lab/support/steam-evidence/OfflineFixture.ps1')
if ($PreFix -and ($PostFix -or $NegativeControl)) { throw '-PreFix cannot combine with -PostFix or -NegativeControl.' }
if ($PreFix -and -not $BridgeSource) { throw '-PreFix requires an explicit old BridgeSource.' }
if (-not $BridgeSource) { $BridgeSource = Join-Path $bridgeRoot 'src/etgm_steamnet_bridge.cpp' }
$BridgeSource = (Resolve-Path -LiteralPath $BridgeSource).Path
if (-not $SdkDirectory) { $SdkDirectory = Join-Path $bridgeRoot 'include/steam' }
$SdkDirectory = (Resolve-Path -LiteralPath $SdkDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $SdkDirectory 'isteamnetworkingsockets.h'))) { throw 'SDK headers missing.' }
if (-not $Compiler) { $Compiler = (Get-Command cl.exe -ErrorAction Stop).Source }
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$clang = [IO.Path]::GetFileName($Compiler) -match 'clang\+\+\.exe$'
if (-not $clang -and [IO.Path]::GetFileName($Compiler) -notin @('cl.exe', 'clang-cl.exe')) {
    throw 'Use configured MSVC/clang-cl or LLVM-MinGW clang++.'
}
$run = New-OfflineFixture $OutputDirectory 'etgm-steam-evidence-native-'
$result = [ordered]@{
    issue = 1282; status = 'running'; cleanup = 'pending'; runs = $run.Runs
    bridgeSource = $BridgeSource; sdkDirectory = $SdkDirectory; compiler = $Compiler
    baseline = $Baseline; boundary = 'Actual bridge C++; SDK interface stubs only. No Steam runtime or game.'
}
$failure = $null
try {
    $sourceRoot = Join-Path $run.Scratch 'src'
    $testsRoot = Join-Path $run.Scratch 'tests'
    $includeRoot = Join-Path $run.Scratch 'include'
    $steamRoot = Join-Path $includeRoot 'steam'
    foreach ($directory in @($sourceRoot, $testsRoot, $steamRoot)) { $null = New-Item -ItemType Directory -Path $directory }
    Copy-Item -LiteralPath (Join-Path $bridgeRoot 'include/etgm_steamnet_bridge.h') -Destination $includeRoot
    Copy-Item -LiteralPath (Join-Path $bridgeRoot 'src/etgm_steam_api_loader.h') -Destination $sourceRoot
    Get-ChildItem -LiteralPath $SdkDirectory -Filter '*.h' -File | Copy-Item -Destination $steamRoot
    $fixture = Join-Path $testsRoot 'registry_fixture.cpp'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'registry_fixture.cpp') -Destination $fixture
    if ($ProbeSource) {
        $probeText = Get-Content -LiteralPath $ProbeSource -Raw
        $requests = [regex]::Matches($probeText, '(?s)EgmNetSocketPairRequest\s+(?<name>request2?);(?<setup>.*?)api\.CreateSocketPair\(&\k<name>,')
        $calls = [regex]::Matches($probeText, 'api\.CreateSocketPair\(')
        if ($requests.Count -ne $calls.Count -or $requests.Count -eq 0) { throw 'Probe request extraction is incomplete.' }
        $generated = [Collections.Generic.List[string]]::new()
        $generated.Add('static void CaseProbeRequests(StubSockets* sockets) {')
        $generated.Add('const uint64_t token = kCtxToken, token1 = kCtxToken, token2 = kCtxToken;')
        $generated.Add('for (int round = 0; round < 100; ++round) {')
        foreach ($request in $requests) {
            $setup = $request.Groups['setup'].Value
            $end = $setup.LastIndexOf(';')
            if ($end -lt 0) { throw 'Probe request setup is missing.' }
            $generated.Add('{ EgmNetSocketPairRequest ' + $request.Groups['name'].Value + ';')
            $generated.Add($setup.Substring(0, $end + 1))
            $generated.Add('CheckProbePair(sockets, ' + $request.Groups['name'].Value + '); }')
        }
        $generated.Add('} }')
        [IO.File]::WriteAllLines((Join-Path $testsRoot 'probe_pair_requests.h'), $generated)
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'probe_pair_fixture.h') -Destination $testsRoot
        $result.probeRequests = $requests.Count
        $result.probeSource = [IO.Path]::GetFullPath($ProbeSource)
    }
    $source = Join-Path $sourceRoot 'etgm_steamnet_bridge.cpp'
    $labels = if ($NegativeControl) { @('candidate', 'baseline') } else { @('candidate') }
    foreach ($label in $labels) {
        if ($label -eq 'baseline') {
            $header = @(& git -C $project show ($Baseline + ':native/steamnet_bridge/include/etgm_steamnet_bridge.h'))
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read matching baseline ABI header.' }
            [IO.File]::WriteAllText((Join-Path $includeRoot 'etgm_steamnet_bridge.h'), ($header -join "`n"))
            $text = @(& git -C $project show ($Baseline + ':native/steamnet_bridge/src/etgm_steamnet_bridge.cpp'))
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline bridge source.' }
            [IO.File]::WriteAllText($source, ($text -join "`n"))
        } else { Copy-Item -LiteralPath $BridgeSource -Destination $source }
        $exe = Join-Path $run.Scratch ($label + '.exe')
        if ($clang) {
            $arguments = @('-std=c++14', '-fms-extensions', '-O2', '-static', '-DWIN32_LEAN_AND_MEAN',
                '-DNOMINMAX', '-D_CRT_SECURE_NO_WARNINGS', ('-I' + $includeRoot), $fixture,
                '-o', $exe, '-lkernel32', '-luser32', '-lversion', '-ladvapi32')
            if (-not $PreFix) { $arguments += '-DPOST_FIX' }
            if ($ProbeSource) { $arguments += '-DPROBE_REQUEST_FIXTURE' }
        } else {
            $arguments = @('/nologo', '/EHsc', '/std:c++14', '/W4', '/MT', '/O2', '/DWIN32_LEAN_AND_MEAN',
                '/DNOMINMAX', '/D_CRT_SECURE_NO_WARNINGS', ('/I' + $includeRoot),
                ('/Fo' + (Join-Path $run.Scratch ($label + '.obj'))), ('/Fe' + $exe), $fixture)
            if (-not $PreFix) { $arguments += '/DPOST_FIX' }
            if ($ProbeSource) { $arguments += '/DPROBE_REQUEST_FIXTURE' }
            $arguments += @('/link', '/MACHINE:X64', '/DYNAMICBASE', '/NXCOMPAT', '/MANIFEST:NO',
                'kernel32.lib', 'user32.lib', 'version.lib', 'advapi32.lib')
        }
        $compile = Invoke-OfflineFixtureProcess $run $Compiler $arguments ($label + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $check = Invoke-OfflineFixtureProcess $run $exe @() $label
        if ($label -eq 'baseline') {
            $failed = @($check.Text -split '\r?\n' | Where-Object { $_ -match '^\s+FAIL ' })
            if ($check.ExitCode -ne 1 -or $failed.Count -ne 2 -or
                @($failed | Where-Object { $_ -notmatch 'FAIL (handed delta matches runtime ownership|allocated equals handed plus bridge released)' }).Count) {
                throw $check.Text
            }
        } elseif ($check.ExitCode -ne 0) { throw $check.Text }
        if ($check.Text -notmatch 'S3-02 native fixture checks=\d+ failures=\d+') { throw 'Fixture summary missing.' }
        Write-Host $Matches[0]
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'passed'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_EVIDENCE_NATIVE passed'
