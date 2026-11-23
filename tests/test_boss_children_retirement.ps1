#requires -Version 7
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'), [string]$OutputDirectory, [switch]$NoMutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (!$OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('boss-children-retirement-' + [guid]::NewGuid().ToString('N')) }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -or (Test-Path -LiteralPath $run)) { throw 'OUTPUT_NOT_FRESH_TEMP_CHILD' }
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
try {
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$lifetime = Join-Path $SourceDirectory 'EtgMultiplayerBossPresentationLifetime.cs'
$lifetimeTest = Join-Path $PSScriptRoot 'BossPresentationLifetimeTests.cs'
$exe = Join-Path $run 'BossPresentationLifetimeTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $lifetime $lifetimeTest
if ($LASTEXITCODE -ne 0) { throw 'Lifetime compilation failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'lifetime.log')
if ($LASTEXITCODE -ne 0) { throw 'Lifetime regression failed' }
$source = Join-Path $SourceDirectory 'EtgMultiplayerBossChildren.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using EtgMultiplayer; using UnityEngine; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('HasStreamedBossDeath', 'TryRetainStreamedBossTerminal', 'RetainBossChildrenForDeath', 'TryGetBossChildrenActor',
    'HandleBossChildren', 'PruneBossChildren', 'DropBossChildren', 'ClearBossChildren')) {
    $matches = [regex]::Matches($body, '(?ms)^        private [^{;]+\b' + $name + '\([^;{]*\)\s*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$world = Join-Path $SourceDirectory 'EtgMultiplayerWorld.cs'
$worldBody = [IO.File]::ReadAllText($world)
$builder = [regex]::Matches($worldBody, '(?ms)^        private byte\[\] BuildEnemyRemovalPacket\([^;{]*\)\s*\{.*?^        \}')
if ($builder.Count -ne 1) { throw 'Removal builder extraction mismatch' }
$pieces.Add($builder[0].Value)
$pieces.Add('}')
$admission = Join-Path $SourceDirectory 'EtgMultiplayerCompanionAdmission.cs'
$flag = [regex]::Matches([IO.File]::ReadAllText($admission), 'public const byte DeathFlagsSilentRetire\s*=\s*0x04;|public const byte DeathFlagsDisplacerImage\s*=\s*0x08;')
if ($flag.Count -ne 2) { throw 'Removal flag extraction mismatch' }
$pieces.Add('internal static class CompanionAdmission { ' + (($flag | ForEach-Object { $_.Value }) -join ' ') + ' }')
$extracted = Join-Path $run 'BossChildrenRetirementMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'BossChildrenRetirementTests.cs'
$dependencies = @('EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerRetiring.cs',
    'EtgMultiplayerTombstoneLedger.cs') | ForEach-Object { Join-Path $SourceDirectory $_ }
$exe = Join-Path $run 'BossChildrenRetirementTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $lifetime @dependencies
if ($LASTEXITCODE -ne 0) { throw 'Retirement compilation failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'retirement.log')
if ($LASTEXITCODE -ne 0) { throw 'Retirement regression failed' }
$mutations = @(
    @{ Name = 'silent-as-boss-death'; Before = 'removal[8 + 3 * i + 2] = CompanionAdmission.DeathFlagsSilentRetire;';
        After = 'removal[8 + 3 * i + 2] = DeathFlagsBoss;';
        Expected = 'FAIL silent retirement overrides both boss death flags without affecting neighbours' },
    @{ Name = 'ungated-terminal'; Before = '(flags & DeathFlagsStreamedBoss) == 0 || ';
        After = ''; Expected = 'FAIL ordinary removal cannot retain death show' },
    @{ Name = 'omit-streamed-terminal'; Before = 'removal[8 + 3 * i + 2] |= DeathFlagsStreamedBoss;';
        After = ';'; Expected = 'FAIL host retention marks terminal' },
    @{ Name = 'collision-on'; Before = 'body.CollideWithOthers = false;';
        After = ''; Expected = 'FAIL all gameplay collision off' },
    @{ Name = 'late-frame-resurrection'; Before = 'if (IsEnemyTombstoned(id) && !retiring) return;';
        After = ''; Expected = 'FAIL late state cannot recreate retired display' },
    @{ Name = 'skip-material-dispose'; Before = 'if (part.material != null) UnityEngine.Object.Destroy(part.material);';
        After = ''; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'skip-phantom-dispose'; Before = 'if (part.phantomMaterial != null) UnityEngine.Object.Destroy(part.phantomMaterial);';
        After = ''; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'ownership-by-current-role'; Before = 'if (retirement.lifetime.IsReplica)';
        After = 'if (IsClient)'; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'orphan-capacity-unbounded'; Before = 'if (bossChildrenFrames.Count >= 32) return;';
        After = ''; Expected = 'FAIL orphan countdown frames respect admission capacity' },
    @{ Name = 'orphan-no-expiry'; Before = 'Time.unscaledTime - entry.Value.receivedAt > 10f';
        After = 'false'; Expected = 'FAIL orphan countdown frames expire and free capacity' },
    @{ Name = 'stale-actor-view'; Before = ' || actor != entry.Value.actor';
        After = ''; Expected = 'FAIL actor replacement discards old countdown frame and view' }
)
foreach ($mutation in $(if ($NoMutations) { @() } else { $mutations })) {
    $original = [IO.File]::ReadAllText($extracted)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture $lifetime @dependencies
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = @(& $mutantExe 2>&1)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $oldPreference
    $text = $output -join "`n"
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
Write-Output "BOSS-CHILDREN-RETIREMENT-EVIDENCE $run"
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_CONSUMER' }
    foreach ($item in Get-ChildItem -LiteralPath $run -File) {
        if ($item.Extension -notin @('.cs', '.exe')) { continue }
        if ($item.DirectoryName -ne $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'OUTPUT_ITEM_INVALID' }
        Remove-Item -LiteralPath $item.FullName -Confirm:$false
    }
    Write-Output "CLEANUP generated source/executables removed; logs retained: $run"
}
exit 0
