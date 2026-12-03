using System;
using System.Collections.Generic;
using UnityEngine;

public class Gun
{
    public int PickupObjectId;
    public ushort contentHashOverride;
    public bool failSample, failDescriptor;
    public Transform transform = new Transform(), barrelOffset;
    public tk2dBaseSprite sprite;
    public object CurrentOwner;
}

public class Projectile
{
    public int deaths;
    public Action onDeath;
    public void DieInAir(bool effects, bool actors, bool projectiles, bool early)
    { deaths++; if (onDeath != null) onDeath(); }
}

public static class SilencerInstance
{
    public static Projectile target;
    public static int calls;
    public static void DestroyBulletsInRange(Vector2 center, float radius, bool enemy, bool player,
        PlayerController user, bool reflects, float? previous, bool useCallback, Action<Projectile> callback)
    {
        calls++;
        if (useCallback && callback != null) callback(target);
        target.DieInAir(false, false, false, true);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PacketSize = 24, Magic = 0x47544d50;
        private const byte ProtocolRevision = 255, MsgWeaponDescriptor = 20;
        private const byte lifeOrbStateBits = 0;
        private const uint gunVfxOverrideAddress = 0;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private ushort localOperationId, localSecondaryOperationId;
        private byte lastLocalPhase, lastSecondaryPhase;
        private float localPhaseStartedAt, secondaryPhaseStartedAt;
        private ShotPulse primaryShot, secondaryShot;
        private struct ShotPulse
        {
            public byte Sample(Gun gun, byte phase, ref ushort operation, ushort previous) { return 0; }
        }
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly List<string> logs = new List<string>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private int contacts, primarySamples, secondarySamples, sendAttempts;
        private bool throwSend, rejectSend;
        private void QueueProjectileContact(uint id, bool early) { contacts++; }
        private void LogBoth(string text) { logs.Add(text); }
        private static int EffectiveGunPickupId(Gun gun) { return gun.PickupObjectId; }
        private static ushort ToWireGunId(int id) { return (ushort)id; }
        private uint LocalOriginBinding() { return 7; }
        private static ushort CollectionHash(tk2dSpriteCollectionData atlas)
        {
            if (atlas == null) return 0;
            if (atlas.spriteCollectionName == "atlasA") return 17;
            if (atlas.spriteCollectionName == "atlasB") return 29;
            return 17;
        }
        private static ushort GunContentHash(Gun gun, ushort id)
        {
            if (gun.failDescriptor) throw new InvalidOperationException("descriptor fault");
            return gun.contentHashOverride != 0 ? gun.contentHashOverride : id;
        }
        private static Color LocalFlatColor(tk2dBaseSprite sprite) { return new Color(); }
        private void WriteDeathPresentation(byte[] packet, PlayerController player) { }
        private byte GunStateFlags(Gun gun, PlayerController player, bool secondary = false)
        {
            if (secondary) secondarySamples++; else primarySamples++;
            if (gun.failSample) throw new InvalidOperationException("sample fault");
            return 0;
        }
        private static byte GunPhase(Gun gun, PlayerController player, bool secondary = false) { return PhaseIdle; }
        private static byte SlashPhase(byte phase, Gun gun) { return phase; }
        private static byte UpdateOperation(byte phase, Gun gun, ref ushort operation, ref byte last, ref float started) { return 0; }
        private byte DrainGunVfxEvents(Gun gun, byte phase) { return 0; }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            sendAttempts++;
            if (throwSend) throw new InvalidOperationException("transport fault");
            if (rejectSend) return false;
            sent.Add(packet);
            return true;
        }
        private static int checks;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new Exception("FAIL " + name);
        }
        private static EtgMultiplayerPlugin Fixture()
        {
            Time.unscaledTime = 10f;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController {
                gameObject = new GameObject("player"),
                CurrentGun = new Gun { PickupObjectId = 20 }, CurrentSecondaryGun = new Gun { PickupObjectId = 30 }
            }};
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }
        private static void Sampling()
        {
            foreach (bool primary in new[] { true, false })
            {
                EtgMultiplayerPlugin plugin = Fixture();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Gun broken = primary ? player.CurrentGun : player.CurrentSecondaryGun;
                ushort before = plugin.localEquipmentRevision;
                byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
                if (primary)
                {
                    plugin.WriteWeaponFooter(packet);
                    Check(plugin.sent.Count == 1 && packet[WeaponSecondaryOffset] == 1, "initial pair announced before primary fault");
                    plugin.primarySamples = 0;
                    plugin.secondarySamples = 0;
                    before = plugin.localEquipmentRevision;
                }
                broken.failSample = true;
                int expectedSent = plugin.sent.Count;
                plugin.WriteWeaponFooter(packet);
                Check(plugin.primarySamples == 1 && plugin.secondarySamples == 1, "both guns sampled independently");
                Check(plugin.localEquipmentRevision == before && plugin.sent.Count == expectedSent, "failed sample keeps equipment revision and descriptor");
                Check(primary ? BitConverter.ToUInt16(packet, WeaponFooterOffset + 1) == NoRemoteGun
                    && packet[WeaponSecondaryOffset] == 1
                    : BitConverter.ToUInt16(packet, WeaponFooterOffset + 1) == 20 && packet[WeaponSecondaryOffset] == 0,
                    "failed hand is empty and healthy hand survives");
                Check(plugin.logs.Count == 1, "sampling fault is logged");
                plugin.WriteWeaponFooter(packet);
                Check(plugin.logs.Count == 1, "sampling logs throttled");
                Time.unscaledTime += 2f;
                plugin.WriteWeaponFooter(packet);
                Check(plugin.logs.Count == 2, "sampling log reopens after limit");
                broken.failSample = false;
                plugin.WriteWeaponFooter(packet);
                Check(primary
                    ? plugin.localEquipmentRevision == before && packet[WeaponSecondaryOffset] == 1
                    : plugin.localEquipmentRevision == before + 1 && plugin.sent.Count == 1 && packet[WeaponSecondaryOffset] == 1,
                    "next healthy sample publishes both identities once");
            }
        }
        private static tk2dSpriteCollectionData MakeAtlas(string name, int clipCount)
        {
            tk2dSpriteDefinition[] defs = new tk2dSpriteDefinition[clipCount];
            for (int i = 0; i < clipCount; i++) defs[i] = new tk2dSpriteDefinition();
            return new tk2dSpriteCollectionData { spriteCollectionName = name, spriteDefinitions = defs };
        }
        private static void SecondarySwapDuringPrimaryFault()
        {
            // Pre-seed descriptor A, primary throws with unchanged A -> A stays present, then swaps A -> B -> suppressed, then recovery.
            EtgMultiplayerPlugin plugin = Fixture();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            tk2dSpriteCollectionData atlasA = MakeAtlas("atlasA", 3);
            tk2dSpriteCollectionData atlasB = MakeAtlas("atlasB", 4);
            player.CurrentGun.sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 1 };
            Gun secondaryA = player.CurrentSecondaryGun;
            secondaryA.sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 2 };
            byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
            plugin.WriteWeaponFooter(packet);
            Check(plugin.sent.Count == 1 && plugin.lastBuiltWeaponDescriptor != null
                && BitConverter.ToUInt16(plugin.lastBuiltWeaponDescriptor, 40) == 30
                && packet[WeaponSecondaryOffset] == 1, "descriptor A seeded");

            ushort rev = plugin.localEquipmentRevision;
            player.CurrentGun.failSample = true;
            secondaryA.sprite.spriteId = 5;
            plugin.WriteWeaponFooter(packet);
            Check(BitConverter.ToUInt16(packet, WeaponFooterOffset + 1) == NoRemoteGun
                && packet[WeaponSecondaryOffset] == 1
                && BitConverter.ToUInt16(packet, WeaponSecondaryOffset + 1) == 5
                && plugin.localEquipmentRevision == rev && plugin.sent.Count == 1,
                "unchanged secondary A survives primary fault across sprite animation");

            Gun secondaryB = new Gun
            {
                PickupObjectId = 31,
                sprite = new tk2dBaseSprite { Collection = atlasB, spriteId = 7 }
            };
            secondaryB.transform.position = new Vector3(1.5f, -0.5f, 0f);
            player.CurrentSecondaryGun = secondaryB;
            plugin.WriteWeaponFooter(packet);
            Check(BitConverter.ToUInt16(packet, WeaponFooterOffset + 1) == NoRemoteGun
                && packet[WeaponSecondaryOffset] == 0,
                "swapped secondary suppressed during primary fault");
            bool secondaryBytesZero = true;
            for (int i = WeaponSecondaryOffset; i < WeaponSecondaryOffset + WeaponSecondaryBlockSize; i++)
                if (packet[i] != 0) secondaryBytesZero = false;
            Check(secondaryBytesZero && plugin.localEquipmentRevision == rev && plugin.sent.Count == 1
                && BitConverter.ToUInt16(plugin.lastBuiltWeaponDescriptor, 40) == 30,
                "swapped secondary block cleared and descriptor A retained");

            // Same gun id (30) but mutated atlas/content/clips must also be suppressed on primary fault.
            player.CurrentSecondaryGun = new Gun
            {
                PickupObjectId = 30,
                contentHashOverride = 99,
                sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 2 }
            };
            plugin.WriteWeaponFooter(packet);
            Check(packet[WeaponSecondaryOffset] == 0, "secondary identity mismatch suppressed on primary fault");

            // Swap back to B and recover primary: descriptor B is published and secondary block resumes.
            player.CurrentSecondaryGun = secondaryB;
            player.CurrentGun.failSample = false;
            plugin.WriteWeaponFooter(packet);
            Check(plugin.localEquipmentRevision == rev + 1 && plugin.sent.Count == 2
                && BitConverter.ToUInt16(packet, WeaponFooterOffset + 1) == 20
                && packet[WeaponSecondaryOffset] == 1
                && BitConverter.ToUInt16(packet, WeaponSecondaryOffset + 1) == 7
                && BitConverter.ToUInt16(plugin.lastBuiltWeaponDescriptor, 40) == 31,
                "recovery publishes swapped secondary descriptor B");

            // If descriptor announcement for swap B -> C failed, a subsequent primary fault must suppress C.
            plugin.rejectSend = true;
            Gun secondaryC = new Gun
            {
                PickupObjectId = 32,
                sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 6 }
            };
            player.CurrentSecondaryGun = secondaryC;
            plugin.WriteWeaponFooter(packet);
            Check(BitConverter.ToUInt16(plugin.lastBuiltWeaponDescriptor, 40) == 31,
                "rejected descriptor retains previous announced B");
            plugin.rejectSend = false;
            player.CurrentGun.failSample = true;
            plugin.WriteWeaponFooter(packet);
            Check(packet[WeaponSecondaryOffset] == 0,
                "uncommitted swap C suppressed on primary fault");

            // Cold start without any announced descriptor: primary fault must suppress unannounced secondary.
            EtgMultiplayerPlugin cold = Fixture();
            PlayerController coldPlayer = GameManager.Instance.PrimaryPlayer;
            coldPlayer.CurrentGun.failSample = true;
            byte[] coldPacket = new byte[WeaponFooterOffset + WeaponFooterSize];
            cold.WriteWeaponFooter(coldPacket);
            Check(coldPacket[WeaponSecondaryOffset] == 0, "unannounced secondary suppressed on primary fault");
            coldPlayer.CurrentGun.failSample = false;
            cold.WriteWeaponFooter(coldPacket);
            Check(cold.sent.Count == 1 && coldPacket[WeaponSecondaryOffset] == 1, "cold start recovery publishes pair");
        }
        private static void WarmFooterNoAllocations()
        {
            Func<long> allocatedBytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            EtgMultiplayerPlugin plugin = Fixture();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            tk2dSpriteCollectionData atlasA = MakeAtlas("atlasA", 3);
            player.sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 0 };
            player.CurrentGun.sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 1 };
            player.CurrentSecondaryGun.sprite = new tk2dBaseSprite { Collection = atlasA, spriteId = 2 };
            byte[] packet = new byte[WeaponFooterOffset + WeaponFooterSize];
            plugin.WriteWeaponFooter(packet);
            Check(plugin.sent.Count == 1, "warm allocation seed sent descriptor once");
            for (int i = 0; i < 512; i++) plugin.WriteWeaponFooter(packet);
            long before = allocatedBytes();
            for (int i = 0; i < 4096; i++) plugin.WriteWeaponFooter(packet);
            long dualAllocated = allocatedBytes() - before;
            Check(dualAllocated == 0 && plugin.sent.Count == 1,
                "warm no-resend dual weapon footer allocates zero bytes");

            player.CurrentSecondaryGun = null;
            plugin.WriteWeaponFooter(packet);
            Check(plugin.sent.Count == 2 && packet[WeaponSecondaryOffset] == 0,
                "warm single-gun transition sent descriptor");
            for (int i = 0; i < 512; i++) plugin.WriteWeaponFooter(packet);
            before = allocatedBytes();
            for (int i = 0; i < 4096; i++) plugin.WriteWeaponFooter(packet);
            long singleAllocated = allocatedBytes() - before;
            Check(singleAllocated == 0 && plugin.sent.Count == 2,
                "warm no-resend single weapon footer allocates zero bytes");
        }
        private static void Descriptors()
        {
            foreach (string fault in new[] { "primary", "secondary", "throw", "reject" })
            {
                EtgMultiplayerPlugin plugin = Fixture();
                plugin.SendWeaponDescriptor();
                ushort before = plugin.localEquipmentRevision;
                byte[] descriptor = plugin.lastBuiltWeaponDescriptor;
                GameManager.Instance.PrimaryPlayer.characterIdentity++;
                GameManager.Instance.PrimaryPlayer.CurrentGun.failDescriptor = fault == "primary";
                GameManager.Instance.PrimaryPlayer.CurrentSecondaryGun.failDescriptor = fault == "secondary";
                plugin.throwSend = fault == "throw"; plugin.rejectSend = fault == "reject";
                plugin.SendWeaponDescriptor();
                Check(plugin.localEquipmentRevision == before && ReferenceEquals(descriptor, plugin.lastBuiltWeaponDescriptor)
                    && plugin.sent.Count == 1, "descriptor failure does not commit identity");
                Check(plugin.descriptorResendAt == 10.25f && plugin.logs.Count == 1, "descriptor failure schedules quarter second retry and logs");
                plugin.SendWeaponDescriptor();
                Check(plugin.logs.Count == 1, "descriptor failure logs throttled");
                plugin.throwSend = plugin.rejectSend = false;
                GameManager.Instance.PrimaryPlayer.CurrentGun.failDescriptor = false;
                GameManager.Instance.PrimaryPlayer.CurrentSecondaryGun.failDescriptor = false;
                Time.unscaledTime = plugin.descriptorResendAt;
                plugin.SendWeaponDescriptor();
                Check(plugin.sent.Count == 2 && plugin.localEquipmentRevision == before + 1
                    && plugin.descriptorResendAt == 12.25f, "successful descriptor retry commits and resumes two seconds");
            }
            EtgMultiplayerPlugin periodic = Fixture();
            byte[] footer = new byte[WeaponFooterOffset + WeaponFooterSize];
            periodic.WriteWeaponFooter(footer);
            periodic.rejectSend = true;
            Time.unscaledTime = 12f;
            periodic.WriteWeaponFooter(footer);
            int attempts = periodic.sendAttempts;
            Time.unscaledTime = 12.24f;
            periodic.WriteWeaponFooter(footer);
            Check(periodic.sendAttempts == attempts, "footer does not retry before quarter second");
            periodic.rejectSend = false;
            Time.unscaledTime = 12.25f;
            periodic.WriteWeaponFooter(footer);
            Check(periodic.sendAttempts == attempts + 1 && periodic.sent.Count == 2, "footer retries at quarter second");
        }
        private static void Melee()
        {
            foreach (bool started in new[] { false, true })
                foreach (bool client in new[] { false, true })
                    foreach (bool reload in new[] { false, true })
                    {
                        EtgMultiplayerPlugin plugin = Fixture();
                        plugin.sessionStarted = started; plugin.IsClient = client;
                        Projectile projectile = new Projectile();
                        plugin.remoteProjectileIds.Add(projectile, 42);
                        projectile.onDeath = delegate { plugin.remoteProjectileIds.Remove(projectile); };
                        int callbacks = 0;
                        if (reload)
                        {
                            SilencerInstance.target = projectile;
                            Gun gun = GameManager.Instance.PrimaryPlayer.CurrentGun;
                            gun.CurrentOwner = GameManager.Instance.PrimaryPlayer;
                            MeleeReloadBlank(Vector2.zero, 2f, true, false, GameManager.Instance.PrimaryPlayer,
                                false, null, true, delegate { callbacks++; }, gun);
                        }
                        else MeleeBlankProjectile(projectile, false, false, false, true);
                        Check(projectile.deaths == 1 && callbacks == (reload ? 1 : 0), "native blank and callback preserved");
                        Check(plugin.contacts == (started && client ? 1 : 0), "melee contacts require active client session");
                    }
        }
        public static int Main()
        {
            try { Sampling(); Descriptors(); SecondarySwapDuringPrimaryFault(); WarmFooterNoAllocations(); Melee(); Console.WriteLine("H4_WEAPONS PASS checks=" + checks); return 0; }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
