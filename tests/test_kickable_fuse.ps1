#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoCapture', 'OldWire', 'NoReplay', 'EarlyBrokenReturn', 'EqualityCadence')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '54c6505939141e5557c2230a70271d14a336bb05',
    [string]$OutputDirectory = '',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-608-' + $Variant.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $OutputDirectory.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a fresh TEMP directory.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Product([string]$name) {
    if ($Variant -eq 'Baseline') {
        $lines = @(& git -C $project show ($BaselineRevision + ':src/' + $name))
        if ($LASTEXITCODE -ne 0) { throw ('Cannot read committed baseline: ' + $name) }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
}
function Parse-Source([string]$content) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($content, $parseOptions)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    return [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
}
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
function One-Method($root, [string]$name) {
    $found = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw ('Method not unique: ' + $name) }
    return $found[0]
}
function Calls($root, [string]$expression) {
    return @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Compact $_) -ceq $expression
    })
}
$kickable = Read-Product 'EtgMultiplayerKickable.cs'
$wire = Read-Product 'EtgMultiplayerKickableWire.cs'
$root = Parse-Source $kickable
$capture = One-Method $root 'CaptureKickable'
$replay = One-Method $root 'ReplayKickable'
$wireRoot = Parse-Source $wire
$decode = One-Method $wireRoot 'TryRead'
$mutation = $null
switch ($Variant) {
    NoCapture {
        $mutation = @($capture.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            (Compact $_.Condition) -ceq 'binding.item.timerVFX!=null&&binding.item.timerVFX.activeSelf'
        })
        if ($mutation.Count -ne 1) { throw 'NoCapture candidate anchor not unique.' }
        $kickable = $kickable.Remove($mutation[0].Span.Start, $mutation[0].Span.Length)
    }
    OldWire {
        $mutation = @($decode.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and (Compact $_.Condition) -ceq 'request' -and
            (Compact $_.WhenTrue) -ceq 'value.Flags==0&&value.Sprite==0&&value.Z==0f'
        })
        if ($mutation.Count -ne 1) { throw 'OldWire candidate anchor not unique.' }
        $span = $mutation[0].WhenFalse.Span
        $wire = $wire.Remove($span.Start, $span.Length).Insert($span.Start, 'value.Flags <= Broken && value.Sprite >= 0')
    }
    NoReplay {
        $mutation = @(Calls $replay 'binding.item.timerVFX.SetActive((value.Flags&KickableWire.Fusing)!=0)')
        if ($mutation.Count -ne 1) { throw 'NoReplay candidate anchor not unique.' }
        $span = $mutation[0].Parent.Span
        $kickable = $kickable.Remove($span.Start, $span.Length).Insert($span.Start, ';')
    }
    EarlyBrokenReturn {
        $mutation = @($replay.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'binding.minor.IsBroken'
        })
        if ($mutation.Count -ne 1) { throw 'EarlyBrokenReturn candidate anchor not unique.' }
        $text = $mutation[0].ToString()
        $kickable = $kickable.Remove($mutation[0].Span.Start, $mutation[0].Span.Length)
        $updatedReplay = One-Method (Parse-Source $kickable) 'ReplayKickable'
        $kickable = $kickable.Insert($updatedReplay.Body.OpenBraceToken.Span.End, "`n" + $text + "`n")
    }
    EqualityCadence {
        $mutation = @($capture.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and
            (Compact $_.Condition) -ceq '(flags&KickableWire.Rolling)!=0'
        })
        if ($mutation.Count -ne 1) { throw 'EqualityCadence candidate anchor not unique.' }
        $span = $mutation[0].Condition.Span
        $kickable = $kickable.Remove($span.Start, $span.Length).Insert($span.Start, 'flags == KickableWire.Rolling')
    }
}
$root = Parse-Source $kickable
$wireRoot = Parse-Source $wire
$capture = One-Method $root 'CaptureKickable'
$replay = One-Method $root 'ReplayKickable'
$decode = One-Method $wireRoot 'TryRead'
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{ name = $name; passed = $passed }) }
$fusing = @($wireRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
    $_.Identifier.ValueText -ceq 'Fusing' -and (Compact $_.Initializer.Value) -ceq '4'
})
Check 'wire-declares-real-fuse-bit' ($fusing.Count -eq 1)
$activeCapture = @($capture.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'binding.item.timerVFX!=null&&binding.item.timerVFX.activeSelf' -and
    (Compact $_.Statement) -ceq 'flags|=KickableWire.Fusing;'
})
Check 'capture-reads-actual-spark-even-when-broken' ($activeCapture.Count -eq 1 -and $activeCapture[0].Parent -eq $capture.Body)
$decodeBranch = @($decode.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and (Compact $_.Condition) -ceq 'request' -and
    (Compact $_.WhenTrue) -ceq 'value.Flags==0&&value.Sprite==0&&value.Z==0f'
})
Check 'wire-admits-four-five-six-without-rolling-broken' ($decodeBranch.Count -eq 1 -and
    (Compact $decodeBranch[0].WhenFalse) -ceq 'value.Flags<=(Broken|Fusing)&&(value.Flags&(Rolling|Broken))!=(Rolling|Broken)&&value.Sprite>=0')
Check 'request-does-not-admit-fuse-data' ($decodeBranch.Count -eq 1 -and
    (Compact $decodeBranch[0].WhenTrue) -ceq 'value.Flags==0&&value.Sprite==0&&value.Z==0f')
$cadence = @($capture.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and
    (Compact $_.Condition) -ceq '(flags&KickableWire.Rolling)!=0' -and
    (Compact $_.WhenTrue) -ceq '0.05f' -and (Compact $_.WhenFalse) -ceq '0.75f'
})
Check 'fusing-rolling-keeps-fifty-millisecond-cadence' ($cadence.Count -eq 1)
$sparkCall = @(Calls $replay 'binding.item.timerVFX.SetActive((value.Flags&KickableWire.Fusing)!=0)')
Check 'replay-consumes-existing-spark-only' ($sparkCall.Count -eq 1)
$terminal = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'binding.minor.IsBroken'
})
$spriteValidation = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'binding.item.sprite.Collection==null||value.Sprite>=binding.item.sprite.Collection.spriteDefinitions.Length'
})
$sparkBlock = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'binding.item.timerVFX!=null&&(!binding.minor.IsBroken||(value.Flags&KickableWire.Broken)!=0)'
})
Check 'generic-first-terminal-spark-precedes-broken-return' ($terminal.Count -eq 1 -and $sparkBlock.Count -eq 1 -and
    $spriteValidation.Count -eq 1 -and $spriteValidation[0].Span.Start -lt $sparkBlock[0].Span.Start -and
    $sparkBlock[0].Span.Start -lt $terminal[0].Span.Start)
Check 'late-alive-does-not-regress-broken-spark' ($sparkBlock.Count -eq 1)
$timers = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.Expression.ToString() -match 'HandleBreakTimer|StartCoroutine|\.Kick$|Instantiate|AddComponent'
})
Check 'replay-does-not-start-timer-or-create-object' ($timers.Count -eq 0)
Check 'broken-still-uses-existing-minor-replay' (@(Calls $replay 'TryReplayEnvironmentState(broken)').Count -eq 1)
Check 'decoded-handler-and-tick-reach-real-replay' (@(Calls (One-Method $root 'HandleKickableState') 'KickableWire.TryRead(packet,Magic,ProtocolRevision,false,outvalue)').Count -eq 1 -and
    @(Calls (One-Method $root 'TickKickables') 'ReplayKickable(snapshot,binding)').Count -eq 1)
$protocol = Read-Product 'EtgMultiplayerProtocol.cs'
$protocolRoot = Parse-Source $protocol
$revisionNode = @($protocolRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'Revision'
})
if ($revisionNode.Count -ne 1) { throw 'Protocol revision not unique.' }
$revision = $revisionNode[0].Initializer.Value.ToString()
$modRoot = Parse-Source (Read-Product 'EtgMultiplayerMod.cs')
$versionNode = @($modRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'PluginVersion'
})
Check 'new-flag-negotiates-revision-two-hundred-five' ($revision -ceq '205' -and $versionNode.Count -eq 1 -and
    $versionNode[0].Initializer.Value.ToString() -ceq '"0.205.0"')
$preparedPath = $null
$fixtureChecks = $null
if ($PrepareOnly) {
    $environment = Read-Product 'EtgMultiplayerEnvironment.cs'
    $environmentRoot = Parse-Source $environment
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'KickableTests.cs'))
    $fixture = $fixture.Replace('/*REVISION*/99', $revision)
    $queueParts = [Collections.Generic.List[string]]::new()
    $fireplaceRoot = Parse-Source (Read-Product 'EtgMultiplayerFireplace.cs')
    $waitField = @($fireplaceRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'FireplacePositionWaitSeconds' }).Count -eq 1
    })
    if ($waitField.Count -ne 1) { throw 'Fireplace queue constant not unique.' }
    $queueParts.Add($waitField[0].ToString())
    foreach ($name in @('PendingEnvironmentRequest','HostEnvironmentQueue')) {
        $container = @($environmentRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($container.Count -ne 1) { throw ('Queue class not unique: ' + $name) }
        $queueParts.Add($container[0].ToString())
    }
    $queueFields = [regex]::Match($environment, '(?ms)^        private readonly List<HostEnvironmentQueue>.*?(?=^        private const byte MsgEnvironmentAck)')
    if (-not $queueFields.Success) { throw 'Queue field span missing.' }
    $queueParts.Add($queueFields.Value)
    foreach ($name in @('HandleEnvironmentRequest','TickHostEnvironmentRequests','HostEnvironmentQueueFor')) {
        $queueParts.Add((One-Method $environmentRoot $name).ToString())
    }
    $minorBranch = @((One-Method $environmentRoot 'TryReplayEnvironmentState').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'kind==EnvironmentMinor'
    })
    if ($minorBranch.Count -ne 1) { throw 'Minor replay body not unique.' }
    $minorStatements = @($minorBranch[0].Statement.Statements | Select-Object -Skip 1 | ForEach-Object ToString)
    $minorSource = 'private bool ReplayMinorForTest(MinorBreakable minor, Vector2 position) {' + ($minorStatements -join "`n") + '}'
    $fixture = $fixture.Replace('// QUEUE_SOURCE', ($queueParts -join "`n")).Replace('// MINOR_REPLAY_SOURCE', $minorSource)
    $fixtureRoot = Parse-Source $fixture
    $fixtureChecks = @((One-Method $fixtureRoot 'FuseTests').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Check'
    }).Count
    $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
    $plugin = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($plugin.Count -ne 1) { throw 'Kickable class not unique.' }
    $prepared += (@($plugin[0].Members | ForEach-Object ToString) -join "`n") + "`n} }`n" + $wire + "`n" + (Read-Product 'EtgMultiplayerTransactionLedger.cs')
    $prepared = $prepared.Replace('using System;', '').Replace('using System.Collections.Generic;', '')
    $prepared = "using System; using System.Collections.Generic; using HarmonyLib;`n" + $prepared
    $null = Parse-Source $prepared
    $preparedPath = Join-Path $OutputDirectory 'PreparedKickableFuse.cs'
    [IO.File]::WriteAllText($preparedPath, $prepared, [Text.UTF8Encoding]::new($false))
}
$failed = @($rows | Where-Object { -not $_.passed } | ForEach-Object name)
[ordered]@{
    variant = $Variant; mode = $(if ($PrepareOnly) { 'PrepareOnly' } else { 'STATIC' })
    source = [IO.Path]::GetFullPath($SourceDirectory); baseline = $BaselineRevision; revision = $revision
    checks = $rows.Count; failures = $failed; assertions = @($rows.ToArray())
    fixtureCheckSitesPrepared = $fixtureChecks; preparedSource = $preparedPath; syntaxParsed = $true; csharpLanguageVersion = '5'
    typeBound = $false; compiled = $false; clrExecuted = $false; nativeExecuted = $false
    scope = 'Exact product AST and optional existing Kickable fixture preparation. GameObject activity, sprite, physics, player/room lookup, network broadcasts and native callbacks are models, not Unity/game execution. Real wire, Kickable members, queue/minor replay bodies and ledger are included; no authenticated transport, actual timer, animation, pixels, damage, Goop or lifecycle timing is executed.'
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
$rows | Format-Table -AutoSize | Out-String | Write-Output
Write-Output ('KICKABLE_FUSE_OUTPUT ' + $OutputDirectory)
if ($failed.Count) { exit 1 }
exit 0
