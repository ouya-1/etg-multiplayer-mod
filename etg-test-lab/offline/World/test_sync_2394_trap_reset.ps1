#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Read-Member([string]$file, [string]$signature) {
    $path = Resolve-EtgmSrc $file
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $file" }
    $text = Get-Content -Raw -LiteralPath $path
    $result = [regex]::Matches($text, '(?ms)^        ' + [regex]::Escape($signature) + '[^\r\n]*\r?\n        \{.*?^        \}')
    if ($result.Count -ne 1) { throw "Expected exactly one $signature" }
    $result[0].Value
}
$gate = Read-Member 'EtgMultiplayerChallengePlaceables.cs' 'public static bool RoomChallengeTrapNearRoom('
$regular = Read-Member 'EtgMultiplayerEnvironmentNativeHooks.cs' 'private bool IsRegularBasicTrap('

# Compile just the production predicates, with the native private/protected state boundary.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Reflection;

public class RoomHandler { public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>(); }
public class GameManager { public bool LocalNear; public bool PlayerIsNearRoom(RoomHandler room) { return LocalNear; } }
public class Peer { public RoomHandler Room; }
public class BasicTrapController
{
    public enum TriggerMethod { SpecRigidbody, PlaceableFootprint, Timer, Script }
    protected enum State { Ready, Triggered, Active, Resetting }
    private State m_state;
    public TriggerMethod triggerMethod;
    public int Triggers;
    public int Phase { get { return (int)m_state; } }
    public void Trigger() { if (m_state == State.Ready) { m_state = State.Triggered; Triggers++; } }
    public void AdvanceFixtureState() { if (m_state != State.Ready) m_state = (State)(((int)m_state + 1) % 4); }
}
public class PitTrapController : BasicTrapController {}
public class ProjectileTrapController : BasicTrapController {}

public class EtgMultiplayerPlugin
{
    private static EtgMultiplayerPlugin Instance;
    private static readonly FieldInfo ChallengeTrapPhase =
        typeof(BasicTrapController).GetField("m_state", BindingFlags.NonPublic | BindingFlags.Instance);
    private bool sessionStarted;
    private bool IsClient;
    private readonly Dictionary<BasicTrapController, object> challengeFlameTraps = new Dictionary<BasicTrapController, object>();
    private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
$regular
$gate
    private static void Check(bool pass, string name) { if (!pass) throw new Exception(name); }
    public static void Run()
    {
        Instance = new EtgMultiplayerPlugin { sessionStarted = true };
        var game = new GameManager();
        var room = new RoomHandler();
        for (int client = 0; client < 2; ++client)
        {
            Instance.IsClient = client != 0;
            var pit = new PitTrapController();
            Check(!RoomChallengeTrapNearRoom(game, room, pit), "distant Ready");
            pit.Trigger();
            for (int phase = 1; phase <= 3; ++phase)
            {
                Check(RoomChallengeTrapNearRoom(game, room, pit), "distant in-progress " + phase);
                Check(RoomChallengeTrapNearRoom(game, room, pit) && pit.Phase == phase, "repeat is read-only");
                pit.Trigger();
                Check(pit.Triggers == 1, "busy duplicate trigger");
                pit.AdvanceFixtureState();
            }
            Check(pit.Phase == 0 && !RoomChallengeTrapNearRoom(game, room, pit), "stops ticking at Ready");
            game.LocalNear = true;
            Check(RoomChallengeTrapNearRoom(game, room, pit), "locally near Ready");
            game.LocalNear = false;
            var timer = new BasicTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
            Check(!RoomChallengeTrapNearRoom(game, room, timer), "distant Ready timer");
            timer.Trigger();
            Check(RoomChallengeTrapNearRoom(game, room, timer) == Instance.IsClient, "preserve old busy timer roles");
            var projectile = new ProjectileTrapController();
            projectile.Trigger();
            Check(!RoomChallengeTrapNearRoom(game, room, projectile), "distant projectile");
            var challenge = new BasicTrapController();
            challenge.Trigger();
            Instance.challengeFlameTraps.Add(challenge, null);
            Check(!RoomChallengeTrapNearRoom(game, room, challenge), "distant challenge trap");
            RoomHandler adjacent = new RoomHandler();
            adjacent.connectedRooms.Add(room);
            Instance.remotePlayers.Add(1, new Peer { Room = adjacent });
            Check(RoomChallengeTrapNearRoom(game, room, projectile) == !Instance.IsClient, "preserve host remote adjacency");
            Instance.remotePlayers.Clear();
        }
    }
}
"@
[EtgMultiplayerPlugin]::Run()
'PASS #2394: host/client distant trap reset; repeat idempotent; Ready/timed/projectile/challenge behavior retained.'
