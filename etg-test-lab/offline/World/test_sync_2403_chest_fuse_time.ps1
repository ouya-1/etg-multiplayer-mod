# Issue 2403. Exercise the real packet builder, receive/duplicate paths, hooks and replay with offline Unity stubs.
$ErrorActionPreference = 'Stop'
$src = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Environment
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
foreach ($file in Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src')) {
    if ($file.Name -in 'EtgMultiplayerEnvMechanisms.cs','EtgMultiplayerMasteryHiddenFloorRules.cs','EtgMultiplayerChestCarrySource.cs') {
        $src += [Environment]::NewLine + [IO.File]::ReadAllText($file.FullName)
    }
}
function Member([string]$signature) {
    $m = [regex]::Match($src, '(?ms)^        ' + [regex]::Escape($signature) + '.*?^        \}')
    if (!$m.Success) { throw "Missing source member: $signature" }
    $m.Value
}
function Slice([string]$body, [string]$from, [string]$until) {
    $a = $body.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing section: $from" }
    $b = $body.IndexOf($until, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing section end: $until" }
    $body.Substring($a, $b - $a)
}
$receive = Member 'private void HandleEnvironmentState('
$convergence = Member 'private void TickEnvironmentConvergence('
$stateSweep = Slice $convergence 'EnvironmentDue due =' "`n        }"
$members = @(
    Slice $src 'private const byte MsgTableFlip' 'internal sealed class ChestTerminalView'
    Member 'internal sealed class EnvironmentState'
    Member 'internal sealed class EnvironmentLedger'
    Member 'internal sealed class EnvironmentDue'
    Member 'public static void ChestTriggerCountdownPostfix('
    Member 'public static void ChestFuseCountdownPostfix('
    Member 'private System.Collections.IEnumerator PlayClientChestFuse('
    Member 'private static int ComputeEnvironmentId(byte kind, Vector3 position)'
    Member 'private System.Collections.IEnumerator ObserveHostChestFuse('
    Member 'private static void FinishHostChestFuse('
    Member 'private static void ClientObserveChestFusePostfix('
    Member 'private System.Collections.IEnumerator ObserveClientChestFuse('
    'static class MasteryHiddenFloorRules {'
    Member 'public static bool ShouldSendClientChestFuseExtinguishRequest('
    '}'
    Member 'public static bool ChestExplodeInSadnessPrefix('
    Member 'private void PublishChestFuseState('
    Member 'private Chest FindChestCarrySource('
    Member 'private int ResolveChestIdAlias('
    Member 'private bool TryReplayChestFuse('
    Member 'private bool TryReplayBrokenChest('
    Member 'private bool TryReplayChestOpen('
    Member 'internal sealed class ChestTerminalView'
    Member 'private ChestEnd ChestLedgerEnd('
    Member 'private ChestEnd CurrentChestEnd('
    Member 'private ChestTerminalView ChestView('
    Member 'private static void StopChestIdle('
    Member 'private bool TrackChestEnd('
    Member 'private static bool RepairChestView('
    Member 'private bool ReplayRetiredChestCarry('
    Member 'private byte[] BuildEnvironmentStatePacket('
    Member 'private static bool IsReceiptTerminal(byte kind,'
    Member 'private static bool IsReceiptTerminal(EnvironmentState state)'
    Member 'private void HandleTerminalReceipt('
    Member 'private void ConfirmEnvironmentApplied('
    Member 'private void EnvironmentReplayEpisodeClear('
) -join [Environment]::NewLine
# Keep the actual size checks, state admission, recovery, revision gate and fuse dispatch.
$reader = @(
    Slice $receive 'if (!IsClient || (packet.Length != EnvironmentPacketSize' 'if (packet[25] == RatMazeWire.EnvironmentKind)'
    Slice $receive 'int id = BitConverter.ToInt32(packet, 8);' 'if (verboseLogs)'
    Slice $receive 'EnvironmentState state = new EnvironmentState' 'if (kind == EnvironmentDragunBridge)'
    Slice $receive 'if (status == EnvironmentOpened && kind == EnvironmentChest)' 'if (status == EnvironmentTriggered && kind == EnvironmentTrap)'
) -join [Environment]::NewLine
$ownerPath=Join-Path $PSScriptRoot '../../../src/World/EtgMultiplayerEnvironmentState.cs'
$rootNode=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($ownerPath)).GetRoot()
$core=@($rootNode.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EnvironmentReplayQueueCore'})
$owner=@($rootNode.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerEnvironmentState'})
if($core.Count -ne 1 -or $owner.Count -ne 1){throw 'Ambiguous environment state owner'}
$fields=@('replayQueue','completedMimicChestSources','chestTerminalViews','environmentStates','pendingEnvironmentStates','pendingEnvironmentReplays','pendingEnvironmentReplayAttempts','pendingEnvironmentReplayFirstAt','lightingClientChest','replayingChestFuse')
$fields += 'EnvironmentReceipts','terminalPeers','terminalAudience','ObserveTerminalPeer','AllTerminalPeersApplied','RecordTerminalReceipt'
$fields += 'chestIdAliases','confirmedChestOpenPositions'
$projection=foreach($f in $fields){$m=@($owner[0].Members|Where-Object {($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $f) -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $f)});if($m.Count -ne 1){throw "Ambiguous environment state member $f"};$m[0].ToString()}
$replays=[regex]::Match($src,'internal const int EnvironmentReplaysPerFrame = \d+;').Value
if(!$replays){throw 'Environment replay budget missing'}
$harness = @"
using System;
using System.Collections;
using System.Collections.Generic;
using EnvironmentWire = EtgMultiplayer.EnvironmentWire;
using Vector3 = EtgMultiplayerPlugin.Vector2;
using EnvironmentRefactorRules = EtgMultiplayer.EnvironmentRefactorRules;
class EtgMultiplayerPlugin
{
    $members

    void HandleEnvironmentState(byte[] packet)
    {
        $reader
    }

    const byte RadialSlowInterfaceTrapAction = 0xDB;
    void ReceiveRadialSlowVisualTrap(byte[] packet, uint revision) { throw new NotSupportedException(); }
    const byte ProtocolRevision = 255, EnvironmentChestCarried = 7, EnvironmentTruthChestUnsealed = 8,
        EnvironmentChestFuseLit = 9, EnvironmentChestFuseKilled = 10, EnvironmentChestFuseExploded = 11,
        EnvironmentChestMimicTransformed = 12, EnvironmentDragunBridge = 7;
    const int BossRewardChestPacketSize = 50, MaxPeers = 4;
    const uint Magic = 1;
    static EtgMultiplayerPlugin Instance;
    $replays
    $($core[0].ToString())
    internal class EtgMultiplayerEnvironmentState {
        $($projection -join [Environment]::NewLine)
        internal int environmentSweepResetGen;
    }
    internal class Peer {
        public int assignedSlot = 1;
        public uint originBinding;
        public Guid admissionAttempt;
        public bool recoveryRequired, hostResumeRequired;
    }
    $([regex]::Match($src,'private const byte EnvironmentAppliedReceipt = [^;]+;').Value)
    bool HasManualPeer = true;
    byte mySlot = 1;
    int manualPeer;
    readonly List<byte[]> receipts = new List<byte[]>();
    void SendWorldPacket(byte[] packet, int peer) { receipts.Add(packet); }
    internal readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();

    bool IsClient, held, verboseLogs, sessionStarted = true;
    $([regex]::Match($src,'private const byte ChestFuseExtinguishTrapAction = [^;]+;').Value)
    readonly HashSet<int> clientChestFuseTimedOut = new HashSet<int>();
    static readonly System.Reflection.FieldInfo ChestExtantFuseField = typeof(Chest).GetField("extantFuse");
    int extinguishRequests;
    int requestedTrap;
    Vector2 requestedPosition;
    bool SendCustomEnvironmentTrapRequest(int id, Vector2 position, byte action) {
        Check(action == 0xFD, "extinguish action");
        requestedTrap = id;
        requestedPosition = position;
        extinguishRequests++;
        return true;
    }
    void SendEnvironmentTrapRequest(Chest chest, byte action) {
        Check(chest == target && action == 0xFD, "extinguish action and target");
        extinguishRequests++;
    }

    byte[] sent;
    Chest target = new Chest();


    const int EnvironmentStatesPerTick = 8;
    bool HasCapturedKickableBreak(int id) { return false; }
    void PollEnvironmentStates() {
        $stateSweep
    }

    internal class FlippableCover {}
    internal class DraGunRoomPlaceable {}
    internal class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float x,y,z; }
    static class Time { public static float unscaledTime; }
    static class BraveTime { public static float ScaledTimeSinceStartup, DeltaTime; }
    static class Mathf {
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static float Min(float a, float b) { return Math.Min(a,b); }
        public static float Clamp(float x, float a, float b) { return Math.Max(a, Math.Min(x,b)); }
        public static float Clamp01(float x) { return Clamp(x,0,1); }
    }
    static class ProjectileWire {
        public static void WriteUInt32(byte[] p,int i,uint v) { BitConverter.GetBytes(v).CopyTo(p,i); }
        public static void WriteUInt16(byte[] p,int i,ushort v) { BitConverter.GetBytes(v).CopyTo(p,i); }
        public static void WriteSingle(byte[] p,int i,float v) { BitConverter.GetBytes(v).CopyTo(p,i); }
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator /(Vector2 p,float scale) { return new Vector2(p.x/scale,p.y/scale); }
        public IntVector2 ToIntVector2(VectorConversions mode) {
            return new IntVector2((int)Math.Floor(x),(int)Math.Floor(y));
        }
        public RoomHandler GetAbsoluteRoom() { return null; } public Vector2 WithX(float v) { return new Vector2(v,y); }
    }
    public enum VectorConversions { Floor }
    public struct IntVector2 {
        public static readonly IntVector2 Zero = new IntVector2(0,0);
        public int x,y;
        public IntVector2(int x,int y) { this.x=x; this.y=y; }
    }
    class GoopDefinition { public bool CanBeIgnited; }
    class DeadlyDeadlyGoopManager {
        public const float GOOP_GRID_SIZE = 0.25f;
        public static readonly Dictionary<IntVector2,DeadlyDeadlyGoopManager> allGoopPositionMap =
            new Dictionary<IntVector2,DeadlyDeadlyGoopManager>();
        public GoopDefinition goopDefinition = new GoopDefinition();
    }
    public class tk2dTiledSprite {
        public Vector2 dimensions;
        public Vector2? spark;
        public tk2dTiledSprite(float width, float sparkX) {
            dimensions = new Vector2(width,1);
            spark = new Vector2(sparkX,0.6f);
        }
    }
    public class ChestFuseController {
        public float progress;
        public tk2dTiledSprite[] fuseSegmentsInOrderOfAppearance = {
            new tk2dTiledSprite(15,-0.35f), new tk2dTiledSprite(50,-0.1f), new tk2dTiledSprite(35,0.1f) };
        public float totalLength = -1f;
        public void CalcLength() {
            totalLength = 0f;
            foreach (var s in fuseSegmentsInOrderOfAppearance) totalLength += s.dimensions.x;
        }
        public Vector2? SetFuseCompletion(float t) {
            progress = t;
            if (totalLength < 0f) CalcLength();
            float left = (1f-t)*totalLength;
            // Native playback returns the spark of the last segment it resized.
            Vector2? spark = null;
            foreach (var s in fuseSegmentsInOrderOfAppearance) {
                if (left > s.dimensions.x) left -= s.dimensions.x;
                else {
                    s.dimensions = s.dimensions.WithX(left);
                    spark = s.spark;
                }
            }
            return spark;
        }
    }
    public class Chest {
        public enum SpecialChestIdentifier { NORMAL, SECRET_RAINBOW, RAT }
        public SpecialChestIdentifier ChestIdentifier;
        public string overrideOpenAnimName, openAnimName = "open";
        public bool IsTruthChest;
        public tk2dSpriteAnimator[] SubAnimators;
        public int minimapRemovals;
        public void DeregisterChestOnMinimap() { minimapRemovals++; }
        public void RevealSecretRainbow() { throw new NotSupportedException(); }
        public void StartCoroutine(object action) { throw new NotSupportedException(); }
        public bool IsBroken, IsOpen, PreventFuse, pickedUp, m_hasBeenCheckedForFuses;
        public T GetComponent<T>() where T:class {return null;}
        public bool IsMimic,IsMirrorChest,IsLocked,activeSelf;
        public void SetActive(bool b){activeSelf=b;}
        public MajorBreakable majorBreakable;
        public tk2dSpriteAnimator spriteAnimator,LockAnimator;
        public Renderer sprite,specRigidbody;
        public ChestFuseController extantFuse;
        public IEnumerator timer;
        public int starts, nativeSteps, explosions, sounds, fuseStops;
        public int GetInstanceID() { return 1; }
        public Chest transform { get { return this; } }
        public Chest gameObject { get { return this; } }
        public Vector2 position;
        public bool extinguishOnFirstStep;
        IEnumerator Native() {
            nativeSteps++;
            // Native water contact ends the iterator without clearing extantFuse.
            if (extinguishOnFirstStep) yield break;
            yield return null;
        }
        public void TriggerCountdownTimer() {
            starts++; extantFuse = new ChestFuseController(); timer = Native();
            ChestFuseCountdownPostfix(this, ref timer);
            ClientObserveChestFusePostfix(this, ref timer);
            timer.MoveNext();
            ChestTriggerCountdownPostfix(this);
        }
        public void ForceKillFuse() {
            if (extantFuse == null) return;
            AkSoundEngine.PostEvent("stop_obj_fuse_loop_01", gameObject);
            extantFuse = null;
        }
        public void ExplodeInSadness() { if (ChestExplodeInSadnessPrefix(this)) { explosions++; IsBroken=true; } }
    }
    public class MajorBreakable { public bool IsDestroyed, usesTemporaryZeroHitPointsState; }
    public class Renderer {public bool enabled; public Renderer renderer {get{return this;}}}
    public class RoomHandler {
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public bool IsRegistered(Chest c){return false;}
        public void DeregisterInteractable(Chest c){}
    }
    public class tk2dSpriteAnimationClip {public object[] frames;public float fps;}
    public class tk2dSpriteAnimator {public Chest gameObject;public bool Playing;public void Stop(){Playing=false;}public void Play(tk2dSpriteAnimationClip c=null){Playing=true;}public bool IsPlaying(tk2dSpriteAnimationClip c){return Playing;}}
    static System.Reflection.FieldInfo ChestIsMimicField;
    static string ChestBreakAnimation(Chest c){return null;}
    static tk2dSpriteAnimationClip ChestClip(Chest c,string name){return null;}
    static class CompatChestReconnectApplier { public static bool ApplyStaticFrame(Chest c,tk2dSpriteAnimationClip clip,bool b){return false;} }
    int EnvironmentId(byte kind,MajorBreakable m){throw new Exception("No major component in fuse fixture");}
    static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
    static class AkSoundEngine {
        public static void PostEvent(string eventName, Chest chest) {
            if (eventName.StartsWith("Play")) chest.sounds++;
            if (eventName == "stop_obj_fuse_loop_01") chest.fuseStops++;
        }
    }
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    static bool IsNpcPersonalReward(Chest c) { return false; }
    static bool IsChestFuseStatus(byte s) { return EtgMultiplayer.TrapAndFuseRules.IsChestFuseStatus(s); }
    static bool ShouldApplyChestFuseTransition(bool broken,bool open,byte old,byte next) {
        return EtgMultiplayer.TrapAndFuseRules.ShouldApplyChestFuseTransition(broken,open,old,next);
    }
    static bool IsChestCarrySourceTerminal(int id) { return false; }
    void ApplyTruthChestUnseal(Chest chest) { throw new NotSupportedException(); }
    object RunChestExchange(Chest chest, bool open) { throw new NotSupportedException(); }
    bool TryApplyCustomChestOpenVisual(int id, Chest chest, out string clip) { clip = null; return false; }
    sealed class CoopView { public object routine; }
    CoopView ChangeCoopChest(Chest chest, bool coop) { return new CoopView(); }
    int EnvironmentId(byte kind,Chest c) { return c == target ? 1 : ComputeEnvironmentId(kind,c.position); }
    Chest FindTruthChest(int id) { return id == 1 ? target : null; }
    bool TryReplayChestCarrySource(int id,Vector2 pos) { return true; }
    bool ReadFoldingTableSource(EnvironmentState s,int id) { return true; }
    bool ClientRecoveryEnvironmentHeld() { return held; }
    bool EnvironmentReplayAllowed() { return !held; }
    void LogBoth(string text) {}
    void ClearPendingEnvironmentRequestsForObject(int id) {}
    void ClearPendingEnvironmentReplay(int id) { environmentState.pendingEnvironmentReplays.Remove(id); }
    void DeferEnvironmentReplay(int id, byte[] p, bool readyForUpdate=false) { environmentState.pendingEnvironmentReplays[id]=p; }
    readonly List<byte[]> published = new List<byte[]>();
    void PublishEnvironmentState(EnvironmentState s,byte status,byte direction=0) {
        sent = BuildEnvironmentStatePacket(s,status,direction); s.lastStatus=status;
        s.lastPublished = Time.unscaledTime;
        s.publishedAudience = environmentState.terminalAudience;
        published.Add(sent);
    }

    static void Check(bool ok, string what) {
        if (ok) return;
        Console.Error.WriteLine(what);
        throw new Exception(what);
    }
    static void Near(float got,float expected,string what) {
        Check(Math.Abs(got-expected)<0.0001f, what + ": " + got + " != " + expected);
    }
    static EtgMultiplayerPlugin Client(byte[] p, bool hold=false) {
        Instance = new EtgMultiplayerPlugin { IsClient=true, held=hold };
        Instance.HandleEnvironmentState(p);
        return Instance;
    }
    static byte[] Sample(byte[] template, float seconds) {
        byte[] p=(byte[])template.Clone(); ProjectileWire.WriteSingle(p,36,seconds); return p;
    }
    static bool CheckFuseEnd(bool pollFirst, bool broken, uint litRevision) {
        var host = Instance = new EtgMultiplayerPlugin();
        host.target.TriggerCountdownTimer();
        var state = host.environmentState.environmentStates[1];
        state.revision = litRevision;
        byte[] lit = host.BuildEnvironmentStatePacket(state, state.lastStatus);
        host.target.IsBroken = broken;
        host.target.IsOpen = !broken;
        if (pollFirst) host.PollEnvironmentStates();
        Check(!host.target.timer.MoveNext(), "host countdown finished");
        Time.unscaledTime += 1f;
        host.PollEnvironmentStates();
        byte[] terminal = host.sent;
        byte expected = broken ? EnvironmentBroken : EnvironmentOpened;
        Check(terminal[24] == expected, "host published chest terminal");

        var live = Client(lit);
        live.HandleEnvironmentState(terminal);
        var waiting = Client(lit, true);
        waiting.HandleEnvironmentState(terminal);
        waiting.HandleEnvironmentState(lit);
        byte[] queued = waiting.environmentState.pendingEnvironmentReplays[1];
        var received = live.environmentState.environmentStates[1];
        Console.WriteLine("Fuse end: pollFirst={0}, status={1}, revision={2}->{3}, live={4}, queued={5}",
            pollFirst, expected, litRevision, state.revision, received.lastStatus, queued[24]);
        uint next = litRevision == uint.MaxValue ? 1u : litRevision + 1;
        return state.revision == next && received.revision == next && received.lastStatus == expected
            && received.destroyed == broken && queued[24] == expected && BitConverter.ToUInt32(queued,12) == next;
    }
    static void CheckLostExtinguish() {
        var host = Instance = new EtgMultiplayerPlugin();
        var peer = new Peer();
        host.environmentState.ObserveTerminalPeer(peer);
        host.target.TriggerCountdownTimer();
        byte[] lit = host.sent;
        var client = Client(lit);
        Check(client.receipts.Count == 0 && client.target.extantFuse != null, "ignition needs no receipt");

        Instance = host;
        Check(!host.target.timer.MoveNext(), "host extinguished after ignition");
        byte[] killed = host.sent;
        Check(killed[24] == EnvironmentChestFuseKilled, "host published extinguish");
        // Drop the initial broadcast and every fast retry, then let the visual timer run out.
        for (int i = 0; i < 3; i++) {
            Time.unscaledTime += 1f;
            host.PollEnvironmentStates();
        }
        int dropped = host.published.Count - 1;
        BraveTime.ScaledTimeSinceStartup += 11f;
        Time.unscaledTime += 11f;
        Instance = client;
        Check(!client.target.timer.MoveNext() && client.target.extantFuse != null, "expiry waits for the host");
        host.PollEnvironmentStates();
        int retries = host.published.Count - 1 - dropped;
        Console.WriteLine("Lost extinguish: dropped={0}, late retries={1}, fuse active={2}",
            dropped, retries, client.target.extantFuse != null);
        Check(retries == 1 && host.sent[24] == EnvironmentChestFuseKilled
            && BitConverter.ToUInt32(host.sent,12) == BitConverter.ToUInt32(killed,12), "retry lost extinguish after fast convergence");
        client.HandleEnvironmentState(host.sent);
        Check(client.target.extantFuse == null && client.target.fuseStops == 1 && client.receipts.Count == 1,
            "stop once and confirm extinguish");
        // Lose that receipt as well. A duplicate must re-acknowledge without replaying.
        int before = host.published.Count;
        Time.unscaledTime += 6f;
        host.PollEnvironmentStates();
        Check(host.published.Count == before + 1, "missing receipt keeps retry active");
        client.HandleEnvironmentState(host.sent);
        Check(client.target.fuseStops == 1 && client.receipts.Count == 2, "repeat receipt only");
        host.HandleTerminalReceipt(client.receipts[1], peer);
        Time.unscaledTime += 6f;
        host.PollEnvironmentStates();
        Check(host.published.Count == before + 1, "confirmed extinguish stops retries");
        var state = host.environmentState.environmentStates[1];
        state.revision++;
        state.lastStatus = EnvironmentOpened;
        host.PollEnvironmentStates();
        Check(host.sent[24] == EnvironmentOpened, "extinguish receipt does not settle a later open");
    }
    static void CheckFuseTargets() {
        var host = Instance = new EtgMultiplayerPlugin();
        var source = new Chest();
        host.PublishChestFuseState(source, EnvironmentChestFuseLit);
        byte[] lit = host.sent;
        int id = BitConverter.ToInt32(lit,8);
        var all = StaticReferenceManager.AllChests;
        bool passed = true;
        foreach (float offset in new float[] { 1f/64, -1f/64, 1f/8 }) {
            var first = new Chest { position = new Vector2(offset,0) };
            var second = new Chest { position = new Vector2(-offset,0) };
            all.Add(first);
            all.Add(second);
            var client = Client(lit);
            bool deferred = client.environmentState.pendingEnvironmentReplays.ContainsKey(id);
            Console.WriteLine("Fuse tie: first x={0}, starts={1}/{2}, deferred={3}",
                offset,first.starts,second.starts,deferred);
            passed &= deferred && first.starts == 0 && second.starts == 0;
            all.Remove(first);
            all.Add(second);
            passed &= client.TryReplayChestFuse(id,source.position,EnvironmentChestFuseLit)
                && second.starts == 1 && first.starts == 0;
            all.Clear();
        }

        foreach (byte status in new byte[] { EnvironmentChestFuseKilled, EnvironmentChestFuseExploded }) {
            // The host position shifts within the same half-cell between ignition and the end.
            host = Instance = new EtgMultiplayerPlugin();
            source.position = new Vector2();
            host.PublishChestFuseState(source,EnvironmentChestFuseLit);
            lit = host.sent;
            source.position = new Vector2(0.125f,0);
            host.PublishChestFuseState(source,status);
            byte[] end = host.sent;
            Check(end[24] == status && BitConverter.ToInt32(end,8) == id
                && BitConverter.ToSingle(end,16) == source.position.x,"same ID with updated host position");
            foreach (bool hold in new bool[] { false, true }) {
                var neighbor = new Chest { position = source.position };
                var original = new Chest();
                all.Add(neighbor);
                all.Add(original);
                var client = Client(lit);
                Check(original.starts == 1 && neighbor.starts == 0,"ignite only the exact match");
                client.held = hold;
                client.HandleEnvironmentState(end);
                if (hold) {
                    byte[] queued = client.environmentState.pendingEnvironmentReplays[id];
                    Check(original.fuseStops == 0 && neighbor.explosions == 0,"hold fuse end during recovery");
                    client.held = false;
                    client.TryReplayChestFuse(id,source.position,queued[24]);
                }
                Console.WriteLine("Fuse end target: status={0}, held={1}, stops={2}, explosions={3}/{4}",
                    status,hold,original.fuseStops,original.explosions,neighbor.explosions);
                passed &= original.fuseStops == 1 && neighbor.explosions == 0
                    && original.explosions == (status == EnvironmentChestFuseExploded ? 1 : 0);
                all.Clear();
            }
        }
        Check(passed,"defer ambiguous ignition and finish the lit chest");
    }
    static void CheckLitChestTerminal(bool open) {
        var host = Instance = new EtgMultiplayerPlugin();
        var source = new Chest();
        source.TriggerCountdownTimer();
        byte[] lit = host.sent;
        int id = BitConverter.ToInt32(lit,8);
        source.IsBroken = !open;
        source.IsOpen = open;
        Check(!source.timer.MoveNext(),"ordinary chest terminal ends the host fuse");
        Time.unscaledTime += 1f;
        host.PollEnvironmentStates();
        byte[] terminal = host.sent;
        byte expected = open ? EnvironmentOpened : EnvironmentBroken;
        Check(terminal[24] == expected && BitConverter.ToInt32(terminal,8) == id,"ordinary chest terminal snapshot");

        var all = StaticReferenceManager.AllChests;
        bool passed = true;
        foreach (bool hold in new bool[] { false, true }) {
            foreach (bool addNeighbor in new bool[] { false, true }) {
                var original = new Chest { position = new Vector2(0.125f,0) };
                var neighbor = new Chest();
                all.Add(original);
                var client = Client(lit);
                Check(original.starts == 1,"unique drifted chest lit");
                if (addNeighbor) all.Add(neighbor);
                client.held = hold;
                client.HandleEnvironmentState(terminal);
                if (open && !hold) passed &= original.IsOpen && !neighbor.IsOpen;
                if (hold) {
                    Check(client.environmentState.pendingEnvironmentReplays[id][24] == expected && original.fuseStops == 0
                        && !original.IsOpen && !neighbor.IsOpen && !original.IsBroken && !neighbor.IsBroken,
                        "hold the terminal for recovery");
                    client.held = false;
                }
                // The fixture has no animation. Retry the visual without repeating fuse side effects.
                for (int retry = 0; retry < 2; retry++) {
                    if (open) client.TryReplayChestOpen(id,source.position);
                    else client.TryReplayBrokenChest(id,source.position);
                }
                Console.WriteLine("Lit {0}: held={1}, neighbor={2}, original={3}, other={4}, stops={5}",
                    open ? "open" : "break",hold,addNeighbor,open ? original.IsOpen : original.IsBroken,
                    open ? neighbor.IsOpen : neighbor.IsBroken,original.fuseStops);
                passed &= original.IsOpen == open && original.IsBroken == !open && original.fuseStops == 1
                    && !neighbor.IsBroken && !neighbor.IsOpen && original.minimapRemovals == (open ? 1 : 0);
                all.Clear();
            }
        }
        var unlit = new Chest { position = new Vector2(0.125f,0) };
        all.Add(unlit);
        var late = Client(terminal);
        if (!open) late.TryReplayBrokenChest(id,source.position);
        Check(!unlit.IsBroken && !unlit.IsOpen,"a terminal without ignition still requires strict matching");
        unlit.position = source.position;
        if (open) late.TryReplayChestOpen(id,source.position);
        else late.TryReplayBrokenChest(id,source.position);
        Check(open ? unlit.IsOpen : unlit.IsBroken,"unlit exact target remains eligible");
        all.Clear();
        if (open) {
            var original = new Chest { position = new Vector2(0.125f,0) };
            var requested = new Chest { position = new Vector2(0.5f,0) };
            all.Add(original);
            var client = Client(lit);
            Check(original.starts == 1,"ignition before an alias arrives");
            all.Add(requested);
            client.environmentState.chestIdAliases[id] = client.EnvironmentId(EnvironmentChest,requested);
            client.HandleEnvironmentState(terminal);
            Check(!original.IsOpen && !requested.IsOpen,"unconfirmed alias cannot use the lit replica");
            client.environmentState.confirmedChestOpenPositions[id] = requested.position;
            client.TryReplayChestOpen(id,source.position);
            Check(!original.IsOpen && requested.IsOpen,"confirmed local open takes precedence over ignition");
            all.Clear();
        }
        Check(passed,"ordinary chest terminal follows the ignited replica");
    }
    static void Main() {
        BraveTime.ScaledTimeSinceStartup = BraveTime.DeltaTime = 0.1f;
        CheckLitChestTerminal(false);
        CheckLitChestTerminal(true);
        CheckFuseTargets();
        bool ended = CheckFuseEnd(false, true, 1);
        ended &= CheckFuseEnd(true, true, 1);
        ended &= CheckFuseEnd(false, false, 1);
        ended &= CheckFuseEnd(true, false, uint.MaxValue);
        Check(ended, "chest terminal must supersede ignition once for live and recovering clients");

        var wet = Instance = new EtgMultiplayerPlugin();
        wet.target.extinguishOnFirstStep = true;
        wet.target.TriggerCountdownTimer();
        var peer = Instance = new EtgMultiplayerPlugin { IsClient=true };
        foreach (var packet in wet.published) peer.HandleEnvironmentState(packet);
        Console.WriteLine("First-step extinguish: statuses={0}, client starts={1}",
            string.Join(",", wet.published.ConvertAll(packet => packet[24])), peer.target.starts);
        Check(wet.target.nativeSteps == 1 && wet.target.extantFuse != null, "native fuse retained on contact");
        Check(wet.published.Count == 1 && wet.sent[24] == EnvironmentChestFuseKilled && peer.target.starts == 0,
            "first-step extinguish cannot relight the client fuse");

        var delayed = Instance = new EtgMultiplayerPlugin();
        delayed.target.TriggerCountdownTimer();
        Check(!delayed.target.timer.MoveNext() && delayed.published.Count == 2
            && delayed.published[0][24] == EnvironmentChestFuseLit && delayed.sent[24] == EnvironmentChestFuseKilled,
            "extinguish after a live first frame");

        var host = Instance = new EtgMultiplayerPlugin();
        host.target.TriggerCountdownTimer();
        Check(host.target.nativeSteps==1, "host native countdown");
        Check(host.published.Count == 1 && host.sent[24] == EnvironmentChestFuseLit, "host lights once");
        Near(BitConverter.ToSingle(host.sent,36),9.9f,"first frame");
        var s = host.environmentState.environmentStates[1];
        Time.unscaledTime=200f;
        Near(BitConverter.ToSingle(host.BuildEnvironmentStatePacket(s,s.lastStatus),36),9.9f,"pause");
        BraveTime.ScaledTimeSinceStartup=5.8f;
        var late=host.BuildEnvironmentStatePacket(s,s.lastStatus);
        Check(late.Length==40 && late[27]==0 && late[32]==1 && BitConverter.ToUInt32(late,12)==1,"wire");
        Near(BitConverter.ToSingle(late,36),4.2f,"republished time");
        s.bossRewardChest=new ShrineChestResult { prefab=2,lootKind=1,z=3 };
        var boss=host.BuildEnvironmentStatePacket(s,s.lastStatus);
        Check(boss.Length==50 && boss[27]==8 && boss[40]==2 && BitConverter.ToSingle(boss,46)==3,"boss birth");
        s.bossRewardChest=null;
        s.chestCarrySlot=2; s.chestCarryToken=1234;
        var carry=host.BuildEnvironmentStatePacket(s,EnvironmentChestCarried);
        Check(carry[26]==2 && BitConverter.ToUInt32(carry,32)==1234 && BitConverter.ToSingle(carry,36)==0,"carry");

        BraveTime.ScaledTimeSinceStartup=100;
        var c=Client(late);
        var chest=c.target;
        var fuse=chest.extantFuse;
        Near(fuse.progress,0.58f,"late first frame");
        Near(fuse.fuseSegmentsInOrderOfAppearance[1].dimensions.x,27f,"late seek uses the full fuse length");
        Near(fuse.fuseSegmentsInOrderOfAppearance[2].dimensions.x,0,"skipped segment");
        c.HandleEnvironmentState(late);
        BraveTime.ScaledTimeSinceStartup+=0.5f;
        c.HandleEnvironmentState(late); chest.timer.MoveNext();
        Near(fuse.progress,0.63f,"duplicate cannot rewind");
        c.HandleEnvironmentState(Sample(late,1)); chest.timer.MoveNext();
        Near(fuse.progress,0.90f,"same revision correction");
        c.HandleEnvironmentState(late); chest.timer.MoveNext();
        Near(fuse.progress,0.90f,"stale sample");
        Check(chest.starts==1 && chest.sounds==1 && chest.nativeSteps==0,"single visual only");
        BraveTime.ScaledTimeSinceStartup+=1;
        Check(!chest.timer.MoveNext() && chest.explosions==0 && !chest.IsBroken,"expiry waits for host");
        Near(fuse.progress,1,"visual expiry");
        int dryRequests = c.extinguishRequests;
        host.PublishChestFuseState(host.target,EnvironmentChestFuseExploded);
        c.HandleEnvironmentState(host.sent); c.HandleEnvironmentState(host.sent); c.HandleEnvironmentState(late);
        Check(chest.explosions==1 && chest.starts==1,"one host terminal");

        var legacy=(byte[])late.Clone(); Array.Clear(legacy,32,8);
        c=Client(legacy);
        Near(c.target.extantFuse.progress,0,"legacy default 10s");
        c.HandleEnvironmentState(late); c.target.timer.MoveNext();
        Near(c.target.extantFuse.progress,0.58f,"legacy upgraded in place");
        float[] input={-2,0,10,12,float.NaN,float.NegativeInfinity,float.PositiveInfinity};
        float[] expected={1,1,0,0,0,1,0};
        for (int i=0;i<input.Length;i++) {
            c=Client(Sample(late,input[i]));
            Near(c.target.extantFuse.progress,expected[i],"boundary "+input[i]);
            Check(c.target.explosions==0 && c.target.nativeSteps==0,"boundary authority");
        }
        c=Client(boss,true);
        Check(c.environmentState.pendingEnvironmentReplays.ContainsKey(1) && c.environmentState.environmentStates[1].chestCarryToken==0,"held");
        c.HandleEnvironmentState(Sample(boss,3)); BraveTime.ScaledTimeSinceStartup+=1;
        c.held=false;
        c.TryReplayChestFuse(1,new Vector2(),EnvironmentChestFuseLit);
        Near(c.target.extantFuse.progress,0.8f,"deferred seek");
        var killed=(byte[])late.Clone(); killed[24]=EnvironmentChestFuseKilled; ProjectileWire.WriteUInt32(killed,12,2);
        c.HandleEnvironmentState(killed); c.HandleEnvironmentState(late);
        Check(!c.target.timer.MoveNext() && c.target.extantFuse==null && c.target.explosions==0,"killed stays off");
        Check(c.extinguishRequests == 0, "host kill is not a client extinguish");
        int stopsAfterKill = c.target.fuseStops;
        c.HandleEnvironmentState(killed);
        int stopsAfterRepeat = c.target.fuseStops;

        c = Client(late,true);
        c.HandleEnvironmentState(Sample(late,3));
        byte[] queued;
        bool hasLit = c.environmentState.pendingEnvironmentReplays.TryGetValue(1,out queued)
            && queued[24] == EnvironmentChestFuseLit;
        Console.WriteLine("Held regular chest: lit={0}, starts={1}",hasLit,c.target.starts);
        Check(hasLit && c.target.starts == 0,"defer regular chest ignition during recovery");
        BraveTime.ScaledTimeSinceStartup += 1;
        c.held = false;
        c.TryReplayChestFuse(1,new Vector2(),queued[24]);
        Near(c.target.extantFuse.progress,0.8f,"regular chest seeks to corrected deadline");

        c = Client(late,true);
        c.HandleEnvironmentState(killed);
        c.HandleEnvironmentState(late);
        bool hasKill = c.environmentState.pendingEnvironmentReplays.TryGetValue(1,out queued)
            && queued[24] == EnvironmentChestFuseKilled;
        Console.WriteLine("Held regular chest after kill and stale lit: killed={0}, starts={1}",hasKill,c.target.starts);
        Check(hasKill && c.target.starts == 0,"hold latest kill despite stale ignition");
        c.held = false;
        Check(c.TryReplayChestFuse(1,new Vector2(),queued[24]) && c.target.starts == 0,"release only latest kill");
        Console.WriteLine("Fuse stops: lit={0}, after repeat={1}, never lit={2}",
            stopsAfterKill, stopsAfterRepeat, c.target.fuseStops);
        Check(stopsAfterKill == 1 && stopsAfterRepeat == 1, "stop an active fuse once");
        Check(c.target.fuseStops == 0, "no stop for a deferred fuse that never started");

        c = Client(host.sent,true);
        Check(c.environmentState.pendingEnvironmentReplays.TryGetValue(1,out queued)
            && queued[24] == EnvironmentChestFuseExploded && c.target.explosions == 0,"defer host explosion");
        c.held = false;
        // This fixture has no break animation. A visual retry must not repeat the explosion.
        c.TryReplayChestFuse(1,new Vector2(),queued[24]);
        c.TryReplayChestFuse(1,new Vector2(),queued[24]);
        Check(c.target.IsBroken && c.target.explosions == 1,"release host explosion once");

        var goop = new DeadlyDeadlyGoopManager();
        var cells = DeadlyDeadlyGoopManager.allGoopPositionMap;
        cells.Add(new IntVector2(0,2),goop);
        Check(Client(legacy).extinguishRequests == 1,"wet tail while still burning");
        int wetTail = Client(late).extinguishRequests;
        cells.Clear();
        cells.Add(new IntVector2(-1,2),goop);
        int wetMiddle = Client(late).extinguishRequests;
        cells.Clear();
        cells.Add(new IntVector2(-2,2),goop);
        int wetFirst = Client(Sample(late,1)).extinguishRequests;
        cells.Clear();
        Console.WriteLine("Late spark requests: tail={0}, middle={1}, first={2}",wetTail,wetMiddle,wetFirst);
        Check(wetTail == 0 && wetMiddle == 1 && wetFirst == 1,"check the live spark on the first replay frame");

        c=Client(late);
        var activeSegment = c.target.extantFuse.fuseSegmentsInOrderOfAppearance[1];
        activeSegment.spark = null;
        cells.Add(new IntVector2(-1,2),goop);
        c.target.timer.MoveNext();
        Check(c.extinguishRequests == 0,"no spark");
        activeSegment.spark = new Vector2(0.1f,0.6f);
        c.target.timer.MoveNext();
        Check(c.extinguishRequests == 0,"nonflammable goop one cell away");
        activeSegment.spark = new Vector2(-0.1f,0.6f);
        goop.goopDefinition.CanBeIgnited = true;
        c.target.timer.MoveNext();
        Check(c.extinguishRequests == 0,"flammable goop");
        Vector2 ignition = c.environmentState.environmentStates[1].position;
        c.target.position = new Vector2(ignition.x + 0.5f, ignition.y);
        goop.goopDefinition.CanBeIgnited = false;
        c.target.timer.MoveNext();
        Console.WriteLine("Extinguish requests: dry expiry={0}, wet spark={1}",dryRequests,c.extinguishRequests);
        Check(dryRequests == 0 && c.extinguishRequests == 1,"only nonflammable contact requests extinguish");
        Check(c.requestedTrap == ComputeEnvironmentId(EnvironmentTrap, ignition)
            && c.requestedTrap != ComputeEnvironmentId(EnvironmentTrap, c.target.position)
            && c.requestedPosition.x == ignition.x && c.requestedPosition.y == ignition.y,
            "use the host ignition cell even when the local chest is offset");
        c.HandleEnvironmentState(late);
        c.target.timer.MoveNext();
        Check(c.extinguishRequests == 1 && c.target.extantFuse != null && c.target.explosions == 0,"one request, await host");
        c.HandleEnvironmentState(killed);
        Check(!c.target.timer.MoveNext() && c.target.extantFuse == null && c.extinguishRequests == 1,"host confirms extinguish");
        cells.Clear();
        c = Instance = new EtgMultiplayerPlugin { IsClient=true };
        c.target.TriggerCountdownTimer();
        Check(!c.target.timer.MoveNext() && c.extinguishRequests == 1,"native extinguish observer remains active");
        c=Client(Sample(late,1.5625f));
        var segments=c.target.extantFuse.fuseSegmentsInOrderOfAppearance;
        Near(segments[1].dimensions.x,0.625f,"second segment before crossing");
        BraveTime.ScaledTimeSinceStartup+=0.125f;
        Check(c.target.timer.MoveNext(),"countdown continues across segments");
        Console.WriteLine("Fuse widths after crossing: {0}, {1}, {2}",
            segments[0].dimensions.x,segments[1].dimensions.x,segments[2].dimensions.x);
        Near(segments[0].dimensions.x,14.375f,"first segment after crossing");
        Near(segments[1].dimensions.x,0f,"spent segment after crossing without a new snapshot");
        Near(segments[2].dimensions.x,0f,"previously spent segment stays hidden");
        DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
        CheckLostExtinguish();
        Console.WriteLine("PASS #2403: 40/50-byte wire, late 4.2s, pause, legacy, bounds, repeat, deferred, host-only terminal.");
    }
}
"@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$root = Get-Item -LiteralPath ([IO.Path]::GetTempPath())
if ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Expected a plain scratch directory' }
$dir = Join-Path $root.FullName ('sync_2403_' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Fuse.cs'
$exe = Join-Path $dir 'Fuse.exe'
$null = New-Item -ItemType Directory -Path $dir
try {
    [IO.File]::WriteAllText($cs, $harness, [Text.Encoding]::UTF8)
    $rules = Join-Path $PSScriptRoot '../../../src/World/EtgMultiplayerTrapAndFuseRules.cs'
    $environmentRules = Join-Path $PSScriptRoot '../../../src/World/EtgMultiplayerEnvironmentRefactorRules.cs'
    & $csc /nologo /langversion:5 /nowarn:0649 /target:exe "/out:$exe" $cs $rules $environmentRules (Join-Path $PSScriptRoot '../../../src/Networking/EnvironmentWire.cs')
    if ($LASTEXITCODE) { throw "csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Fuse regression failed: $LASTEXITCODE" }
} finally {
    [IO.File]::Delete($exe)
    [IO.File]::Delete($cs)
    [IO.Directory]::Delete($dir)
}
