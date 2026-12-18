#requires -Version 7.0
param(
    [string]$OutputDirectory = (Join-Path $env:TEMP ('reinforcement-' + [guid]::NewGuid().ToString('N'))),
    [string]$SourceRevision = '',
    [switch]$ExpectAllocationFailure
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temporary = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $temporary -or (Test-Path -LiteralPath $output)) { throw 'Fresh TEMP child required.' }
for ($ancestor = $temporary; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{ status='incomplete'; baseline=$SourceRevision; compileExit=$null; testExit=$null; nativeExecution=$false; cleanup='pending' }
try {
    $sources = @()
    foreach ($name in @('EtgMultiplayerReinforcementVfxWire.cs', 'EtgMultiplayerProjectileWire.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
        $text = if ($SourceRevision) {
            $lines = git -C $project show "${SourceRevision}:src/$name"
            if ($LASTEXITCODE) { throw "Missing source: $name" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project "src/Networking/$name")) }
        $path = Join-Path $output $name
        [IO.File]::WriteAllText($path, $text)
        $sources += $path
        $generated.Add($path)
    }
    if (-not $SourceRevision) { $sources += Join-Path $project 'src/Networking/EtgMultiplayerPacketSlice.cs' }
    $sources += Join-Path $PSScriptRoot '../fixtures/ReinforcementVfxWireTests.cs'
    $sources += Join-Path $PSScriptRoot '../../../support/restored-companions/ReinforcementWireAllocationTests.cs'
    $executable = Join-Path $output 'ReinforcementWireAllocationTests.exe'
    $generated.Add($executable)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $compiler -nologo -noconfig "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll" -utf8output -codepage:65001 -optimize+ -langversion:5 -main:ReinforcementWireAllocationTests "-out:$executable" @sources 2>&1 |
        Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    $result.compileExit = $LASTEXITCODE
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
    $lines = @(& $executable 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $lines | Write-Output
    $summary = @($lines | Where-Object { $_ -match '^REINFORCEMENT_ALLOCATION semanticChecks=\d+ checks=\d+ failures=\d+$' })
    $expectedFailures = if ($ExpectAllocationFailure) { 3 } else { 0 }
    $expectedExit = if ($ExpectAllocationFailure) { 1 } else { 0 }
    $allocationFailures = @($lines | Where-Object { $_ -match '^FAIL encode allocates only its returned packet:' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch "failures=$expectedFailures$" -or
        $allocationFailures.Count -ne $expectedFailures -or $result.testExit -ne $expectedExit) { throw 'Unexpected regression result.' }
    $result.status = 'passed-offline'
} catch { $result.error = $_.Exception.Message; throw }
finally {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Owner changed.' }
    if (@(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) { throw 'Active consumer.' }
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $output -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected generated path.' }
        Remove-Item -LiteralPath $path
    }
    $result.cleanup = 'Generated source and executable removed; logs/results retained.'
    $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
