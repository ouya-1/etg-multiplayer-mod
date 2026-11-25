param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $outputRoot) { throw 'OutputDirectory must be fresh.' }
$null = New-Item -ItemType Directory -Path $outputRoot
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerKeyOptions.cs'))
if ($source -notmatch '(?s)harmony\.Patch\(rebuild,.*?postfix: new HarmonyMethod\(\s*typeof\(EtgMultiplayerPlugin\)\.GetMethod\("OptionsBindingsInitializedPostfix"\)') {
    throw 'Complete native binding rebuild must run the navigation postfix.'
}
$slice = Join-Path $outputRoot 'Navigation.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source (Join-Path $project 'src') -Out $slice `
    -Members @{ 'EtgMultiplayerKeyOptions.cs' = @('LinkMultiplayerKeyRows') }
$exe = Join-Path $outputRoot 'KeyBindingNavigation.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -langversion:5 `
    "-out:$exe" $slice (Join-Path $PSScriptRoot 'KeyBindingNavigationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Navigation fixture compilation failed.' }
& $exe | Tee-Object -FilePath (Join-Path $outputRoot 'result.txt')
if ($LASTEXITCODE -ne 0) { throw 'Navigation fixture failed.' }
