param([switch]$ExpectRegression)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/boss-bars-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($relative in @('src/EtgMultiplayerBosses.cs', 'decompiled/GameUIBossHealthController.cs',
    'tests/BossBarTests.cs', 'tests/test_boss_bars.ps1')) {
    $source = Join-Path $project $relative
    $snapshot = Join-Path $inputs (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
function Extract-Method([string]$source, [string]$name, [string]$indent) {
    $matches = [regex]::Matches($source, '(?ms)^' + $indent + '(?:private|public) (?:static )?[^\r\n]*\b' +
        $name + '\([^\r\n]*\).*?^' + $indent + '\}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $matches[0].Value
}
$body = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerBosses.cs'))
$native = [IO.File]::ReadAllText((Join-Path $inputs 'GameUIBossHealthController.cs'))
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Text; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('TickBossSync', 'ClearBossBars', 'ClearBossState')) { $pieces.Add((Extract-Method $body $name '        ')) }
if ($body.Contains('private void UpdateClientBossBars(')) {
    $pieces.Add((Extract-Method $body 'UpdateClientBossBars' '        '))
    foreach ($field in @('bossBarHealth', 'bossBarRoom')) {
        $match = [regex]::Matches($body, '(?m)^        private [^\r\n]*\b' + $field + '[^\r\n]*;')
        if ($match.Count -ne 1) { throw "Field extraction mismatch: $field" }
        $pieces.Add($match[0].Value)
    }
}
$pieces.Add('} public partial class GameUIBossHealthController {')
foreach ($name in @('RegisterBossHealthHaver', 'DeregisterBossHealthHaver', 'ClearExtraBarData', 'DisableBossHealth')) {
    $pieces.Add((Extract-Method $native $name "`t"))
}
$pieces.Add('}')
$extracted = Join-Path $run 'Methods.cs'
[IO.File]::WriteAllText($extracted, $pieces -join "`r`n")
@($manifest) + @([pscustomobject]@{ source='extracted methods'; snapshot=$extracted; sha256=(Get-FileHash -LiteralPath $extracted).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$exe = Join-Path $run 'BossBarTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
    $extracted (Join-Path $inputs 'BossBarTests.cs') 2>&1 | Set-Content -LiteralPath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $run" }
$output = @(& $exe)
$exit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $run 'result.log')
$expected = 'FAIL: first death retains native two-segment denominator'
$passed = if ($ExpectRegression) { $exit -ne 0 -and $output -contains $expected } else { $exit -eq 0 }
$output
if (-not $passed) { throw "Boss bar test failed: $run" }
$mutations = @(
    @{ Name='rebuild-on-death'; Before='if (removalsOnly && visible.Count > 0)'; After='if (false)';
       Expected='FAIL: first death retains native two-segment denominator' },
    @{ Name='omit-deregister'; Before='entry.Value.DeregisterBossHealthHaver(entry.Key);'; After='{}';
       Expected='FAIL: surviving full-health twin occupies half bar' },
    @{ Name='omit-health'; Before='health.ForceSetCurrentHealth(frame.health);'; After='{}';
       Expected='FAIL: either first target decreases combined fraction' },
    @{ Name='omit-max-health'; Before='health.SetHealthMaximum(frame.maximum);'; After='{}';
       Expected='FAIL: host maximum-health change reflected' },
    @{ Name='ignore-controller-change'; Before=' || previous != BossController(health)'; After='';
       Expected='FAIL: routing change rebuilds unchanged signature' },
    @{ Name='all-changes-are-removals'; Before='removalsOnly = false;'; After='removalsOnly = removalsOnly;';
       Expected='FAIL: routing change rebuilds unchanged signature' },
    @{ Name='omit-expiry'; Before='Time.unscaledTime - bossReceivedAt <= 3f'; After='true';
       Expected='FAIL: expired frames clear bars' },
    @{ Name='ignore-room'; Before='player.CurrentRoom.area.basePosition != frame.room'; After='false';
       Expected='FAIL: other room cannot display old bar' },
    @{ Name='ignore-authority-visibility'; Before='(frame.flags & 2) == 0 || actor.healthHaver == null'; After='actor.healthHaver == null';
       Expected='FAIL: authority visibility required' },
    @{ Name='ignore-session'; Before='!sessionStarted || !CanCreateEnemyDummies()'; After='!CanCreateEnemyDummies()';
       Expected='FAIL: offline never mirrors boss bars' }
)
if (-not $ExpectRegression) {
    $original = [IO.File]::ReadAllText($extracted)
    foreach ($mutation in $mutations) {
        if (-not $original.Contains($mutation.Before)) { throw "Missing mutation anchor: $($mutation.Name)" }
        $mutantSource = Join-Path $run ($mutation.Name + '.cs')
        [IO.File]::WriteAllText($mutantSource, $original.Replace($mutation.Before, $mutation.After))
        $mutantExe = Join-Path $run ($mutation.Name + '.exe')
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$mutantExe" `
            $mutantSource (Join-Path $inputs 'BossBarTests.cs') 2>&1 |
            Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '-compile.log'))
        if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
        $mutantOutput = @(& $mutantExe)
        $mutantExit = $LASTEXITCODE
        $mutantOutput | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log'))
        if ($mutantExit -eq 0 -or $mutantOutput -notcontains $mutation.Expected) {
            throw "Mutation not caught at expected check: $($mutation.Name)"
        }
        Write-Output "MUTATION-REJECTED $($mutation.Name)"
    }
}
@{ passed=$passed; expectedRegression=[bool]$ExpectRegression; exitCode=$exit;
    mutationCount=$(if ($ExpectRegression) { 0 } else { $mutations.Count });
    nativeUnityExecution=$false; nativeMethodsExtracted=4; fractionCalculation='native LateUpdate formula, modeled UI' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json')
Write-Output "EVIDENCE $run"
