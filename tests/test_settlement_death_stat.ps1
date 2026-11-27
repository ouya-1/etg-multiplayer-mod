param(
    [Alias('SourceRoot')][string]$Source = '',
    [Alias('OutputRoot')][Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$RoslynDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
if (Test-Path -LiteralPath (Join-Path $Source 'src')) { $Source = Join-Path $Source 'src' }
$scoreboard = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerScoreboard.cs'))
$hasEquipmentPages = Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerStatsEquipment.cs') -PathType Leaf
# The inline protocol keeps its original, source-paired fixture. The paged protocol needs the page-aware driver.
$fixture = if ($hasEquipmentPages) { Join-Path $PSScriptRoot 'SettlementDeathStatTests.cs' }
    else { Join-Path (Split-Path -Parent $Source) 'tests/SettlementDeathStatTests.cs' }
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).Owner
$outputChain = [Collections.Generic.List[object]]::new()
$directory = Get-Item -LiteralPath $Out -Force
while ($null -ne $directory) {
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Output directory chain contains a reparse point: $($directory.FullName)"
    }
    $outputChain.Add([pscustomobject]@{ path = $directory.FullName;
        owner = (Get-Acl -LiteralPath $directory.FullName).Owner })
    $directory = $directory.Parent
}
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; fixture = $fixture; nativeExecution = $false;
    outputOwner = $outputOwner; equipmentPages = $hasEquipmentPages;
    boundary = 'Actual settlement freeze, receive, reset, republish and stat codecs; native session, world, duration, boss/UI aggregation, checkpoint and transport are stand-ins.' }
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $RoslynDirectory ($assemblyName + '.dll'))
    }
    $members = @{
        'EtgMultiplayerScoreboard.cs' = @('settlementDeathRecorded', 'remoteRoomLedgerRevision', 'FreezeSettlement', 'HandleSettlement',
            'RecordLocalSettlementDeath', 'ResetSettlement', 'RepublishSettlement', 'BuildSettlementPacket', 'SettlementChecksum')
        'EtgMultiplayerCombat.cs' = @('PlayerRunStats', 'RoomLedgerShare', 'WriteRunStatsRecord',
            'WriteRunStatsCard', 'WriteCardText', 'ReadCardText', 'WriteRunStatsShares', 'StatsShareCompare',
            'RoomShareHash', 'ReadRunStatsRecord', 'CloneRunStats', 'statsShareScratch', 'IsFinite')
    }
    if ($scoreboard.Contains('private void ApplyReceivedSettlement()')) {
        $members['EtgMultiplayerScoreboard.cs'] += 'ApplyReceivedSettlement'
    }
    if ($hasEquipmentPages) {
        $members['EtgMultiplayerScoreboard.cs'] += 'ApplyCardItemsText'
        $members['EtgMultiplayerCombat.cs'] += @('MsgRunStats', 'participantHistory')
        $members['EtgMultiplayerIdentity.cs'] = @('ReadParticipantId', 'ProtocolRevision')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    $locations = [Collections.Generic.List[object]]::new()
    foreach ($fileName in ($members.Keys | Sort-Object)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $Source $fileName)))
        $root = $tree.GetRoot()
        $constants = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Modifiers.ValueText -ccontains 'const' -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            ($fileName -eq 'EtgMultiplayerScoreboard.cs' -or $_.Declaration.Variables.Identifier.ValueText -cmatch '^Stats')
        })
        foreach ($node in $constants) { $declarations.Add($node.ToFullString()) }
        foreach ($memberName in $members[$fileName]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)) -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one member: $fileName $memberName" }
            $declarations.Add($nodes[0].ToFullString())
            $locations.Add([ordered]@{ file = $fileName; member = $memberName;
                line = $tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1 })
        }
    }
    $generated = 'using System; using System.Collections.Generic; using System.Globalization; using System.Text; using UnityEngine; '
    $generated += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n"
    $generated += ($declarations -join "`n") + "`n} }"
    if ($hasEquipmentPages) {
        $protocol = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerProtocol.cs')))
        $wire = @($protocol.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'WireProtocol'
        })
        if ($wire.Count -ne 1) { throw 'Expected one WireProtocol class.' }
        $reader = & "$PSScriptRoot/extract_envelope_guid.ps1" $protocol.GetRoot().ToFullString()
        $generated += "`nnamespace EtgMultiplayer {`n" + $wire[0].ToFullString() + $reader + "`n}"
    }
    $sourceOutput = Join-Path $Out 'SettlementDeathStatProduct.cs'
    [IO.File]::WriteAllText($sourceOutput, $generated, [Text.UTF8Encoding]::new($false))
    $result.members = $locations
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'SettlementDeathStatTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/reference:System.dll', '/reference:System.Core.dll',
        "/out:$executable", $sourceOutput, $fixture)
    if ($hasEquipmentPages) {
        $arguments += @('/define:SETTLEMENT_EQUIPMENT_PAGES', (Join-Path $PSScriptRoot 'SettlementTestDelivery.cs'),
            (Join-Path $Source 'EtgMultiplayerStatsEquipment.cs'), (Join-Path $Source 'EtgMultiplayerVitalsEquipmentWire.cs'))
    }
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $expected = @('host-freeze-records-own-final-death-once', 'host-repeat-freeze-does-not-recount',
        'host-republish-changes-id-without-recount', 'client-final-records-own-death-not-down-count',
        'client-repeat-final-acks-without-recount', 'client-new-revision-applied-without-recount',
        'client-first-received-correction-records-once', 'victory-does-not-record-death',
        'no-settlement-does-not-write-stat', 'disconnected-own-slot-does-not-record',
        'foreign-participant-record-does-not-record', 'repeated-recording-call-preserves-once-state',
        'normal-reset-allows-next-run-death', 'host-does-not-write-remote-session',
        'invalid-record-not-admitted-or-written', 'out-of-range-reason-not-admitted-or-written')
    # The original, unpaged #486 fixture deliberately asserts the then-existing rejection of a correction.
    if (-not $hasEquipmentPages -and [IO.File]::ReadAllText($fixture).Contains('Check("client-new-revision-old-rejection-retained"')) {
        $expected = $expected -replace '^client-new-revision-applied-without-recount$', 'client-new-revision-old-rejection-retained'
    }
    foreach ($level in @('FOYER', 'TUTORIAL', 'RESOURCEFUL_RAT', 'END_TIMES', 'CHARACTER_PAST', 'DEBUG_TEST')) {
        $expected += 'special-level-not-counted-' + $level
    }
    $actual = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' } | ForEach-Object { $_.ToString().Substring(5) })
    $result.checks = $actual.Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $differences = @(Compare-Object ($expected | Sort-Object) ($actual | Sort-Object))
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or
        $actual.Count -ne $expected.Count -or $differences.Count -ne 0) {
        throw 'Fixture failed; see test.log.'
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("SETTLEMENT_DEATH checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result.cleanup = @()
    # The compiler and test executable are foreground calls; cleanup runs after they return.
    foreach ($entry in $outputChain) {
        $directory = Get-Item -LiteralPath $entry.path -Force
        if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            (Get-Acl -LiteralPath $entry.path).Owner -ne $entry.owner) {
            throw "Output directory chain changed; generated files retained: $($entry.path)"
        }
    }
    foreach ($name in @('SettlementDeathStatProduct.cs', 'SettlementDeathStatTests.exe')) {
        $generatedPath = Join-Path $Out $name
        if (Test-Path -LiteralPath $generatedPath) {
            $leaf = Get-Item -LiteralPath $generatedPath -Force
            if (($leaf.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $generatedPath).Owner -ne $outputOwner) {
                throw "Generated file ownership or reparse check failed; retained: $generatedPath"
            }
            Remove-Item -LiteralPath $generatedPath -Force -Confirm:$false
            $result.cleanup += $name
        }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
