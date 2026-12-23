#requires -Version 7.0
param([string]$SourceRevision = '', [switch]$ExpectAllocationFailure,
    [ValidateRange(-1,20)][int]$ExpectedAllocationFailures = -1,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-wire1292-' + [Guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temporary = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $temporary) { throw 'Output must be a direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output must be fresh.' }
for ($ancestor = $temporary; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{ status = 'blocked'; revision = $SourceRevision; compileExit = $null; testExit = $null;
    semanticFailures = $null; allocationFailures = $null; expectedAllocationFailures = $null;
    cleanup = 'pending'; error = $null;
    nativeExecution = $false; window = 'NOT_USED' }
Write-Output "PRESENTATION_WIRE_OUTPUT $output"
try {
    $sources = @()
    foreach ($name in @('EtgMultiplayerEnemyLaserWire.cs','EtgMultiplayerEnemyVfxWire.cs',
        'EtgMultiplayerEnemyHealthWire.cs',
        'EtgMultiplayerProjectileWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs')) {
        $path = Join-Path $output $name
        $text = if ($SourceRevision) {
            $lines = git -C $project show "${SourceRevision}:src/$name"
            if ($LASTEXITCODE) { throw "Cannot read $name at $SourceRevision" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project "src/Networking/$name")) }
        [IO.File]::WriteAllText($path, $text)
        $generated.Add($path)
        $sources += $path
    }
    $sources += @(
        (Join-Path $PSScriptRoot '../../../support/restored-companions/EnemyLaserWireTests.cs'),
        (Join-Path $PSScriptRoot '../fixtures/EnemyVfxWireTests.cs'),
        (Join-Path $PSScriptRoot '../../../support/restored-companions/EnemyHealthWireTests.cs'),
        (Join-Path $PSScriptRoot '../../../support/restored-companions/EnemyPresentationWireAllocationTests.cs')
    )
    $executable = Join-Path $output 'EnemyPresentationWireAllocationTests.exe'
    $generated.Add($executable)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $compiler -nologo -noconfig "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll" -utf8output -codepage:65001 -optimize+ -langversion:5 -main:EnemyPresentationWireAllocationTests "-out:$executable" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $output 'compile.log') | Out-Host
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit) { throw 'Compilation failed.' }
    $lines = @(& $executable 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $output 'result.log') -Encoding utf8
    $lines | Write-Output
    $summary = @($lines | Where-Object { $_ -match '^PRESENTATION_WIRE checks=\d+ semanticFailures=\d+ allocationFailures=\d+$' })
    if ($summary.Count -ne 1) { throw 'Missing result summary.' }
    $null = $summary[0] -match 'semanticFailures=(\d+) allocationFailures=(\d+)'
    $result.semanticFailures = [int]$Matches[1]
    $result.allocationFailures = [int]$Matches[2]
    $expectedFailures = if ($ExpectedAllocationFailures -ge 0) { $ExpectedAllocationFailures }
        elseif ($ExpectAllocationFailure) { 9 } else { 0 }
    $result.expectedAllocationFailures = $expectedFailures
    $expectedExit = if ($expectedFailures -gt 0) { 1 } else { 0 }
    if ($result.testExit -ne $expectedExit -or $result.semanticFailures -ne 0 -or
        $result.allocationFailures -ne $expectedFailures) { throw 'Unexpected semantic or allocation result.' }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
} finally {
    try {
        for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $generated) {
            if (!(Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path -Force
            if ($item.DirectoryName -ine $output -or $item.PSIsContainer -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated file ownership or location changed.' }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup = 'generated source and executable removed; logs retained'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed') { throw $result.error }
