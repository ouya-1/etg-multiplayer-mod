#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
$core = Join-Path $GameRoot 'BepInEx/core'
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
$build = (Resolve-Path (Join-Path $PSScriptRoot '../../../../build')).Path
$plugin = (Resolve-Path (Join-Path $build 'EtgMultiplayerMod.dll')).Path
$probe = Join-Path $build ('HitDamageIL-' + [guid]::NewGuid().ToString('N') + '.exe')
$references = foreach ($lib in '0Harmony','MonoMod.Utils','Mono.Cecil') { '/r:' + (Join-Path $core "$lib.dll") }
try {
    & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /optimize+ "/out:$probe" @references (Join-Path $PSScriptRoot 'HitDamageHarmonyTests.cs')
    if ($LASTEXITCODE) { throw 'IL probe compilation failed' }
    & $probe $core $managed $plugin
    if ($LASTEXITCODE) { throw 'IL probe failed' }
} finally {
    if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe }
}
