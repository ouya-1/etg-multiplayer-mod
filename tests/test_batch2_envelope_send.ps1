#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $env:TEMP ('etgm-2096-envelope-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($version in 'before','after') {
    $protocol = if ($version -eq 'before') { (git -C $root show '1c40238f:src/EtgMultiplayerProtocol.cs') -join "`n" }
        else { [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProtocol.cs')) }
    $source = Join-Path $out "$version.cs"
    [IO.File]::WriteAllText($source, $protocol)
    $exe = Join-Path $out "$version.exe"
    $arguments = @('/nologo', '/langversion:5', '/optimize+', "/out:$exe", $source,
        (Join-Path $root 'src/EtgMultiplayerReliableStream.cs'), (Join-Path $PSScriptRoot 'EnvelopeSendBudgetTests.cs'))
    if ($version -eq 'after') { $arguments += '/define:CANDIDATE' }
    & $compiler @arguments
    if ($LASTEXITCODE) { throw "Envelope compilation failed $version" }
    & $exe
    if ($LASTEXITCODE) { throw "Envelope send fixture failed $version" }
}
