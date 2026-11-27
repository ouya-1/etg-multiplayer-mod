param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-ui-nickname-clip-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Actual SettlementShortName and both FitHudLabel overloads, plus the two verbatim SettlementBuildView label/tooltip assignments. Row container, source names and display budgets are CLR boundary inputs. No name transport, Steam, font glyph/pixel rendering, full settlement view or Unity execution; surrogate codepoints only, not grapheme layout.' }
$failure = $null
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerHud.cs', 'EtgMultiplayerScoreboard.cs')) {
        if ($SourceRevision) {
            $sources[$file] = (git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$file") -join "`n"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read source revision: $file" }
        } else {
            $sources[$file] = [IO.File]::ReadAllText((Join-Path $sourceRoot $file))
        }
    }
    $members = [Collections.Generic.List[string]]::new()
    $hud = [regex]::Matches($sources['EtgMultiplayerHud.cs'], '(?ms)^        (?:private|internal) static string FitHudLabel\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if ($hud.Count -ne 2) { throw 'Expected both actual HUD label overloads.' }
    foreach ($member in $hud) { $members.Add($member.Value) }
    $shortName = [regex]::Matches($sources['EtgMultiplayerScoreboard.cs'], '(?ms)^        private string SettlementShortName\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if ($shortName.Count -ne 1) { throw 'Settlement short-name extraction failed.' }
    $members.Add($shortName[0].Value)
    $assignments = [regex]::Matches($sources['EtgMultiplayerScoreboard.cs'], '(?m)^                row\.tooltip = name;\r?\n                row\.label = SettlementShortName\(name\);')
    if ($assignments.Count -ne 1) { throw 'Actual settlement label/tooltip projection changed.' }
    $members.Add('private SettlementViewRow ProjectSettlementName(string name) { var row = new SettlementViewRow();' + $assignments[0].Value + 'return row; }')
    $slice = Join-Path $run.Scratch 'UiNicknameProduct.cs'
    [IO.File]::WriteAllText($slice, 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'UiNicknameClipTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), $slice, (Join-Path $PSScriptRoot 'UiNicknameClipTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw 'UI nickname regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'UI_NICKNAME_CLIP checks=89 failures=0') { throw 'UI nickname regression failed.' }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
