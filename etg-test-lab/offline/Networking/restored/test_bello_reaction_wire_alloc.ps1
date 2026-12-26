function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerBelloReactionWire.cs'
$before = (git -C $root show "a8f2adfe:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot load baseline' }
$after = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary scalar arrays remain' }

# Same stand-in magic on both sides. Prepare all inputs outside the measured loop.
$fixture = @'
namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 0x89ABCDEF; }

    static class Fixture
    {
        static BelloFiringFact firing;
        static BelloStealFailedFact steal;
        static BelloReactionFrame frame;

        public static void Setup(uint seq, int shop, float facing, string clip, int count)
        {
            firing = new BelloFiringFact { Slot = 3, Sequence = seq, Shop = shop, IsFiring = shop != 0 };
            steal = new BelloStealFailedFact { Slot = 1, Sequence = seq, Shop = shop };
            frame = new BelloReactionFrame {
                Shop = shop, Sequence = seq, Facing = facing, Clip = clip,
                AnimationFrame = ushort.MaxValue, HitCount = 255, FsmEnabled = true,
                PreventTeleport = true, State = BelloShopState.RefuseService,
                Prices = count < 0 ? null : new BelloPrice[count]
            };
            for (int i = 0; i < count; i++)
                frame.Prices[i] = new BelloPrice {
                    Index = (byte)i, Locked = i % 2 == 0,
                    Current = i % 2 == 0 ? int.MinValue : int.MaxValue,
                    Override = i % 3 == 0 ? (int?)-1 : null
                };
        }

        public static byte[] Write(int kind)
        {
            if (kind == 0) return BelloReactionWire.WriteFiring(firing, 255);
            if (kind == 1) return BelloReactionWire.WriteStealFailed(steal, 255);
            return BelloReactionWire.WriteReaction(frame, 255);
        }

        public static bool Read(byte[] p)
        {
            BelloReactionFrame result;
            return BelloReactionWire.TryReadReaction(p, 255, out result);
        }
    }
}
'@
$check = @'
using System;
using Old = Baseline.EtgMultiplayer.Fixture;
using Now = Working.EtgMultiplayer.Fixture;

public static class BelloAllocationTest
{
    static void Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) throw new Exception("Length mismatch");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Byte mismatch at " + i);
    }

    static void Setup(uint seq, int shop, float facing, string clip, int count)
    {
        Old.Setup(seq, shop, facing, clip, count);
        Now.Setup(seq, shop, facing, clip, count);
        for (int kind = 0; kind < 3; kind++)
        {
            byte[] expected = Old.Write(kind), a = Now.Write(kind), b = Now.Write(kind);
            Equal(expected, a);
            a[0] ^= 255;
            Equal(expected, b);
            Equal(expected, Now.Write(kind));
        }
    }

    static long Bytes(Func<int,byte[]> write, int kind)
    {
        for (int i = 0; i < 2000; i++) write(kind);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) write(kind);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static void Run()
    {
        string max = new string('x', 96);
        foreach (float f in new float[] { 0f, BitConverter.Int32BitsToSingle(int.MinValue),
            float.NaN, BitConverter.Int32BitsToSingle(0x7FC12345), float.NegativeInfinity,
            float.PositiveInfinity, float.MaxValue, float.MinValue, float.Epsilon, -1.25f })
        {
            Setup(0, int.MinValue, f, null, -1);
            Setup(1, 0, f, "", 0);
            Setup(uint.MaxValue, -1, f, new string('x', 95) + "\u4e2d", 65);
            Setup(uint.MaxValue, int.MaxValue, f, max + "x", 64);
        }
        Setup(uint.MaxValue, int.MaxValue, 1f, max, 64);
        byte[] packet = Now.Write(2);
        if (packet.Length != 764 || !Old.Read(packet) || !Now.Read(packet))
            throw new Exception("Invalid maximum packet");
        foreach (int size in new int[] { 0, 27, 763, 765 })
        {
            byte[] bad = (byte[])packet.Clone();
            Array.Resize(ref bad, size);
            if (Old.Read(bad) || Now.Read(bad)) throw new Exception("Invalid length accepted");
        }
        foreach (int pos in new int[] { 19, 22 })
        {
            byte[] bad = (byte[])packet.Clone();
            bad[pos]++;
            if (Old.Read(bad) || Now.Read(bad)) throw new Exception("Overflow accepted");
        }
        string[] names = { "Firing", "StealFailed", "Reaction(max)", "Reaction(empty)" };
        for (int i = 0; i < names.Length; i++)
        {
            if (i == 3) Setup(1, 1, 0f, "", 0);
            long oldBytes = Bytes(Old.Write, i), newBytes = Bytes(Now.Write, i);
            Console.WriteLine("{0}: {1} -> {2} B/packet", names[i], oldBytes / 10000m, newBytes / 10000m);
            if (newBytes >= oldBytes) throw new Exception("No allocation reduction");
        }
    }
}
'@
$reactions = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerBelloReaction.cs'))
$prefix = [regex]::Match($reactions, '(?ms)^        private static bool BelloShopUpdatePrefix\(.*?^        \}').Value
$publish = [regex]::Match($reactions, '(?ms)^        private void PublishBelloReaction\(.*?^        \}').Value
$apply = [regex]::Match($reactions, '(?ms)^        private void ApplyBelloReaction\(.*?^        \}').Value
if (!$apply) { throw 'Missing ApplyBelloReaction' }
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$check
namespace Baseline {
$before
$fixture
}
namespace Working {
$after
$fixture
namespace EtgMultiplayer {
    public class EtgMultiplayerPlugin {
        class PlayerController {
            public object CurrentRoom=new object(),gameObject=new object();
            public bool ForceRefreshInteractable;
            public int Escapes;
            public enum EscapeSealedRoomStyle { TELEPORTER }
            public void EscapeRoom(EscapeSealedRoomStyle style,bool force) { Escapes++; }
        }
        class GameManager {
            public static GameManager Instance=new GameManager();
            public PlayerController[] AllPlayers={new PlayerController(),null,new PlayerController()};
            public PlayerController BestActivePlayer { get { return AllPlayers[0]; } }
        }
        static class AkSoundEngine { public static void PostEvent(string name,object target) {} }
        class Component {
            public bool enabled;
            public bool activeSelf=true, ButtonPlaying;
            public bool IsPlaying(string clip) { return clip == "button" && ButtonPlaying; }
            public float FacingDirection;
            public void SendEvent(string name) {}
            public void SetActive(bool active) {}
            public void InterruptAndDisable() {}
        }
        class BaseShopController {
            public BelloShopState State;
            public bool PreventTeleportingPlayerAway;
            public int Hits=0;
            public static bool Empty=false;
            public Component shopkeepFSM=new Component(),cat=new Component();
            public void SetState(BelloShopState state) { State=state; }
            public void LockItems() {}
        }
        class tk2dSpriteAnimationClip { public string name="idle"; public int[] frames=new int[8]; }
        class tk2dSpriteAnimator : Component {
            public int CurrentFrame { get { return frame; } }
            public tk2dSpriteAnimationClip CurrentClip=new tk2dSpriteAnimationClip();
            public tk2dSpriteAnimationClip GetClipByName(string name) { return CurrentClip; }
            public void Play(tk2dSpriteAnimationClip clip,float start,float end,bool loop) {}
            public int frame;
            public void SetFrame(int value,bool play) { frame=value; }
        }
        static class Mathf { public static int Min(int left,int right) { return Math.Min(left,right); } }
        class Keeper {
            public bool IsTalking=false,IsInteractable;
            public Component aiAnimator=new Component(),behaviorSpeculator=new Component();
            public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
        }
        class RoomHandler { public bool IsSealed; }
        class Peer { public RoomHandler Room; }
        class BelloBinding {
            public RoomHandler Room=new RoomHandler();
            public int Id=1, PublishedHitCount=-1;
            public BelloShopState PublishedState;
            public bool TeleportCompleted;
            public float PublishAt;
            public Keeper Keeper=new Keeper();
            public bool PresentationOwned,TeleportApplied;
            public uint AppliedSequence;
            public BaseShopController Shop=new BaseShopController();
        }
        static BelloShopState ReadBelloState(BaseShopController shop) { return shop.State; }
        static readonly System.Reflection.FieldInfo belloStateField=typeof(BaseShopController).GetField("State"),
            belloHitCountField=typeof(BaseShopController).GetField("Hits"),belloEmptyField=typeof(BaseShopController).GetField("Empty");
        static readonly System.Reflection.MethodInfo belloStateSetter=typeof(BaseShopController).GetMethod("SetState"),
            belloLockItemsMethod=typeof(BaseShopController).GetMethod("LockItems");
        static readonly System.Reflection.FieldInfo belloPreventTeleportField =
            typeof(BaseShopController).GetField("PreventTeleportingPlayerAway");
        static class Time { public const float unscaledTime=1f; }
        const byte ProtocolRevision=255;
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted=true, IsClient=false;
        readonly System.Collections.Generic.Dictionary<int, Peer> remotePlayers =
            new System.Collections.Generic.Dictionary<int, Peer>();
        RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        BelloBinding host;
        BelloBinding BindBello(BaseShopController shop) { return shop == host.Shop ? host : null; }
        class ReactionState { public uint belloReactionSequence; }
        readonly ReactionState belloReactionTailState = new ReactionState();
        BelloReactionFrame received;
        bool BroadcastWorldPacket(byte[] packet) {
            return BelloReactionWire.TryReadReaction(packet, ProtocolRevision, out received);
        }
$prefix
$publish
$apply
        void CheckTeleport(string scenario, bool sealedDuringButton, bool sealedAtDeparture, bool expectEscape,
                           bool sameShop = false, bool nativePrevention = false) {
            Instance = this;
            host = new BelloBinding();
            var remoteRoom = sameShop ? host.Room : new RoomHandler();
            remotePlayers[2] = new Peer { Room = remoteRoom };
            host.Shop.State = BelloShopState.TeleportAway;
            host.Shop.PreventTeleportingPlayerAway = nativePrevention;
            host.Keeper.aiAnimator.ButtonPlaying = true;
            remoteRoom.IsSealed = sealedDuringButton;
            if (!BelloShopUpdatePrefix(host.Shop)) throw new Exception(scenario + ": host update blocked");
            PublishBelloReaction(host);

            // The native shop checks the flag when the button stops, then enters Gone.
            host.Keeper.aiAnimator.ButtonPlaying = false;
            remoteRoom.IsSealed = sealedAtDeparture;
            if (!BelloShopUpdatePrefix(host.Shop)) throw new Exception(scenario + ": departure blocked");
            host.Shop.State = BelloShopState.Gone;
            PublishBelloReaction(host);
            if (received == null || received.State != BelloShopState.Gone || !received.TeleportCompleted)
                throw new Exception(scenario + ": missing departure frame");

            var client = new BelloBinding();
            var player = GameManager.Instance.BestActivePlayer;
            player.CurrentRoom = client.Room;
            player.Escapes = 0;
            ApplyBelloReaction(client, received);
            bool expectPrevention = !expectEscape;
            if (host.Shop.PreventTeleportingPlayerAway != expectPrevention || received.PreventTeleport != expectPrevention
                || player.Escapes != (expectEscape ? 1 : 0))
                throw new Exception(scenario + ": hostPrevent=" + host.Shop.PreventTeleportingPlayerAway
                    + ", wirePrevent=" + received.PreventTeleport + ", clientEscapes=" + player.Escapes);
        }

        public void Run() {
            var binding=new BelloBinding();var players=GameManager.Instance.AllPlayers;
            var frame=new BelloReactionFrame { Shop=1, Clip="idle", HitCount=1, Interactable=true };
            for(uint seq=1;seq<=30;seq++) {
                frame.Sequence=seq;frame.Facing=seq;frame.AnimationFrame=(ushort)(seq%8);
                if(seq==11) { frame.State=BelloShopState.GunDrawn;frame.HitCount=2; }
                if(seq==21) { frame.State=BelloShopState.Hostile;frame.HitCount=3;frame.Interactable=false; }
                players[0].ForceRefreshInteractable=false;players[2].ForceRefreshInteractable=seq==13;
                ApplyBelloReaction(binding,frame);
                bool transition=seq==11 || seq==21;
                if(players[0].ForceRefreshInteractable!=transition || players[2].ForceRefreshInteractable!=(transition || seq==13))
                    throw new Exception("unexpected label refresh at "+seq);
                if(binding.AppliedSequence!=seq || binding.Shop.State!=frame.State || binding.Shop.Hits!=frame.HitCount
                    || binding.Keeper.spriteAnimator.frame!=frame.AnimationFrame || binding.Keeper.aiAnimator.FacingDirection!=seq
                    || binding.Keeper.IsInteractable!=frame.Interactable) throw new Exception("reaction lost at "+seq);
            }
            CheckTeleport("still sealed", sealedDuringButton: true, sealedAtDeparture: true, expectEscape: false);
            CheckTeleport("newly sealed", sealedDuringButton: false, sealedAtDeparture: true, expectEscape: false);
            CheckTeleport("same shop", sealedDuringButton: true, sealedAtDeparture: true, expectEscape: true, sameShop: true);
            CheckTeleport("native prevention", sealedDuringButton: false, sealedAtDeparture: false,
                          expectEscape: false, nativePrevention: true);
            CheckTeleport("cleared before departure", sealedDuringButton: true, sealedAtDeparture: false, expectEscape: true);
        }
    }
}
namespace HutongGames.PlayMaker.Actions {
    static class EndConversation { public static void ForceEndConversation(object keeper) {} }
}
}
"@
[BelloAllocationTest]::Run()
[Working.EtgMultiplayer.EtgMultiplayerPlugin]::new().Run()
'PASS'
