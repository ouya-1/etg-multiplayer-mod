# Run with pwsh. Project actual cleanup methods in memory; no Unity/Steam runtime.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src/Session'
function ReadUnit($name) {
    Get-Content -Raw -LiteralPath (Join-Path $src "EtgMultiplayer$name.cs")
}
function Method($unit, $name) {
    $m = [regex]::Match($unit, "(?ms)^        private void $name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if (!$m.Success) { throw "Missing $name" }
    $m.Value
}
function Order($body, [string[]]$steps) {
    $pos = 0
    foreach ($step in $steps) {
        $i = $body.IndexOf($step, $pos, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $step" }
        $pos = $i + $step.Length
    }
}
$life = ReadUnit Lifecycle
$session = ReadUnit Session
$reconnect = ReadUnit Reconnect
$drop = Method $session DropConnection
$reset = Method $reconnect ResetCurrentClientForReconnect
$floor = Method $life PrepareCoopFloorLoad
$shared = 'ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation'
foreach ($body in @($drop,$reset)) {
    Order $body @('ClearTransientRevivals(cleanupPhase);','ClearClientLinkEffects(cleanupPhase);',
        'ResetMidRunJoinState(', 'ClearClientLinkPresentation(cleanupPhase);','sessionAuthority.ReleaseSlot();',
        '"ClearPendingEnemyHits"', 'hasRosterRevision = false;', 'connectionState.SetLinkWithError(LinkState.Connecting,')
    if ($body -match 'ClearPeerState\(|PrepareClientRecovery\(|ClearBossRevival\(|ResetMapTeleportPending\(') { throw 'Broad reset or duplicate cleanup' }
}
Order $drop @('cleanupPhase = "disconnect"', 'admissionAttemptId = Guid.NewGuid()', 'ClearHeroSacrifice();','CancelLocalClone();',
    'RemoveDoctorParticipant(slot);','ClearGhosts();','ClearRemotePlayers();','preserveLocalGhostWait: true',
    'connectionState.SetLinkWithError(LinkState.Connecting, "Host timed out; reconnecting.");','HandleSteamClientPeerTimeout();')
Order $reset @('cleanupPhase = "reconnect"','ClearHeroSacrifice();','CancelLocalClone();','admissionAttemptId = Guid.NewGuid()',
    'ClearClientInventoryPreparation();','peers.Clear();','RemoveRemotePlayer(slot);','ClearGhosts();',
    'localDowned && localMidRunGhostWaiting','connectionState.SetSinceLastRx(PeerTimeout);','helloTimer = 0f;',
    'connectionState.SetLinkWithError(LinkState.Connecting, "");','ProtectForRecovery();')
Order $floor @('ClearTransientRevivals(phase);','"rescueChannels"','if (!nextFloor.HasValue) return;',
    'if (IsClient || life.phase == LifePhaseAlive) continue;', 'life.revivedDeaths = life.deaths;',
    'SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);','"RestoreFloorPlayer"','if (localMidRunGhostWaiting)',
    'RestoreCoopPlayer(false);','RestoreCoopPlayer(true);','RestoreCoopPlayerNative(','SetLocalRecoveryStart(0f);')
$methods = @('RunCleanupStepIsolated') + $shared | ForEach-Object { Method $life $_ }
$methods += Method $session ClearClientDisconnectExtras
$methods += $floor
$rev = 'ClearBossRevival ClearChestRevival ClearCookieRevival SetCoopChestMode'
$effects = 'ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ClearRoomChallengePlaceables ClearGhostCorpses ClearAuthoredAudioPlayback'
$tail = 'ResetMapTeleportPending EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation'
$floorDomains = 'coopSignals ClearHeroSacrifice ClearGunSoulReset ClearGunSoulRecoveryWorld ClearGhostShots ClearGhostCorpses ReleaseMinimapMarkers ClearGhostExploration ghostExploredRooms ClearRevivalTraversalTrace rescueChannels RestoreFloorPlayer'
$labels = [regex]::Matches($floor,'RunCleanupStepIsolated\(phase, "(\w+)"') | ForEach-Object { $_.Groups[1].Value }
if (($labels -join ' ') -cne $floorDomains) { throw 'Unprotected or reordered floor domain' }
$extras = 'DisconnectInventory cheese DisconnectMinigame punchout DisconnectCamera mech'
$expected = "$rev $effects $tail".Replace('ClearBossDeathView', "$extras ClearBossDeathView")
$floorSteps = $floorDomains.Split(' ') -cmatch '^(Clear|Release)'
$floorTrace = "$rev $($floorSteps -join ' ')"
$stubs = foreach ($step in (("$rev $effects $tail".Split(' ') + $floorSteps) | Select-Object -Unique)) {
    $arg = if ($step -eq 'SetCoopChestMode') { 'bool enabled' } else { '' }
    'void ' + $step + '(' + $arg + ') { Step("' + $step + '"); }'
}
$code = @"
using System;
using System.Collections.Generic;
public sealed class CleanupCloseoutProbe {
    List<string> trace = new List<string>();
    string fault, diagnostic;
    void Step(string domain) {
        trace.Add(domain);
        if (domain == fault) throw new InvalidOperationException("sentinel");
    }
    void LogBoth(string message) {
        diagnostic = message;
        throw new Exception("logger also failed");
    }
    $($methods -join [Environment]::NewLine)
    $($stubs -join [Environment]::NewLine)
    class PlayerController { public bool IsGhost; public Action<string> ClearInputOverride; }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    object clientRecoveryHandshake, clientInventoryPreparation = new object();
    void RetireClientInventoryPreparation(object item) {
        Step(clientRecoveryHandshake == null && item == clientInventoryPreparation ? "DisconnectInventory" : "bad inventory");
    }
    void ForceCleanupCheeseWheel(object user, object item) { Step("cheese"); }
    void ClearMinigameAuthority(bool native) { Step(native ? "DisconnectMinigame" : "bad minigame"); }
    void ClearBossCameraLeaseOnDisconnect() { Step("DisconnectCamera"); }
    void ReleaseClientMechCamera() { Step("mech"); }

    // Exercise the complete floor method, with empty remote lives and a local player.
    enum CoopRevivalKind { Ordinary }
    class CoopLife {
        public CoopRevivalKind revival;
        public int phase = 0, deaths = 0, revivedDeaths, reviveFloor, anchor, anchorFloor, rescuer;
        public float ghostSpeed, progress, episodeTicks, recoveryStart;
        public bool committedPublished;
    }
    const int LifePhaseAlive = 1, LifeReasonFloorLoad = 2;
    static class Vector2 { public const int zero = 0; }
    static class Color { public const int white = 1; }
    Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
    List<int> coopSignals = new List<int>(), ghostExploredRooms = new List<int>(), rescueChannels = new List<int>();
    bool IsClient = false, localDowned, localMidRunGhostWaiting;
    public int localDownAnchor, localRescueTarget;
    public float localGhostSpeed, wipeHoldSeconds, coopLifeSendTimer;
    void SetLifePhase(CoopLife life, int phase, int reason) {}
    void RestoreCoopPlayer(bool heal) { Step(heal ? "heal" : "carry"); localDowned = false; }
    void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owns, bool prevent, bool collisions, int color, Action validate) {
        Step(!heal && !owns && !prevent && collisions && color == Color.white && validate == null ? "native" : "bad native");
    }
    void SetLocalLifePhase(int phase) { Step(phase == LifePhaseAlive ? "alive" : "bad phase"); }
    void SetLocalRecoveryStart(float value) { Step(value == 0f ? "reset" : "bad time"); }
    void Verify(string phase, string domain, string expected) {
        bool logOk = fault == null ? diagnostic == null : diagnostic != null &&
            diagnostic.Contains("phase=" + phase + " domain=" + domain + ":") && diagnostic.Contains("sentinel");
        string actual = String.Join(" ", trace.ToArray());
        if (!logOk || actual != expected) throw new Exception("Bad isolation at " + phase + "/" + fault + ": " + actual + " " + diagnostic);
    }
    void Floor(bool waiting, bool down, bool ghost, string fail, string expected) {
        trace.Clear(); fault = fail; diagnostic = null;
        localMidRunGhostWaiting = waiting; localDowned = down;
        GameManager.Instance.PrimaryPlayer.IsGhost = ghost;
        PrepareCoopFloorLoad(2);
        if (localMidRunGhostWaiting) throw new Exception("Waiter not retired");
        Verify("floor-load", "RestoreFloorPlayer", "$floorTrace " + expected);
    }
    public int Run() {
        const string expected = "$expected";
        string[] steps = expected.Split(' ');
        string[] extras = "$extras".Split(' ');
        GameManager.Instance.PrimaryPlayer.ClearInputOverride = Step;
        foreach (string phase in new string[] { "disconnect", "reconnect" })
        foreach (string fail in steps) {
            trace.Clear(); fault = fail; diagnostic = null;
            clientRecoveryHandshake = new object();
            ClearTransientRevivals(phase);
            ClearClientLinkEffects(phase);
            ClearClientLinkPresentation(phase);
            // Only the remainder of the throwing domain can be skipped.
            string order = expected, domain = fail;
            for (int i = 0; i < extras.Length; i += 2) {
                if (fail == extras[i]) order = order.Replace(" " + extras[i+1], "");
                if (fail == extras[i+1]) domain = extras[i];
            }
            Verify(phase, domain, order);
        }
        Floor(true, true, false, null, "carry alive reset");
        Floor(false, true, false, null, "heal alive reset");
        Floor(false, false, true, null, "native alive reset");
        Floor(true, true, false, "carry", "carry reset");
        Floor(false, true, false, "heal", "heal reset");
        Floor(false, false, true, "native", "native alive reset");
        trace.Clear(); fault = diagnostic = null;
        localDowned = localMidRunGhostWaiting = true;
        PrepareCoopFloorLoad(null);
        Verify("session-reset", "", "$floorTrace");
        if (!localMidRunGhostWaiting || !localDowned) throw new Exception("Reset must not carry a player");
        return 2 * steps.Length;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count = [CleanupCloseoutProbe]::new().Run()
"PASS: $count disconnect/reconnect fault injections + 3 floor faults (logger also throws); $($labels.Count) floor-local isolation sites; 3 normal carries and session reset."
