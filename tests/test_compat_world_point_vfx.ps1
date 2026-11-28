#requires -Version 7.0
# PR17（固定世界坐标的一次性物品特效）离线 CLR 测试 + 静态边界/红线断言。
# 支持通过 -SourceRoot 对任意基线（如 main e1dee0ab）或候选工作树执行同一套对照测试。
param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$resolvedRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$srcDir = Join-Path $resolvedRoot 'src'
$fixtureCs = Join-Path $PSScriptRoot 'CompatWorldPointVfxTests.cs'

$staticPassed = 0
$staticFailed = 0
function Assert-Static([string]$name, [bool]$cond, [string]$detail = '') {
    if ($cond) {
        $script:staticPassed++
        Write-Host "PASS static:$name"
    } else {
        $script:staticFailed++
        Write-Host ("FAIL static:$name" + $(if ($detail) { ": $detail" } else { '' }))
    }
}

$vfxFile = Join-Path $srcDir 'EtgMultiplayerCompatWorldPointVfx.cs'
$visualAssetsFile = Join-Path $srcDir 'EtgMultiplayerCompatVisualAssets.cs'
$modFile = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$worldFile = Join-Path $srcDir 'EtgMultiplayerWorld.cs'
$sessionFile = Join-Path $srcDir 'EtgMultiplayerSession.cs'
$policyFile = Join-Path $srcDir 'EtgMultiplayerTransportPolicy.cs'
$protoFile = Join-Path $srcDir 'EtgMultiplayerProtocol.cs'

$vfxExists = Test-Path -LiteralPath $vfxFile
Assert-Static 'product-file-exists' $vfxExists 'src/EtgMultiplayerCompatWorldPointVfx.cs missing'

$vfxText = if ($vfxExists) { [IO.File]::ReadAllText($vfxFile) } else { '' }
$modText = [IO.File]::ReadAllText($modFile)
$worldText = [IO.File]::ReadAllText($worldFile)
$sessionText = [IO.File]::ReadAllText($sessionFile)
$policyText = [IO.File]::ReadAllText($policyFile)
$protoText = [IO.File]::ReadAllText($protoFile)

# 剥掉整行注释，避免注释里提到禁止词被误判
$vfxCode = @(($vfxText -split "`r?`n") | ForEach-Object {
    if ($_.TrimStart().StartsWith('//')) { '' } else { $_ }
}) -join "`n"

# 1. 硬红线：绝不全局拦截 UnityEngine.Object.Instantiate
$hasInstantiatePatch = ($vfxCode -match 'typeof\s*\(\s*(UnityEngine\.)?Object\s*\)\s*,\s*"Instantiate"') -or
    ($vfxCode -match 'HarmonyPatch[^\n]*Instantiate')
Assert-Static 'no-global-instantiate-hook' ($vfxExists -and -not $hasInstantiatePatch) 'detected Instantiate patch'

# 2. 选定真实生成点 LootEngine.DoDefaultItemPoof，且全仓无其他冲突补丁/异型 __state
Assert-Static 'target-spawn-site-wired' ($vfxCode.Contains('typeof(LootEngine), "DoDefaultItemPoof"')) 'missing LootEngine.DoDefaultItemPoof patch'
$hasStateInVfx = $vfxCode -match '\b__state\b'
Assert-Static 'no-harmony-state-introduced' ($vfxExists -and -not $hasStateInVfx) 'PR17 patch must not introduce __state'

# 3. 禁止升 CompatibilityRevision（保持 384）
Assert-Static 'compat-revision-unchanged-384' ($protoText -match 'CompatibilityRevision\s*=\s*384\s*;') 'CompatibilityRevision must stay 384'

# 4. 正式消息号 0x3F，不占用 0x38-0x3A 与 0xC5，且默认回退对接 PR12 CompatApi
Assert-Static 'opcode-0x3F-declared' ($vfxCode.Contains('public const byte Message = 0x3F;')) 'missing finalized opcode 0x3F'
Assert-Static 'pr12-compat-api-fallback-wired' ($vfxCode.Contains('CompatApi.TryResolveVisualAsset<GameObject>') -and $vfxCode.Contains('CompatApi.TryGetVisualAssetKey')) 'missing PR12 CompatApi visual asset fallback'

# 5. 最薄接线检查（Mod / World / Session / TransportPolicy）
Assert-Static 'wiring-mod-install' ($modText.Contains('InstallCompatWorldPointVfxHooks(h);')) 'missing hook install in EtgMultiplayerMod.cs'
Assert-Static 'wiring-mod-tick' ($modText.Contains('TickCompatWorldPointVfx();')) 'missing tick in EtgMultiplayerMod.cs'
Assert-Static 'wiring-mod-client-dispatch' ($modText.Contains('type == CompatWorldPointVfxWire.Message')) 'missing client dispatch in EtgMultiplayerMod.cs'
Assert-Static 'wiring-mod-validate' ($modText.Contains('case CompatWorldPointVfxWire.Message:')) 'missing validate case in EtgMultiplayerMod.cs'
Assert-Static 'wiring-world-whitelist' ($worldText.Contains('|| type == CompatWorldPointVfxWire.Message')) 'missing world payload whitelist'
Assert-Static 'wiring-world-uplink' ($worldText.Contains('HandleCompatWorldPointVfxUplink(packet, connection);')) 'missing host uplink dispatch'
Assert-Static 'wiring-session-reset' ($sessionText.Contains('ResetCompatWorldPointVfxState(')) 'missing session reset'
Assert-Static 'wiring-policy-row' ($policyText.Contains('Row(0x3F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CompatWorldPointVfxWire.Message")')) 'missing transport policy row'

$clrPassed = 0
$clrFailed = 0
if ($vfxExists) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $outDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-compat-world-vfx-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $outDir
    $exe = Join-Path $outDir 'CompatWorldPointVfxTests.exe'
    try {
        & $csc /nologo /langversion:5 /codepage:65001 /warnaserror /target:exe "/out:$exe" $vfxFile $visualAssetsFile $fixtureCs
        if ($LASTEXITCODE -ne 0) {
            Assert-Static 'clr-csharp5-compile' $false "csc exit=$LASTEXITCODE"
        } else {
            Assert-Static 'clr-csharp5-compile' $true
            $lines = @(& $exe)
            $exeExit = $LASTEXITCODE
            foreach ($line in $lines) {
                Write-Host $line
                if ($line -match '^SUMMARY passed=(\d+) failed=(\d+)$') {
                    $clrPassed = [int]$Matches[1]
                    $clrFailed = [int]$Matches[2]
                }
            }
            if ($exeExit -ne 0 -and $clrFailed -eq 0) { $clrFailed = 1 }
        }
    } finally {
        if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
        if (Test-Path -LiteralPath $outDir) { [IO.Directory]::Delete($outDir) }
    }
} else {
    Write-Host 'SKIP clr-runtime-tests: src/EtgMultiplayerCompatWorldPointVfx.cs absent on target source root'
    $clrFailed = 1
}

$totalPassed = $staticPassed + $clrPassed
$totalFailed = $staticFailed + $clrFailed
Write-Host "TOTAL source=$resolvedRoot static_pass=$staticPassed static_fail=$staticFailed clr_pass=$clrPassed clr_fail=$clrFailed total_pass=$totalPassed total_fail=$totalFailed"
if ($totalFailed -gt 0) { exit 1 }
exit 0
