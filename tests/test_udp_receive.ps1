#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Reparse output ancestor.'
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$cecil = Join-Path (Split-Path $project -Parent) 'BepInEx/core/Mono.Cecil.dll'
$gameSystem = Join-Path (Split-Path $project -Parent) 'EtG_Data/Managed/System.dll'
$sources = @((Join-Path $project 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerUdpTransport.cs'), (Join-Path $PSScriptRoot 'UdpReceiveTests.cs'))
$inputs = @(@($sources) + @($PSCommandPath, $csc, $cecil, $gameSystem, (Join-Path $PSHOME 'pwsh.exe')) |
    ForEach-Object {
        [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
    })
$null = New-Item -ItemType Directory -Path $Out
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$exe = Join-Path $Out 'udp-receive.exe'
$result = [ordered]@{schema=1;issue=25;status='INCOMPLETE';checks=0;failures=@()
    compilerExit=$null;testExit=$null;powerShell=$PSVersionTable.PSVersion.ToString()
    boundary='Complete transport sources, real Windows CLR UDP loopback; Unity clock is injected. Mono IL is read-only evidence, not native performance acceptance.'}
try {
    & $csc /nologo /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exe" @sources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'UDP fixture compilation failed.' }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    if ($result.checks -ne 5 -or @($lines | Where-Object { $_ -match '^UDP_RECEIVE ' }).Count -ne 1) {
        throw 'Incomplete UDP fixture result.'
    }
    Add-Type -Path $cecil
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($exe)
    try {
        $plugin = @($assembly.MainModule.Types | Where-Object FullName -CEQ 'EtgMultiplayer.EtgMultiplayerPlugin')[0]
        $adapter = @($plugin.NestedTypes | Where-Object Name -CEQ 'UdpTransport')[0]
        $receive = @($adapter.Methods | Where-Object Name -CEQ 'Receive')[0]
        $calls = @($receive.Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and
            $_.Operand.DeclaringType.FullName -ceq 'System.Net.Sockets.UdpClient' -and $_.Operand.Name -ceq 'Receive'
        })
        $result.checks++
        $result.legacyReceiveCalls = $calls.Count
        if ($calls.Count) { $result.failures += 'FAIL no-per-packet-Mono-64KiB-allocation: UdpClient.Receive is still called.' }
    } finally { $assembly.Dispose() }
    $mono = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($gameSystem)
    try {
        $udp = @($mono.MainModule.Types | Where-Object FullName -CEQ 'System.Net.Sockets.UdpClient')[0]
        $receive = @($udp.Methods | Where-Object Name -CEQ 'Receive')[0]
        $result.monoReceiveAllocation = @($receive.Body.Instructions | Where-Object {
            $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Newarr -and
            $_.Operand.FullName -ceq 'System.Byte' -and $_.Previous.Operand -eq 65536
        } | ForEach-Object { [ordered]@{offset=$_.Offset;bytes=65536;method=$receive.FullName} })
    } finally { $mono.Dispose() }
    foreach ($input in $inputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    $result.status = if ($result.testExit -eq 0 -and $result.failures.Count -eq 0) { 'PASS_LOOPBACK' } else { 'FAIL_CONTRACT' }
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $cleanup = [ordered]@{status='NOT_ATTEMPTED';beforeBytes=0L;afterBytes=0L;removed=@()}
    try {
        Assert-PlainAncestors $Out
        $cleanup.beforeBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
        if (Test-Path -LiteralPath $exe -PathType Leaf) {
            $file = Get-Item -LiteralPath $exe
            if ($file.DirectoryName -ine $Out -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unsafe generated executable.'
            }
            $live = @(Get-Process | Where-Object { $_.Path -and $_.Path.Equals($exe, [StringComparison]::OrdinalIgnoreCase) })
            if ($live.Count) { throw 'UDP fixture still running.' }
            $cleanup.removed = @([ordered]@{path=$exe;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $exe).Hash})
            Remove-Item -LiteralPath $exe -ErrorAction Stop
        }
        $cleanup.status = 'CLEANED'
    } catch { $cleanup.status='BLOCKED'; $cleanup.error=$_.Exception.Message }
    $cleanup.afterBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
    $cleanup.retained = 'Input identities and bounded logs; byte totals exclude this result receipt.'
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 7
}
if ($result.status -cne 'PASS_LOOPBACK') { exit 1 }
