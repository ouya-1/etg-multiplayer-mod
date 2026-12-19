param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src'),
    [switch]$ExpectAllocationFailure,
    [switch]$SupplementOnly
)
# The original .NET Framework test sources and GC probe run unmodified. Keep the
# three compilation units separate, emit in memory only and run in this pwsh process.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
. (Join-Path $PSScriptRoot '../../tools/test_input_index.ps1')
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (Test-Path -LiteralPath (Join-Path $source 'src') -PathType Container) { $source = Join-Path $source 'src' }
$sourceFiles = @(Get-EtgmSourceFile $source)
function Read-Source([string]$fileName) {
    $hits = $sourceFiles.Where({ $_.Name -ceq $fileName })
    if ($hits.Count -ne 1) { throw "Expected one $fileName under $source, found $($hits.Count)" }
    [IO.File]::ReadAllText((Get-TestInputPlainItem $hits[0].FullName).FullName)
}
# Project through the TickSend pose builder only. Footer, dispatch and receive are outside this prefix.
$result = [ordered]@{ status = 'blocked'; error = $null }
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $roots = @{}
    function Read-Members([string]$File, [string]$Class, [string[]]$Names, [switch]$Nodes, [switch]$Optional) {
        if (!$roots.ContainsKey($File)) {
            $roots[$File] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
                (Read-Source $File), $parse, $File).GetRoot()
        }
        $classes = @($roots[$File].Members.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
            $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $_.Identifier.ValueText -ceq $Class
        })
        if (!$classes.Count -or (!$Names -and $classes.Count -ne 1)) {
            throw "Expected one type: $File/$Class, found $($classes.Count)"
        }
        if (!$Names) { return $classes[0].ToFullString() }
        # Multiple partial declarations are valid. Each requested direct member must be unique.
        foreach ($name in $Names) {
            $members = @($classes.Members | Where-Object {
                ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
            })
            if ($Optional -and !$members.Count) { continue }
            if ($members.Count -ne 1) { throw "Expected one member: $File/$Class/$name, found $($members.Count)" }
            if ($Nodes) { $members[0] } else { $members[0].ToFullString() }
        }
    }
    $mod = 'EtgMultiplayerMod.cs'
    $heartbeat = 'EtgMultiplayerModNetworkHeartbeat.cs'
    # Historical input had the entire send path in Mod, including the pre-reuse baseline.
    $split = $sourceFiles.Name -ccontains $heartbeat
    $poseFile = if ($split) { $heartbeat } else { $mod }
    $hollow = 'EtgMultiplayerHollowPresentation.cs'
    $roots[$hollow] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        (Read-Source $hollow), $parse, $hollow).GetRoot()
    $sizeFile = if ('HollowPosePresentation' -cin $roots[$hollow].Members.Members.Identifier.ValueText) {
        'EtgMultiplayerPlayerPresentation.cs'
    } else { $hollow }
    # The presentation exit retains the literal on its service; forward at the
    # fixture's plugin boundary just as the current production host does.
    $sizeClass = 'EtgMultiplayerPlugin'
    if ($sizeFile -ceq 'EtgMultiplayerPlayerPresentation.cs' -and
        (Read-Source $sizeFile) -cmatch '\binternal sealed class PlayerPresentationRuntime\b') {
        $sizeClass = 'PlayerPresentationRuntime'
    }
    $plugin = @(
        Read-Members $mod 'EtgMultiplayerPlugin' @('Magic', 'MsgPlayerState', 'PacketSize',
            'PlayerStatePacketSize', 'WritePacketHeader', 'BuildPacket', 'poseTx')
        Read-Members $poseFile 'EtgMultiplayerPlugin' @('BuildPlayerStatePacket', 'playerStateSendSeq', 'playerStateSourceTick')
        Read-Members 'EtgMultiplayerWeapons.cs' 'EtgMultiplayerPlugin' @('WeaponSecondaryBlockSize', 'WeaponFooterSize')
        Read-Members $sizeFile $sizeClass @('DeathPresentationSize')
        # The original single-file sender used a BitConverter-based PayloadHash without SessionWireBits.
        Read-Members 'EtgMultiplayerSession.cs' 'EtgMultiplayerPlugin' @('SessionWireBits') -Optional:(!$split)
        Read-Members 'EtgMultiplayerSession.cs' 'EtgMultiplayerPlugin' @('PayloadHash')
    )
    $send = Read-Members $poseFile 'EtgMultiplayerPlugin' @('TickSend') -Nodes
    if ($send -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { throw 'Expected TickSend method.' }
    $poseBranch = @($send.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgPlayerState'
    })
    if ($poseBranch.Count -ne 1) { throw 'Expected one pose construction branch.' }
    $statements = @($poseBranch[0].Statement.Statements)
    $innerDeclaration = @(0..($statements.Count - 1) | Where-Object {
        $statements[$_].ToString().StartsWith('byte[] inner = BuildPlayerStatePacket(')
    })
    if ($innerDeclaration.Count -ne 1) { throw 'Expected one pose builder declaration.' }
    $plugin += 'private byte[] SamplePoseSendPrefix(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX) {' +
        (($statements[0..$innerDeclaration[0]] | ForEach-Object ToFullString) -join "`n") + 'return inner; }'
    # Project the fields actually read by the measured prefix, not a prescribed
    # cache name. The split/current sender still owes a zero-excess-byte budget.
    $prefixNames = @($statements[0..$innerDeclaration[0]] | ForEach-Object {
        $_.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] } |
            ForEach-Object { $_.Identifier.ValueText }
    })
    $requiredPoseFields = @($send.Parent.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object {
            $_.Identifier.ValueText -cin $prefixNames -and $_.Identifier.ValueText -cnotin @('playerStateSendSeq','playerStateSourceTick','poseTx','mySlot','myFloor','hostFloorCounter','IsClient')
        }).Count
    })
    $plugin += $requiredPoseFields | ForEach-Object ToFullString
    $builder = Read-Members $poseFile 'EtgMultiplayerPlugin' @('BuildPlayerStatePacket') -Nodes
    if ($builder.DescendantNodes().Identifier.ValueText -ccontains 'lastPosePayloadHash' -and $requiredPoseFields.Declaration.Variables.Identifier.ValueText -cnotcontains 'lastPosePayloadHash') {
        $plugin += Read-Members $poseFile 'EtgMultiplayerPlugin' @('lastPosePayloadHash') -Optional
    }
    $reusesPose = $split
    $protocol = @(
        Read-Members 'EtgMultiplayerProtocol.cs' 'WireProtocol' @()
        Read-Members 'EtgMultiplayerProtocol.cs' 'WireEnvelope' @()
        Read-Members 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec' @()
    )
    $footprintSize = Read-Members 'EtgMultiplayerRoomFootprintWire.cs' 'RoomFootprintWire' @('Size')
    $text = "using System; using System.Text; using UnityEngine; namespace EtgMultiplayer {`n" +
        ($protocol -join "`n") + "`npublic static class RoomFootprintWire { $footprintSize }`n" +
        "public partial class EtgMultiplayerPlugin {`n" + ($plugin -join "`n") + "`n} }"
    # /langversion:5 /optimize+ against the same Framework references. Do not write
    # a generated source file, an executable, or logs to the caller's TEMP.
    if ($reusesPose) { $parse = $parse.WithPreprocessorSymbols([string[]]@('REUSED_POSE')) }
    $fixture = (Get-TestInputPlainItem (Join-Path $PSScriptRoot 'PacketAllocationTests.cs')).FullName
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse, 'ProductMembers.cs')
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            (Read-Source 'EtgMultiplayerProjectileWire.cs'), $parse, 'EtgMultiplayerProjectileWire.cs')
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($fixture), $parse, $fixture)
    )
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $dll))
    })
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('ConsoleApplication').WithOptimizationLevel('Release')
    $program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PacketAllocationTests', $trees, $refs, $options)
    $image = [IO.MemoryStream]::new()
    try {
        $emit = $program.Emit($image)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        $entry = [Reflection.Assembly]::Load($image.ToArray()).EntryPoint
    } finally { $image.Dispose() }
    [string[]]$testArguments = @()
    if ($SupplementOnly) { $testArguments += 'supplement' }
    $writer = [IO.StringWriter]::new()
    $previous = [Console]::Out
    try {
        [Console]::SetOut($writer)
        # Finish compiler cleanup before Main. Never collect, compensate or retry inside a measurement.
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
        [GC]::Collect()
        $result.testExit = $entry.Invoke($null, (,$testArguments))
        $lines = @($writer.ToString().TrimEnd() -split '\r?\n')
    } finally {
        [Console]::SetOut($previous)
        $writer.Dispose()
    }
    $lines | Write-Output
    $summary = [regex]::Match(($lines -join "`n"), '(?m)^PACKET_ALLOCATION checks=(\d+) semanticFailures=(\d+) allocationFailures=(\d+) native=false$')
    if (-not $summary.Success) { throw 'Test summary missing.' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.semanticFailures = [int]$summary.Groups[2].Value
    $result.allocationFailures = [int]$summary.Groups[3].Value
    $result.allocation = @($lines | Where-Object { $_ -like 'ALLOC *' })
    $cases = @('origin-key', 'pose-send-prefix')
    if (!$SupplementOnly) { $cases = @('envelope', 'header', 'pose') + $cases }
    $expectedFailures = if ($ExpectAllocationFailure) { $cases.Count } else { 0 }
    $expectedExit = if ($ExpectAllocationFailure) { 1 } else { 0 }
    $matched = $result.testExit -eq $expectedExit -and $result.checks -gt 0 -and $result.semanticFailures -eq 0 -and
        $result.allocationFailures -eq $expectedFailures -and $result.allocation.Count -eq $cases.Count
    for ($i = 0; $i -lt $cases.Count; $i++) {
        if ($result.allocation[$i] -cnotmatch "^ALLOC $($cases[$i]) iterations=20000 actual=(\d+) required=(\d+) excess=(\d+) legacyTemporaryBytes=(\d+)$") {
            $matched = $false
        } elseif ([long]$Matches[1] - [long]$Matches[2] -ne [long]$Matches[3] -or
            ($ExpectAllocationFailure -and [long]$Matches[3] -ne [long]$Matches[4]) -or
            (!$ExpectAllocationFailure -and [long]$Matches[3] -ne 0)) {
            $matched = $false
        }
    }
    $result.status = if ($matched) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
}
Write-Output "PACKET_ALLOCATION_RESULT $($result.status) in-memory C#5/CoreCLR reusedPose=$reusesPose"
if ($result.error) { Write-Output $result.error }
if ($result.status -ne 'passed') { exit 1 }
exit 0
