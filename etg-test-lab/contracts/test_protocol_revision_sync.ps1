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
$announcementPath = Join-Path $sourceRoot 'Session/EtgMultiplayerIdentityAnnouncements.cs'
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

# Read the effective operands in production, including the announcement consumer
# of the host partial's alias and the separate Hello compatibility tier.
. (Join-Path $project 'tools/test_input_index.ps1')
$identityText = Read-Text $identityPath
$identityHostText = Read-Text $identityHostPath
$announcementText = Read-Text $announcementPath
$announcementWireText = Read-Text (Join-Path $sourceRoot 'Networking/IdentityAnnouncementWire.cs')
$modText = Read-Text (Join-Path $sourceRoot 'Runtime/EtgMultiplayerMod.cs') # MaxPeers for overload binding

function Test-IdentityRevision([string]$wire, [int]$expected, [int]$expectedCompatibility) {
    $index = New-TestInputIndex -VirtualSource @(
        @{ Path='wire.cs'; Text=$wire }, @{ Path='identity.cs'; Text=$identityText },
        @{ Path='host.cs'; Text=$identityHostText }, @{ Path='announcement.cs'; Text=$announcementText },
        @{ Path='IdentityAnnouncementWire.cs'; Text=$announcementWireText }, @{ Path='mod.cs'; Text=$modText })
    # Select the actual declarations by scope. Unrelated transport parameter types
    # need not be bound to evaluate the protocol constants at their use sites.
    function Consumer([string]$file, [string]$owner, [string]$name) {
        $tree = @($index.Compilation.SyntaxTrees | Where-Object FilePath -ceq $file)[0]
        $decl = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq $owner -and
            $_.Parent.Parent.Name.ToString() -ceq 'EtgMultiplayer'
        })
        if ($decl.Count -eq 1) { $decl[0] }
    }
    $hello = Consumer identity.cs ParticipantIdentityFlow TickParticipantHello
    $admit = Consumer identity.cs ParticipantIdentityFlow HandleParticipantHello
    $identity = Consumer announcement.cs IdentityAnnouncementAdmission IsCompletePacket
    $leaf = Consumer IdentityAnnouncementWire.cs IdentityAnnouncementWire IsCompletePacket
    if (!$hello -or !$admit -or !$identity -or !$leaf) { return 'missing or ambiguous Hello/announcement consumer declaration' }
    $stmts = $identity.Body.Statements
    if ($stmts.Count -ne 1 -or $stmts[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]) {
        return 'announcement admission must return the wire result directly'
    }
    $call = $stmts[0].Expression
    if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
        (($call.ArgumentList.Arguments | ForEach-Object { $_.ToString() }) -join ',') -cne 'packet,Access.IdentityMessage,EtgMultiplayerPlugin.MaxPeers,Access.MaxCharacter') {
        return 'wrong announcement admission forwarder/arguments'
    }
    $cancel = [Threading.CancellationToken]::None
    $callModel = $index.Compilation.GetSemanticModel($call.GetLocation().SourceTree)
    $target = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($callModel,$call,$cancel).Symbol
    $leafModel = $index.Compilation.GetSemanticModel($leaf.GetLocation().SourceTree)
    $wanted = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($leafModel,$leaf,$cancel)
    if (!$target -or !$wanted -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($target,$wanted)) {
        return 'announcement admission does not bind to IdentityAnnouncementWire.IsCompletePacket'
    }
    $invocation = [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]
    $binary = [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax]
    $send = @($hello.DescendantNodes() | Where-Object { $_ -is $invocation -and
        $_.Expression.ToString() -cmatch '(?:^|\.)BuildPacket$' -and $_.ArgumentList.Arguments.Count -eq 4 -and
        $_.ArgumentList.Arguments[0].Expression.ToString() -cmatch '(?:^|\.)MsgHello$' } |
        ForEach-Object { $_.ArgumentList.Arguments[3].Expression })
    $recv = @($admit.DescendantNodes() | Where-Object { $_ -is $binary -and
        $_.OperatorToken.Text -ceq '!=' -and $_.Left.ToString() -cmatch '^packet\[\s*6\s*\]$' } | ForEach-Object Right)
    $announcement = @($leaf.DescendantNodes() | Where-Object { $_ -is $binary -and
        $_.OperatorToken.Text -ceq '==' -and $_.Left.ToString() -cmatch '^packet\[\s*7\s*\]$' } | ForEach-Object Right)
    $sendCompatibility = @($hello.DescendantNodes() | Where-Object { $_ -is $invocation -and
        $_.Expression.ToString() -cmatch '(?:^|\.)IdentityWireBits\.Write$' -and $_.ArgumentList.Arguments.Count -eq 3 -and
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq 'packet' -and
        $_.ArgumentList.Arguments[1].Expression.ToString() -ceq 'ContentManifest.HelloCompatibilityOffset' } |
        ForEach-Object { $_.ArgumentList.Arguments[2].Expression })
    $recvCompatibility = @($admit.DescendantNodes() | Where-Object { $_ -is $binary -and
        $_.OperatorToken.Text -ceq '!=' -and $_.Left -is $invocation -and
        $_.Left.Expression.ToString() -cmatch '(?:^|\.)BitConverter\.ToInt32$' -and
        $_.Left.ArgumentList.Arguments.Count -eq 2 -and
        $_.Left.ArgumentList.Arguments[0].Expression.ToString() -ceq 'packet' -and
        $_.Left.ArgumentList.Arguments[1].Expression.ToString() -ceq 'ContentManifest.HelloCompatibilityOffset' } |
        ForEach-Object Right)
    $uses = @(
        @{ Name='hello-byte-send'; Nodes=$send; Expected=$expected }
        @{ Name='hello-byte-admit'; Nodes=$recv; Expected=$expected }
        @{ Name='announcement-byte-admit'; Nodes=$announcement; Expected=$expected }
        @{ Name='hello-compat-send'; Nodes=$sendCompatibility; Expected=$expectedCompatibility }
        @{ Name='hello-compat-admit'; Nodes=$recvCompatibility; Expected=$expectedCompatibility }
    )
    foreach ($use in $uses) {
        if ($use.Nodes.Count -ne 1) { return "$($use.Name) expected exactly one consumer, found $($use.Nodes.Count)" }
        $expr = $use.Nodes[0]
        $model = $index.Compilation.GetSemanticModel($expr.GetLocation().SourceTree)
        $value = $model.GetConstantValue($expr,[Threading.CancellationToken]::None)
        if (!$value.HasValue -or $value.Value -ne $use.Expected) {
            $found = if ($value.HasValue) { $value.Value } else { '<unresolved>' }
            return "$($use.Name) expected=$($use.Expected) actual=$found"
        }
    }
    return ''
}
$v2Error = 'invalid wire or compatibility declaration'
if ($v1Ok -and $compatDecls.Count -eq 1 -and $compatibility -gt $revision) {
    $v2Error = Test-IdentityRevision $protocolText $revision $compatibility
    if (!$v2Error) {
        $other=$revision-1; $otherCompatibility=$compatibility+1
        $variant=$protocolText
        $changes=@(@{ Token=$decls[0].Groups[1]; Value=$other }, @{ Token=$compatDecls[0].Groups[1]; Value=$otherCompatibility })
        foreach ($change in ($changes | Sort-Object { $_.Token.Index } -Descending)) {
            $g=$change.Token
            $variant=$variant.Remove($g.Index,$g.Length).Insert($g.Index,[string]$change.Value)
        }
        $v2Error = Test-IdentityRevision $variant $other $otherCompatibility
    }
}
Add-Result 'V2' (!$v2Error) $(if ($v2Error) { $v2Error } else { 'effective Hello byte/compatibility send and admission, and announcement byte admission, follow both live and alternate declarations' })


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

# Exercise the fixtures' wire substitutions as data. Never invoke either runner.
$ownedFixture = Read-Text $ownedFixturePath
$aiaFixture = Read-Text $aiaFixturePath
$aiaRunner = Read-Text $aiaRunnerPath
function Test-FixtureGeneration([string]$fixture, [string]$runner, [bool]$marked, [int]$value) {
    $decl = [regex]::Matches($fixture,'(?m)^\s*(?:\w+\s+)*const\s+byte\s+\w+\s*=\s*' +
        $(if($marked){'(/\*REVISION\*/\d+)'}else{'(\d+)'}) + '\s*;')
    if ($marked) {
        if($decl.Count -ne 1 -or [regex]::Matches($fixture,'/\*REVISION\*/\d+').Count -ne 1) { return $false }
        # Follow the active runner's fixture text through rewrite -> generated
        # file -> compiler arguments. Do not invoke its runner or compiler.
        if ($runner -cnotmatch '(?m)^\s*\$rewrittenFixtureText\s*=\s*\$fixtureText\.Replace\(\s*\$anchorToken\s*,\s*\[string\]\$pins\.protocolRevision\s*\)' -or
            $runner -cnotmatch '\[IO\.File\]::WriteAllText\(\s*\$revisionFixture\s*,\s*\$rewrittenFixtureText\s*,' -or
            $runner -cnotmatch '\$fixtureToCompile\s*=\s*if\s*\(\$null\s+-ne\s+\$revisionFixture\)\s*\{\s*\$revisionFixture\s*\}\s*else\s*\{\s*\$null\s*\}' -or
            $runner -cnotmatch '(?ms)^\s*\$arguments\s*=\s*@\([^)]*\$memberFile\s*,\s*\$fixtureToCompile\s*\)') { return $false }
        $g=$decl[0].Groups[1]
        $generated=$fixture.Replace($g.Value,[string]$value)
        # A marker on an unrelated const (e.g. a display value) is not evidence:
        # resolve the specific fixture field read by the projected packet code.
        $fixtureIndex = New-TestInputIndex -VirtualSource @{ Path='active-generated.cs'; Text=$generated }
        try {
            $effective = Get-TestMember -Index $fixtureIndex -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.ProtocolRevision'
        } catch {
            if ($_.Exception.Message -notmatch '^TEST_INPUT_(MISSING|AMBIGUOUS)') { throw }
            return $false
        }
        $field = $effective.Node
        if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $field = @($field.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'ProtocolRevision' })[0]
        }
        if (!(($field.Parent.Parent.Modifiers | ForEach-Object ValueText) -contains 'const') -or
            $field.Parent.Type.ToString() -cne 'byte' -or !$field.Initializer) { return $false }
        $model = $fixtureIndex.Compilation.GetSemanticModel(@($fixtureIndex.Compilation.SyntaxTrees)[0])
        $actual = $model.GetConstantValue($field.Initializer.Value,[Threading.CancellationToken]::None)
        return ($actual.HasValue -and $actual.Value -eq $value)

    }
    # Read the regex and replacement that this runner actually uses. Do not execute its script.
    $rewrite=[regex]::Match($runner,'(?i)\[regex\]::Replace\(\s*\$\w+\s*,\s*(\$\w+)\s*,\s*"([^"\r\n]*\$protocolRevision[^"\r\n]*)"\s*\)')
    if(!$rewrite.Success){return $false}
    $setting=[regex]::Match($runner,('(?m)^\s*'+[regex]::Escape($rewrite.Groups[1].Value)+"\s*=\s*'([^'\r\n]+)'"))
    if(!$setting.Success){return $false}
    $pattern=$setting.Groups[1].Value
    if([regex]::Matches($fixture,$pattern).Count -ne 1){return $false}
    $new=[regex]::Replace($fixture,$pattern,$rewrite.Groups[2].Value.Replace('$protocolRevision',[string]$value))
    return [regex]::Matches($new,$pattern).Count -eq 1 -and [regex]::Match($new,$pattern).Value -match ('=\s*'+$value+'\s*;')
}
Add-Result 'V5' ((Test-FixtureGeneration $ownedFixture $ownedRunner $false $revision) -and (Test-FixtureGeneration $ownedFixture $ownedRunner $false ($revision-1))) 'owned fixture generation follows current and previous revision'
Add-Result 'V6' ((Test-FixtureGeneration $aiaFixture $aiaRunner $true $revision) -and (Test-FixtureGeneration $aiaFixture $aiaRunner $true ($revision-1))) 'effective active-item fixture wire constant follows current and previous revision'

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
