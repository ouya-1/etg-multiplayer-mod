param([string]$BeforeSource, [switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/boss-intro-minimap-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force
$manifest = @(foreach ($path in @((Join-Path $project 'src/EtgMultiplayerBosses.cs'),
    (Join-Path $PSScriptRoot 'BossIntroMinimapTests.cs'), $PSCommandPath)) {
    $snapshot = Join-Path $inputs (Split-Path $path -Leaf)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
})
function Extract([string]$source) {
    $parts = @('public partial class EtgMultiplayerPlugin {')
    foreach ($name in 'BeginClientBossIntro','EndClientBossIntro') {
        $matches = [regex]::Matches($source, '(?ms)^        private void ' + $name + '\(\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Extraction mismatch: $name" }
        $parts += $matches[0].Value
    }
    return ($parts + '}') -join "`r`n"
}
function Run([string]$name, [string]$text, [string]$failure='') {
    $cs = Join-Path $out "$name.cs"
    [IO.File]::WriteAllText($cs, $text)
    $exe = Join-Path $out "$name.exe"
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $cs `
        (Join-Path $inputs 'BossIntroMinimapTests.cs') 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Compile $name failed: $compile" }
    $log = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log")
    if ($failure) {
        if ($exit -eq 0 -or -not ($log -match [regex]::Escape($failure))) { throw "Counterexample absent $name : $log" }
    } elseif ($exit -ne 0) { throw "Regression failed: $log" }
    return $log
}
$methods = Extract (Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerBosses.cs') -Raw)
$log = Run 'current' $methods
if ($BeforeSource) {
    $path = (Resolve-Path -LiteralPath $BeforeSource).Path
    $snapshot = Join-Path $inputs 'BeforeBosses.cs'
    Copy-Item -LiteralPath $path -Destination $snapshot
    $manifest += [pscustomobject]@{ source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
    $null = Run 'before' (Extract (Get-Content -LiteralPath $snapshot -Raw)) 'intro hides minimap'
}
$count = 0
if ($Mutations) {
    $cases = @(
        @('Hide', 'bossIntroMinimap.TemporarilyPreventMinimap = true;', ''),
        @('Collapse', 'bossIntroMinimap.ToggleMinimap(false);', ''),
        @('Save', 'bossSavedPreventMinimap = bossIntroMinimap.TemporarilyPreventMinimap;', 'bossSavedPreventMinimap = false;'),
        @('Restore', 'bossIntroMinimap.TemporarilyPreventMinimap = bossSavedPreventMinimap;', ''),
        @('Owner', 'bossIntroMinimap.TemporarilyPreventMinimap = bossSavedPreventMinimap;', 'Minimap.Instance.TemporarilyPreventMinimap = bossSavedPreventMinimap;'),
        @('Release', 'bossIntroMinimap = null;', ''),
        @('BeginTwice', 'if (clientBossIntro) return;', ''),
        @('SceneCleanup', 'if (!clientBossIntro) return;', 'if (!clientBossIntro || GameManager.Instance == null) return;')
    )
    foreach ($case in $cases) {
        if (-not $methods.Contains($case[1])) { throw "Mutation target absent: $($case[0])" }
        $null = Run $case[0] ($methods.Replace($case[1], $case[2])) 'FAIL:'
        $count++
    }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json')
[ordered]@{ status='PASS'; output=$log; mutantsRejected=$count; counterexample=[bool]$BeforeSource; nativeUnityExecution=$false } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
$log
"BOSS-MINIMAP $out mutants=$count"
