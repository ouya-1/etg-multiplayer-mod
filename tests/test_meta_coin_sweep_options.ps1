param()
# #355 最小离线准入/接线门：只解析和执行纯函数，不启动 runner/Unity，不编译或改源。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$failures = [Collections.Generic.List[string]]::new()
$count = 0
function Assert-Check([bool]$Ok, [string]$Name) {
    $script:count++
    if (-not $Ok) { $failures.Add($Name) }
}
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$probePath = Join-Path $PSScriptRoot 'RealPlayPickupSweep.cs'
$wrapperPath = Join-Path $PSScriptRoot 'test_meta_coin_sweep_native.ps1'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_meta_coin_sweep.ps1'
$runnerAst = $null
foreach ($path in @($runnerPath, $wrapperPath, $analyzerPath, $PSCommandPath)) {
    $tokens = $null; $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
    Assert-Check ($errors.Count -eq 0) ('parse-' + (Split-Path -Leaf $path) + ':' + (@($errors | ForEach-Object { $_.Message }) -join '|'))
    if ($path -eq $runnerPath) { $runnerAst = $ast }
}
foreach ($name in @('Assert-MetaSweepAdmission','Get-MetaSweepLaunchArguments')) {
    $nodes = @($runnerAst.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name }, $true))
    Assert-Check ($nodes.Count -eq 1) ('one-pure-helper-' + $name)
    if ($nodes.Count -eq 1) { Invoke-Expression $nodes[0].Extent.Text }
}
if ($failures.Count -eq 0) {
    $cases = @(
        @{ requested=$false; kind='Currency'; conflict=$false; roles=2; capture='unity'; rejected=$false },
        @{ requested=$true; kind='Currency'; conflict=$false; roles=2; capture='unity'; rejected=$false },
        @{ requested=$true; kind='Meta'; conflict=$false; roles=2; capture='unity'; rejected=$false },
        @{ requested=$false; kind='Meta'; conflict=$false; roles=2; capture='unity'; rejected=$true },
        @{ requested=$true; kind='Meta'; conflict=$true; roles=2; capture='unity'; rejected=$true },
        @{ requested=$true; kind='Meta'; conflict=$false; roles=3; capture='unity'; rejected=$true },
        @{ requested=$true; kind='Meta'; conflict=$false; roles=2; capture='desktop'; rejected=$true },
        @{ requested=$true; kind='unknown'; conflict=$false; roles=2; capture='unity'; rejected=$true }
    )
    foreach ($case in $cases) {
        $rejected = $false
        try { Assert-MetaSweepAdmission -PickupSweep $case.requested -PickupSweepKind $case.kind -ConflictingMode $case.conflict -RoleCount $case.roles -ScreenshotCapture $case.capture }
        catch { $rejected = $true }
        Assert-Check ($rejected -eq $case.rejected) ('admission-' + ($case | ConvertTo-Json -Compress))
    }
    Assert-Check (@(Get-MetaSweepLaunchArguments $false 'Currency').Count -eq 0) 'default-no-new-argv'
    Assert-Check (@(Get-MetaSweepLaunchArguments $true 'Currency').Count -eq 0) 'ordinary-sweep-no-new-argv'
    Assert-Check ((@(Get-MetaSweepLaunchArguments $true 'Meta') -join '|') -ceq '-etgm-pickup-sweep-kind|Meta') 'meta-exact-real-argv'
}
$runner = [IO.File]::ReadAllText($runnerPath)
$probe = [IO.File]::ReadAllText($probePath)
$wrapper = [IO.File]::ReadAllText($wrapperPath)
$analyzer = [IO.File]::ReadAllText($analyzerPath)
Assert-Check ($runner.Contains("[ValidateSet('Currency','Meta')][string]`$PickupSweepKind = 'Currency'")) 'Currency-default-preserved'
Assert-Check ($runner.Contains('$argsList += @(Get-MetaSweepLaunchArguments')) 'runner-uses-tested-argv-helper'
Assert-Check ($runner.Contains('Assert-MetaSweepAdmission -PickupSweep')) 'runner-uses-tested-admission-helper'
Assert-Check ($runner.Contains('if ($PickupSweep -and ($PickupHotfix')) 'existing-sweep-mutual-exclusion-retained'
Assert-Check ($runner.Contains('$names = [regex]::Matches($block') -and $runner.Contains("(Join-Path `$inputs 'RealPlayPickupSweep.cs')")) 'live-and-CompileOnly-source-set'
Assert-Check ($probe.Contains('if (Arg("-etgm-pickup-sweep-kind") == "Meta")') -and $probe.Contains('yield return MetaCoinSweepChecks();')) 'real-CSharp-dispatch'
Assert-Check ($probe.Contains('string sweepCase = "pickup-sweep-2p";') -and $probe.Contains('walletDelta == items')) 'ordinary-body-still-present'
$metaAt = $probe.IndexOf('// #355 独立受控诊断')
Assert-Check ($metaAt -ge 0) 'meta-owned-section'
if ($metaAt -ge 0) {
    $meta = $probe.Substring($metaAt)
    Assert-Check ($meta -notmatch '\.Pickup\s*\(') 'no-direct-Pickup-call'
    Assert-Check ($meta -notmatch '=\s*[^;\r\n]*\.PreventPickup\s*=(?!=)') 'no-PreventPickup-write'
    Assert-Check ($meta -notmatch 'ClearInputOverride|SetInputOverride|ClearAllInput|RegisterStatChange|carriedConsumables\.Currency\s*=') 'no-input-unlock-or-balance-mint'
    foreach ($text in @('groundLootTracePath','Path.Combine(output, "meta-coin-product-trace.log")','MetaSweepTeardown',
        'MetaSweepPickupPrefix','MetaSweepPickupPostfix','playerPrimary','playerInCoinRoom','coinRoom','playerRoom','row.walking',
        '0x40-receive','create-replica-postfix','on-native-meta-pickup','native-meta-drop',
        'TargetAutomaticSprite','renderer.isVisible','ForceMoveToPoint','META_CURRENCY','MetaSweepWriteResult','finally')) {
        Assert-Check ($meta.Contains($text)) ('meta-wiring-' + $text)
    }
}
foreach ($text in @("ValidateSet('meta-coin-sweep-2p')","'-PickupSweepKind','Meta'","'-RoleCount','2'",
    "'-HostSaveDirectory'","'-ClientSaveDirectory'","'-UserAuthorizedLive'","'-SaveProtectionWaived'",
    'exit $probeExit','meta-coin-entry.json','GameDirectory','EtgMultiplayerMod.dll')) {
    Assert-Check ($wrapper.Contains($text)) ('wrapper-' + $text)
}
foreach ($text in @('ac1-position-and-form-','ac1-stable-visible-window-','ac2-native-walk-pickup-',
    'ac3-corresponding-removal-','ac4-independent-result','recorded-observation','blocked','native-pickup-prefix')) {
    Assert-Check ($analyzer.Contains($text)) ('analyzer-' + $text)
}
foreach ($failure in $failures) { 'FAIL ' + $failure }
'META355 OPTIONS ' + $(if ($failures.Count -eq 0) {'PASS'} else {'FAIL'}) + ' checks=' + $count + ' failures=' + $failures.Count
'边界：准入真值表与静态接线，不是 C# 编译通过、Harmony 实机安装通过或产品功能验收。'
if ($failures.Count -ne 0) { exit 1 }
exit 0
