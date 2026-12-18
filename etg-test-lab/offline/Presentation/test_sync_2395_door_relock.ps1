param([string]$ScratchRoot = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$body = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerDoorLock.cs'))
$methods = foreach ($name in @('DoorStateApplyScopeCore', 'PendingDoorLockState', 'PendingDoorLockRequest', 'TryApplyDoorState',
    'TryRelockRatDoor', 'DoorIsLocked', 'DoorIsBusted', 'UnlockDoor', 'BreakDoorLock',
    'ResetDoorLockAnimator', 'DiscardDoorLockAnimators', 'RemoveDoorRegistration', 'RelockDoor',
    'DoorLockExitRangePrefix', 'DetachDoorInteractionTargets', 'DoorLockBuild', 'InstantiateDoorLockRoot')) {
    $parts = [regex]::Matches($body, '(?ms)^        (?:private|public) [^=;\r\n]*\b' + $name + '(?=\(|\r?$).*?^        \}')
    if ($parts.Count -ne 1) { throw "Product extraction mismatch: $name" }
    $parts[0].Value
}

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;

// Unity destroyed components compare equal to null, but are still managed references.
class tk2dSpriteAnimator
{
    public bool destroyed;
    readonly GameObject owner;
    public tk2dSpriteAnimator(GameObject owner = null) { this.owner = owner ?? new GameObject(); }
    public bool pendingDestroy { get { return owner.pendingDestroy; } }
    public Action AnimationCompleted;
    public int resets;
    public GameObject gameObject { get { CheckAlive(); return owner; } }
    public static bool operator ==(tk2dSpriteAnimator a, tk2dSpriteAnimator b)
    {
        if (ReferenceEquals(a, null)) return ReferenceEquals(b, null) || b.destroyed;
        if (ReferenceEquals(b, null)) return a.destroyed;
        return ReferenceEquals(a, b);
    }
    public static bool operator !=(tk2dSpriteAnimator a, tk2dSpriteAnimator b) { return !(a == b); }
    public override bool Equals(object obj) { return ReferenceEquals(this, obj); }
    public override int GetHashCode() { return base.GetHashCode(); }
    public void CheckAlive()
    {
        if (destroyed) throw new Exception("used destroyed animator");
    }
    public void StopAndResetFrameToDefault()
    {
        CheckAlive();
        if (AnimationCompleted != null) throw new Exception("callback still armed");
        resets++;
    }
    public void PlayAndDestroyObject()
    {
        CheckAlive();
        AnimationCompleted += delegate { SpawnManager.Despawn(gameObject); };
    }
}
static class SpawnManager
{
    public static void Despawn(GameObject obj) { obj.pendingDestroy = true; }
}
interface IPlayerInteractable { void OnExitRange(PlayerController player); }
class PlayerController
{
    IPlayerInteractable m_lastInteractionTarget;
    public PlayerController(IPlayerInteractable value) { m_lastInteractionTarget = value; }
    public IPlayerInteractable GetLastInteractable() { return m_lastInteractionTarget; }
    public void RemoveBrokenInteractable(IPlayerInteractable ixable)
    {
        if (m_lastInteractionTarget == ixable)
        {
            m_lastInteractionTarget.OnExitRange(this);
            m_lastInteractionTarget = null;
        }
    }
}
class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController[] AllPlayers;
}
static class RoomHandler
{
    public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
}
class DungeonDoorController : IPlayerInteractable
{
    public bool isLocked, lockIsBusted, canBuild = true, incompleteBuild, throwDuringBuild;
    public tk2dSpriteAnimator LockAnimator, ChainsAnimator, builtHead, builtChains;
    public int forceCalls, unlocks, breaks, validExits, failBeforeFields;
    public GameObject builtRoot;
    public void OnExitRange(PlayerController player)
    {
        if (!DoorRelockTests.DoorLockExitRangePrefix(this)) return;
        LockAnimator.CheckAlive(); // native dereferences LockAnimator.Sprite even when unlocked
        validExits++;
    }
    public void ForceBecomeLockedDoor()
    {
        forceCalls++;
        if (!isLocked) return;
        if (LockAnimator == null && canBuild)
        {
            builtRoot = DoorRelockTests.InstantiateDoorLockRoot(new GameObject(), this);
            if (failBeforeFields == 1) throw new InvalidOperationException("before native parenting");
            builtRoot.parent = this;
            if (failBeforeFields == 2) throw new InvalidOperationException("before animator fields");
            builtHead = LockAnimator = new tk2dSpriteAnimator(builtRoot);
            builtChains = ChainsAnimator = incompleteBuild ? null : new tk2dSpriteAnimator();
            if (throwDuringBuild) throw new InvalidOperationException("native lock build failed");
        }
        RoomHandler.unassignedInteractableObjects.Add(this);
    }
    public void Unlock()
    {
        if (!isLocked) return;
        unlocks++;
        isLocked = false;
        if (LockAnimator != null)
        {
            LockAnimator.PlayAndDestroyObject();
            ChainsAnimator.PlayAndDestroyObject();
        }
        RoomHandler.unassignedInteractableObjects.Remove(this);
    }
    public void BreakLock()
    {
        if (!isLocked || lockIsBusted) return;
        breaks++;
        lockIsBusted = true;
        // Native Update immediately needs a live LockAnimator on this branch.
        LockAnimator.CheckAlive();
    }
}
class GameObject
{
    public bool activeSelf, pendingDestroy;
    public DungeonDoorController parent;
    public void SetActive(bool active) { activeSelf = active; }
}
namespace UnityEngine
{
    static class Object
    {
        public static GameObject Instantiate(GameObject prefab) { return new GameObject(); }
    }
}
class InteractableLock
{
    public bool IsLocked, IsBusted;
    public GameObject gameObject = new GameObject();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public void ForceUnlock() { IsLocked = false; }
    public void BreakLock() { IsBusted = true; }
}
struct Vector2 {}
class PlayerConsumables {}
static class Time { public const float unscaledTime = 10f; }
static class DoorLockWire
{
    public const byte StateLocked = 0, StateUnlocked = 1, StateBusted = 2;
    public const byte ClassInteractableLock = 1, WantUnlocked = 1;
    public static bool IsRatLockMode(byte mode) { return mode != 0; }
    public static string Describe(params object[] args) { return ""; }
}
class DoorRelockTests
{
    const uint sessionEpoch = 1;
    const int myFloor = 1, LocalDoorSlot = 1;
    readonly DoorStateApplyScopeCore doorStateApplyScope = new DoorStateApplyScopeCore();
    bool verboseLogs = false;
    int stateFailures;
    long doorLockLookupMisses, doorLockRelocks;
    object current;
    Dictionary<int, uint> ratRefundPendingById = new Dictionary<int, uint>();
    Dictionary<int, PendingDoorLockState> pendingDoorStates = new Dictionary<int, PendingDoorLockState>();
    bool DoorLockSceneReady() { return true; }
    bool TryResolveDoorObject(byte cls, byte mode, int id, Vector2 pos, out object target)
    {
        target = current;
        return true;
    }
    PendingDoorLockRequest TakePendingDoorRequest(int id) { return null; }
    string DoorMissDetails(byte cls, Vector2 pos) { return ""; }
    void DoorLog(string category, string message)
    {
        if (category == "state-failed") stateFailures++;
    }
    void LogBoth(string message) {}

    // PRODUCT

    int checks;
    void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        checks++;
    }
    bool Apply(DungeonDoorController door, byte state)
    {
        current = door;
        bool ok = TryApplyDoorState(new PendingDoorLockState { epoch = sessionEpoch, floor = myFloor, state = state });
        Check(!doorStateApplyScope.IsApplying, "replay guard released");
        return ok;
    }
    void CheckLocked(DungeonDoorController d, bool busted)
    {
        Check(d.isLocked && d.lockIsBusted == busted, "authority flags");
        Check(d.LockAnimator != null && !d.LockAnimator.pendingDestroy, "usable lock");
        Check(d.ChainsAnimator != null && !d.ChainsAnimator.pendingDestroy, "usable chains");
        Check(RoomHandler.unassignedInteractableObjects.FindAll(x => ReferenceEquals(x, d)).Count == 1,
            "exactly one interaction");
    }
    void Run()
    {
        const byte locked = DoorLockWire.StateLocked, busted = DoorLockWire.StateBusted;
        var list = RoomHandler.unassignedInteractableObjects;
        var other = new DungeonDoorController();
        list.Add(other);
        var d = new DungeonDoorController();
        Check(Apply(d, locked), "relock after completed unlock");
        CheckLocked(d, false);
        Check(Apply(d, locked) && d.forceCalls == 1, "repeat locked is a no-op");
        CheckLocked(d, false);

        d.Unlock();
        var oldLock = d.LockAnimator;
        var oldChain = d.ChainsAnimator;
        Check(!list.Contains(d), "native unlock deregisters");
        Check(Apply(d, busted), "bust during unlock");
        Check(oldLock.AnimationCompleted == null && oldChain.AnimationCompleted == null, "cancel both callbacks");
        CheckLocked(d, true);
        Check(Apply(d, busted) && d.breaks == 1 && d.forceCalls == 2, "repeat busted is a no-op");
        list.Add(d);
        Check(Apply(d, locked), "clear busted and stale registration");
        CheckLocked(d, false);
        Check(d.LockAnimator.resets == 1 && d.ChainsAnimator.resets == 1, "reset retained pair");
        Check(list.Contains(other), "unrelated registration retained");

        d.BreakLock();
        int calls = d.forceCalls;
        Check(Apply(d, DoorLockWire.StateUnlocked), "temporary reset then unlock");
        Check(!d.isLocked && !d.lockIsBusted && d.unlocks == 2 && !list.Contains(d), "native unlock applied");
        Check(d.forceCalls == calls, "temporary reset never rebuilds or registers");

        d.LockAnimator = null;
        Check(Apply(d, busted), "null lock");
        CheckLocked(d, true);
        d.LockAnimator.destroyed = true;
        Check(Apply(d, busted), "already busted but destroyed lock");
        CheckLocked(d, true);
        d.ChainsAnimator.destroyed = true;
        Check(Apply(d, locked), "missing chain with surviving lock");
        CheckLocked(d, false);
        d.LockAnimator.destroyed = true;
        d.canBuild = false;
        Check(!Apply(d, busted), "unavailable prefab leaves state pending");
        Check(!d.isLocked && !d.lockIsBusted && !list.Contains(d), "no unsafe native Update or interaction");
        d.canBuild = true;
        Check(Apply(d, busted), "retry when prefab available");
        CheckLocked(d, true);

        foreach (bool throws in new bool[] { false, true })
        {
            var brokenBuild = new DungeonDoorController { incompleteBuild = !throws, throwDuringBuild = throws };
            list.Add(brokenBuild);
            Check(!Apply(brokenBuild, busted), "failed native build remains pending");
            Check(!brokenBuild.isLocked && !brokenBuild.lockIsBusted && !list.Contains(brokenBuild),
                "failed build rolls back flags and interaction");
            Check(ReferenceEquals(brokenBuild.LockAnimator, null) && ReferenceEquals(brokenBuild.ChainsAnimator, null)
                && brokenBuild.builtHead.pendingDestroy && (!throws || brokenBuild.builtChains.pendingDestroy),
                "failed build clears and despawns all live parts");
            Check(brokenBuild.breaks == 0, "never bust incomplete lock");
            brokenBuild.incompleteBuild = brokenBuild.throwDuringBuild = false;
            Check(Apply(brokenBuild, busted) && brokenBuild.forceCalls == 2, "retry performs a fresh build");
            CheckLocked(brokenBuild, true);
        }

        foreach (bool destroyedChain in new bool[] { false, true })
        foreach (bool wasBusted in new bool[] { false, true })
        {
            var head = new tk2dSpriteAnimator();
            head.PlayAndDestroyObject();
            var missingChain = new DungeonDoorController {
                isLocked = true, lockIsBusted = wasBusted, LockAnimator = head,
                ChainsAnimator = destroyedChain ? new tk2dSpriteAnimator { destroyed = true } : null
            };
            list.Add(missingChain);
            list.Add(missingChain);
            Check(Apply(missingChain, DoorLockWire.StateUnlocked), "partial lock safely unlocks");
            Check(!missingChain.isLocked && !missingChain.lockIsBusted && missingChain.unlocks == 1
                && missingChain.forceCalls == 0 && !list.Contains(missingChain), "partial unlock deregisters without rebuilding");
            Check(ReferenceEquals(missingChain.LockAnimator, null) && ReferenceEquals(missingChain.ChainsAnimator, null)
                && head.AnimationCompleted == null && head.pendingDestroy, "partial unlock discards residual head");
            Check(Apply(missingChain, DoorLockWire.StateUnlocked) && missingChain.unlocks == 1,
                "repeated partial unlock is a no-op");
        }
        for (int failure = 1; failure <= 2; failure++)
        {
            var failed = new DungeonDoorController { failBeforeFields = failure };
            var originalChild = new GameObject { parent = failed };
            var unrelatedRoot = DoorRelockTests.InstantiateDoorLockRoot(new GameObject(), other);
            Check(!Apply(failed, locked), "pre-field native failure stays pending");
            GameObject abandoned = failed.builtRoot;
            Check(abandoned.pendingDestroy && (failure == 1 ? abandoned.parent == null : abandoned.parent == failed),
                "the exact unbound root is cleaned before or after parenting");
            Check(!originalChild.pendingDestroy && !unrelatedRoot.pendingDestroy, "original and unrelated roots untouched");
            Check(!failed.isLocked && !list.Contains(failed) && failed.LockAnimator == null && failed.ChainsAnimator == null,
                "pre-field failure clears state");
            failed.failBeforeFields = 0;
            Check(Apply(failed, locked), "retry after pre-field failure");
            CheckLocked(failed, false);
            Check(!failed.builtRoot.pendingDestroy, "successful reconstruction retains new root");
        }
        foreach (int kind in new int[] { 0, 1, 2 })
        {
            var cached = new DungeonDoorController { isLocked = true };
            if (kind != 0) cached.LockAnimator = new tk2dSpriteAnimator { destroyed = kind == 1 };
            var first = new PlayerController(cached);
            var second = new PlayerController(cached);
            var unrelated = new PlayerController(other);
            GameManager.Instance = new GameManager { AllPlayers = new[] { first, second, unrelated } };
            // Exercise native exit dispatch separately; clearing an invalid pair must not call it again.
            cached.OnExitRange(first);
            Check(Apply(cached, DoorLockWire.StateUnlocked), "cached partial lock safely unlocks");
            Check(first.GetLastInteractable() == null && second.GetLastInteractable() == null
                && ReferenceEquals(unrelated.GetLastInteractable(), other), "detach every matching native cache only");
            Check(cached.validExits == (kind == 2 ? 1 : 0), "exit bypasses only missing or destroyed animators");
        }
        GameManager.Instance = null;
        Check(stateFailures == 3, "only injected native exceptions were logged");

        var rat = new InteractableLock { IsBusted = true };
        current = rat;
        Check(TryRelockRatDoor(1, 1, 1, new Vector2(), 1, 1), "rat correction");
        Check(rat.IsLocked && !rat.IsBusted && rat.gameObject.activeSelf && rat.spriteAnimator.resets == 1,
            "interactable lock behavior unchanged");
        Console.WriteLine("DoorRelock2395: PASS ({0} checks)", checks);
    }
    public static void Main() { new DoorRelockTests().Run(); }
}
'@

$work = Join-Path $ScratchRoot ('door-relock-2395-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
$source = Join-Path $work 'DoorRelockTests.cs'
$exe = Join-Path $work 'DoorRelockTests.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllText($source, $fixture.Replace('// PRODUCT', ($methods -join [Environment]::NewLine)))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /nowarn:0649 "/out:$exe" $source
    if ($LASTEXITCODE -ne 0) { throw "Door relock compilation failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Door relock regression failed: $LASTEXITCODE" }
}
finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($work)
}
