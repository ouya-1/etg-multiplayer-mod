param([string]$SourceRoot = '', [string]$OutputDirectory = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (-not $SourceRoot) { $SourceRoot = $project }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build/next-round/live-regression-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $out.StartsWith([IO.Path]::GetFullPath((Join-Path $project 'build/next-round')) + '\',
        [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Preserving existing evidence.' }
$null = New-Item -ItemType Directory -Path $out
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using UnityEngine; using Steamworks; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($spec in @(
    @{File='EtgMultiplayerRooms.cs'; Methods=@('PublishNetworkRoom','RemoteEntrySealGuard')},
    @{File='EtgMultiplayerEnvironment.cs'; Methods=@('PublishHangingTriggered')},
    @{File='EtgMultiplayerProjectiles.cs'; Methods=@('TickProjectileSync')},
    @{File='EtgMultiplayerMagnificence.cs'; Methods=@('ResetMagnificenceRun')}
)) {
    $path = Resolve-EtgmSrc $SourceRoot $spec.File
    $text = [IO.File]::ReadAllText($path)
    foreach ($name in $spec.Methods) {
        $matches = [regex]::Matches($text, '(?ms)^        (?:private|public) (?:static )?\w+ ' +
            [regex]::Escape($name) + '\(.*?^        \{.*?^        \}')
        if ($matches.Count -ne 1) { throw "Extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    Copy-Item -LiteralPath $path -Destination (Join-Path $out $spec.File)
}
$path = Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerPickups.cs'
$text = [IO.File]::ReadAllText($path)
$drain = [regex]::Match($text, '(?ms)^        private void DrainPendingPickupSpawns\(\).*?^        \}')
if ($drain.Success) { $pieces.Add($drain.Value) }
else {
    # Before extraction into a method, the same drain was inline in TickSharedPickups.
    $drain = [regex]::Match($text, '(?ms)^                    int budget = 4;.*?^                    \}')
    if (-not $drain.Success) { throw 'Extraction mismatch: pickup drain' }
    $pieces.Add("private void DrainPendingPickupSpawns() {`r`n" + $drain.Value + "`r`n}")
}
Copy-Item -LiteralPath $path -Destination (Join-Path $out 'EtgMultiplayerPickups.cs')
$pieces.Add('public partial class SteamP2PTransport {')
$path = Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerSteamTransport.cs'
$text = [IO.File]::ReadAllText($path)
$matches = [regex]::Matches($text, '(?ms)^            public bool TryReceiveSteam\(.*?^            \{.*?^            \}')
if ($matches.Count -ne 1) { throw 'Extraction mismatch: TryReceiveSteam' }
$pieces.Add($matches[0].Value)
$pieces.Add('} } }')
Copy-Item -LiteralPath $path -Destination (Join-Path $out 'EtgMultiplayerSteamTransport.cs')
$extracted = Join-Path $out 'ProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'Live20260929Tests.cs'
Copy-Item -LiteralPath $fixture -Destination (Join-Path $out 'Live20260929Tests.cs')
$exe = Join-Path $out 'Live20260929Tests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed.' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'results.log')
$code = $LASTEXITCODE
Get-ChildItem -LiteralPath $out -File | Where-Object Extension -eq '.cs' |
    Get-FileHash | Select-Object Path,Hash | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
Write-Output "EVIDENCE $out"
exit $code
