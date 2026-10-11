$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\death-summary-registry-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('src/EtgMultiplayerDeathSummary.cs','src/EtgMultiplayerDeathSummaryRegistry.cs',
    'src/EtgMultiplayerMod.cs','tests/DeathSummaryRegistryTests.cs','tests/test_death_summary_registry.ps1')
$manifest = foreach ($file in $files) {
    $target = Join-Path $run $file
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath (Join-Path $project $file) -Destination $target
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerDeathSummary.cs'))
$methods = [regex]::Matches($source, '(?ms)^        (?:private|public static) void (?:TickDeathSummary|InstallDeathSummaryHooks|DeathSummaryInitPrefix|DeathSummaryInitPostfix|DeathSummaryPagePostfix|RestoreDeathSummaryGameType|UnbindDeathSummary)\([^)]*\).*?^        \}')
if ($methods.Count -ne 7) { throw "Expected seven actual methods, found $($methods.Count)" }
$registry = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerDeathSummaryRegistry.cs'))
$baseline = $registry + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    (($methods | ForEach-Object Value) -join "`n") + "`n} }"
$baseline = $baseline.Replace("`r`n", "`n")
function Compile-Run([string]$Name, [string]$Text) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, "using System.Reflection; using HarmonyLib;`n" + $Text)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -utf8output "-out:$exe" `
        $cs (Join-Path $run 'tests/DeathSummaryRegistryTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $output = @(& $exe)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($output -match '^DEATH-SUMMARY-REGISTRY checks=')) { throw "Test did not finish: $Name" }
    return [pscustomobject]@{exit=$exit; output=$output -join "`n"}
}
$result = Compile-Run 'baseline' $baseline
if ($result.exit -ne 0) { throw $result.output }
Write-Host $result.output
$mutations = @(
    @('always-scan','if (deathSummaryDiscoverySeeded && deathSummaryLifecycleHooked) return;','',
        'one bootstrap not per-frame scan'),
    @('no-fallback','deathSummaryDiscoverySeeded && deathSummaryLifecycleHooked','deathSummaryDiscoverySeeded',
        'partial hook failure preserves legacy discovery'),
    @('active-only','GetComponentsInChildren<AmmonomiconDeathPageController>(true)',
        'GetComponentsInChildren<AmmonomiconDeathPageController>(false)','inactive left and active right'),
    @('duplicates','!deathSummaryKnownPages.Contains(page)','true','duplicate initialization deduplicated'),
    @('hidden-active','active == null && page.gameObject.activeInHierarchy','active == null','hidden clears all bound references'),
    @('mix-books','if (page.transform.root != root) continue;','','different books never mixed'),
    @('no-prune','deathSummaryKnownPages.RemoveAt(i);','','destroyed pruned and active book retained'),
    @('stale-session-seed','deathSummaryDiscoverySeeded = false;','','session end clears registry and seed'),
    @('keep-session-registry','deathSummaryKnownPages.Clear();','','session end clears registry and seed'),
    @('no-finalizer-restore','if (Instance != null) Instance.RestoreDeathSummaryGameType();','',
        'finalizer restores temporary native state'),
    @('swallow-native-error','return __exception;','return null;','finalizer preserves native exception'),
    @('offline-init','if (Instance == null || (!Instance.hosting && !Instance.IsClient)) return;',
        'if (Instance == null) return;','offline native initialization unchanged'),
    @('right-not-immediate',"Instance.CaptureDeathSummaryEquipment(__instance);`n            Instance.TickDeathSummary(0f);",
        'Instance.CaptureDeathSummaryEquipment(__instance);','short-lived page applied after equipment capture')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.output.Contains("FAIL $($m[3])")) { throw "Mutation not caught: $($m[0])" }
    Write-Host "MUTATION REJECTED $($m[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerMod.cs'))
foreach ($call in @('InstallDeathSummaryHooks(h);','TickDeathSummary(dt);')) {
    if (-not $mod.Contains($call)) { throw "Missing product wiring: $call" }
}
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=2} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Host "DEATH-SUMMARY-REGISTRY $run (offline; no FPS/network evidence)"
