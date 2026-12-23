# Offline gate for the teammate presentation evidence capture
# (etg-test-lab/probes/TeammatePresentationCapture.cs + etg-test-lab/support/restored-companions/TeammatePresentationCaptureTests.cs).
#
# Both sources are plain .NET: the capture reads the product by reflection and the self-check builds
# a fake product surface, so csc can compile them with a console Main and run every case without
# Unity, without the product assembly and without starting the game.  This script only compiles and
# runs that self-check; it does not launch the game, deploy a plugin or touch a save.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $csc
$out = Join-Path ([IO.Path]::GetTempPath()) ('teammate-presentation-offline-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
try {
    $capture = Join-Path $project 'etg-test-lab/probes/TeammatePresentationCapture.cs'
    $fixture = Join-Path $project 'etg-test-lab/support/restored-companions/TeammatePresentationCaptureTests.cs'
    $sources = @($capture,$fixture)
    foreach ($source in $sources) {
        if (!(Test-Path -LiteralPath $source)) {
            Write-Output ('TEAMMATE-PRESENTATION-OFFLINE FAIL missing ' + $source)
            exit 2
        }
    }
    $exe = Join-Path $out 'TeammatePresentationCaptureTests.exe'
    $compile = @(& $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$(Join-Path $framework 'System.dll')" "-r:$(Join-Path $framework 'System.Core.dll')" @sources 2>&1 |
        ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        Write-Output 'TEAMMATE-PRESENTATION-OFFLINE FAIL compile'
        $compile | Select-Object -First 20 | ForEach-Object { Write-Output ('  ' + $_) }
        exit 2
    }
    & $exe
    $testExit = $LASTEXITCODE
    if ($testExit -eq 0) {
        Write-Output 'TEAMMATE-PRESENTATION-OFFLINE PASS'
        exit 0
    }
    Write-Output ('TEAMMATE-PRESENTATION-OFFLINE FAIL exit=' + $testExit)
    exit 1
}
finally {
    Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue
}
