#requires -Version 7.0
# #83 故障双魔眼材质离线门：只验本 lane 自有文件自洽，不启动游戏、不碰产品进程、不写仓库跟踪文件。
#
# 检查项（逐项 PASS/FAIL，任何一项失败退出码非 0）：
#   1. PS7 AST：本脚本可被 PowerShell 解析器解析，0 error；
#   2. 文件存在：src/EtgMultiplayerGlitchBeholsterRules.cs、src/EtgMultiplayerGlitchBeholster.cs、
#      tests/GlitchBeholsterMaterialRulesTests.cs；
#   3. 规则常量：房名/Shader 名字面量与原生 BeholsterController.cs:71/:76 逐字符一致；
#   4. 实现锚点：usesOverrideMaterial=true / material.shader=shader / ShaderCache.Acquire(ShaderName) /
#      Dungeon.IsGlitchDungeon=true / ShouldApply(IsClient,...) 各恰 1 次；
#   5. 实现禁项（只看代码行，不含注释）：0 次 SetHealthMaximum / ForceSetCurrentHealth /
#      GlitchWorldHealthModifier / BecomeGlitchChest / AIActor.Spawn / WarpToPoint / LoadLevel /
#      wip/84-scream2 —— 即"不二次施加血量、不碰旁支、不传送/不生成"；
#   6. 接线点：src/EtgMultiplayerMod.cs 里 RestoreReplicaGlitchBeholsterVisuals 出现 0 次 = queued
#      （#93 令牌未释放，见 PREREG §4.3）、恰 1 次且形如 RestoreReplicaGlitchBeholsterVisuals(st); = wired、
#      >1 次 = FAIL；
#   7. csc v4（-langversion:5，与产品同一种）编译规则+单测并运行：必须 exit 0 且 SUMMARY failures=0
#      （-NoCompile 时跳过并记 SYNTAX_OK_COMPILE_DEFERRED，用于构建冻结期）；
#   8. 5 个突变必须被拒绝（编译通过但运行退出码非 0 且输出 FAIL 行）。
#
# 默认输出 build/issue83-material-offline-<stamp>（build/ 不入 Git）。
[CmdletBinding()]
param([string]$Out, [switch]$NoCompile)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$rules = Join-Path $project 'src\EtgMultiplayerGlitchBeholsterRules.cs'
$impl = Join-Path $project 'src\EtgMultiplayerGlitchBeholster.cs'
$unit = Join-Path $PSScriptRoot 'GlitchBeholsterMaterialRulesTests.cs'
$mod = Join-Path $project 'src\EtgMultiplayerMod.cs'
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$build = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $project ('build' + [IO.Path]::DirectorySeparatorChar + 'issue83-material-offline-' + $stamp)
}
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $build.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a child of build/ for -Out.'
}
New-Item -ItemType Directory -Path $build -Force | Out-Null

$items = [Collections.Generic.List[object]]::new()
$failed = 0
function Add-Item([string]$name, [bool]$ok, [string]$detail) {
    $script:items.Add([pscustomobject]@{ name = $name; ok = $ok; detail = $detail })
    if (-not $ok) { $script:failed++; Write-Output ('FAIL ' + $name + ': ' + $detail) }
    else { Write-Output ('PASS ' + $name + ': ' + $detail) }
}
function Get-CodeOnly([string[]]$lines) {
    return (@($lines | Where-Object { $_.TrimStart() -notlike '//*' }) -join "`n")
}
function Get-Count([string]$text, [string]$needle) {
    if ($needle.Length -eq 0) { return 0 }
    return [regex]::Matches($text, [regex]::Escape($needle)).Count
}

# ---------------------------------------------------------------- 1. PS7 AST
$tokens = $null; $errors = $null
[void][System.Management.Automation.Language.Parser]::ParseFile($PSCommandPath, [ref]$tokens, [ref]$errors)
Add-Item 'ast.self' ($errors.Count -eq 0) ('errors=' + $errors.Count)

# ---------------------------------------------------------------- 2. files
$present = (Test-Path -LiteralPath $rules -PathType Leaf) -and (Test-Path -LiteralPath $impl -PathType Leaf) -and
    (Test-Path -LiteralPath $unit -PathType Leaf) -and (Test-Path -LiteralPath $mod -PathType Leaf)
Add-Item 'files.exist' $present ('rules/impl/unit/mod all present=' + $present)
if (-not $present) {
    $items | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'offline-result.json') -Encoding utf8NoBOM
    exit 1
}

# ---------------------------------------------------------------- 3. rules constants
$rulesText = [IO.File]::ReadAllText($rules).Replace("`r`n", "`n")
$roomAnchor = 'public const string RoomName = "DoubleBeholsterRoom01";'
$shaderAnchor = 'public const string ShaderName = "Brave/Internal/Glitch";'
Add-Item 'rules.room-name' ($rulesText.Contains($roomAnchor)) $roomAnchor
Add-Item 'rules.shader-name' ($rulesText.Contains($shaderAnchor)) $shaderAnchor

# ---------------------------------------------------------------- 4. impl anchors
$implText = [IO.File]::ReadAllText($impl).Replace("`r`n", "`n")
$implCode = Get-CodeOnly ([IO.File]::ReadAllLines($impl))
$anchors = @(
    @{ name = 'override'; needle = 'sprite.usesOverrideMaterial = true;'; count = 1 },
    @{ name = 'material-instance'; needle = 'Material material = sprite.renderer.material;'; count = 1 },
    @{ name = 'shader-assign'; needle = 'material.shader = shader;'; count = 1 },
    @{ name = 'shader-acquire'; needle = 'ShaderCache.Acquire(GlitchBeholsterRules.ShaderName)'; count = 1 },
    @{ name = 'dungeon-flag'; needle = 'manager.Dungeon.IsGlitchDungeon = true;'; count = 1 },
    @{ name = 'rules-gate'; needle = 'GlitchBeholsterRules.ShouldApply(IsClient, controller != null, roomName)'; count = 1 },
    @{ name = 'no-health-write'; needle = 'SetHealthMaximum'; count = 0 },
    @{ name = 'no-current-health-write'; needle = 'ForceSetCurrentHealth'; count = 0 }
)
foreach ($anchor in $anchors) {
    $observed = Get-Count $implCode $anchor.needle
    Add-Item ('impl.' + $anchor.name) ($observed -eq $anchor.count) ('count=' + $observed + ' expected=' + $anchor.count)
}
foreach ($needle in @('GlitchWorldHealthModifier', 'BecomeGlitchChest', 'AIActor.Spawn(', 'WarpToPoint', 'LoadLevel(', 'wip/84-scream2')) {
    $observed = Get-Count $implCode $needle
    Add-Item ('impl.forbidden.' + $needle.Replace('/', '-').Replace('(', '').Replace(')', '').Replace('.', '-')) ($observed -eq 0) ('count=' + $observed)
}

# ---------------------------------------------------------------- 5. call site
$modText = [IO.File]::ReadAllText($mod)
$callCount = Get-Count $modText 'RestoreReplicaGlitchBeholsterVisuals'
if ($callCount -eq 0) {
    Add-Item 'call-site' $true 'queued (#93 token not released; insert after src/EtgMultiplayerMod.cs:2560)'
} elseif ($callCount -eq 1) {
    $wired = [regex]::IsMatch($modText, '(?m)^\s*RestoreReplicaGlitchBeholsterVisuals\(st\);\s*$')
    Add-Item 'call-site' $wired ('wired=' + $wired + ' count=1')
} else {
    Add-Item 'call-site' $false ('count=' + $callCount + ' (must be 0=queued or 1=wired)')
}

# ---------------------------------------------------------------- 6/7. compile + mutations
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if ($NoCompile) {
    Add-Item 'csharp.deferred' $true 'NoCompile: AST + anchors only; compile/mutations deferred during the build freeze'
} else {
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'csc v4 is missing.' }
    $exe = Join-Path $build 'GlitchBeholsterMaterialRulesTests.exe'
    $compileLog = & $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" $rules $unit 2>&1
    $compileExit = $LASTEXITCODE
    Add-Item 'unit.compile' ($compileExit -eq 0 -and (Test-Path -LiteralPath $exe)) ('exit=' + $compileExit + ' log=' + (@($compileLog) -join ' '))
    if ($compileExit -ne 0) {
        $items | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'offline-result.json') -Encoding utf8NoBOM
        exit 1
    }
    $runLog = & $exe 2>&1
    $runExit = $LASTEXITCODE
    $summary = @($runLog | Where-Object { $_ -match '^SUMMARY ' })
    $passLines = @($runLog | Where-Object { $_ -match '^PASS ' }).Count
    Add-Item 'unit.run' ($runExit -eq 0 -and $summary.Count -eq 1 -and $summary[0] -match 'failures=0' -and $passLines -ge 15)         ('exit=' + $runExit + ' pass=' + $passLines + ' ' + ($summary -join ' '))
    if ($runExit -ne 0) { $runLog | ForEach-Object { Write-Output $_ } }

    $mutations = @(
        @{ name = 'drop-client-gate';
           old = 'return isClient && hasBeholsterController && IsGlitchRoomName(prototypeRoomName);';
           new = 'return hasBeholsterController && IsGlitchRoomName(prototypeRoomName);' },
        @{ name = 'drop-controller-gate';
           old = 'return isClient && hasBeholsterController && IsGlitchRoomName(prototypeRoomName);';
           new = 'return isClient && IsGlitchRoomName(prototypeRoomName);' },
        @{ name = 'contains-room-name';
           old = '&& string.Equals(prototypeRoomName, RoomName, StringComparison.Ordinal);';
           new = '&& prototypeRoomName.Contains(RoomName);' },
        @{ name = 'shader-name-drift';
           old = 'public const string ShaderName = "Brave/Internal/Glitch";';
           new = 'public const string ShaderName = "Brave/Internal/Glitchy";' },
        @{ name = 'null-room-accepted';
           old = "return !string.IsNullOrEmpty(prototypeRoomName)`n                && string.Equals(prototypeRoomName, RoomName, StringComparison.Ordinal);";
           new = "return string.IsNullOrEmpty(prototypeRoomName)`n                || string.Equals(prototypeRoomName, RoomName, StringComparison.Ordinal);" }
    )
    foreach ($mutation in $mutations) {
        if (-not $rulesText.Contains($mutation.old)) {
            Add-Item ('mutation.' + $mutation.name) $false 'the mutation anchor is stale; update the gate, not the rules'
            continue
        }
        $mutatedPath = Join-Path $build ('mutated-' + $mutation.name + '.cs')
        [IO.File]::WriteAllText($mutatedPath, $rulesText.Replace($mutation.old, $mutation.new), [Text.UTF8Encoding]::new($false))
        $mutatedExe = Join-Path $build ('mutated-' + $mutation.name + '.exe')
        $mutatedCompile = & $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$mutatedExe" $mutatedPath $unit 2>&1
        if ($LASTEXITCODE -ne 0) {
            Add-Item ('mutation.' + $mutation.name) $false ('mutation did not compile: ' + (@($mutatedCompile) -join ' '))
            continue
        }
        $mutatedLog = & $mutatedExe 2>&1
        $mutatedExit = $LASTEXITCODE
        $hasFail = @($mutatedLog | Where-Object { $_ -match '^FAIL ' }).Count -gt 0
        Add-Item ('mutation.' + $mutation.name) ($mutatedExit -ne 0 -and $hasFail)             ('exit=' + $mutatedExit + ' failLines=' + @($mutatedLog | Where-Object { $_ -match '^FAIL ' }).Count)
    }
}

# ---------------------------------------------------------------- result
$status = if ($failed -ne 0) { 'OFFLINE_FAIL' } elseif ($NoCompile) { 'SYNTAX_OK_COMPILE_DEFERRED' } else { 'OFFLINE_PASS' }
$result = [ordered]@{
    schema = 1; issue = 83; instance = 'bossintro-glitchbeholster-material'; status = $status
    compileExecuted = (-not $NoCompile)
    rules = 'src/EtgMultiplayerGlitchBeholsterRules.cs'; rulesSha256 = (Get-FileHash -LiteralPath $rules).Hash
    implementation = 'src/EtgMultiplayerGlitchBeholster.cs'; implementationSha256 = (Get-FileHash -LiteralPath $impl).Hash
    unitTest = 'tests/GlitchBeholsterMaterialRulesTests.cs'; unitSha256 = (Get-FileHash -LiteralPath $unit).Hash
    build = $build; passed = ($failed -eq 0); failed = $failed; items = $items
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $build 'offline-result.json') -Encoding utf8NoBOM
Write-Output ('MATERIAL-OFFLINE ' + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + ' status=' + $status + ' items=' + $items.Count + ' failed=' + $failed)
if ($failed -eq 0) { exit 0 }
exit 1
