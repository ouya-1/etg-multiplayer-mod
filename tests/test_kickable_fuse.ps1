#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoCapture', 'OldWire', 'NoReplay', 'EarlyBrokenReturn', 'EqualityCadence')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '54c6505939141e5557c2230a70271d14a336bb05',
    [string]$OutputDirectory = '',
    [switch]$PrepareOnly,
    [switch]$RunModel,
    [string]$BepInExCore = '',
    [string]$ParserDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PrepareOnly -and $RunModel) { throw 'Select PrepareOnly or RunModel, not both.' }
$project = Split-Path -Parent $PSScriptRoot
if ($RunModel -and -not $SourceDirectory) { throw 'RunModel requires explicit SourceDirectory.' }
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-608-' + $Variant.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ((Split-Path -Parent $OutputDirectory).TrimEnd('\') -ine $temp) {
    throw 'OutputDirectory must be a fresh direct child of TEMP.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
Write-Output ('KICKABLE_FUSE_OUTPUT ' + $OutputDirectory)
if ($RunModel -and -not $ParserDirectory) { throw 'RunModel requires explicit ParserDirectory.' }
if (-not $ParserDirectory) { $ParserDirectory = $PSHOME }
$ParserDirectory = [IO.Path]::GetFullPath($ParserDirectory)
[void][Reflection.Assembly]::LoadFrom((Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.CSharp.dll'))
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
$compatibilityNode = @($protocolRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'CompatibilityRevision'
})
Check 'new-flag-negotiates-compatibility-two-hundred-sixty-one-wire-two-hundred-fifty-five' (
    $revision -ceq '255' -and $compatibilityNode.Count -eq 1 -and
    $compatibilityNode[0].Initializer.Value.ToString() -ceq '261' -and $versionNode.Count -eq 1 -and
    $versionNode[0].Initializer.Value.ToString() -ceq '"0.261.0"')
$preparedPath = $null
$fixtureChecks = $null
$executablePath = $null
$compilerInvoked = $false
$clrExecuted = $false
$compileExitCode = $null
$modelExitCode = $null
$modelSummary = @()
$compilerCommand = @()
$modelCommand = @()
$executionError = $null
$cleanup = 'NotRequired'
$cleanupError = $null
$scratch = [Collections.Generic.List[string]]::new()
$modelEligible = $RunModel -and $Variant -ne 'Baseline'
$compileLog = Join-Path $OutputDirectory 'compile.log'
$modelLog = Join-Path $OutputDirectory 'model.log'
function One-Field($root, [string]$name) {
    $fields = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
    })
    if ($fields.Count -ne 1) { throw ('Field not unique: ' + $name) }
    return $fields[0]
}
try {
    if ($PrepareOnly -or $modelEligible) {
        $environmentRoot = Parse-Source (Read-Product 'EtgMultiplayerEnvironment.cs')
        $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'KickableTests.cs'))
        $fixture = $fixture.Replace('/*REVISION*/99', $revision)
        $queueParts = [Collections.Generic.List[string]]::new()
        $fireplaceRoot = Parse-Source (Read-Product 'EtgMultiplayerFireplace.cs')
        $queueParts.Add((One-Field $fireplaceRoot 'FireplacePositionWaitSeconds').ToString())
        $queueParts.Add((One-Field $environmentRoot 'EnvironmentMajor').ToString())
        $queueParts.Add((One-Field $environmentRoot 'EnvironmentChest').ToString())
        $queueParts.Add((One-Field $environmentRoot 'EnvironmentRequestTotalTimeout').ToString())
        $curseRoot = Parse-Source (Read-Product 'EtgMultiplayerCursePots.cs')
        $queueParts.Add((One-Field $curseRoot 'EnvironmentCursePot').ToString())
        foreach ($name in @('PendingEnvironmentRequest','HostEnvironmentQueue')) {
            $container = @($environmentRoot.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($container.Count -ne 1) { throw ('Queue class not unique: ' + $name) }
            $queueParts.Add($container[0].ToString())
        }
        $queueStart = One-Field $environmentRoot 'pendingHostEnvironmentRequests'
        $queueEnd = One-Field $environmentRoot 'MsgEnvironmentAck'
        foreach ($field in $queueStart.Parent.Members) {
            if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $field.Span.Start -ge $queueStart.Span.Start -and $field.Span.Start -lt $queueEnd.Span.Start) {
                $queueParts.Add($field.ToString())
            }
        }
        foreach ($name in @('HandleEnvironmentRequest','TickHostEnvironmentRequests','HostEnvironmentQueueFor')) {
            $queueParts.Add((One-Method $environmentRoot $name).ToString())
        }
        $minorBranch = @((One-Method $environmentRoot 'TryReplayEnvironmentState').DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'kind==EnvironmentMinor'
        })
        if ($minorBranch.Count -ne 1) { throw 'Minor replay body not unique.' }
        # The first statement binds the native lookup result; the fixture supplies that boundary argument.
        $minorStatements = @($minorBranch[0].Statement.Statements | Select-Object -Skip 1 | ForEach-Object ToString)
        $minorSource = 'private bool ReplayMinorForTest(MinorBreakable minor, Vector2 position) {' + ($minorStatements -join "`n") + '}'
        $fixture = $fixture.Replace('// QUEUE_SOURCE', ($queueParts -join "`n")).Replace('// MINOR_REPLAY_SOURCE', $minorSource)
        $fixtureRoot = Parse-Source $fixture
        $fixtureChecks = @((One-Method $fixtureRoot 'FuseTests').DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Check'
        }).Count
        # Bind the real Harmony reference, not the historical fixture's Harmony type substitutes.
        $harmonyStub = @($fixtureRoot.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'HarmonyLib'
        })
        if ($harmonyStub.Count -ne 1) { throw 'Fixture Harmony boundary not unique.' }
        $fixtureRoot = Parse-Source ($fixture.Remove($harmonyStub[0].Span.Start, $harmonyStub[0].Span.Length))
        $ledgerRoot = Parse-Source (Read-Product 'EtgMultiplayerTransactionLedger.cs')
        $torchRoot = Parse-Source (Read-Product 'EtgMultiplayerTorchWire.cs')
        $sliceRoot = Parse-Source (Read-Product 'EtgMultiplayerPacketSlice.cs')
        $magicField = One-Field $protocolRoot 'Magic'
        $prepared = "using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; using UnityEngine; using HarmonyLib;`n"
        $prepared += 'namespace EtgMultiplayer { public static class WireProtocol { ' + $magicField.ToString() + " } }`n"
        foreach ($sourceRoot in @($fixtureRoot, $root, $wireRoot, $ledgerRoot, $torchRoot, $sliceRoot)) {
            foreach ($member in $sourceRoot.Members) { $prepared += $member.ToFullString() + "`n" }
        }
        $null = Parse-Source $prepared
        $preparedPath = Join-Path $OutputDirectory 'PreparedKickableFuse.cs'
        $scratch.Add($preparedPath)
        [IO.File]::WriteAllText($preparedPath, $prepared, [Text.UTF8Encoding]::new($false))
    }
    if ($modelEligible) {
        $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
        $compiler = Join-Path $framework 'csc.exe'
        if (-not $BepInExCore) { throw 'RunModel requires explicit BepInExCore containing the actual 0Harmony.dll.' }
        $harmony = Join-Path ([IO.Path]::GetFullPath($BepInExCore)) '0Harmony.dll'
        foreach ($inputPath in @($compiler, $harmony, (Join-Path $framework 'System.dll'), (Join-Path $framework 'System.Core.dll'))) {
            if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw ('Missing model compiler/reference: ' + $inputPath) }
        }
        $modelHarmony = Join-Path $OutputDirectory '0Harmony.dll'
        $scratch.Add($modelHarmony)
        Copy-Item -LiteralPath $harmony -Destination $modelHarmony
        $executablePath = Join-Path $OutputDirectory 'KickableFuseTests.exe'
        $scratch.Add($executablePath)
        $compilerArguments = @('/noconfig', '/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/target:exe',
            ('/out:' + $executablePath), ('/reference:' + $harmony),
            ('/reference:' + (Join-Path $framework 'System.dll')), ('/reference:' + (Join-Path $framework 'System.Core.dll')), $preparedPath)
        $compilerCommand = @($compiler) + $compilerArguments
        $compilerInvoked = $true
        $compileLines = @(& $compiler @compilerArguments 2>&1)
        $compileExitCode = $LASTEXITCODE
        $compileLines | Set-Content -LiteralPath $compileLog -Encoding utf8NoBOM
        if ($compileExitCode -eq 0) {
            $modelCommand = @($executablePath)
            $modelLines = @(& $executablePath 2>&1)
            $modelExitCode = $LASTEXITCODE
            $clrExecuted = $true
            $modelLines | Set-Content -LiteralPath $modelLog -Encoding utf8NoBOM
            $modelSummary = @($modelLines | Where-Object { $_ -match '^PASS kickable checks=\d+$|^FAIL: ' })
        }
    }
}
catch {
    $executionError = $_.Exception.Message
    $_.ToString() | Set-Content -LiteralPath (Join-Path $OutputDirectory 'execution-error.log') -Encoding utf8NoBOM
}
finally {
    if ($RunModel -and $scratch.Count) {
        $cleanup = 'Blocked'
        try {
            $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
            $ancestor = Get-Item -LiteralPath $OutputDirectory -Force
            while ($null -ne $ancestor) {
                if ($ancestor -isnot [IO.DirectoryInfo] -or ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw ('Cleanup ancestor is not a plain directory: ' + $ancestor.FullName)
                }
                $ancestor = $ancestor.Parent
            }
            $allItems = @((Get-Item -LiteralPath $OutputDirectory -Force)) + @(Get-ChildItem -LiteralPath $OutputDirectory -Recurse -Force)
            foreach ($item in $allItems) {
                if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $sid) {
                    throw ('Cleanup reparse/owner mismatch: ' + $item.FullName)
                }
                if ($item.FullName -ine $OutputDirectory -and
                    ((Split-Path -Parent $item.FullName) -ine $OutputDirectory -or $item -isnot [IO.FileInfo])) {
                    throw ('Cleanup item is not a direct leaf: ' + $item.FullName)
                }
            }
            $consumers = @(Get-CimInstance Win32_Process | Where-Object {
                $_.ProcessId -ne $PID -and
                (($_.CommandLine -and $_.CommandLine.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                 ($_.ExecutablePath -and $_.ExecutablePath.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0))
            })
            if ($consumers.Count) { throw ('Cleanup active consumer PIDs: ' + (($consumers.ProcessId) -join ',')) }
            foreach ($path in $scratch) {
                if ((Split-Path -Parent $path) -ine $OutputDirectory) { throw ('Cleanup path outside output: ' + $path) }
                if ((Test-Path -LiteralPath $path) -and -not (Test-Path -LiteralPath $path -PathType Leaf)) {
                    throw ('Cleanup scratch is not a file: ' + $path)
                }
            }
            foreach ($path in $scratch) {
                if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
            }
            $cleanup = 'Cleaned'
        }
        catch { $cleanupError = $_.Exception.Message }
    }
}
$failed = @($rows | Where-Object { -not $_.passed } | ForEach-Object { $_.name })
$mode = if ($PrepareOnly) { 'PrepareOnly' } elseif ($modelEligible) { 'RunModel' } else { 'STATIC' }
$status = 'passed'
if ($failed.Count -or ($compilerInvoked -and $compileExitCode -ne 0) -or ($clrExecuted -and $modelExitCode -ne 0)) { $status = 'failed' }
if ($executionError -or $cleanup -eq 'Blocked' -or ($modelEligible -and -not $compilerInvoked) -or
    ($compilerInvoked -and $compileExitCode -eq 0 -and (-not $clrExecuted -or $modelSummary.Count -ne 1))) { $status = 'blocked' }
$expectedAssertion = switch ($Variant) {
    NoCapture { 'FAIL: capture reads the actual active spark' }
    OldWire { 'FAIL: fuse flags round trip 4' }
    NoReplay { 'FAIL: real captured packet activates existing spark without kick or break' }
    EarlyBrokenReturn { 'FAIL: generic first broken snapshot still applies spark without moving or breaking twice' }
    EqualityCadence { 'FAIL: fusing rolling retains fifty millisecond cadence' }
    default { $null }
}
[ordered]@{
    variant = $Variant; mode = $mode; status = $status; runModelRequested = [bool]$RunModel
    source = $SourceDirectory; baseline = $BaselineRevision; revision = $revision
    compatibilityRevision = $(if ($compatibilityNode.Count -eq 1) { $compatibilityNode[0].Initializer.Value.ToString() } else { $null })
    parserDirectory = $ParserDirectory; bepinexCore = $BepInExCore
    checks = $rows.Count; failures = $failed; assertions = @($rows.ToArray())
    fixtureCheckSitesPrepared = $fixtureChecks; preparedSource = $preparedPath
    preparedSourceRetained = $preparedPath -and (Test-Path -LiteralPath $preparedPath -PathType Leaf)
    syntaxParsed = $true; csharpLanguageVersion = '5'; compilerInvoked = $compilerInvoked
    compilerCommand = $compilerCommand; compileExitCode = $compileExitCode
    compileLog = $(if ($compilerInvoked) { $compileLog } else { $null })
    typeBound = $compilerInvoked -and $compileExitCode -eq 0; compiled = $compilerInvoked -and $compileExitCode -eq 0
    clrExecuted = $clrExecuted; modelCommand = $modelCommand; modelExitCode = $modelExitCode
    modelLog = $(if ($clrExecuted) { $modelLog } else { $null }); modelSummary = $modelSummary
    expectedAssertion = $expectedAssertion
    expectedModelFailureObserved = $modelEligible -and $compileExitCode -eq 0 -and $modelExitCode -ne 0 -and
        $expectedAssertion -and $modelSummary -contains $expectedAssertion
    executionError = $executionError; cleanup = $cleanup; cleanupError = $cleanupError; scratchPaths = @($scratch)
    nativeExecuted = $false; windowUsed = $false
    legacyParentRegression = 'BLOCKED/not run: legacy wrapper hash receipt is outside this runner and unchanged.'
    scope = 'Current product AST: all Kickable members, real KickableWire, environment request queue fields/classes and three queue methods, minor replay statements after native lookup binding, TransactionLedger, TorchWire and actual constants. Original fixture runs Fuse/Wire/Runtime/BreakAnimation/Queue methods; Unity activity/sprite/physics/player/room and native callbacks/network broadcasts remain boundaries. Actual 0Harmony is referenced, not hooked/executed. No authenticated transport, actual timer, pixels, damage, Goop or native lifecycle timing is executed. Baseline uses committed source for identical static predicates and is not compiled; no empty baseline runtime pass is invented.'
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
$summary = 'KICKABLE-FUSE-' + $Variant + ' mode=' + $mode + ' status=' + $status + ' ASTchecks=' + $rows.Count +
    ' failures=' + $failed.Count + ' fuseSites=' + $fixtureChecks + ' compileExit=' + $compileExitCode +
    ' modelExit=' + $modelExitCode + ' CLR=' + $clrExecuted + ' native=false cleanup=' + $cleanup
$summary | Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.log') -Encoding utf8NoBOM
$rows | Format-Table -AutoSize | Out-String | Write-Output
Write-Output $summary
if ($status -eq 'blocked') { exit 2 }
if ($status -eq 'failed') { exit 1 }
exit 0
