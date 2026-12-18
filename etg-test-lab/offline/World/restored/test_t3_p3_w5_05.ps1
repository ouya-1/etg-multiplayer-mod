#requires -Version 7.0
# Compile the actual hook, timer, and Rooms adapter in memory against instrumented native stubs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$source = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengeShrine.cs'))
$rooms = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerRooms.cs'))
$stub = 'publicpartialclassEtgMultiplayerPlugin{publicstaticboolChallengeShrineUpdatePrefix(RoomHandler___m_parentRoom,reffloat___m_noEnemySealTime){returnUpdateChallengeShrineRoom(___m_parentRoom,ref___m_noEnemySealTime);}}'
$hook = 'harmony.Patch(AccessTools.Method(typeof(ChallengeShrineController),"Update"),prefix:newHarmonyMethod(hooks.GetMethod("ChallengeShrineUpdatePrefix")));'
if (!($source -replace '\s+', '').Contains($stub)) { throw 'The physical Harmony prefix must remain a single forwarder with its original signature.' }
if (!($rooms -replace '\s+', '').Contains($hook)) { throw 'Original ChallengeShrineController.Update registration missing.' }
$leaf = [regex]::Match($source, '(?ms)^    internal static class ChallengeShrineSealTimer\b.*?^    \}').Value
if (!$leaf -or $leaf -match '\b(EtgMultiplayerPlugin|Peer|GameManager|PlayerController|remotePlayers|ResolveRemoteRoom)\b') { throw 'Timer must be an independent namespace static class.' }
$adapter = [regex]::Match($rooms, '(?ms)^        private static bool UpdateChallengeShrineRoom\(.*?^        \}').Value
if (!$adapter) { throw 'Rooms adapter missing.' }

$fixture = @'
namespace Dungeonator {
    public sealed class RoomHandler {
        public enum NPCSealState { SealNone, Sealed }
        public enum ActiveEnemyType { All, RoomClear }
        public bool Sealed = true, Enemies;
        public bool IsSealed { get { return Sealed; } }
        public NPCSealState npcSealState = NPCSealState.Sealed;
        public string Calls = "";
        public System.Action Wave;
        public bool HasActiveEnemies(ActiveEnemyType kind) {
            if (kind != ActiveEnemyType.RoomClear) throw new System.Exception("wrong enemy query");
            Calls += "E"; return Enemies;
        }
        public void TriggerNextReinforcementLayer() { Calls += "R"; if (Wave != null) Wave(); }
        public void UnsealRoom() {
            if (npcSealState != NPCSealState.SealNone) throw new System.Exception("unseal before clear");
            Calls += "U"; Sealed = false;
        }
    }
}
public static class BraveTime {
    public static int Reads; public static float Step;
    public static float DeltaTime { get { Reads++; return Step; } }
}
public sealed class PlayerController { public Dungeonator.RoomHandler CurrentRoom; public bool Living; }
public sealed class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static EtgMultiplayerPlugin Instance;
        private bool authority, IsClient;
        private int localReads, remoteReads;
        private bool ShrineAuthorityOn() { return authority; }
        private bool IsLivingLocalRoomOccupant(PlayerController p) { localReads++; return p != null && p.Living; }
        private sealed class Peer { internal RoomHandler Room; }
        private readonly System.Collections.Generic.Dictionary<int, Peer> remotePlayers =
            new System.Collections.Generic.Dictionary<int, Peer>();
        private RoomHandler ResolveRemoteRoom(Peer p) { remoteReads++; return p.Room; }
        __ADAPTER__
        private static int checks;
        private static void Check(bool ok, string name) {
            if (!ok) throw new System.Exception(name);
            checks++;
        }
        public static int Probe() {
            checks = 0; Instance = null; GameManager.Instance = null; BraveTime.Reads = 0;
            float t = 1f;
            Check(ChallengeShrineUpdatePrefix(null, ref t) && t == 1f, "missing plugin");
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            Check(ChallengeShrineUpdatePrefix(null, ref t) && t == 1f, "authority off");
            p.authority = true; p.IsClient = true;
            Check(!ChallengeShrineUpdatePrefix(null, ref t) && t == 1f, "client");
            p.IsClient = false;
            RoomHandler room = new RoomHandler();
            room.Sealed = false;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && room.Calls == "" && t == 1f
                && p.localReads == 0 && p.remoteReads == 0 && BraveTime.Reads == 0, "already unsealed");
            room.Sealed = true;
            PlayerController local = new PlayerController { CurrentRoom = room, Living = true };
            GameManager.Instance = new GameManager { PrimaryPlayer = local };
            p.remotePlayers.Add(7, new Peer { Room = room });
            BraveTime.Step = 2f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 3f && room.Calls == "E"
                && p.localReads == 1 && p.remoteReads == 0 && BraveTime.Reads == 1, "exactly three");
            room.Calls = ""; BraveTime.Step = 0.125f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 3.125f && room.Calls == "ER", "above three");
            room.Calls = ""; BraveTime.Step = 1.875f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 5f && room.Calls == "ER" && room.Sealed, "exactly five");
            room.Calls = ""; BraveTime.Step = 0.125f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 5.125f && room.Calls == "ERU" && !room.Sealed, "above five");
            room.Sealed = true; room.Calls = ""; room.Enemies = true;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 0f && room.Calls == "E"
                && BraveTime.Reads == 4 && p.remoteReads == 0, "enemy reset");

            local.Living = false; room.Enemies = false; room.Calls = ""; BraveTime.Step = 0.5f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 0.5f && room.Calls == "E"
                && p.remoteReads == 1 && BraveTime.Reads == 5, "remote only");
            p.remotePlayers[7].Room = new RoomHandler(); room.Calls = ""; room.Enemies = true;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 0.5f && room.Calls == "U"
                && p.remoteReads == 2 && BraveTime.Reads == 5, "vacant no query or reset");

            room.Sealed = true; room.Enemies = false; room.Calls = ""; local.Living = true;
            room.Wave = delegate { t = 0f; }; t = 5f; BraveTime.Step = 1f;
            Check(!ChallengeShrineUpdatePrefix(room, ref t) && t == 0f && room.Calls == "ER" && room.Sealed,
                "reentrant timer write");
            return checks;
        }
    }
}
'@
function Fixture([string]$name, [string]$src, [string]$bridge) {
    "namespace W505$name {" + [Environment]::NewLine + $src + $fixture.Replace('__ADAPTER__', $bridge) + [Environment]::NewLine + '}'
}
$cases = @(
    @{ Name='Three'; Old='noEnemySealTime > 3f'; New='noEnemySealTime >= 3f'; Why='exactly three' }
    @{ Name='Five'; Old='noEnemySealTime > 5f'; New='noEnemySealTime >= 5f'; Why='exactly five' }
    @{ Name='Exclusive'; Old='if (noEnemySealTime > 5f)'; New='else if (noEnemySealTime > 5f)'; Why='above five' }
    @{ Name='Reset'; Old='else noEnemySealTime = 0f'; New='else noEnemySealTime = -1f'; Why='enemy reset' }
    @{ Name='Remote'; Bridge=$true; Old='plugin.ResolveRemoteRoom(peer) == room'; New='plugin.ResolveRemoteRoom(peer) != room'; Why='remote only' }
)
$units = @(Fixture 'Original' $source $adapter)
foreach ($c in $cases) {
    $s = $source; $a = $adapter
    if ($c.Bridge) { $a = $a.Replace($c.Old, $c.New) } else { $s = $s.Replace($c.Old, $c.New) }
    if ($s -ceq $source -and $a -ceq $adapter) { throw "Mutation not applied: $($c.Name)" }
    $units += Fixture $c.Name $s $a
}
$types = Add-Type -TypeDefinition ($units -join [Environment]::NewLine) -CompilerOptions '/langversion:5' -PassThru
function Get-Probe([string]$name) {
    ($types | Where-Object FullName -eq ("W505$name.EtgMultiplayer.EtgMultiplayerPlugin")).GetMethod('Probe')
}
$n = (Get-Probe 'Original').Invoke($null, @())
foreach ($c in $cases) {
    $errorName = $null
    try { $null = (Get-Probe $c.Name).Invoke($null, @()) } catch { $errorName = $_.Exception.GetBaseException().Message }
    if ($errorName -cne $c.Why) { throw "Wrong mutation result: $($c.Name), expected '$($c.Why)', got '$errorName'" }
}
Write-Host "W5-05 PASS: 1 original Harmony stub; C#5 host/client/occupancy/timer: $n checks; $($cases.Count) mutation controls rejected."
