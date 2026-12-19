#requires -Version 7.0
# Client-side Bello reaction replay, without Unity or a running session.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$source = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerBelloReaction.cs')
$apply = [regex]::Match($source, '(?ms)^        private void ApplyBelloReaction\(.*?^        \}').Value
if (!$apply) { throw 'Missing ApplyBelloReaction' }
$wire = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerBelloReactionWire.cs')
$code = @"
$wire
namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 0x89ABCDEF; }
    public class ShopLabelTests
    {
        class PlayerController
        {
            public object CurrentRoom = new object(), gameObject = new object();
            public bool ForceRefreshInteractable;
            public enum EscapeSealedRoomStyle { TELEPORTER }
            public void EscapeRoom(EscapeSealedRoomStyle style, bool force) {}
        }
        class GameManager
        {
            public static GameManager Instance = new GameManager();
            public PlayerController[] AllPlayers = { new PlayerController(), null };
            public PlayerController BestActivePlayer { get { return AllPlayers[0]; } }
        }
        static class AkSoundEngine { public static void PostEvent(string name, object target) {} }
        class Component
        {
            public bool enabled;
            public float FacingDirection;
            public void SendEvent(string name) {}
            public void SetActive(bool active) {}
            public void InterruptAndDisable() {}
        }
        class BaseShopController
        {
            public BelloShopState State;
            public void SetState(BelloShopState state) { State = state; }
            public int Hits = 0;
            public static bool Empty = false;
            public Component shopkeepFSM = new Component(), cat = new Component();
            public void LockItems() {}
        }
        class tk2dSpriteAnimationClip { public int[] frames = new int[8]; }
        class tk2dSpriteAnimator : Component
        {
            public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
            public tk2dSpriteAnimationClip GetClipByName(string name) { return CurrentClip; }
            public void Play(tk2dSpriteAnimationClip clip, float a, float b, bool c) {}
            public int frame;
            public void SetFrame(int value, bool play) { frame = value; }
        }
        static class Mathf { public static int Min(int a, int b) { return Math.Min(a,b); } }
        class Keeper
        {
            public bool IsTalking = false, IsInteractable;
            public Component aiAnimator = new Component(), behaviorSpeculator = new Component();
            public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
        }
        class BelloBinding
        {
            public object Room = new object();
            public Keeper Keeper = new Keeper();
            public bool PresentationOwned, TeleportApplied;
            public uint AppliedSequence;
            public BaseShopController Shop = new BaseShopController();
        }
        static BelloShopState ReadBelloState(BaseShopController shop) { return shop.State; }
        static readonly System.Reflection.FieldInfo belloStateField = typeof(BaseShopController).GetField("State"),
            belloHitCountField = typeof(BaseShopController).GetField("Hits"),
            belloEmptyField = typeof(BaseShopController).GetField("Empty");
        static readonly System.Reflection.MethodInfo belloStateSetter = typeof(BaseShopController).GetMethod("SetState"),
            belloLockItemsMethod = typeof(BaseShopController).GetMethod("LockItems");
$apply
        public void Run()
        {
            var binding = new BelloBinding();
            var player = GameManager.Instance.BestActivePlayer;
            var frame = new BelloReactionFrame { Shop = 1, Clip = "idle", HitCount = 1, Interactable = true };
            int refreshes = 0;
            for (uint i = 1; i <= 30; ++i)
            {
                frame.Sequence = i;
                frame.Facing = i;
                frame.AnimationFrame = (ushort)(i % 8);
                if (i == 11) { frame.State = BelloShopState.GunDrawn; frame.HitCount = 2; }
                if (i == 21) { frame.State = BelloShopState.Hostile; frame.HitCount = 3; frame.Interactable = false; }
                player.ForceRefreshInteractable = false;
                ApplyBelloReaction(binding, frame);
                if (player.ForceRefreshInteractable) refreshes++;
                if (binding.AppliedSequence != i || binding.Keeper.spriteAnimator.frame != frame.AnimationFrame
                    || binding.Keeper.aiAnimator.FacingDirection != i || binding.Shop.State != frame.State
                    || binding.Keeper.IsInteractable != frame.Interactable || binding.Shop.Hits != frame.HitCount)
                    throw new Exception("Reaction skipped at " + i);
                if ((i == 11 || i == 21) && !player.ForceRefreshInteractable)
                    throw new Exception("Missing price or lock refresh at " + i);
            }
            if (refreshes != 2) throw new Exception("Expected 2 refreshes in 30 packets, got " + refreshes);
            player.ForceRefreshInteractable = true;
            ApplyBelloReaction(binding, frame);
            if (!player.ForceRefreshInteractable) throw new Exception("Cleared pending native refresh");
            Console.WriteLine("PASS Bello label: 30 frames, 2 transitions, 2 refreshes");
        }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    static class EndConversation { public static void ForceEndConversation(object keeper) {} }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
[EtgMultiplayer.ShopLabelTests]::new().Run()
