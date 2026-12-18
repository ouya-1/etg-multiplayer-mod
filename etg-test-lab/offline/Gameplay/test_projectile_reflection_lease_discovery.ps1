#requires -Version 7.0
# In-memory, reflection-only C# 5 test. No generated files, sockets, Unity or game assemblies.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
function Source([string]$path) {
    $item = Get-Item -LiteralPath $path -Force
    while ($null -ne $item) {
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Link in input path: $($item.FullName)"
        }
        $item = [IO.Directory]::GetParent($item.FullName)
    }
    [IO.File]::ReadAllText($path)
}
function ReflectionUnit([string]$suffix) {
    $text = Source (Resolve-EtgmSrc $project "EtgMultiplayerProjectileReflection$suffix.cs")
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Parse failed: $suffix" }
    $tree.GetRoot().Members[0]
}
function Pick($scope, [string[]]$names) {
    foreach ($name in $names) {
        $matchesByName = @($scope.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($matchesByName.Count -ne 1) { throw "Expected one reflection member: $name" }
        $matchesByName[0].ToString()
    }
}

# Production message/lease/clock/snapshot operations; only their surrounding
# non-reflection dependencies (Unity, world maps, protocol primitives) are fake.
$parts = @(
    Source (Join-Path $PSScriptRoot 'ProjectileReflectionLeaseDiscoveryTests.cs')
    foreach ($unit in 'LeaseDiscovery','Delivery','Messages','Observation','State','ReplicaState') {
        (ReflectionUnit $unit).ToString()
    }
    (ReflectionUnit Capability).ToString()
    'namespace EtgMultiplayer {'
    Pick (ReflectionUnit Handoff) @('ProjectileReflectionParticipant','ProjectileReflectionLease',
        'ProjectileReflectionRequest','ProjectileReflectionGrant')
    'internal static class ProjectileReflectionAgunimNative {'
    Pick (ReflectionUnit Agunim).Members[0] @('IsReflectable')
    '} public partial class EtgMultiplayerPlugin {'
    # Run the real pool prefix before the native birth hooks. Only this callback
    # is projected from the world layer; unrelated housekeeping is stubbed.
    $world = Source (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileNativeCapture.cs')
    $plugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($world).GetRoot().Members[0].Members[0]
    Pick $plugin @('NetworkProjectileReused')
    $projectiles = Source (Resolve-EtgmSrc $project 'EtgMultiplayerProjectiles.cs')
    $projectilePlugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projectiles).GetRoot().Members[0].Members[0]
    Pick $projectilePlugin @('ClientReflectionPredictionPhase','ClientReflectionPredictionState')
    Pick (ReflectionUnit Replicas).Members[0] @('LeaseSnapshotChanged','LeaseReplicaMaterialized',
        'ApplyProjectileReflectionSnapshot')
    Pick (ReflectionUnit Native).Members[0] @('MarkLeaseTopologyDirty','ReleaseLeaseLifetime','CaptureLeaseBirth',
        'InvalidateLeaseBirth',
        'RememberClientReflectionProjection','RememberClientReflectionProjections','RememberedClientReflectionProjection',
        'ForgetClientReflectionBirth','NativeReflectionSpawn','NativeReflectionQuarantine','NativeReflectionQuarantined',
        'FindNativeReflectionQuarantine','StopNativeReflectionObject','ProjectileReflectionSpawnPrefix',
        'ProjectileReflectionSpawnObserveFinalizer','ProjectileReflectionSpawnFinalizer')
    Pick (ReflectionUnit Transport).Members[0] @('ReleaseLeaseChannel','ReflectionTransportDue',
        'CloseReflectionTransportPeer','ClearProjectileReflectionTransport','FlushReflectionTransportBatch')
    $nativePlugin = (ReflectionUnit Native).Members[0]
    $holder = @($nativePlugin.Members | Where-Object { $_.Declaration -and $_.Declaration.Type -and $_.Declaration.Type.ToString() -ceq 'ProjectileReflectionCapability' })
    if ($holder.Count -ne 1) { throw 'Expected one native capability owner' }
    $holder[0].ToString()
    Pick $nativePlugin @('NoteRuntimeObservedReflector','UpdateProjectileReflectionLeasePrefetch')
    # Project only this self-contained memory test. No loopback/sockets or test executable.
    $cases = Source (Join-Path $PSScriptRoot 'ProjectileReflectionDeliveryTests.cs')
    $deliveryFixture = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($cases).GetRoot().Members[0]
    Pick $deliveryFixture @('LeaseQueryAckHole')
    '} }'
)
Add-Type -TypeDefinition ($parts -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunLeaseDiscoveryTests()
