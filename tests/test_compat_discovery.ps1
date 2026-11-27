#requires -Version 7.0
param([switch] $AcceptDuplicate)
$ErrorActionPreference='Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
$out = Join-Path $env:TEMP ('etgm-compat-discovery-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"output=$out"
$discovery = Join-Path $src 'EtgMultiplayerCompatDiscovery.cs'
if ($AcceptDuplicate) {
    $text = [IO.File]::ReadAllText($discovery)
    $from = 'candidates.TryGetValue(key, out previous) ? -1 : i'
    if (!$text.Contains($from)) { throw 'Control not applicable' }
    $discovery = Join-Path $out 'AcceptDuplicate.cs'
    [IO.File]::WriteAllText($discovery,$text.Replace($from,'candidates.TryGetValue(key, out previous) ? previous : i'))
}
$exe = Join-Path $out 'discovery.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" $discovery (Join-Path $src 'EtgMultiplayerCompatPickups.cs') (Join-Path $PSScriptRoot 'CompatDiscoveryTests.cs')
if ($LASTEXITCODE) { throw "Compile failed: $LASTEXITCODE" }
& $exe
exit $LASTEXITCODE
