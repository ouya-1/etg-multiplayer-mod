#requires -Version 7.0
param(
    [string]$Baseline,
    [switch]$BaselineOnly,
    [switch]$PairedHits,
    [ValidateRange(1, 20)][int]$Rounds = 5
)
$ErrorActionPreference = 'Stop'
if ($Baseline -and $env:DOTNET_TieredCompilation -ne '0') { throw 'Start pwsh with DOTNET_TieredCompilation=0 for -Baseline' }
if ($BaselineOnly -and !$Baseline) { throw '-BaselineOnly requires -Baseline <git revision>' }
if ($PairedHits -and (!$Baseline -or $BaselineOnly)) { throw '-PairedHits requires both baseline and candidate' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')

function Read-Production([string]$Path) {
    if (!$revision) { return [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $repo "src/$Path")).FullName) }
    $lines = git --no-optional-locks -C $repo show --no-textconv --no-ext-diff "${revision}:src/$Path"
    if ($LASTEXITCODE) { throw "Missing $Path at $revision" }
    $lines -join "`n"
}

function Select-Members([string]$Path, [string]$Owner, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Production $Path), $parse)
    $type = @($tree.GetRoot().Members[0].Members.Where({ $_.Identifier.ValueText -ceq $Owner }))
    if (!$type.Count) { throw "$Path missing $Owner" }
    $members = [hashtable]::new([StringComparer]::Ordinal)
    foreach ($node in $type.Members) {
        $ids = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $node.Declaration.Variables.Identifier.ValueText
        } else { $node.Identifier.ValueText }
        foreach ($id in $ids) { if ($Names -ccontains $id) { $members.Add($id, $node) } }
    }
    foreach ($name in $Names) {
        if (!$members.ContainsKey($name)) { throw "$Path missing $Owner.$name" }
        $members[$name].ToString()
        if ($name -ceq 'UploadMeshZeroGc' -and $PairedHits) {
            'static int PrepareIndexList(ushort pattern, int newCount) {'
            $inList = $false
            foreach ($statement in $members[$name].Body.Statements) {
                $text = $statement.ToString()
                if ($text.Contains('GetSharedPatternIndices(')) { $inList = $true }
                if ($text.Contains('mesh.SetTriangles(')) { break }
                if ($inList) { $text }
            }
            'return uploadMeshIndices.Count; }'
        }
    }
}

function New-Probe([string]$revision) {
    $items = 'Gameplay/ItemsAndOther'
    $loot = "$items/Loot"
    $relay = "$items/Runtime/EtgMultiplayerCompatBeamRelay.cs"
    $protocol = 'Networking/EtgMultiplayerProtocol.cs'
    $production = @(
        'using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer {'
        'static class WireProtocol {'
        Select-Members $protocol WireProtocol Revision,CompatibilityRevision,MaxPeers
        '} static class EnvelopeCodec {'
        Select-Members $protocol EnvelopeCodec ReadGuid
        '} static class CompatBeamMeshWire {'
        Select-Members $relay CompatBeamMeshWire MaxVertices
        '} static class CompatBeamMeshCodec {'
        Select-Members $relay CompatBeamMeshCodec ValidQuadPattern
        '} public partial class EtgMultiplayerPlugin {'
        Select-Members 'Runtime/EtgMultiplayerMod.cs' EtgMultiplayerPlugin Magic,MaxPeers
        Select-Members 'Session/EtgMultiplayerIdentity.cs' ParticipantIdentityFlow ProtocolRevision,ReadParticipantId
        Select-Members 'Presentation/EtgMultiplayerPlayerMeshes.cs' EtgMultiplayerPlugin @(
            'MaxPlayerMeshVertices','uploadMeshIndices','uploadMeshNormals','sharedPatternIndicesCache',
            'sharedBackNormals','GetSharedPatternIndices','UploadMeshZeroGc')
        Select-Members 'Presentation/EtgMultiplayerEnemyViews.cs' EtgMultiplayerPlugin @(
            'MsgPlayerViewport','PlayerViewportSize','EnemyViewsState','enemyViewsState','PlayerViewport',
            'BuildPlayerViewport','IsCompletePlayerViewport','IsCompletePlayerViewportSlice','TickPlayerViewport','HandlePlayerViewport')
        Select-Members "$loot/EtgMultiplayerPickupAcquisition.cs" EtgMultiplayerPlugin @(
            'PickupHighlightCandidate','PickupHighlightIncludeCurrency','PickupHighlightMinAlpha','NativePickupRoomsMatch')
        Select-Members "$items/Economy/EtgMultiplayerCoinAttract.cs" EtgMultiplayerPlugin PickupShareRoomMatch
        '}}'
    ) -join "`n"
    $projected = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($production, $parse, 'Production.cs')
    $symbols = @()
    $writer = $projected.GetRoot().Members[0].Members.Members.Where({ $_.Identifier.ValueText -ceq 'BuildPlayerViewport' })
    if ($writer[0].ParameterList.Parameters.Count -eq 4) {
        $symbols += 'OWNED_VIEWPORT'
    }
    if ($PairedHits) { $symbols += 'PAIRED_HITS' }
    $fixtureParse = $parse.WithPreprocessorSymbols([string[]]$symbols)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        $projected
        foreach ($source in 'Networking/EtgMultiplayerPacketSlice.cs','Networking/EtgMultiplayerProjectileWire.cs',
                'Networking/EtgMultiplayerPlayerPacketRules.cs',"$items/Runtime/PoseBufferSlot.cs",
                "$loot/EtgMultiplayerPickupHighlight.cs","$loot/EtgMultiplayerPickupSources.cs",
                "$loot/EtgMultiplayerPickupHighlightScanCore.cs","$loot/EtgMultiplayerSharing.cs") {
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Production $source), $parse, $source)
        }
        foreach ($fixture in 'PickupHighlightDoubles.cs','PresentationHotPaths.cs') {
            $file = Get-TestInputPlainItem (Join-Path $PSScriptRoot $fixture)
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName), $fixtureParse, $fixture)
        }
    )
    $compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("Presentation$revision", $trees, $references, $options)
    $image = [IO.MemoryStream]::new()
    try {
        $emit = $compiler.Emit($image)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
        [Reflection.Assembly]::Load($image.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    } finally { $image.Dispose() }
}

$probes = [ordered]@{}
if ($Baseline) {
    $commit = git --no-optional-locks -C $repo rev-parse --verify --end-of-options "$Baseline^{commit}"
    if ($LASTEXITCODE) { throw "Unknown baseline: $Baseline" }
    $probes['baseline'] = New-Probe $commit
    "baseline=$commit"
}
if (!$BaselineOnly) { $probes['candidate'] = New-Probe '' }
"pid=$PID PS=$($PSVersionTable.PSVersion) CLR=$([Environment]::Version) arch=$([Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture) Roslyn=$([Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.GetName().Version) C#5 Release GC_server=$([Runtime.GCSettings]::IsServerGC) tiered=$($env:DOTNET_TieredCompilation ?? 'default') frequency=$([Diagnostics.Stopwatch]::Frequency) rounds=$Rounds warmup=1024"
foreach ($entry in $probes.GetEnumerator()) {
    $probe = $entry.Value
    $probe::Verify()
    "$($entry.Key) PASS behavior: 2 x 1024 topologies + upload order; pickup selection + outline + reentry; viewport dirty slot + identity + rejection + reentry"
}
"source`tcase`tround`titerations`traw_thread_bytes`tB/op`tmean_ns/op`tp50_ns`tp99_ns`tmax_ns"
foreach ($entry in $probes.GetEnumerator()) {
    $probe = $entry.Value
    $probe::Run($entry.Key, $Rounds)
    if ($probe::Failure) { throw $probe::Failure }
}
if ($PairedHits) {
    $candidate = $probes['candidate']
    $prepare = $probes['baseline'].GetMethod('PrepareHit').CreateDelegate([Func[uint16,int,bool,Func[int]]])
    "comparison`tcase`tround`titerations_each`traw_pair_bytes`tbaseline_p50_ns`tbaseline_p99_ns`tcandidate_p50_ns`tcandidate_p99_ns"
    $candidate::PairedHits($prepare)
    if ($candidate::Failure) { throw $candidate::Failure }
}
