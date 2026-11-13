#requires -Version 7.0
param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$run = Join-Path $tempRoot ('etgm-adrenaline-offline-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
Write-Output ('ADRENALINE_OFFLINE_OUTPUT=' + $run)
$game = if ($GameDirectory) { [IO.Path]::GetFullPath($GameDirectory) } else { Split-Path -Parent $project }
$core = Join-Path $game 'BepInEx\core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$executable = Join-Path $run 'AdrenalineOfflineTests.exe'
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerAdrenaline.cs'),
    (Join-Path $project 'src\EtgMultiplayerAdrenalineWire.cs'),
    (Join-Path $PSScriptRoot 'AdrenalineOfflineTests.cs')
)
$identity = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerIdentity.cs'))
$methods = @()
foreach ($signature in @('private void RotateLocalIncarnation(string reason)', 'private void ReleasePeerOrigin(Peer peer)')) {
    $start = $identity.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Identity method missing: $signature" }
    $open = $identity.IndexOf('{', $start)
    $depth = 0
    $close = -1
    for ($index = $open; $index -lt $identity.Length; $index++) {
        if ($identity[$index] -eq '{') { $depth++ }
        elseif ($identity[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { $close = $index; break }
        }
    }
    if ($close -lt 0) { throw "Identity method body missing: $signature" }
    $methods += $identity.Substring($start, $close - $start + 1)
}
$identitySource = Join-Path $run 'ActualAdrenalineIdentity.cs'
[IO.File]::WriteAllText($identitySource, 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($methods -join "`n") + '}}')
$sources += $identitySource
$references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
    ForEach-Object { '/r:' + (Join-Path $core $_) }
try {
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /target:exe "/out:$executable" @references @sources
    if ($LASTEXITCODE -ne 0) { throw 'Adrenaline offline fixture compilation failed.' }
    & $executable $core
    if ($LASTEXITCODE -ne 0) { throw 'Adrenaline offline product-source checks failed.' }
}
finally {
    $absolute = (Resolve-Path -LiteralPath $run).Path
    if ($absolute -ne [IO.Path]::GetFullPath($run) -or
        -not $absolute.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Adrenaline scratch cleanup target changed.'
    }
    $current = Get-Item -LiteralPath $absolute -Force
    while ($null -ne $current) {
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw ('Adrenaline scratch ancestor is a reparse point: ' + $current.FullName)
        }
        $parent = [IO.Directory]::GetParent($current.FullName)
        $current = if ($null -ne $parent) { Get-Item -LiteralPath $parent.FullName -Force } else { $null }
    }
    $owner = (Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier])
    if ($owner.Value -ne [Security.Principal.WindowsIdentity]::GetCurrent().User.Value) {
        throw 'Adrenaline scratch belongs to a different owner.'
    }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ExecutablePath -eq $executable -or ($_.CommandLine -and $_.CommandLine.Contains($absolute))
    })
    if ($active.Count -ne 0) { throw 'Adrenaline scratch is still used by a process.' }
    Remove-Item -LiteralPath $absolute -Recurse -Force
    Write-Output 'ADRENALINE_OFFLINE_CLEANUP=REMOVED'
}
