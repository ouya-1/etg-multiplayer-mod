# Offline PowerShell 7: exercise the real ACK, reset and destroy methods with an in-memory hierarchy.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$source = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPickups.cs') -Raw -Encoding utf8
function Read-Method([string]$signature) {
    $m = [regex]::Match($source, '(?ms)^        private void ' + [regex]::Escape($signature) + '.*?^        \}')
    if (!$m.Success) { throw "Missing method: $signature" }
    return $m.Value
}

$capacity = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPickupOutcomeCapacityGateCore.cs') -Raw
$core = [regex]::Matches($capacity, '(?ms)^    internal sealed class PickupOutcomeCapacityGateCore\s*\{.*?^    \}')
if ($core.Count -ne 1) { throw 'Expected exactly one product pickup capacity gate' }
$identities = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPickupGrantAndIdentityCore.cs') -Raw
$identities = $identities.Substring($identities.IndexOf('namespace EtgMultiplayer',[StringComparison]::Ordinal))
$ack = Read-Method 'HandlePickupDropAck('
$destroy = Read-Method 'DestroyGroundPickup(PickupObject pickup, string reason, DebrisObject debris)'
$reset = Read-Method 'ResetPickupSession('
if (!$ack.Contains('DestroyGroundPickup(pending.escrow.pickup, "pending-cancel", pending.escrow.debris);')) {
    throw 'Positive ACK must pass its captured debris'
}
if ($destroy.Contains('GetComponentInParent')) { throw 'Do not rediscover an inactive or reparented shell' }

$code = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
public class SellPit2411 {
    class OwnerRoomClearDrop { public int operation = 0; public PickupObject personalKey = null; }
    void CompleteNpcPersonalKey(PickupObject key) { throw new Exception("unexpected personal key receipt"); }
    readonly List<OwnerRoomClearDrop> pendingRoomClearDrops = new List<OwnerRoomClearDrop>();
    class Transform {
        public Transform parent;
        public bool IsChildOf(Transform other) {
            for (var t=parent; t!=null; t=t.parent) if (t==other) return true;
            return false;
        }
    }
    class GameObject {
        public Transform transform = new Transform();
        public bool active = true, destroyed = false;
        int id;
        public GameObject(int n) { id=n; }
        public int GetInstanceID() { return id; }
        public void SetActive(bool value) { active=value; }
    }
    class PickupObject {
        public string name="test";
        public int PickupObjectId=7;
        public GameObject gameObject=new GameObject(11);
        public Transform transform { get { return gameObject.transform; } }
        public int GetInstanceID() { return 99; }
    }
    class DebrisObject { public GameObject gameObject=new GameObject(22); }
    class LocalDrop { public PickupObject pickup=new PickupObject(); public DebrisObject debris=new DebrisObject(); }
    class PendingDrop {
        public LocalDrop escrow=new LocalDrop(); public object state=null;
        public int retractNetId,retractAttempts; public float retractAt; public bool rejected;
    }
    class PickupOutcome { public PickupObject localPickup = null; }
    static class UnityEngine {
        public static class Object { public static void Destroy(GameObject go) { go.destroyed=true; } }
    }
    static class Time { public const float unscaledTime=0; }
    const float PickupRetractResendInterval=1;
    Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
    Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
    List<int> pickupOutcomeRecovery=new List<int>(), completedPickupGrants=new List<int>(),
        pendingRecoveryPickupAcks=new List<int>(), dropReceiptWindows=new List<int>();
    int pendingDropCursor;
    readonly EtgMultiplayer.PickupGrantAndIdentityCore pickupGrantAndIdentity = new EtgMultiplayer.PickupGrantAndIdentityCore();
    readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate = new PickupOutcomeCapacityGateCore();
    bool pickupOutcomeRecoveryTurn;
    HashSet<PickupObject> npcRewardOrigins=new HashSet<PickupObject>();
    HashSet<int> retiredPickupObjects=new HashSet<int>();
    int groundPickupsDestroyed,groundDestroyLogCount,dropAckKeptLocal,retracts;
    int[] groundDestroyByReason=new int[1];
    bool reclaimed;
    string log="";
    bool CurrentHeartOrDropReceipt(){return true;}
    bool IsHeartStorageDrop(object state){return false;}
    bool LocalGameReclaimed(PickupObject p){return reclaimed;}
    void LogBoth(string s){log+=s;}
    int EquipmentKind(PickupObject p){return 1;}
    int GroundDestroyReasonIndex(string s){return 0;}
    void DetachPickupInteraction(PickupObject p){}
    void TraceNpcRewardOrigin(PickupObject p,string s){}
    void DestroyGroundPickup(PickupObject p,string s){throw new Exception("lost escrow");}
    void SendPickupRetract(int id,int op){retracts++;}
    void MarkClientRecoveryDirty(){}
    void ClearPickupState(){}
    void ClearPickupAcquisitions(){}
    void ResetPersonalLootRunHistory(){}
'@ + $ack + $destroy + $reset + @'
    void RunCase(string scenario) {
        var pending=new PendingDrop();
        pendingDrops[1]=pending;
        var pickup=pending.escrow.pickup;
        var shell=pending.escrow.debris.gameObject;
        shell.SetActive(false);
        pickup.transform.parent=new Transform { parent=shell.transform };
        if (scenario=="same") pickup.gameObject=shell;
        if (scenario=="moved") pickup.transform.parent=new Transform();
        if (scenario=="missing") pending.escrow.debris=null;
        reclaimed=scenario=="reclaimed";
        byte[] packet=new byte[16];
        packet[8]=1;
        if (scenario!="denied") packet[12]=3;
        HandlePickupDropAck(packet);
        if (reclaimed || scenario=="denied") {
            if (shell.destroyed || pickup.gameObject.destroyed || pendingDrops.Count!=1
                || (reclaimed ? retracts!=1 : !pending.rejected)) throw new Exception(scenario);
            return;
        }
        bool useShell=scenario=="same" || scenario=="ancestor";
        GameObject root=useShell ? shell : pickup.gameObject;
        if (!root.destroyed || root.active || shell.destroyed!=useShell || pendingDrops.Count!=0
            || (pickup.gameObject!=root && pickup.gameObject.destroyed)
            || !log.Contains("escrowRoot="+(scenario=="missing"?0:22)+" destroyRoot="+root.GetInstanceID()))
            throw new Exception(scenario);
    }
    void RunResetCase(string scenario) {
        var pending=new PendingDrop();
        pendingDrops[1]=pending;
        var pickup=pending.escrow.pickup;
        var shell=pending.escrow.debris.gameObject;
        var newParent=new DebrisObject { gameObject=new GameObject(33) }.gameObject;
        shell.SetActive(false);
        pickup.transform.parent=new Transform { parent=shell.transform };
        if (scenario=="moved") pickup.transform.parent=newParent.transform;
        reclaimed=scenario=="reclaimed";
        pendingDropCursor=7;
        pickupGrantAndIdentity.RestoreDropId(8);
        pickupGrantAndIdentity.ObserveTradePickup(7);
        pickupOutcomeCapacityGate.RememberFailedReclaim();
        pickupOutcomeRecoveryTurn=false;
        ResetPickupSession();
        if (pendingDrops.Count!=0 || pendingDropCursor!=0 || pickupGrantAndIdentity.NextPickupNetId!=1 || pickupGrantAndIdentity.NextDropId!=1
            || pickupOutcomeCapacityGate.IsBlocked || !pickupOutcomeRecoveryTurn)
            throw new Exception("reset left pending state: "+scenario);
        if (shell.destroyed!=(scenario=="ancestor") || shell.active
            || pickup.gameObject.destroyed!=(scenario=="moved") || newParent.destroyed || !newParent.active)
            throw new Exception("reset chose the wrong root: "+scenario);
    }
    public static void Run() {
        foreach (string c in new[]{"ancestor","same","moved","missing","reclaimed","denied"})
            new SellPit2411().RunCase(c);
        foreach (string c in new[]{"ancestor","moved","reclaimed"})
            new SellPit2411().RunResetCase(c);
    }
}
'@
Add-Type -TypeDefinition (($code,$capacity,$identities) -join [Environment]::NewLine) -Language CSharp -CompilerOptions '/langversion:5'
[SellPit2411]::Run()
'PASS: 2 source contracts; 6 ACK cases and 3 session-reset cases (inactive ancestor, moved, reclaimed)'
