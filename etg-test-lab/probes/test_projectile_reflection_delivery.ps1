param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith($project + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must stay within the workspace.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$sources = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs')) {
    Join-Path $Source $name
})
$fixture = Join-Path $PSScriptRoot '../offline/Gameplay/ProjectileReflectionDeliveryTests.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$manifest = @(foreach ($path in @($sources) + @($fixture, $PSCommandPath, $csc)) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    sourceCompilation='Eight complete product files; no member extraction or product stand-ins'
    inputBinding='Compile original inputs directly; SHA256 verified before and after; no duplicate source/library copies'
    boundary='Real message codec, bounded delivery, handoff and endpoint; fixture application dispatch and native delegates; direct fault injection plus real loopback UDP'
    nativeUnityExecution=$false;nativeReflectionExecution=$false;pluginDispatch=$false
    transportScope='Loopback UDP only; no game World envelope, Steam backend or real four-process topology'
    checks=0;udpDatagrams=0;failures=@()
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
try {
    $exe = Join-Path $Out 'projectile-reflection-delivery.exe'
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
    $summary = @($lines | Select-String '^REFLECTION_DELIVERY_CHECKS=(\d+) FAIL=(\d+) UNITY=0 NATIVE_REFLECTION=0 PLUGIN_DISPATCH=0 UDP_DATAGRAMS=(\d+)$')
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous reflection delivery summary.' }
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    $result.udpDatagrams = [int]$summary[0].Matches[0].Groups[3].Value
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.path)"
        }
    }
    if ($result.checks -lt 1 -or $result.udpDatagrams -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or
        ($result.testExit -notin @(0, 1)) -or ([bool]$ExpectFailure -ne ($failed -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = if ($failed -gt 0) { 'FAIL_ACTUAL_PRODUCT_PATH' } else { 'PASS_LOOPBACK_DELIVERY_NOT_PLUGIN_OR_NATIVE' }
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
