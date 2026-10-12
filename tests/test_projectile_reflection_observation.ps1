param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith($project + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must stay within the workspace.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$sources = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs')) {
    Join-Path $Source $name
})
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionObservationTests.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$manifest = @(foreach ($path in @($sources) + @($fixture, $PSCommandPath, $csc)) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    sourceCompilation='Four complete product files; no member extraction or product stand-ins'
    inputBinding='Compile original inputs directly; SHA256 verified before and after; no source/library copies'
    boundary='Pure invocation/observation format and actor identity; not native state restoration, plugin, handoff delivery or authentication'
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    pluginIntegration=$false;checks=0;failures=@()
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
try {
    $exe = Join-Path $Out 'projectile-reflection-observation.exe'
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe', "/out:$exe") + $sources + @($fixture)
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_OBSERVATION_CHECKS=(\d+) FAIL=(\d+) UNITY=0 NETWORK=0$')
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous reflection observation summary.' }
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.path)"
        }
    }
    if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or
        ($result.testExit -notin @(0, 1)) -or ([bool]$ExpectFailure -ne ($failed -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = if ($failed -gt 0) { 'FAIL_ACTUAL_PRODUCT_PATH' } else { 'PASS_OFFLINE_OBSERVATION_NOT_DELIVERY' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
$result | ConvertTo-Json -Depth 8
