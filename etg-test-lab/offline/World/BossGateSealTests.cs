using System;
using System.Collections.Generic;

// #305: offline contract for the boss-gate seal statement in TickBossAssemblies.
// test_boss_gate_seal.ps1 slices the real BossAssembly class, the sealed-state helper and the
// seal statement out of src/EtgMultiplayerBossAssembly.cs; the native door types below are stubs
// that keep only what DoSeal touches (decompiled/DungeonDoorController.cs DoSeal/SealInternal,
// decompiled/DungeonDoorSubsidiaryBlocker.cs Seal/Unseal). One "handler" stands for each
// OnSealAnimationEvent that native appends to a seal animator's AnimationEventTriggered.
public struct Vector2 { public float x, y; }
public class Component { }
public class GameObject { public bool activeInHierarchy = true; }
public class RoomHandler { public string name; public RoomHandler(string name) { this.name = name; } }

public class DungeonDoorSubsidiaryBlocker
{
    public bool isSealed;
    public int handlers, seals;
    public void Seal() { handlers++; seals++; isSealed = true; }
    public void Unseal() { if (isSealed) { handlers = 0; isSealed = false; } }
}

public class DungeonDoorController
{
    public GameObject gameObject = new GameObject();
    public DungeonDoorSubsidiaryBlocker subsidiaryBlocker;
    public DungeonDoorController subsidiaryDoor;
    public RoomHandler upstreamRoom;
    private bool isSealed;
    public int handlers, seals;
    public bool IsSealed { get { return isSealed; } }
    // Native non-jointed shape: a door with a subsidiary seals itself only for its upstream room;
    // any other source room seals the subsidiary door/blocker and leaves this door unsealed.
    public void DoSeal(RoomHandler sourceRoom)
    {
        if (subsidiaryBlocker != null || subsidiaryDoor != null)
        {
            if (sourceRoom == upstreamRoom) { SealInternal(); return; }
            if (subsidiaryDoor != null) subsidiaryDoor.SealInternal();
            if (subsidiaryBlocker != null) subsidiaryBlocker.Seal();
            return;
        }
        SealInternal();
    }
    public void SealInternal() { handlers++; seals++; isSealed = true; }
    public void UnsealInternal() { handlers = 0; isSealed = false; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private int failures, checks;

        private void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private BossAssembly Gate(DungeonDoorController door, RoomHandler bossRoom)
        {
            BossAssembly gate = new BossAssembly();
            gate.room = bossRoom; gate.door = door; gate.bound = true; gate.phase = 0;
            return gate;
        }

        private void Frames(BossAssembly gate, int frames)
        {
            for (int i = 0; i < frames; i++) TickBossGateSeal(gate);
        }

        private int Run()
        {
            RoomHandler boss = new RoomHandler("boss"), approach = new RoomHandler("approach");

            // Plain boss door: DoSeal seals the door itself.
            DungeonDoorController plain = new DungeonDoorController();
            BossAssembly g1 = Gate(plain, boss);
            Frames(g1, 600);
            Check(plain.IsSealed && plain.seals == 1 && plain.handlers == 1, "plain-door-sealed-once (seals=" + plain.seals + ")");

            // MeduziRoom01 shape: the boss side is a subsidiary blocker, so the main door never reports IsSealed.
            DungeonDoorController withBlocker = new DungeonDoorController();
            withBlocker.upstreamRoom = approach;
            withBlocker.subsidiaryBlocker = new DungeonDoorSubsidiaryBlocker();
            BossAssembly g2 = Gate(withBlocker, boss);
            Frames(g2, 600);
            Check(!withBlocker.IsSealed, "fixture-main-door-stays-unsealed");
            Check(withBlocker.subsidiaryBlocker.isSealed, "subsidiary-blocker-sealed");
            Check(withBlocker.subsidiaryBlocker.seals == 1 && withBlocker.subsidiaryBlocker.handlers == 1,
                "subsidiary-blocker-sealed-once (seals=" + withBlocker.subsidiaryBlocker.seals + ")");

            // Same with a subsidiary door instead of a blocker.
            DungeonDoorController withDoor = new DungeonDoorController();
            withDoor.upstreamRoom = approach;
            withDoor.subsidiaryDoor = new DungeonDoorController();
            BossAssembly g3 = Gate(withDoor, boss);
            Frames(g3, 600);
            Check(withDoor.subsidiaryDoor.IsSealed && withDoor.subsidiaryDoor.seals == 1 && withDoor.subsidiaryDoor.handlers == 1,
                "subsidiary-door-sealed-once (seals=" + withDoor.subsidiaryDoor.seals + ")");

            // A door with a subsidiary whose upstream side is the boss room seals itself.
            DungeonDoorController upstreamSelf = new DungeonDoorController();
            upstreamSelf.upstreamRoom = boss;
            upstreamSelf.subsidiaryBlocker = new DungeonDoorSubsidiaryBlocker();
            BossAssembly g4 = Gate(upstreamSelf, boss);
            Frames(g4, 600);
            Check(upstreamSelf.IsSealed && upstreamSelf.seals == 1 && upstreamSelf.subsidiaryBlocker.seals == 0,
                "upstream-door-seals-itself-once (seals=" + upstreamSelf.seals + ")");

            // Native unseal of the sealed part during the hold re-seals exactly once, list stays bounded.
            withBlocker.subsidiaryBlocker.Unseal();
            Frames(g2, 600);
            Check(withBlocker.subsidiaryBlocker.isSealed && withBlocker.subsidiaryBlocker.seals == 2
                && withBlocker.subsidiaryBlocker.handlers == 1,
                "reseal-after-native-unseal-once (seals=" + withBlocker.subsidiaryBlocker.seals + ")");

            // Committed gate (phase 2) and an inactive door are left to native code.
            DungeonDoorController committed = new DungeonDoorController();
            BossAssembly g5 = Gate(committed, boss);
            g5.phase = 2;
            Frames(g5, 10);
            Check(committed.seals == 0, "committed-gate-not-sealed");
            DungeonDoorController inactive = new DungeonDoorController();
            inactive.gameObject.activeInHierarchy = false;
            BossAssembly g6 = Gate(inactive, boss);
            Frames(g6, 10);
            Check(inactive.seals == 0, "inactive-door-not-sealed");
            BossAssembly g7 = Gate(null, boss);
            Frames(g7, 10);
            Check(true, "null-door-no-throw");

            Console.WriteLine("BOSS-GATE-SEAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        public static int Main()
        {
            try { return new EtgMultiplayerPlugin().Run(); }
            catch (Exception exception)
            {
                Console.WriteLine("FAIL exception " + exception.GetType().Name + ": " + exception.Message);
                return 1;
            }
        }
    }
}
