param(
    [string]$GameDirectory = '',
    [string]$SourceDirectory = ((Join-Path $PSScriptRoot '../../..')),
    [string]$SourceRevision = '',
    [string]$OutputDirectory = '',
    [string]$CompilerPath = (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Resolve-Path -LiteralPath ((Join-Path $PSScriptRoot '../../..'))).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$memory = !$GameDirectory
if (!$memory) {
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$compiler = (Resolve-Path -LiteralPath $CompilerPath).Path
$build = Join-Path $project 'build'
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $build ('npc-reward-delivery-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $build -or [IO.Path]::GetFileName($output) -notlike 'npc-reward-delivery-*') {
    throw 'Output must be a new build/npc-reward-delivery-* directory in this runner worktree.'
}
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
$outputOwner = $null
function Assert-OutputPath {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $build) { throw 'OUTPUT_OUTSIDE_BUILD' }
    for ($ancestor = $output; $ancestor; $ancestor = [IO.Path]::GetDirectoryName($ancestor)) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "OUTPUT_REPARSE_ANCESTOR: $ancestor"
        }
    }
    if ($outputOwner -and (Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
}
Assert-OutputPath
}
$resolvedRevision = ''
if ($SourceRevision) {
    $revisionOutput = @(& git -C $source rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_REVISION_NOT_FOUND' }
    $resolvedRevision = ($revisionOutput -join '').Trim()
}
$files = @{}
if ($resolvedRevision) {
    $paths = git --no-optional-locks -C $source ls-tree -r --name-only $resolvedRevision src
    if ($LASTEXITCODE) { throw 'Cannot index revision' }
    foreach ($path in $paths -like '*.cs') { $files.Add([IO.Path]::GetFileName($path),$path) }
} else {
    foreach ($item in Get-ChildItem (Join-Path $source src) -Recurse -File -Filter '*.cs') {
        $files.Add($item.Name,$item.FullName)
    }
}
if (!$memory) {
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
foreach ($dependency in $dependencies) {
    if (-not (Test-Path -LiteralPath (Join-Path $game "BepInEx/core/$dependency") -PathType Leaf)) {
        throw "GAME_DEPENDENCY_MISSING: $dependency"
    }
}
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $output
$outputOwner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
}
$members = [Collections.Generic.List[string]]::new()
$products = @{}
$result = [ordered]@{
    status = 'BLOCKED'; phase = 'prepare'; sourceDirectory = $source; sourceRevision = $resolvedRevision
    fixture = (Join-Path $PSScriptRoot 'NpcRewardDeliveryTests.cs'); gameDirectory = $game; compiler = $compiler
    dependencies = $dependencies; compileExit = $null; testExit = $null; checks = $null; failures = $null
    regression989 = @(); regression991 = @(); productFiles = @(); productMembers = $members; nativeUnityExecution = $false
    boundaries = @('Unity objects and time', 'local admission and payment context',
        'equipment fields and acquisition', 'storage and host transport')
    cleanup = 'PENDING'; error = $null; cleanupError = $null
}
Write-Output "NPC-DELIVERY-OUTPUT $output"

function Read-Product([string]$Name) {
    if (-not $products.ContainsKey($Name)) {
        if ($resolvedRevision) {
            $content = @(& git -C $source show "${resolvedRevision}:$($files[$Name])" 2>&1)
            if ($LASTEXITCODE -ne 0) { throw "SOURCE_READ_FAILED: $Name" }
            $products[$Name] = $content -join "`n"
        } else {
            $products[$Name] = [IO.File]::ReadAllText($files[$Name])
        }
    }
    return $products[$Name]
}
function Member([string]$Name, [string]$Signature, [switch]$Field) {
    $text = Read-Product $Name
    $start = $text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "MEMBER_NOT_UNIQUE: $Name $Signature"
    }
    if ($Field) {
        $end = $text.IndexOf(';', $start)
        if ($end -lt 0) { throw "FIELD_UNTERMINATED: $Name $Signature" }
        $members.Add("${Name}: $Signature")
        return $text.Substring($start, $end - $start + 1)
    }
    $open = $text.IndexOf('{', $start)
    $depth = 0
    for ($cursor = $open; $cursor -lt $text.Length; $cursor++) {
        if ($text[$cursor] -eq '{') { $depth++ }
        elseif ($text[$cursor] -eq '}') {
            $depth--
            if ($depth -eq 0) {
                $members.Add("${Name}: $Signature")
                return $text.Substring($start, $cursor - $start + 1)
            }
        }
    }
    throw "MEMBER_UNBALANCED: $Name $Signature"
}
# The same fixture also runs against pre-manager revisions. Rewire only its setup,
# fake external services and storage accessors; fail closed on a missing or repeated anchor.
function Project-Fixture([string]$text, [Collections.IDictionary]$anchors) {
    foreach ($anchor in $anchors.Keys) {
        $first = $text.IndexOf($anchor, [StringComparison]::Ordinal)
        if ($first -lt 0 -or $text.IndexOf($anchor, $first + 1, [StringComparison]::Ordinal) -ge 0) {
            throw "FIXTURE_ANCHOR_NOT_UNIQUE: $anchor"
        }
        $text = $text.Replace($anchor, $anchors[$anchor])
    }
    return $text
}
function Write-Generated([string]$Name, [string]$Text) {
    if ($memory) { return $Text }
    $path = Join-Path $output $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}

try {
    $delivery = Write-Generated 'delivery.cs' (Read-Product 'EtgMultiplayerNpcRewardDelivery.cs')
    $ledger = Write-Generated 'ledger.cs' (Read-Product 'NpcTradeLedger.cs')
    $fixtureText = [IO.File]::ReadAllText($result.fixture)
    $storage = if ((Read-Product 'EtgMultiplayerNpcTradeStorage.cs').Contains('internal static class NpcTradeStorageFlow')) { 'EtgMultiplayerNpcTradeDelivery.cs' } else { 'EtgMultiplayerNpcTradeStorage.cs' }
    $deliveryOwner = 'EtgMultiplayerNpcTradeDelivery.cs'
    $liftedDelivery = (Read-Product $deliveryOwner).Contains('internal sealed class NpcTradeDeliveryCoordinator') -and !(Read-Product $deliveryOwner).Contains('public partial class EtgMultiplayerPlugin')
    if ($liftedDelivery) { $deliveryOwner = 'EtgMultiplayerNpcGunPayment.cs'; $storage = $deliveryOwner }
    $managedJournal = $files.ContainsKey('EtgMultiplayerNpcTradeJournalManager.cs')
    $journalFile = 'EtgMultiplayerNpcTradeJournalManager.cs'
    $resumeOwner = if ((Read-Product 'EtgMultiplayerNpcTradeAdmission.cs').Contains('internal static class NpcTradeAdmissionPolicy')) { 'EtgMultiplayerNpcTalkAdmission.cs' } else { 'EtgMultiplayerNpcTradeAdmission.cs' }
    $topJournal = $managedJournal -and (Read-Product $journalFile).Contains('internal sealed class NpcTradeJournalManager')
    if ($topJournal) {
        $fixtureText = Project-Fixture $fixtureText ([ordered]@{
            'private sealed class NpcTradeAction' = 'private sealed class NpcTradeAction : INpcTradeResumeIdentity'
            'public NpcGunAction action;' = ('public NpcGunAction action;', (Member $resumeOwner 'object INpcTradeResumeIdentity.ResumeIdentity') -join [char]10)
        })
    }
    if ($managedJournal) {
        $fixtureText = Project-Fixture $fixtureText ([ordered]@{
            'private readonly List<NpcTrade> npcTrades = new List<NpcTrade>();' = $(if ($liftedDelivery) { Member $storage 'private NpcTradeJournalManager npcTradeJournal {' } else { Member $storage 'private readonly NpcTradeJournalManager npcTradeJournal' -Field })
            'private object npcTradeResume;' = (Member $storage 'private int npcTradeGeneration {')
            'npcTradeTickCursor, npcTradeGeneration, npcTradePersistedGeneration' = 'npcTradeTickCursor, npcTradePersistedGeneration'
            'npcTradeGeneration++;' = 'npcTradeJournal.RecordChange();'
            'plugin.npcTrades.Add(trade);' = 'plugin.npcTradeJournal.BeginRestore(new List<NpcTrade> { trade });'
            'return npcTrades[0];' = 'return npcTradeJournal.At(0);'
            'NpcTradeCodec.Encode(plugin.npcTrades)' = 'plugin.npcTradeJournal.Encode()'
            'plugin.npcTrades.Clear();' = 'plugin.npcTradeJournal.ClearTransactions();'
            'plugin.npcTrades.AddRange(NpcTradeCodec.Decode(journal));' = 'plugin.npcTradeJournal.BeginRestore(NpcTradeCodec.Decode(journal));'
        })
    }
    $managedIds = $files.ContainsKey('EtgMultiplayerPickupGrantAndIdentityCore.cs')
    if ($liftedDelivery) {
        $fix = [ordered]@{}
        foreach ($name in 'npcTradeRewards', 'npcTradeRewardObjects', 'npcTradeDeferredExports', 'npcTradeRecoveredClaims') {
            $line = [regex]::Match($fixtureText, '(?m)^        private readonly [^\r\n]+\b'+$name+' = [^\r\n]+;').Value
            $decl = [regex]::Match($line, 'private readonly (.+) '+$name+' =').Groups[1].Value
            $prefix = if ($name -eq 'npcTradeRecoveredClaims') { 'private HashSet<Guid> ' } else { 'private System.Collections.Generic.'+$decl.Replace('<Guid,','<System.Guid,')+' ' }
            $fix[$line] = (Member $deliveryOwner ($prefix+$name+' {'))
        }
        $fix['private NpcTradeReward npcTradeClaimInFlight, npcTradeMaterializing;'] = ((Member $deliveryOwner 'private NpcTradeReward npcTradeClaimInFlight'), (Member $deliveryOwner 'private NpcTradeReward npcTradeMaterializing'), (Member $deliveryOwner 'private EtgMultiplayer.NpcTradeDeliveryCoordinator.RewardBook<NpcTradeReward, LocalDrop> NpcRewards') -join [char]10)
        $fix['private int npcTradeTickCursor, npcTradePersistedGeneration = -1;'] = (Member $deliveryOwner 'private int npcTradePersistedGeneration')
        $fixtureText = Project-Fixture $fixtureText $fix
    }
    if ($managedIds) {
        $pickups = 'EtgMultiplayerPickups.cs'
        $fixtureText = Project-Fixture $fixtureText ([ordered]@{
            'private int nextPickupNetId = 100, nextDropId = 1, myFloor = 1' = (
                (Member $pickups 'private readonly PickupGrantAndIdentityCore pickupGrantAndIdentity' -Field),
                (Member $pickups 'private int nextPickupNetId {'), (Member $pickups 'private int nextDropId {'),
                'private int myFloor = 1' -join [char]10)
            'trade.pickupId == 0 ? nextPickupNetId++' = 'trade.pickupId == 0 ? pickupGrantAndIdentity.TakePickupNetId()'
            'new EtgMultiplayerPlugin { IsClient = client };' = 'new EtgMultiplayerPlugin { IsClient = client }; plugin.pickupGrantAndIdentity.ObserveTradePickup(99);'
        })
    }
    $receiptSource = 'EtgMultiplayerNpcRewardReceipt.cs'
    $extractedReceipt = (Read-Product $receiptSource).Contains('internal static class NpcRewardReceiptPolicy')
    $receiptAdapter = if ($extractedReceipt) { 'EtgMultiplayerNpcContributions.cs' } else { $receiptSource }
    if ($extractedReceipt) {
        $fixtureText = Project-Fixture $fixtureText ([ordered]@{'private enum NpcRewardEvidence { None, Observed, Returned, Uncertain }' = ''})
    } else {
        # Historical oracle revisions predate the standalone policy.
        $fixtureText = [regex]::Replace($fixtureText,'(?s)        // W11_POLICY_BEGIN.*?        // W11_POLICY_END','')
        $fixtureText = $fixtureText.Replace('            Run("W11 receipt policy", ReceiptPolicyContracts);','')
    }
    $fixture = Write-Generated 'fixture.cs' $fixtureText
    $body = [Collections.Generic.List[string]]::new()
    $body.Add('using System; using System.Collections.Generic; using System.IO; using System.Text; using UnityEngine; namespace EtgMultiplayer {')
    if ($extractedReceipt) {
        $body.Add((Member $receiptSource 'internal enum NpcRewardEvidence'))
        $body.Add((Member $receiptSource 'internal static class NpcRewardReceiptPolicy'))
    }
    $body.Add((Member 'NpcTradeWire.cs' 'internal enum NpcTradeCommand'))
    # Load only dependencies used by the selected revision, including pre-wire-map baselines.
    $mapReceipts = (Read-Product $deliveryOwner).Contains('TryMapNpcTradeEquipment(')
    if ($mapReceipts) {
        $body.Add((Member 'EtgMultiplayerCompatPickups.cs' 'internal sealed class CompatPickupCatalog'))
        $body.Add((Member 'EtgMultiplayerCompatCatalogHello.cs' 'internal static class CompatCatalogHello'))
        $body.Add((Member 'EtgMultiplayerCompatWireMap.cs' 'internal sealed partial class CompatPickupWireMap'))
    }
    if ($managedIds) { $body.Add((Member 'EtgMultiplayerPickupGrantAndIdentityCore.cs' 'internal sealed class PickupGrantAndIdentityCore')) }
    if ($topJournal) {
        $body.Add((Member $journalFile 'internal interface INpcTradeResumeIdentity'))
        $body.Add((Member $journalFile 'internal sealed class NpcTradeJournalManager'))
    }
    if ($mapReceipts -and (Read-Product 'EtgMultiplayerNpcTradeNetwork.cs').Contains('internal static class NpcTradeMessageFlow')) {
        $body.Add('internal static class NpcTradeMessageFlow {')
        $body.Add((Member 'EtgMultiplayerNpcTradeNetwork.cs' 'internal static byte[] TryMapNpcTradeEquipment(').Replace('Port port','EtgMultiplayerPlugin.NpcTradeMessagePort port'))
        $body.Add('}')
    }
    if ($liftedDelivery) {
        $body.Add((Member 'EtgMultiplayerNpcTradeDelivery.cs' 'internal sealed class NpcTradeDeliveryCoordinator'))
        $body.Add((Member 'EtgMultiplayerNpcTradeStorage.cs' 'internal static class NpcTradeStorageFlow'))
        $body.Add((Member 'EtgMultiplayerNpcCheckpoint.cs' 'internal static class NpcCheckpointTrades'))
        $body.Add((Member 'EtgMultiplayerNpcHostJournal.cs' 'internal static class NpcHostJournalPolicy'))
        $body.Add((Member 'EtgMultiplayerCrestOfferingWire.cs' 'public enum CrestOfferingCommand'))
        $body.Add((Member 'EtgMultiplayerCrestOfferingWire.cs' 'public sealed class CrestOfferingFrame'))
    }
    $body.Add('public partial class EtgMultiplayerPlugin {')
    if ($liftedDelivery) {
        $body.Add('private sealed class NpcTradeStorageTailState { internal readonly NpcTradeDeliveryCoordinator Delivery = NpcTradeDeliveryCoordinator.WithRewards<NpcTradeReward, LocalDrop>(); }')
        $body.Add((Member $deliveryOwner 'private readonly NpcTradeStorageTailState npcTradeStorageTail' -Field))
        foreach ($port in 'NpcTradeClaimPort','NpcTradeRoutePort','NpcLocalPersistencePort','NpcMaintenancePort') {
            $part = Member $deliveryOwner "private struct ${port} :"
            # The offline capture boundary dispatches callbacks through the fixture instance.
            if ($port -eq 'NpcTradeRoutePort') { $part = $part.Replace('EncodeNpcTradeEquipment(CaptureRecoveryEquipment(', 'EncodeNpcTradeEquipment(host.CaptureRecoveryEquipment(') }
            $body.Add($part)
        }
    }

    # The historical delivery source was a plugin partial. Its replacement compiles whole;
    # take the private-type adapters and optional-hook declarations from the same revision.
    if ((Read-Product 'EtgMultiplayerNpcRewardDelivery.cs').Contains('internal sealed class NpcRewardDeliveryCore<')) {
        $tradeDelivery = $deliveryOwner
        foreach ($signature in 'private sealed class NpcRewardDelivery :', 'private bool TryGetNpcDeliveryOrigin(',
            'partial void HandleNpcRewardGrounded(', 'partial void QueueNpcRewardDelivery(', 'partial void NpcRewardPickupGate(',
            'partial void TickNpcRewardDelivery(', 'partial void CommitNpcRewardPickup(', 'partial void ResetNpcRewardDelivery(') {
            $body.Add((Member $tradeDelivery $signature))
        }
        foreach ($signature in 'private readonly NpcRewardDeliveryCore<', 'private static readonly System.Reflection.FieldInfo NpcMuncherGunsTossed') {
            $body.Add((Member $tradeDelivery $signature -Field))
        }
        foreach ($signature in 'partial void HandleAuthorizedNpcGrounded(', 'partial void RouteAuthorizedNpcReward(', 'partial void AuthorizedNpcRewardGate(') {
            $body.Add((Member $receiptAdapter $signature -Field))
        }
    }
    if ($managedJournal -and !$topJournal) { $body.Add((Member $journalFile 'private sealed class NpcTradeJournalManager')) }
    if ($mapReceipts) {
        $body.Add('private CompatPickupWireMap pickupWireMap = CompatPickupWireMap.Build(PickupObjectDatabase.RewardSlots(), new CompatPickupCatalog());')
        $body.Add((Member 'EtgMultiplayerWeapons.cs' 'internal const ushort NoRemoteGun' -Field))
        $weaponOwner = if ((Read-Product 'EtgMultiplayerWeaponDescriptorWire.cs').Contains('internal static class WeaponDescriptorFlow')) { 'EtgMultiplayerPlayerMeshes.cs' } else { 'EtgMultiplayerWeaponDescriptorWire.cs' }
        foreach ($signature in 'private ushort ToWireGunId(', 'private ushort FromWireGunId(') {
            $body.Add((Member $weaponOwner $signature))
        }
        $network = 'EtgMultiplayerNpcTradeNetwork.cs'
        if (!$managedJournal) {
            $body.Add((Member $network 'private struct NpcTradeReceiptPair'))
            foreach ($signature in 'private List<NpcTradeReceiptPair> npcTradeReceiptPairs',
                'private int npcTradeReceiptCursor', 'private CompatPickupWireMap npcTradeReceiptMap') {
                $body.Add((Member $network $signature -Field))
            }
        }
        if ((Read-Product $network).Contains('internal static class NpcTradeMessageFlow')) {
            $bridge = 'EtgMultiplayerNpcCoopFixes.cs'
            $body.Add((Member $bridge 'private byte[] TryMapNpcTradeEquipment('))
            $body.Add('internal struct NpcTradeMessagePort { private readonly EtgMultiplayerPlugin owner;')
            foreach ($signature in 'internal NpcTradeMessagePort(EtgMultiplayerPlugin owner)', 'internal NpcTradeJournalManager Journal {', 'internal CompatPickupWireMap Map {', 'internal byte[] ProjectReceipt(') {
                $body.Add((Member $bridge $signature))
            }
            $body.Add('}')
        } else {
            $body.Add((Member $network 'private byte[] TryMapNpcTradeEquipment('))
        }
    }
    foreach ($signature in @(
        'private sealed class NpcTradeReward',
        'private RecoveryEquipment ValidateAuthorizedNpcResult(',
        'partial void RouteAuthorizedNpcReward(',
        'partial void CaptureAuthorizedNpcResult(',
        'private NpcTradeReward CreateNpcTradeReward(',
        'private bool NpcTradeRewardCurrent(',
        'partial void AuthorizedNpcRewardGate(',
        'partial void HandleAuthorizedNpcGrounded(',
        'partial void FilterAuthorizedNpcPickup(',
        'private PickupObject CreateNpcTradeRecoveryItem(',
        'private void MaterializeNpcTradeReward(',
        'private static void RestoreNpcMergedResult(',
        'private bool PrepareNpcMergedClaimSource(',
        'private bool FinishNpcTradeClaim(',
        'private void CleanupNpcTradeReward(',
        'private bool RetryNpcTradePayments(',
        'private void RetryNpcTrade(',
        'private void TickNpcTransactions(',
        'private void ResetNpcTradeRuntime('
    )) { $body.Add((Member $deliveryOwner $signature)) }
    foreach ($signature in @('private static void ValidateNpcTradeEquipment(', 'private static byte[] EncodeNpcTradeEquipment(',
        'private static RecoveryEquipment DecodeNpcTradeEquipment(', 'private bool PersistLocalNpcTrades(')) {
        $body.Add((Member $storage $signature))
    }
    foreach ($signature in @('partial void CompleteNpcContributionReward(', 'private void PersistNpcRewardReceipt(',
        'private void FlushNpcRewardReceipt(')) {
        $body.Add((Member $receiptAdapter $signature))
    }
    if ($extractedReceipt) {
        foreach ($signature in 'private static void ValidateNpcRewardGroups(', 'private static void WriteNpcRewardEvidence(',
            'private static void ReadNpcRewardEvidence(', 'private static NpcRewardReceiptPolicy.Operation NpcReceiptOperation(') {
            $body.Add((Member $receiptAdapter $signature))
        }
    }
    $body.Add((Member 'EtgMultiplayerNpcContributions.cs' 'private static bool SameNpcEquipment('))
    $body.Add((Member 'EtgMultiplayerNpcRewardOrigin.cs' 'private bool NpcRewardOriginCurrent('))
    $pickups = 'EtgMultiplayerPickups.cs'
    $grounded = Member $pickups 'private void GroundedLocalDrop('
    $body.Add($grounded)
    if ($grounded.Contains('IsOrdinarySharedKey(')) {
        $body.Add((Member 'EtgMultiplayerSharedKeys.cs' 'private static bool IsOrdinarySharedKey('))
        $body.Add('private static class SharedKeyPolicy {')
        foreach ($id in 'OrdinaryKeyId', 'IronKeyId', 'RatKeyId', 'NpcJailKeyId') {
            $body.Add((Member 'EtgMultiplayerSharedKeysCore.cs' "public const int $id" -Field))
        }
        $body.Add((Member 'EtgMultiplayerSharedKeysCore.cs' 'public static bool IsOrdinarySharedKeyItemId('))
        $body.Add('}')
    }
    $heart = 'EtgMultiplayerHeartStorageDrops.cs'
    if ($grounded.Contains('HeartStorageDropSource')) {
        $body.Add((Member $heart 'private const int HeartStorageDropSource' -Field))
    }
    if ($grounded.Contains('IsHeartStorageDrop(')) {
        $body.Add((Member $heart 'private static bool IsHeartStorageDrop('))
    }
    if ($grounded.Contains('CanAdmitLocalPickupDrop(')) {
        $admit = Member $pickups 'private bool CanAdmitLocalPickupDrop('
        $body.Add($admit)
        $body.Add((Member $pickups 'private const int PickupDropJournalCapacity' -Field))
        $body.Add((Member $pickups 'private const int DropReceiptWindowSize' -Field))
        if ($admit.Contains('pendingHeartStorageDropSpawns')) {
            $body.Add((Member $heart 'private sealed class HeartStorageDropOrigin'))
            $body.Add((Member $heart 'private readonly HashSet<HeartStorageDropOrigin> pendingHeartStorageDropSpawns' -Field))
        }
    }
    if ($grounded.Contains('PickupWireBytes.')) {
        $body.Add((Member $pickups '[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]'))
    }
    if ($files.ContainsKey('EtgMultiplayerSharedPickupSpawnScopeCore.cs')) {
        $body.Add((& (Join-Path $PSScriptRoot 'test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly -Pickups (Read-Product 'EtgMultiplayerPickups.cs') -Core (Read-Product 'EtgMultiplayerSharedPickupSpawnScopeCore.cs')))
    } else {
        $body.Add((Read-Product 'EtgMultiplayerPickups.cs') -split '\r?\n' -cmatch 'private bool spawningSharedPickup;' -join '')
    }
    $body.Add('}}')
    $adapters = Write-Generated 'adapters.cs' ($body -join "`n")
    if ($memory) {
        # Offline equivalent for the fixture's one private field lookup. No real Harmony.
        $lookup = 'namespace HarmonyLib { static class AccessTools { public static FieldInfo Field(Type t, string n) { return t.GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); } } }'
        $all = @($delivery,$ledger,$fixture,$adapters,$lookup) -join [char]10
        $pattern = '\busing [\w.]+;'
        $usings = [regex]::Matches($all,$pattern) | ForEach-Object Value | Sort-Object -Unique
        $all = ($usings -join [char]10) + [char]10 + ($all -replace $pattern,'')
        Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
        exit [EtgMultiplayer.EtgMultiplayerPlugin]::Main()
    }
    $result.productFiles = @($products.Keys | Sort-Object)
    foreach ($dependency in $dependencies) {
        $target = Join-Path $output $dependency
        $generated.Add($target)
        Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$dependency") -Destination $target
    }
    $executable = Join-Path $output 'NpcRewardDeliveryTests.exe'
    $generated.Add($executable)
    $result.phase = 'compile'
    $compileLog = & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
        -r:System.dll -r:System.Core.dll "-r:$output/0Harmony.dll" "-out:$executable" $delivery $ledger $fixture $adapters 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'NPC_DELIVERY_COMPILE_FAILED' }
    $result.phase = 'behavior'
    $testLog = & $executable 2>&1 | Out-String
    $result.testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    Write-Output $testLog.TrimEnd()
    $summary = [regex]::Match($testLog, 'NPC-DELIVERY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
    if (-not $summary.Success -or $testLog -match '(?m)^ERROR ') { throw 'NPC_DELIVERY_INCOMPLETE_BEHAVIOR' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    $result.regression989 = @($testLog -split '\r?\n' | Where-Object { $_ -match '^FAIL REGRESSION989 ' })
    $result.regression991 = @($testLog -split '\r?\n' | Where-Object { $_ -match '^FAIL REGRESSION991 ' })
    $result.status = if ($result.testExit -eq 0 -and $result.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    if ($memory) { throw }
    $result.status = 'FAIL'
    $result.error = $_.Exception.Message
} finally {
    if (!$memory) {
    try {
        Assert-OutputPath
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'GENERATED_FILE_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'GENERATED_PATH_NOT_REGULAR_FILE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'GENERATED_FILES_REMOVED_LOGS_RETAINED'
    } catch {
        $result.status = 'FAIL'; $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
    }
}
Write-Output "NPC-DELIVERY $($result.status) phase=$($result.phase) result=$output/result.json"
if ($result.status -ne 'PASS') { exit 1 }
