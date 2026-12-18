#requires -Version 7.0
<#
.SYNOPSIS
    #260 协议 Revision 单一来源离线校验（票面逐字关闭条件）。
.DESCRIPTION
    只读静态校验协议常量与夹具引用，不编译、不跑 native、不写 local/。
    负控：-SourceDirectory 指向改值副本 + -ExpectRed 时，必须至少 1 条 FAIL 并输出
    REVISION_SYNC_NEGATIVE_CONFIRMED（exit 0）；全绿反而 exit 1。
.EXAMPLE
    pwsh -NoProfile -File etg-test-lab/contracts/test_protocol_revision_sync.ps1
.EXAMPLE
    pwsh -NoProfile -File etg-test-lab/contracts/test_protocol_revision_sync.ps1 -SourceDirectory <changed-copy> -ExpectRed
#>
param(
    [string]$SourceDirectory = '',
    [string]$TestsDirectory = '',
    [switch]$ExpectRed
)
$ErrorActionPreference = 'Stop'
# RF-5 fail-closed: 任何输入缺失/不可读/正则失败都不得被 catch 后 skip 或当成通过；
# 未捕获的终止错误也必须转成结构化 FAILED（exit 1），-ExpectRed 只在 failures>=1 时 exit 0。
trap {
    Write-Output ('REVISION_SYNC_FAILED fatal-error=' + $_.Exception.Message)
    exit 1
}
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$sourceRoot = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$testsRoot = if ($TestsDirectory) { (Resolve-Path -LiteralPath $TestsDirectory).Path } else { Join-Path $PSScriptRoot 'revision-inputs' }
$protocolPath = Join-Path $sourceRoot 'Networking/EtgMultiplayerProtocol.cs'
$identityPath = Join-Path $sourceRoot 'Session/EtgMultiplayerIdentity.cs'
$identityHostPath = Join-Path $sourceRoot 'Session/EtgMultiplayerSessionAuthorityAccess.cs'
# Prefer a canonical post-migration test or fixture if one has since been admitted.
# The copied source artifacts are read as data only; do not execute a fixture runner.
function Resolve-RevisionInput([string]$name) {
    if ($TestsDirectory) { return Join-Path $testsRoot $name }
    $copies = @(foreach($sub in 'offline','fixtures') {
        $base = Join-Path (Split-Path -Parent $PSScriptRoot) $sub
        if (Test-Path -LiteralPath $base) { Get-ChildItem -LiteralPath $base -File -Recurse -Filter $name }
    })
    if ($copies.Count -gt 1) { throw "ambiguous active revision input: $name" }
    if ($copies.Count -eq 1) { return $copies[0].FullName }
    if ($name.EndsWith('.ps1')) { return Join-Path $testsRoot ($name + '.source') }
    return Join-Path $testsRoot $name
}
$ownedRunnerPath = Resolve-RevisionInput 'test_owned_presentation.ps1'
$ownedFixturePath = Resolve-RevisionInput 'OwnedPresentationTests.cs'
$r13FixturePath = Resolve-RevisionInput 'R13ContractTests.cs'
$psmPath = Resolve-RevisionInput 'PlayerShotModelTests.cs'
$aiaFixturePath = Resolve-RevisionInput 'ActiveItemAuthorityTests.cs'
$aiaRunnerPath = Resolve-RevisionInput 'test_active_item_authority.ps1'

$checks = 0
$failures = @()
function Add-Result([string]$id, [bool]$ok, [string]$detail) {
    $script:checks++
    if ($ok) { Write-Output ('PASS ' + $id + ' ' + $detail) }
    else {
        $script:failures += ($id + ' ' + $detail)
        Write-Output ('FAIL ' + $id + ' ' + $detail)
    }
}
function Read-Text([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ('missing input: ' + $path) }
    return [IO.File]::ReadAllText($path)
}
function Get-LineNumber([string]$text, [int]$index) {
    if ($index -le 0) { return 1 }
    return ([regex]::Matches($text.Substring(0, $index), '\n')).Count + 1
}

# ---- V1 真源唯一 --------------------------------------------------------------------
$protocolText = Read-Text $protocolPath
$decls = @([regex]::Matches($protocolText, '(?m)^\s*public const byte Revision = (\d+);'))
$revision = if ($decls.Count -eq 1) { [int]$decls[0].Groups[1].Value } else { -1 }
$v1Ok = ($decls.Count -eq 1 -and $revision -ge 2 -and $revision -le 255)
Add-Result 'V1' $v1Ok ('source=' + $protocolPath + ' declarations=' + $decls.Count + ' wireRevision=' + $revision)
$compatDecls = @([regex]::Matches($protocolText, '(?m)^\s*public const int CompatibilityRevision = (\d+);'))
$compatibility = if ($compatDecls.Count -eq 1) { [int]$compatDecls[0].Groups[1].Value } else { -1 }
Add-Result 'C1' ($compatDecls.Count -eq 1 -and $compatibility -gt $revision) ('compatibility=' + $compatibility)

# ---- V2 Identity 别名 ---------------------------------------------------------------
$identityText = Read-Text $identityPath
$identityHostText = Read-Text $identityHostPath
$aliasPattern = '(?m)^\s*internal const byte ProtocolRevision = WireProtocol\.Revision;\s*$'
$hostAliasPattern = '(?m)^\s*private const byte ProtocolRevision = EtgMultiplayer\.ParticipantIdentityFlow\.ProtocolRevision;\s*$'
$aliasCount = ([regex]::Matches($identityText, $aliasPattern)).Count
$hostAliasCount = ([regex]::Matches($identityHostText, $hostAliasPattern)).Count
Add-Result 'V2' ($aliasCount -eq 1 -and $hostAliasCount -eq 1) ('identity=' + $identityPath + ' aliases=' + $aliasCount + ' host=' + $identityHostPath + ' hostAliases=' + $hostAliasCount)

# ---- V3 owned runner 动态化 ---------------------------------------------------------
$ownedRunner = Read-Text $ownedRunnerPath
$v3a = $ownedRunner.Contains('public const byte Revision = (\d+);')
$v3b = (-not [regex]::IsMatch($ownedRunner, '\$protocolRevision\s+-ne\s+\d+'))
$v3c = $ownedRunner.Contains('/\*REVISION\*/\d+')
$v3d = ($ownedRunner.Contains('.Replace($anchorToken') -and $ownedRunner.Contains('$r13AnchorToken'))
$v3e = ([regex]::IsMatch($ownedRunner, '\$r13Legal132Label[^\r\n]*\$protocolRevision') -and
        [regex]::IsMatch($ownedRunner, '\$r13Reject131Label[^\r\n]*\$previousRevision'))
$v3f = $ownedRunner.Contains('$previousRevision = $protocolRevision - 1')
$v3Ok = ($v3a -and $v3b -and $v3c -and $v3d -and $v3e -and $v3f)
Add-Result 'V3' $v3Ok ('readsSource=' + $v3a + ' noFixedGate=' + $v3b + ' anchorPattern=' + $v3c + ' tokenReplace=' + $v3d + ' dynamicLabels=' + $v3e + ' previous=' + $v3f)

# ---- V4 R13 夹具单源 ----------------------------------------------------------------
$r13Text = Read-Text $r13FixturePath
$r13Anchors = @([regex]::Matches($r13Text, '/\*REVISION\*/\d+'))
$r13AnchorLineOk = $false
if ($r13Anchors.Count -eq 1) {
    $r13AnchorLine = (Get-LineNumber $r13Text $r13Anchors[0].Index)
    $r13AnchorLineText = ([IO.File]::ReadAllLines($r13FixturePath))[$r13AnchorLine - 1]
    $r13AnchorLineOk = [bool]($r13AnchorLineText -match 'private const int CurrentProtocol')
}
$v4a = ($r13Anchors.Count -eq 1 -and $r13AnchorLineOk)
$injectedR13 = if ($v4a) { $r13Text.Replace($r13Anchors[0].Value, [string]$revision) } else { '' }
$v4b = ($injectedR13 -ne '' -and
        ([regex]::Matches($injectedR13, ('private const int CurrentProtocol = ' + $revision + ';'))).Count -eq 1 -and
        ([regex]::Matches($injectedR13, '/\*REVISION\*/\d+')).Count -eq 0)
$v4c = $r13Text.Contains('private const int PreviousProtocol = CurrentProtocol - 1;')
$gmNumeric = @([regex]::Matches($r13Text, 'GoodMetadata\(\s*(\d+)\s*,') | ForEach-Object { [int]$_.Groups[1].Value })
$gmNumericLines = @([regex]::Matches($r13Text, 'GoodMetadata\(\s*(\d+)\s*,') | ForEach-Object { (Get-LineNumber $r13Text $_.Index).ToString() + '=' + $_.Groups[1].Value })
$v4d = ($gmNumeric.Count -ge 3 -and @($gmNumeric | Where-Object { $_ -ne 64 }).Count -eq 0)
$v4e = (([regex]::Matches($r13Text, 'GoodMetadata\(CurrentProtocol, 5\), 2, CurrentProtocol, 5')).Count -eq 1 -and
        ([regex]::Matches($r13Text, 'GoodMetadata\(PreviousProtocol, 5\), 2, CurrentProtocol, 5')).Count -eq 1)
$v4Ok = ($v4a -and $v4b -and $v4c -and $v4d -and $v4e)
Add-Result 'V4' $v4Ok ('anchors=' + $r13Anchors.Count + ' anchorOnConstLine=' + $r13AnchorLineOk + ' injectedCurrentAndNoResidual=' + $v4b + ' previousDerived=' + $v4c + ' numericGoodMetadataLines=' + ($gmNumericLines -join ',') + ' symbolicControls=' + $v4e)

# ---- V5 Owned pin + runner 重写 ------------------------------------------------------
$ownedFixture = Read-Text $ownedFixturePath
$pinMatches = @([regex]::Matches($ownedFixture, 'private const byte ProtocolRevision = \d+;'))
$v5a = ($pinMatches.Count -eq 1)
$v5b = $ownedRunner.Contains('[regex]::Replace($fixtureText, $pinPattern')
Add-Result 'V5' ($v5a -and $v5b) ('pinLines=' + $pinMatches.Count + ' pinPatternRewrite=' + $v5b)

# ---- V6 AIA 动态（或显式 fallback） --------------------------------------------------
$aiaFixture = Read-Text $aiaFixturePath
$aiaRunner = Read-Text $aiaRunnerPath
$aiaAnchors = @([regex]::Matches($aiaFixture, '/\*REVISION\*/\d+'))
$aiaPlain = @([regex]::Matches($aiaFixture, 'const byte ProtocolRevision = \d+;'))
$aiaAnchorLineOk = $false
if ($aiaAnchors.Count -eq 1) {
    $aiaAnchorLine = (Get-LineNumber $aiaFixture $aiaAnchors[0].Index)
    $aiaAnchorLineText = ([IO.File]::ReadAllLines($aiaFixturePath))[$aiaAnchorLine - 1]
    $aiaAnchorLineOk = [bool]($aiaAnchorLineText -match 'private const byte ProtocolRevision')
}
if ($aiaAnchors.Count -eq 1 -and $aiaAnchorLineOk -and $aiaPlain.Count -eq 0) {
    $injectedAia = $aiaFixture.Replace($aiaAnchors[0].Value, [string]$revision)
    $v6b = (([regex]::Matches($injectedAia, ('const byte ProtocolRevision = ' + $revision + ';'))).Count -eq 1 -and
            ([regex]::Matches($injectedAia, '/\*REVISION\*/\d+')).Count -eq 0)
    $v6c = ($aiaRunner.Contains('/\*REVISION\*/\d+') -and $aiaRunner.Contains('.Replace(') -and
            $aiaRunner.Contains('$fixtureToCompile') -and $aiaRunner.Contains('fixtureRevisionAudit') -and
            $aiaRunner.Contains('revisionAnchorCount') -and $aiaRunner.Contains('revisionAnchorToken'))
    $v6d = ($aiaRunner.Contains('WIRE_PIN') -and $aiaRunner.Contains('$pins.fixtureRevision -ne $pins.protocolRevision'))
    Add-Result 'V6' ($v6b -and $v6c -and $v6d) ('mode=dynamic anchors=1 anchorOnConstLine=' + $aiaAnchorLineOk + ' injectedPinNoResidual=' + $v6b + ' runnerInjection=' + $v6c + ' honestPin=' + $v6d)
} else {
    $fallbackPin = @([regex]::Matches($aiaFixture, 'private const byte ProtocolRevision = (\d+);'))
    $fallbackValue = if ($fallbackPin.Count -eq 1) { [int]$fallbackPin[0].Groups[1].Value } else { -1 }
    $fallbackOk = ($fallbackPin.Count -eq 1 -and $fallbackValue -eq $revision)
    Add-Result 'V6' $fallbackOk ('mode=fallback INFO aia-fallback-mode pin=' + $fallbackValue + ' revision=' + $revision)
}

# ---- V7 PSM 全符号 ------------------------------------------------------------------
$psmText = Read-Text $psmPath
$v7a = $psmText.Contains('private const byte ProtocolRevision = WireProtocol.Revision;')
$v7b = ($psmText.Contains('ProtocolRevision - 1') -and $psmText.Contains('ProtocolRevision + 1'))
$v7c = $true
$forbidden = @([string]$revision, [string]($revision - 1), [string]($revision + 1))
$psmLines = [IO.File]::ReadAllLines($psmPath)
for ($i = 0; $i -lt $psmLines.Count; $i++) {
    $line = $psmLines[$i]
    # 白名单只覆盖修复后的 C1 六行：:510 正控行 + :525-528 mutated/两条 Require 文案行 + :529 恢复行。
    if ($line -notmatch 'packet\[7\] == ProtocolRevision|mutated\[7\]|previous revision accepted|next revision accepted') { continue }
    foreach ($token in $forbidden) {
        if ([regex]::IsMatch($line, ('(?<![A-Za-z0-9_])' + [regex]::Escape($token) + '(?![A-Za-z0-9_])'))) { $v7c = $false }
    }
}
$v7Ok = ($v7a -and $v7b -and $v7c)
Add-Result 'V7' $v7Ok ('symbol=' + $v7a + ' neighbours=' + $v7b + ' noBareCurrent=' + $v7c)

# ---- C2 接纳版本与插件版本 ------------------------------------------------------------
$modText = Read-Text (Join-Path $sourceRoot 'Runtime/EtgMultiplayerMod.cs')
$version = [regex]::Match($modText, 'public const string PluginVersion = "0\.(\d+)\.(\d+)";')
Add-Result 'C2' ($version.Success -and [int]$version.Groups[1].Value -eq $compatibility) ('pluginVersion=' + $version.Value)

Add-Result 'C3' ($revision -eq 255 -and $compatibility -eq 410 -and $version.Groups[2].Value -eq '0') 'M6 expected=255/410/0.410.0'

# ---- 汇总 ---------------------------------------------------------------------------
$failureCount = $failures.Count
if ($ExpectRed) {
    if ($failureCount -ge 1) {
        Write-Output ('REVISION_SYNC_NEGATIVE_CONFIRMED revision=' + $revision + ' failures=' + $failureCount)
        exit 0
    }
    Write-Output 'REVISION_SYNC_UNEXPECTED_GREEN'
    exit 1
}
if ($failureCount -eq 0) {
    Write-Output ('REVISION_SYNC_OK revision=' + $revision + ' checks=' + $checks)
    exit 0
}
Write-Output ('REVISION_SYNC_FAILED checks=' + $checks + ' failures=' + $failureCount)
foreach ($failure in $failures) { Write-Output ('  - ' + $failure) }
exit 1
