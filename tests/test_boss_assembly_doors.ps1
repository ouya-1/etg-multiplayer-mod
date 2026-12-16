function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-assembly-doors-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputDirectory = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputDirectory -Force
$source = Resolve-EtgmSrc $project 'EtgMultiplayerBossAssembly.cs'
$fixtureSource = Join-Path $PSScriptRoot 'BossAssemblyDoorTests.cs'
$manifest = foreach ($path in @($source, $fixtureSource, $PSCommandPath)) {
    $snapshot = Join-Path $inputDirectory (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
$body = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerBossAssembly.cs'))
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using HarmonyLib; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('InstallBossAssemblyHooks', 'BossAssemblyDoorPrefix', 'ClientBossDoorProximityHeld')) {
    $matches = [regex]::Matches($body, '(?ms)^        (?:private|public) (?:static )?[^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('}')
$extracted = Join-Path $run 'BossDoorMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $inputDirectory 'BossAssemblyDoorTests.cs'
@($manifest) + @([pscustomobject]@{ source = 'extracted product methods'; snapshot = $extracted;
    sha256 = (Get-FileHash -LiteralPath $extracted).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'BossDoorTests.exe'
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Boss door compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Boss door regression failed: $run" }
$mutations = @(
    foreach ($method in @('DoUnseal', 'Update', 'UnsealInternal', 'Open')) {
        $remaining = @('DoUnseal', 'Update', 'UnsealInternal', 'Open') | Where-Object { $_ -ne $method }
        @{
            Name = "missing-hook-$method"
            Before = 'new[] { "DoUnseal", "Update", "UnsealInternal", "Open" }'
            After = 'new[] { ' + (($remaining | ForEach-Object { '"' + $_ + '"' }) -join ', ') + ' }'
            Expected = "FAIL installs phase guard on $method"
        }
    }
    @{
        Name = 'boarding-released-early'
        Before = 'gate.phase < 2'
        After = 'gate.phase < 1'
        Expected = 'FAIL boarding blocks native Update'
    }
    @{
        Name = 'committed-door-still-held'
        Before = 'gate.phase < 2'
        After = 'gate.phase < 3'
        Expected = 'FAIL committed allows native Update'
    }
    @{
        Name = 'unrelated-door-held'
        Before = 'gate.door == __instance'
        After = 'true'
        Expected = 'FAIL unrelated door is not held'
    }
    @{
        Name = 'unbound-door-held'
        Before = 'gate.bound && '
        After = ''
        Expected = 'FAIL unbound door is not held'
    }
    @{
        Name = 'offline-door-held'
        Before = 'plugin == null || !plugin.sessionStarted || __instance == null'
        After = 'plugin == null || __instance == null'
        Expected = 'FAIL offline allows native Update'
    }
    @{
        Name = 'client-combat-proximity-bypass'
        Before = 'if (proximity && plugin.ClientBossDoorProximityHeld(gate)) return false;'
        After = ''
        Expected = 'FAIL BOSS_DOOR_ONLY_UNSEALS client combat cannot auto-open from an empty native enemy list'
    }
    @{
        Name = 'client-clear-entry-blocked'
        Before = 'if (proximity && plugin.ClientBossDoorProximityHeld(gate))'
        After = 'if (plugin.ClientBossDoorProximityHeld(gate))'
        Expected = 'FAIL committed client native clear entry remains available DoUnseal'
    }
    @{
        Name = 'authoritative-enemies-ignored'
        Before = ' || state.enemies > 0'
        After = ''
        Expected = 'FAIL client live enemy count alone blocks proximity'
    }
    @{
        Name = 'authoritative-seal-ignored'
        Before = ' || (state.flags & 1) != 0'
        After = ''
        Expected = 'FAIL client authoritative seal alone blocks proximity'
    }
    @{
        Name = 'missing-authority-fails-open'
        Before = 'return !networkRooms.TryGetValue(gate.key, out state) || (state.flags & 1) != 0 || state.enemies > 0;'
        After = 'return networkRooms.TryGetValue(gate.key, out state) && ((state.flags & 1) != 0 || state.enemies > 0);'
        Expected = 'FAIL client missing room authority cannot auto-open'
    }
    @{
        Name = 'outside-player-held'
        Before = ' || gm.PrimaryPlayer.CurrentRoom != gate.room'
        After = ''
        Expected = 'FAIL remote combat does not seize an outside player''s door'
    }
    @{
        Name = 'host-combat-authority-overridden'
        Before = '!IsClient || gate.phase != 2'
        After = 'gate.phase != 2'
        Expected = 'FAIL host committed proximity remains native'
    }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($extracted)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 |
        Tee-Object -FilePath (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $output = @(& $mutantExe)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or $output -notcontains $mutation.Expected) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
Write-Output "BOSS-DOOR-EVIDENCE $run"
