#requires -Version 7.0
# Offline only. Compile in memory; no Unity assemblies, game process or output directory.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
function Resolve-ProductFile([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $leaf" }
    $found[0].FullName
}
function Read-Source([string]$name) {
    [IO.File]::ReadAllText((Resolve-ProductFile "EtgMultiplayer$name.cs"))
}

Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Owner([string]$file,[string]$name) {
    $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $file)).GetRoot()
    $nodes=@($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if($nodes.Count -ne 1){throw "Missing/ambiguous type $file/$name"}
    $nodes[0]
}
function Pieces($type,[string[]]$names) {
    $seen=@{}
    foreach($name in $names) {
        $nodes=@($type.Members|Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if($nodes.Count -ne 1 -or $nodes[0].ContainsDiagnostics){throw "Missing/ambiguous real $($type.Identifier).$name"}
        if(!$seen.ContainsKey($nodes[0].SpanStart)){$seen[$nodes[0].SpanStart]=$true;$nodes[0].ToString()}
    }
}
$native=Owner ProjectileNativeCapture EtgMultiplayerPlugin
$replica=Owner ProjectileReplicaLifecycle ProjectileReplicaLifecycle
$routes=Owner ProjectileSnapshotRoute ProjectileSnapshotRouter
$state=Owner ProjectilesState EtgMultiplayerProjectilesState
$projectiles=Owner Projectiles EtgMultiplayerPlugin
$wireProtocol=Owner Protocol WireProtocol
$layout=Owner Protocol ShotRecordLayout
$finiteValues=Owner ActiveEffectFeedback PacketValidationValues
$payload=Owner BeholsterCharge NetworkProjectile
$base=@(Pieces $native @('RemoveHostProjectile','UnlinkHostProjectile','ClearHostReflectionFlags','FlushPlainProjectileRemoves')) -join [Environment]::NewLine
$receive=@(Pieces $routes @('Receive','IsNewer')) -join [Environment]::NewLine
# The adapter substitutes only native boundary calls. It retains every branch of the real receive method.
$receive=$receive.Replace('internal static void Receive(IRuntime runtime, EtgMultiplayerProjectilesState projectilesState, byte[] packet,','private void HandleProjectileSnapshot(byte[] packet)').
    Replace('int sourceOffset, int corpseKind)','')
foreach($pair in @(
    @('sourceOffset','ProjectileSourceOffset'),@('corpseKind','CorpseProjectileKind'),
    @('runtime.Seal','HandleBirthGroupSeal'),@('runtime.ProfileRecords','ProfileEntityRecords'),
    @('runtime.ArrivalTime','SampleArrivalTime'),@('runtime.RecordAnomaly','ObserveAnomaly'),
    @('runtime.RecordGap','ObserveGap'),@('runtime.PruneLateCreates','PruneLateCreateProjectiles'),
    @('runtime.IsChallengeTrap','IsChallengeTrap'),@('runtime.NewRecord','RentClientNetworkProjectile'),
    @('runtime.RecordRelocation','ObserveRelocation'),@('runtime.AcceptSprite','AcceptLoopSnapshot'),
    @('runtime.TraceBirth','ObserveBirth')
)){ $receive=$receive.Replace($pair[0],$pair[1]) }
if($receive.Contains('runtime.')){throw 'Unmapped actual projectile receive boundary'}
$life=@(Pieces $replica @('HandleProjectileRemove','DestroyRemoteProjectile','PruneLateCreateProjectiles')) -join [Environment]::NewLine
$life=$life.Replace('Port port, ','').Replace('Port port','').Replace('port.State.','').
    Replace('DestroyRemoteProjectile(port, ','DestroyRemoteProjectile(').Replace('ReplayPreparedRemoteProjectileTerminal(port, ','ReplayPreparedRemoteProjectileTerminal(').
    Replace('ReturnClientNetworkProjectile(port, ','ReturnClientNetworkProjectile(').Replace('StopRemoteProjectilePresentation(port, ','StopRemoteProjectilePresentation(').
    Replace('port.','')
$members=@(
    $base.Replace('projectilesState.','')
    $receive.Replace('projectilesState.','')
    $life
    Pieces $projectiles @('RemoteProjectileExplosion','RemoteProjectileCollision','MsgProjectileRemove','MsgProjectileSnapshot',
        'ProjectileHeaderSize','ProjectileRecordSize','MaxProjectileSnapshotRecords','ProjectileSourceOffset','TrapOwnerFamily','LateCreateProjectileSeconds','LateCreateProjectileCapacity')
    (Pieces $state @('hostProjectiles','hostProjectileIds','remoteProjectiles','remoteProjectileIds','pendingProjectiles','removedProjectileIds',
        'lateCreateProjectileIds','lateCreateProjectileOrder','watchedProjectiles','projectileRemovePacket','projectileImpactPacket',
        'projectileExplosionPacket','scratchPlainRemoveIds','plainProjectileRemovePackets','captureLedger','projectileSnapshotsReceived') |
        ForEach-Object { $_.Replace('EtgMultiplayerPlugin.','') })
    Pieces (Owner ProjectileTrapBridge EtgMultiplayerPlugin) @('IsTrapOwner')
    (Pieces (Owner PlayerProjectileTargets EtgMultiplayerPlugin) @('IsChallengeTrap')).Replace('bool ProjectileSnapshotRouter.IRuntime.IsChallengeTrap','private bool IsChallengeTrap')
    Pieces (Owner ChallengeRoomEffects EtgMultiplayerPlugin) @('RoomChallengeProjectileKind')
    'private static class Values {'
    (Pieces $finiteValues @('IsFinite')).Replace('EtgMultiplayerPlugin.IsFinite','PendingVfxIndex2311.IsFinite')
    '}'
    Pieces (Owner PacketValidation PacketValidationDispatcher) @('IsCompleteProjectileRemoveRange')
    Pieces (Owner Combat EtgMultiplayerPlugin) @('IsFinite')
    'private static class WireProtocol {'
    Pieces $wireProtocol @('Magic','Revision')
    '}'
    'private static class ShotRecordLayout {'
    Pieces $layout @('BirthMemberPacket','ValidProjectileHeader','IsCompleteProjectileAt')
    '}'
) -join [Environment]::NewLine
$stone=Pieces (Owner ProjectileCaptureLedgerCore ProjectileCaptureLedgerCore) @(
    'plainRemoveFrame','projectileSnapshotShapeRejected','NeedsRemoveFlush','QueuePlainRemove','TombstoneSkips',
    'RejectSnapshotShape','RecordTombstoneSkip','RecordLateCreateAttempt')
$terminalMembers=(@(Pieces $payload @('impactScratch','explosionScratch','SetTerminalImpact','SetTerminalExplosion')) -join [Environment]::NewLine).
    Replace('UnityEngine.Vector2','Vector2')

# Keep the original namespace bodies intact, hoisting their imports for one Add-Type compilation.
$code = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
'@
foreach ($name in @('BirthGroupPolicy','ProjectileWire','ProjectileMotion')) {
    $source = Read-Source $name
    $code += [Environment]::NewLine + $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
}
$fixture = @'
namespace EtgMultiplayer
{
    public sealed class PendingVfxIndex2311
    {
__MEMBERS__
        // Only native objects, unrelated services and the final presentation calls are fixtures.
        private const uint Magic = BirthGroupPolicy.SealMagic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static class Time { internal static float unscaledTime; internal static int frameCount; }
        internal struct Vector2
        {
            public float x, y;
            public Vector2(float x, float y) { this.x = x; this.y = y; }
        }
        internal struct Vector3
        {
            public float x, y, z;
            public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }
        internal enum CoreDamageTypes { None }
        internal struct Prediction { public bool Active; }
        internal sealed class Projectile
        {
            public bool IsReflectedBySword;
            public int LastReflectedSlashId;
            public object gameObject;
            public Action OnDestruction;
        }
        private static class UnityEngine
        {
            internal static class Object { internal static void Destroy(object value) { } }
        }
        private static class DrawSmoothing { internal static void Clear(Projectile value) { } }
        internal sealed class NetworkProjectile
        {
            public uint id, sequence, birthGroupKey, sourceMillis;
            public int owner, clockCalibration;
            public ushort template;
            public byte kind, flags, module, variant, terminalEffects;
            public float receivedAt, createdAt, lastPacket, damage, angle, silence, stoppingTrailLifetime, clientPendingSampleTime;
            public bool relocateFrame, clientSnapped, clientHasPendingSample;
            public Vector2 velocity, scale;
            public Vector3 position;
            public CoreDamageTypes damageTypes;
            public SourceSampleClock clock;
            public ProjectileMotionHistory motion;
            public Prediction reflectionPrediction;
            public Projectile projectile;
            public RemoteProjectileCollision terminalCollision;
            public RemoteProjectileExplosion terminalExplosion;
__TERMINALS__
        }
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private bool IsClient = true;
        private Action cachedOnNetworkProjectileDestroyed;
        private SourceOffsetEstimator projectileSourceOffset;
        private float replicaPresentationTime;
        private long projectileTombstoneSkips { get { return captureLedger.TombstoneSkips; } }
        private int projectileUnknownRemovals, projectileLateCreateExpired, projectileLateCreateAttempted;
        private int sourceClockAnomalies, sourceClockNetGaps, sourceClockSourceStalls, sourceClockRelocations;
        private byte[] sent;
        private int rents, preparedCalls, liveCalls;
        private byte effects;
        private void RetireHostProjectileReflection(Projectile value) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void ReturnHostNetworkProjectile(NetworkProjectile state) { }
        private bool BroadcastProjectilePacket(byte[] packet) { sent = (byte[])packet.Clone(); return true; }
        private void ObserveAnomaly() { sourceClockAnomalies++; }
        private void ObserveGap(byte kind) { if(kind==1)sourceClockNetGaps++;else if(kind==2)sourceClockSourceStalls++; }
        private void ObserveRelocation() { sourceClockRelocations++; }
        private void ObserveBirth(uint id,uint key) { }
        private void RestoreProjectileRange(Projectile value) { }
        private void RecordUnknownRemoval() { projectileUnknownRemovals++; }
        private void RecordLateCreateExpiry() { projectileLateCreateExpired++; }
        private void HandleBirthGroupSeal(byte[] packet) { throw new Exception("Unexpected seal"); }
        private void ProfileEntityRecords(int count) { }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private NetworkProjectile RentClientNetworkProjectile() { rents++; return new NetworkProjectile(); }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { }
        private void AcceptLoopSnapshot(NetworkProjectile state, ushort spriteId) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunk) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void PerfDangerTerminal(double ms) { }
        private void RememberClientReflectionProjection(Projectile value, uint id) { }
        private void AbortClientReflectionPrediction(NetworkProjectile state, string reason) { }
        private void RestoreReusedComponentState(Projectile value) { }
        private bool TryReturnProjectileToPool(Projectile value) { return true; }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy) { preparedProjectiles.Remove(state.id); }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte flags)
        {
            preparedCalls++;
            Check(state.projectile != null && id == state.id, "prepared endpoint");
            effects = flags;
        }
        private void StopRemoteProjectilePresentation(Projectile value, bool tombstone, byte flags)
        {
            liveCalls++;
            Check(tombstone && value != null, "live endpoint");
            effects = flags;
        }
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        private const uint Id = 0x12345678u, Key = 10000u;
        private byte[] RemovePacket(byte flags)
        {
            NetworkProjectile h = new NetworkProjectile { id = Id, terminalEffects = flags };
            h.terminalCollision = new RemoteProjectileCollision { x = 3, y = -2, normalX = 1, normalY = 0 };
            if (flags == 9) h.terminalExplosion = new RemoteProjectileExplosion {
                position = new Vector2(4, 5), sourceNormal = new Vector2(0, -1) };
            hostProjectiles.Add(Id, h);
            RemoveHostProjectile(Id);
            Check(sent != null && sent.Length == (flags == 8 ? 28 : 44)
                && BitConverter.ToUInt32(sent, 0) == 0x4D475445u && sent[4] == 0x31 && sent[5] == 0
                && sent[6] == 1 && sent[7] == flags && BitConverter.ToUInt32(sent, 8) == Id
                && IsCompleteProjectileRemoveRange(sent, 0, sent.Length), "invalid host remove");
            return sent;
        }
        private static byte[] Birth(uint id = Id, uint key = Key, uint sequence = 7)
        {
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileSnapshot; packet[5] = ProtocolRevision; packet[6] = 1;
            packet[7] = ShotRecordLayout.BirthMemberPacket;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, key);
            int at = ProjectileHeaderSize;
            ProjectileWire.WriteUInt32(packet, at, id);
            packet[at + 6] = 1; packet[at + 7] = 2;
            ProjectileWire.WriteSingle(packet, at + 12, 3);
            ProjectileWire.WriteSingle(packet, at + 20, 20);
            ProjectileWire.WriteSingle(packet, at + 28, .5f);
            ProjectileWire.WriteSingle(packet, at + 40, 1);
            ProjectileWire.WriteSingle(packet, at + 44, 1);
            return packet;
        }
        private void Endpoint(string stage, byte flags)
        {
            Time.unscaledTime = 10f;
            byte[] remove = new PendingVfxIndex2311().RemovePacket(flags);
            byte[] birth = Birth();
            string label = stage + "/" + remove.Length + "B";
            bool unknown = stage == "unknown", live = stage == "live", prepared = stage == "prepared";
            NetworkProjectile state = null;
            Check(birthGroupLedger.NoteSeal(Key, 1, 10f) == BirthGroupLedger.SealAction.Accepted, label);
            if (!unknown)
            {
                HandleProjectileSnapshot(birth);
                state = pendingProjectiles[Id];
                Check(state.projectile == null && state.birthGroupKey == Key && birthGroupLedger.IsPending(Key, Id), label);
                if (live || prepared)
                {
                    pendingProjectiles.Remove(Id);
                    state.projectile = new Projectile();
                    birthGroupLedger.NotePrepared(Key, Id, 10f);
                    if (prepared) preparedProjectiles.Add(Id, state);
                    else
                    {
                        remoteProjectiles.Add(Id, state);
                        remoteProjectileIds.Add(state.projectile, Id);
                        birthGroupLedger.NoteCommitted(Key, Id, 10f);
                        birthGroupLedger.NoteGroupFinished(Key);
                    }
                }
            }
            // Assert immediately, after duplicate removal, and after each byte-identical old birth.
            for (int step = 0; step < 4; step++)
            {
                Time.unscaledTime = step == 3 ? 12.1f : 10.01f + step * .01f;
                if (step < 2) HandleProjectileRemove(remove);
                else HandleProjectileSnapshot(birth);
                Check(removedProjectileIds.Contains(Id) && pendingProjectiles.Count == 0
                    && preparedProjectiles.Count == 0 && remoteProjectiles.Count == 0 && remoteProjectileIds.Count == 0
                    && birthGroupLedger.HeldInPendingCount == 0 && lateCreateProjectileIds.Count == 0
                    && rents == (unknown ? 0 : 1) && projectileTombstoneSkips == Math.Max(0, step - 1),
                    label + " resurrection or birth not rejected at tombstone, step " + step);
                Check(liveCalls == (live ? 1 : 0) && preparedCalls == (prepared ? 1 : 0)
                    && effects == (live || prepared ? flags : 0), label + " replay count/flags, step " + step);
                if (step == 0 && !unknown)
                {
                    RemoteProjectileCollision c = state.terminalCollision;
                    RemoteProjectileExplosion e = state.terminalExplosion;
                    Check(c != null && c.x == 3 && c.y == -2 && c.normalX == 1 && c.normalY == 0
                        && (flags == 8 ? e == null : e != null && e.position.x == 4 && e.position.y == 5
                            && e.sourceNormal.x == 0 && e.sourceNormal.y == -1), label + " payload");
                }
            }
            Console.WriteLine("PASS #24 {0} replay={1} tombstoneSkips={2}", label, liveCalls + preparedCalls, projectileTombstoneSkips);
        }

        private const int Width = 64;
        private static void Finish(BirthGroupLedger ledger, int groups)
        {
            uint first = 1;
            for (uint key = 1; key <= groups; key++, first += Width)
            {
                float now = key * .05f;
                Check(ledger.NoteSeal(key, Width, now) == BirthGroupLedger.SealAction.Accepted, "seal");
                for (uint id = first; id < first + Width; id++)
                {
                    Check(ledger.NoteMember(key, id, now) == BirthGroupLedger.MemberAction.Claim, "claim");
                    ledger.NotePrepared(key, id, now);
                }
                Check(ledger.DecideGroup(key, now) == BirthGroupLedger.GroupDecision.CommitSameFrame, "decision");
                for (uint id = first; id < first + Width; id++) ledger.NoteCommitted(key, id, now);
                ledger.NoteGroupFinished(key);
            }
        }
        private static int Entries(BirthGroupLedger ledger)
        {
            FieldInfo field = typeof(BirthGroupLedger).GetField("memberGroup", BindingFlags.NonPublic | BindingFlags.Instance);
            return ((Dictionary<uint, uint>)field.GetValue(ledger)).Count;
        }
        // A finished ID is guarded by the receiver's live record or terminal tombstone,
        // not permanent membership in a finished group's transient index.
        private void CheckReceiveGuards(int groups)
        {
            uint key = (uint)groups + 1, freshId = (uint)(groups * Width + 1);
            Time.unscaledTime = groups * .05f + 1f;
            NetworkProjectile survivor = new NetworkProjectile { id = 1, sequence = 5,
                birthGroupKey = 1, projectile = new Projectile() };
            remoteProjectiles.Add(1, survivor);
            remoteProjectileIds.Add(survivor.projectile, 1);
            HandleProjectileSnapshot(Birth(1, key, 7));
            Check(rents == 0 && Object.ReferenceEquals(remoteProjectiles[1], survivor)
                && survivor.sequence == 7 && survivor.sourceMillis == key && survivor.birthGroupKey == 1
                && birthGroupLedger.OpenGroupCount == 0 && birthGroupLedger.HeldInPendingCount == 0
                && Entries(birthGroupLedger) == 0 && pendingProjectiles.Count == 0, "existing ID reborn under fresh key");
            HandleProjectileSnapshot(Birth(1, key + 1, 6));
            Check(survivor.sequence == 7 && survivor.sourceMillis == key && rents == 0
                && birthGroupLedger.OpenGroupCount == 0, "stale sample updated the survivor");

            // #24 drives real removes; here start from their terminal state for a different old ID.
            removedProjectileIds.Add(2);
            byte[] duplicate = Birth(2, key, 8);
            HandleProjectileSnapshot(duplicate);
            HandleProjectileSnapshot(duplicate);
            Check(projectileTombstoneSkips == 2 && removedProjectileIds.Contains(2) && rents == 0
                && remoteProjectiles.Count == 1 && preparedProjectiles.Count == 0 && pendingProjectiles.Count == 0
                && birthGroupLedger.GroupReceivedCount(key) == 1 && !birthGroupLedger.IsPending(key, 2)
                && birthGroupLedger.HeldInPendingCount == 0, "tombstone replayed or double-counted a birth");

            HandleProjectileSnapshot(Birth(freshId, key, 9));
            Check(rents == 1 && pendingProjectiles.Count == 1 && pendingProjectiles[freshId].birthGroupKey == key
                && birthGroupLedger.IsPending(key, freshId) && birthGroupLedger.GroupReceivedCount(key) == 2
                && birthGroupLedger.HeldInPendingCount == 1 && Entries(birthGroupLedger) == 2,
                "fresh ID on same route must be admitted");
            Console.WriteLine("ROUTE #25 groups={0} existing=updated stale=ignored tombstoneSkips={1} fresh=admitted", groups, projectileTombstoneSkips);
        }
        private static void Bench(int groups)
        {
            PendingVfxIndex2311 receiver = new PendingVfxIndex2311();
            BirthGroupLedger ledger = receiver.birthGroupLedger;
            Stopwatch timer = new Stopwatch();
            // Heap delta includes transient group allocations and natural collections, not retained size.
            long baseline = GC.GetTotalMemory(false);
            timer.Start();
            Finish(ledger, groups);
            timer.Stop();
            long delta = GC.GetTotalMemory(false) - baseline;
            int count = Entries(ledger);
            Console.WriteLine("BENCH #25 groups={0} memberGroup={1} committed={2} open={3} held={4} elapsedMs={5:F3} managedDeltaBytes={6}",
                groups, count, ledger.CommittedMembers, ledger.OpenGroupCount, ledger.HeldInPendingCount, timer.Elapsed.TotalMilliseconds, delta);
            Check(count == 0 && ledger.CommittedGroups == groups && ledger.CommittedMembers == groups * Width
                && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0, "finished members retained or lost: " + groups);
            FieldInfo field = typeof(BirthGroupLedger).GetField("recentFinishedKeys", BindingFlags.NonPublic | BindingFlags.Instance);
            List<uint> recent = (List<uint>)field.GetValue(ledger);
            Check(recent.Count == Math.Min(16, groups), "recent finished window size");
            for (int i = 0; i < recent.Count; i++)
                Check(recent[i] == (uint)(groups - recent.Count + i + 1), "wrong recent finished key");
            uint lastKey = (uint)groups;
            Check(ledger.NoteMember(lastKey, (uint)(groups * Width + 1), groups * .05f + 1, true) == BirthGroupLedger.MemberAction.Late
                && ledger.NoteSeal(lastKey, Width, groups * .05f + 1) == BirthGroupLedger.SealAction.DuplicateIgnored
                && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0 && Entries(ledger) == 0, "recent key reopened");
            Console.WriteLine("INDEX #25 groups={0} recent={1} firstPresent={2} member=late seal=duplicate", groups, recent.Count, recent.Contains(1u));
            receiver.CheckReceiveGuards(groups);
            ledger.Reset();
            Check(Entries(ledger) == 0 && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0 && recent.Count == 0, "reset");
            Console.WriteLine("PASS #25 groups={0} memberGroup={1} open=0 held=0 elapsedMs={2:F3} managedDeltaBytes={3} reset=0",
                groups, count, timer.Elapsed.TotalMilliseconds, delta);
        }
        public static void Run()
        {
            foreach (byte flags in new byte[] { 0x08, 0x09 })
                foreach (string stage in new string[] { "unknown", "pending", "prepared", "live" })
                    new PendingVfxIndex2311().Endpoint(stage, flags);
            Finish(new BirthGroupLedger(), 2); // Warm up JIT with a separate ledger.
            // Discard Add-Type compilation garbage once, never force a GC in or between timed runs.
            GC.GetTotalMemory(true);
            var failures = new List<string>();
            foreach (int groups in new int[] { 1, 64, 1024 })
            {
                try { Bench(groups); }
                catch (InvalidOperationException e) { failures.Add(e.Message); }
            }
            if (failures.Count != 0) throw new InvalidOperationException(String.Join("; ", failures.ToArray()));
        }
    }
}
'@
$code += [Environment]::NewLine + 'namespace EtgMultiplayer { internal sealed class ProjectileCaptureLedgerCore {'+
    ($stone -join [Environment]::NewLine)+'} }'
$code += [Environment]::NewLine + $fixture.Replace('__MEMBERS__', $members).Replace('__TERMINALS__',$terminalMembers)
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opts,'PendingVfxProjection.cs')
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)){
    if($path){$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))}
}
$co=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PendingVfxIndex2311',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$co)
$stream=[IO.MemoryStream]::new()
try{
    $result=$c.Emit($stream)
    if(!$result.Success){
        $errors=@($result.Diagnostics|Where-Object Severity -eq Error)
        throw ("G2 compile errors="+$errors.Count+": "+(($errors|ForEach-Object {$_.Id+' '+$_.GetMessage([Globalization.CultureInfo]::InvariantCulture)}) -join [Environment]::NewLine))
    }
    $asm=[Reflection.Assembly]::Load($stream.ToArray())
    $asm.GetType('EtgMultiplayer.PendingVfxIndex2311',$true).GetMethod('Run').Invoke($null,@())
}finally{$stream.Dispose()}
