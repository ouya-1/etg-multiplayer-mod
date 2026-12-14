using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ChallengeFriendlyFireWire
    {
        internal const byte Message = 0xEF;
        internal const byte Arm = 1;
        internal const byte Claim = 2;
        internal const byte Blank = 3;
        internal const byte Hit = 4;
        internal const byte Stop = 5;
        internal const byte HitAck = 6;
        internal const byte StopAck = 7;
        internal const int Size = 108;
        internal const byte BlackBullet = 1;
        internal const byte IgnoreDamageCaps = 2;
        internal const byte Survive = 4;
        internal const byte KnownFlags = BlackBullet | IgnoreDamageCaps | Survive;
        internal const byte SpeedEffect = 1;
        internal const byte DirectFire = 2;
        internal const byte FireBullets = 4;

        internal struct ShotData
        {
            internal ushort Template;
            internal byte Module;
            internal byte Variant;
            internal byte Kind;
            internal byte Effects;
            internal byte FireSource;
            internal byte Flip;
            internal float Force;
            internal float VelocityX;
            internal float VelocityY;
            internal float KnockbackX;
            internal float KnockbackY;
            internal float Angle;
            internal float SpeedChance;
            internal float FireChance;
            internal float MotionX;
            internal float MotionY;
            internal string FireGoop;
        }

        internal struct Event
        {
            internal byte OwnerSlot;
            internal byte Kind;
            internal int Room;
            internal uint Generation;
            internal uint ShotId;
            internal float Damage;
            internal byte VictimSlot;
            internal byte Flags;
            internal byte DamageTypes;
            internal uint HitIndex;
            internal ShotData Source;
            internal float ContactX;
            internal float ContactY;
            internal float ShotX;
            internal float ShotY;
            internal float ShotZ;
            internal float CenterX;
            internal float CenterY;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint UInt32;
            [FieldOffset(0)] internal int Int32;
            [FieldOffset(0)] internal ushort UInt16;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;

            internal void Write4(byte[] packet, int offset)
            {
                packet[offset] = B0;
                packet[offset + 1] = B1;
                packet[offset + 2] = B2;
                packet[offset + 3] = B3;
            }
        }

        internal static byte[] Build(uint magic, byte revision, Event value)
        {
            byte[] goop = Encoding.UTF8.GetBytes(value.Source.FireGoop ?? string.Empty);
            byte[] packet = new byte[Size + goop.Length];
            new NativeBytes { UInt32 = magic }.Write4(packet, 0);
            packet[4] = Message;
            packet[5] = value.OwnerSlot;
            packet[6] = value.Kind;
            packet[7] = revision;
            new NativeBytes { Int32 = value.Room }.Write4(packet, 8);
            new NativeBytes { UInt32 = value.Generation }.Write4(packet, 12);
            new NativeBytes { UInt32 = value.ShotId }.Write4(packet, 16);
            new NativeBytes { Single = value.Damage }.Write4(packet, 20);
            packet[24] = value.VictimSlot;
            packet[25] = value.Flags;
            packet[26] = value.DamageTypes;
            new NativeBytes { UInt32 = value.HitIndex }.Write4(packet, 27);
            packet[31] = value.Source.Effects;
            NativeBytes template = new NativeBytes { UInt16 = value.Source.Template };
            packet[32] = template.B0;
            packet[33] = template.B1;
            packet[34] = value.Source.Module;
            packet[35] = value.Source.Variant;
            packet[36] = value.Source.Kind;
            packet[37] = value.Source.FireSource;
            packet[38] = value.Source.Flip;
            packet[39] = (byte)goop.Length;
            new NativeBytes { Single = value.Source.Force }.Write4(packet, 40);
            new NativeBytes { Single = value.Source.VelocityX }.Write4(packet, 44);
            new NativeBytes { Single = value.Source.VelocityY }.Write4(packet, 48);
            new NativeBytes { Single = value.Source.KnockbackX }.Write4(packet, 52);
            new NativeBytes { Single = value.Source.KnockbackY }.Write4(packet, 56);
            new NativeBytes { Single = value.Source.Angle }.Write4(packet, 60);
            new NativeBytes { Single = value.Source.SpeedChance }.Write4(packet, 64);
            new NativeBytes { Single = value.Source.FireChance }.Write4(packet, 68);
            new NativeBytes { Single = value.ContactX }.Write4(packet, 72);
            new NativeBytes { Single = value.ContactY }.Write4(packet, 76);
            new NativeBytes { Single = value.ShotX }.Write4(packet, 80);
            new NativeBytes { Single = value.ShotY }.Write4(packet, 84);
            new NativeBytes { Single = value.ShotZ }.Write4(packet, 88);
            new NativeBytes { Single = value.Source.MotionX }.Write4(packet, 92);
            new NativeBytes { Single = value.Source.MotionY }.Write4(packet, 96);
            new NativeBytes { Single = value.CenterX }.Write4(packet, 100);
            new NativeBytes { Single = value.CenterY }.Write4(packet, 104);
            Array.Copy(goop, 0, packet, Size, goop.Length);
            return packet;
        }

        internal static bool IsComplete(byte[] packet, uint magic, byte revision)
        {
            return IsCompleteSlice(new PacketSlice(packet), magic, revision);
        }

        internal static bool IsCompleteSlice(PacketSlice packet, uint magic, byte revision)
        {
            return packet.Length >= Size && packet.Length == Size + packet[39]
                && packet.ReadUInt32(0) == magic
                && packet[4] == Message && packet[7] == revision;
        }

        internal static bool TryRead(byte[] packet, out Event value)
        {
            value = new Event();
            if (packet[6] < Arm || packet[6] > StopAck
                || packet[5] > 3 || packet[24] > 3
                || (packet[25] & ~KnownFlags) != 0
                || (packet[31] & ~(SpeedEffect | DirectFire | FireBullets)) != 0
                || packet[36] > 2 || packet[37] > 2 || packet[38] > 3) return false;
            float damage = BitConverter.ToSingle(packet, 20);
            bool zeroDamage = packet[6] == Claim || packet[6] == Blank || packet[6] == Stop
                || packet[6] == HitAck || packet[6] == StopAck;
            if (BitConverter.ToUInt32(packet, 12) == 0
                || BitConverter.ToUInt32(packet, 16) == 0
                || float.IsNaN(damage) || float.IsInfinity(damage)
                || (zeroDamage ? damage != 0f : damage <= 0f || damage > 1000000f))
                return false;
            if (!zeroDamage && packet[36] == 0) return false;
            for (int offset = 40; offset < Size; offset += 4)
            {
                float number = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(number) || float.IsInfinity(number)) return false;
            }
            value.OwnerSlot = packet[5];
            value.Kind = packet[6];
            value.Room = BitConverter.ToInt32(packet, 8);
            value.Generation = BitConverter.ToUInt32(packet, 12);
            value.ShotId = BitConverter.ToUInt32(packet, 16);
            value.Damage = damage;
            value.VictimSlot = packet[24];
            value.Flags = packet[25];
            value.DamageTypes = packet[26];
            value.HitIndex = BitConverter.ToUInt32(packet, 27);
            value.Source = new ShotData
            {
                Template = BitConverter.ToUInt16(packet, 32), Module = packet[34], Variant = packet[35],
                Kind = packet[36], Effects = packet[31], FireSource = packet[37], Flip = packet[38],
                Force = BitConverter.ToSingle(packet, 40),
                VelocityX = BitConverter.ToSingle(packet, 44), VelocityY = BitConverter.ToSingle(packet, 48),
                KnockbackX = BitConverter.ToSingle(packet, 52), KnockbackY = BitConverter.ToSingle(packet, 56),
                Angle = BitConverter.ToSingle(packet, 60), SpeedChance = BitConverter.ToSingle(packet, 64),
                FireChance = BitConverter.ToSingle(packet, 68),
                MotionX = BitConverter.ToSingle(packet, 92), MotionY = BitConverter.ToSingle(packet, 96),
                FireGoop = Encoding.UTF8.GetString(packet, Size, packet[39])
            };
            value.ContactX = BitConverter.ToSingle(packet, 72);
            value.ContactY = BitConverter.ToSingle(packet, 76);
            value.ShotX = BitConverter.ToSingle(packet, 80);
            value.ShotY = BitConverter.ToSingle(packet, 84);
            value.ShotZ = BitConverter.ToSingle(packet, 88);
            value.CenterX = BitConverter.ToSingle(packet, 100);
            value.CenterY = BitConverter.ToSingle(packet, 104);
            return true;
        }
    }

    internal static class ChallengeFriendlyFireRules
    {
        internal static float PlayerHitDamage(float modifiedDamage, bool hasPierced, int healthHaversHit,
            float[] pierceScaling)
        {
            if (!hasPierced || healthHaversHit <= 0) return modifiedDamage;
            int index = healthHaversHit - 1;
            if (index >= pierceScaling.Length) index = pierceScaling.Length - 1;
            return modifiedDamage * pierceScaling[index];
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChallengeFriendlyFireArmedShot
        {
            public int OwnerSlot;
            public uint ShotId;
            public int RoomKey;
            public uint Generation;
            public float Damage;
            public float BaseDamage;
            public int NativeHitCount;
            public int RemainingPierces;
            public byte Flags;
            public byte DamageTypes;
            public uint HitIndex;
            public bool ClaimSent;
            public bool BlankSent;
            public bool HitPending;
            public bool VisualEnded;
            public PlayerShotOwnerLease VisualOwner;
            public float VisualFirstSeen;
            public bool VictimConsumed;
            public float NextArmAt;
            public Projectile SourceProjectile;
            public GameActorFireEffect FireEffect;
            public ChallengeFriendlyFireWire.ShotData Source;
            public Vector2 Contact;
            public Vector3 HitPosition;
            public Vector2 HitCenter;
            public List<PixelCollider> ContactColliders;
            public readonly Queue<ChallengeFriendlyFireWire.Event> PendingVictims =
                new Queue<ChallengeFriendlyFireWire.Event>();
            public byte ClaimedVictims;
        }

        private sealed class ChallengeFriendlyFireHitResult
        {
            public ChallengeFriendlyFireWire.Event Value;
            public bool LocalDamageApplied;
            public bool LocalShotAdvanced;
            public bool ImpactPlayed;
        }

        private sealed class ChallengeFriendlyFireShotResult
        {
            public bool Stopped;
            public bool LocalShotStopped;
            public readonly Dictionary<uint, ChallengeFriendlyFireHitResult> Hits =
                new Dictionary<uint, ChallengeFriendlyFireHitResult>();
        }

        private sealed class ChallengeFriendlyFireRequest
        {
            public ChallengeFriendlyFireWire.Event Value;
            public float NextSend;
        }

        private sealed class ChallengeFriendlyFireDelivery
        {
            public ChallengeFriendlyFireWire.Event Value;
            public float NextSend;
            public readonly Dictionary<PeerHandle, uint> Recipients = new Dictionary<PeerHandle, uint>();
        }

        private const float ChallengeFriendlyFireRetry = 0.35f;
        private const float ChallengeFriendlyFireArmReplay = 0.25f;
        private static readonly FieldInfo ChallengeFriendlyFirePiercedField =
            typeof(Projectile).GetField("m_hasPierced", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChallengeFriendlyFireHitCountField =
            typeof(Projectile).GetField("m_healthHaverHitCount", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChallengeFriendlyFireImpactedField =
            typeof(Projectile).GetField("m_hasImpactedEnemy", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo ChallengeFriendlyFireDeathMethod =
            AccessTools.Method(typeof(Projectile), "HandleNormalProjectileDeath");
        private readonly Dictionary<ulong, ChallengeFriendlyFireArmedShot> challengeFriendlyFireArmed =
            new Dictionary<ulong, ChallengeFriendlyFireArmedShot>();
        private readonly Dictionary<ulong, ChallengeFriendlyFireShotResult> challengeFriendlyFireResults =
            new Dictionary<ulong, ChallengeFriendlyFireShotResult>();
        private readonly List<ChallengeFriendlyFireRequest> challengeFriendlyFireRequests =
            new List<ChallengeFriendlyFireRequest>();
        private readonly List<ChallengeFriendlyFireDelivery> challengeFriendlyFireDeliveries =
            new List<ChallengeFriendlyFireDelivery>();
        private readonly List<PeerHandle> challengeFriendlyFireDepartedRecipients = new List<PeerHandle>();
        private readonly List<ulong> challengeFriendlyFireTickKeys = new List<ulong>();
        private readonly List<ChallengeFriendlyFireArmedShot> challengeFriendlyFireBlankCapture =
            new List<ChallengeFriendlyFireArmedShot>();

        public static void InstallRoomChallengeFriendlyFireHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(FriendlyFireChallengeModifier), "OnFirstBounce"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                    "ChallengeFriendlyFireFirstBouncePostfix")));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "DestroyBulletsInRange"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                    "ChallengeFriendlyFireBlankPrefix")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                    "ChallengeFriendlyFireBlankPostfix")));
        }

        public static void ChallengeFriendlyFireFirstBouncePostfix(FriendlyFireChallengeModifier __instance,
            BounceProjModifier mod, SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || mod == null
                || (otherRigidbody != null && otherRigidbody.minorBreakable != null)) return;
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            ChallengeBinding binding;
            if (group == null || !group.LocalActive
                || !plugin.challengeModifierBindings.TryGetValue(__instance, out binding)) return;
            Projectile projectile = mod.GetComponent<Projectile>();
            PlayerController owner = projectile != null ? projectile.Owner as PlayerController : null;
            if (owner == null || Array.IndexOf(binding.Subscribers, owner) < 0) return;
            PlayerShot shot;
            if (!plugin.localPlayerShots.TryGetValue(projectile, out shot)
                || shot == null || shot.frame == null || shot.ownerLease == null
                || shot.frame.kind == CompatShotShell.Kind) return;
            int slot = plugin.IsClient ? plugin.mySlot : 0;
            if (shot.ownerLease.slot != slot) return;
            bool hasPierced = (bool)ChallengeFriendlyFirePiercedField.GetValue(projectile);
            float damage = ChallengeFriendlyFireRules.PlayerHitDamage(projectile.ModifiedDamage,
                hasPierced, projectile.NumberHealthHaversHit, GameManager.Instance.PierceDamageScaling);
            if (!(damage > 0f)) return;
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = (byte)slot,
                Kind = ChallengeFriendlyFireWire.Arm,
                Room = NetworkRoomKey(group.Room.area.basePosition),
                Generation = group.Generation,
                ShotId = shot.frame.id,
                Damage = damage,
                Flags = ChallengeFriendlyFireProjectileFlags(projectile),
                DamageTypes = (byte)projectile.damageTypes
            };
            value.Source.Template = shot.frame.template;
            value.Source.Module = shot.frame.module;
            value.Source.Variant = shot.frame.variant;
            value.Source.Kind = shot.frame.kind;
            ChallengeFriendlyFireArmedShot armed = plugin.ChallengeFriendlyFireRemember(value);
            if (armed == null) return;
            armed.SourceProjectile = projectile;
            plugin.ChallengeFriendlyFireSendArm(armed);
        }

        public static void ChallengeFriendlyFireBlankPrefix(Vector2 centerPoint, float radius,
            bool destroysEnemyBullets, bool destroysPlayerBullets = false, bool reflectsBullets = false)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.challengeFriendlyFireBlankCapture.Clear();
            if (plugin == null || !plugin.sessionStarted || !destroysEnemyBullets
                || reflectsBullets && !destroysPlayerBullets) return;
            float radiusSquared = radius * radius;
            foreach (ChallengeFriendlyFireArmedShot armed in plugin.challengeFriendlyFireArmed.Values)
            {
                if (armed.SourceProjectile != null
                    && plugin.localPlayerShots.ContainsKey(armed.SourceProjectile))
                {
                    Projectile projectile = armed.SourceProjectile;
                    if (projectile.sprite != null && !projectile.ImmuneToBlanks
                        && projectile.ForcePlayerBlankable
                        && (projectile.sprite.WorldCenter - centerPoint).sqrMagnitude <= radiusSquared)
                        plugin.challengeFriendlyFireBlankCapture.Add(armed);
                    continue;
                }
                PlayerShot shot;
                if (plugin.teammateShots.TryGetValue(PlayerShotKey(armed.OwnerSlot, armed.ShotId), out shot)
                    && plugin.ChallengeFriendlyFireGroup(armed.RoomKey, armed.Generation) != null
                    && plugin.ChallengeFriendlyFireVisualCurrent(armed, shot) && shot.visual != null
                    && (shot.visual.WorldCenter - centerPoint).sqrMagnitude <= radiusSquared)
                    plugin.challengeFriendlyFireBlankCapture.Add(armed);
            }
        }

        public static void ChallengeFriendlyFireBlankPostfix(Vector2 centerPoint, float radius,
            bool destroysEnemyBullets)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            for (int index = 0; index < plugin.challengeFriendlyFireBlankCapture.Count; index++)
            {
                ChallengeFriendlyFireArmedShot armed = plugin.challengeFriendlyFireBlankCapture[index];
                if (armed.BlankSent) continue;
                armed.BlankSent = true;
                if (plugin.IsClient)
                    plugin.SendChallengeFriendlyFireRequest(armed, ChallengeFriendlyFireWire.Blank);
                else plugin.ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Stop, 0);
            }
            plugin.challengeFriendlyFireBlankCapture.Clear();
        }

        private ChallengeRoomGroup ChallengeFriendlyFireGroup(int roomKey, uint generation)
        {
            ChallengeRoomGroup group;
            return challengeRoomGroups.TryGetValue(roomKey, out group)
                && !group.ForceStopped && group.Generation == generation ? group : null;
        }

        private bool ChallengeFriendlyFireLocalPlayerEligible(PlayerController player, ChallengeRoomGroup group)
        {
            return player != null && group != null && group.LocalActive
                && IsLivingLocalRoomOccupant(player) && player.CurrentRoom == group.Room
                && !player.IsEthereal && player.healthHaver.IsVulnerable
                && (player.spriteAnimator == null || !player.spriteAnimator.QueryInvulnerabilityFrame());
        }

        private ChallengeFriendlyFireArmedShot ChallengeFriendlyFireRemember(
            ChallengeFriendlyFireWire.Event value)
        {
            ulong key = PlayerShotKey(value.OwnerSlot, value.ShotId);
            ChallengeFriendlyFireShotResult result;
            if (challengeFriendlyFireResults.TryGetValue(key, out result) && result.Stopped) return null;
            ChallengeFriendlyFireArmedShot armed;
            if (challengeFriendlyFireArmed.TryGetValue(key, out armed))
            {
                if (value.HitIndex < armed.HitIndex || value.Room != armed.RoomKey
                    || value.Generation != armed.Generation || value.Source.Template != armed.Source.Template
                    || value.Source.Module != armed.Source.Module || value.Source.Variant != armed.Source.Variant
                    || value.Source.Kind != armed.Source.Kind
                    || (armed.VisualOwner != null && !PlayerShotOwnerCurrent(armed.VisualOwner))) return null;
                if (value.HitIndex > armed.HitIndex)
                {
                    // The preceding victim can advance HitIndex while our own
                    // claim is still queued on the host or awaiting its reply.
                    armed.HitIndex = value.HitIndex;
                    armed.HitPending = false;
                }
                armed.Damage = value.Damage;
                armed.Flags = value.Flags;
                armed.DamageTypes = value.DamageTypes;
                armed.Source = value.Source;
                return armed;
            }
            armed = new ChallengeFriendlyFireArmedShot
            {
                OwnerSlot = value.OwnerSlot,
                ShotId = value.ShotId,
                RoomKey = value.Room,
                Generation = value.Generation,
                Damage = value.Damage,
                Flags = value.Flags,
                DamageTypes = value.DamageTypes,
                HitIndex = value.HitIndex,
                Source = value.Source,
                NextArmAt = Time.unscaledTime + ChallengeFriendlyFireArmReplay
            };
            PlayerShot visual;
            SlotEndedShots.Timeout hidden;
            if (teammateShots.TryGetValue(key, out visual))
            {
                armed.VisualOwner = visual.ownerLease;
                armed.VisualFirstSeen = visual.firstSeen;
            }
            else if (endedTeammateShotsBySlot[value.OwnerSlot].silent.TryGetValue(value.ShotId, out hidden)
                && !hidden.undrawn)
            {
                playerShotOwners.TryGetValue(value.OwnerSlot, out armed.VisualOwner);
                armed.VisualFirstSeen = hidden.firstSeen;
            }
            challengeFriendlyFireArmed.Add(key, armed);
            return armed;
        }

        private static byte ChallengeFriendlyFireProjectileFlags(Projectile projectile)
        {
            byte flags = (byte)((projectile.IsBlackBullet ? ChallengeFriendlyFireWire.BlackBullet : 0)
                | (projectile.ignoreDamageCaps ? ChallengeFriendlyFireWire.IgnoreDamageCaps : 0));
            PierceProjModifier pierce = projectile.GetComponent<PierceProjModifier>();
            if (projectile.BulletScriptSettings.surviveRigidbodyCollisions
                || pierce != null && !pierce.preventPenetrationOfActors
                    && (pierce.BeastModeLevel == PierceProjModifier.BeastModeStatus.BEAST_MODE_LEVEL_ONE
                        || pierce.penetration > 0))
                flags |= ChallengeFriendlyFireWire.Survive;
            return flags;
        }

        private readonly Dictionary<GameActorFireEffect, GoopDefinition> friendlyFireGoops =
            new Dictionary<GameActorFireEffect, GoopDefinition>();
        private float friendlyFireGoopScanAt;
        private readonly Dictionary<GameActorFireEffect, float> friendlyFireUnresolved = new Dictionary<GameActorFireEffect, float>();
        private readonly Queue<GameActorFireEffect> friendlyFireUnresolvedOrder = new Queue<GameActorFireEffect>();

        private GoopDefinition FindFriendlyFireGoop(GameActorFireEffect effect, bool fromProjectile = false)
        {
            GoopDefinition value;
            if (friendlyFireGoops.TryGetValue(effect, out value) && value != null) return value;
            float now = Time.unscaledTime;
            float retryAt;
            if (now < friendlyFireGoopScanAt && (!fromProjectile ||
                (friendlyFireUnresolved.TryGetValue(effect, out retryAt) && now < retryAt))) return null;
            friendlyFireGoopScanAt = now + 2f;
            friendlyFireGoops.Clear();
            foreach (GoopDefinition goop in Resources.FindObjectsOfTypeAll<GoopDefinition>())
            {
                if (goop == null || goop.fireEffect == null || friendlyFireGoops.ContainsKey(goop.fireEffect)) continue;
                friendlyFireGoops.Add(goop.fireEffect, goop);
            }
            friendlyFireGoops.TryGetValue(effect, out value);
            if (fromProjectile && value == null)
            {
                if (!friendlyFireUnresolved.ContainsKey(effect))
                {
                    if (friendlyFireUnresolvedOrder.Count == 128) friendlyFireUnresolved.Remove(friendlyFireUnresolvedOrder.Dequeue());
                    friendlyFireUnresolvedOrder.Enqueue(effect);
                }
                friendlyFireUnresolved[effect] = now + 2f;
            }
            return value;
        }

        private void ChallengeFriendlyFireSendArm(ChallengeFriendlyFireArmedShot armed)
        {
            if (armed.SourceProjectile != null)
            {
                Projectile projectile = armed.SourceProjectile;
                bool hasPierced = (bool)ChallengeFriendlyFirePiercedField.GetValue(projectile);
                float damage = ChallengeFriendlyFireRules.PlayerHitDamage(projectile.ModifiedDamage,
                    hasPierced, projectile.NumberHealthHaversHit, GameManager.Instance.PierceDamageScaling);
                if (!(damage > 0f)) return;
                armed.Damage = damage;
                armed.BaseDamage = projectile.ModifiedDamage;
                armed.NativeHitCount = projectile.NumberHealthHaversHit;
                PierceProjModifier pierce = projectile.GetComponent<PierceProjModifier>();
                armed.RemainingPierces = projectile.BulletScriptSettings.surviveRigidbodyCollisions
                    || pierce != null && !pierce.preventPenetrationOfActors
                        && pierce.BeastModeLevel == PierceProjModifier.BeastModeStatus.BEAST_MODE_LEVEL_ONE
                    ? int.MaxValue : pierce != null && !pierce.preventPenetrationOfActors ? pierce.penetration : 0;
                armed.Flags = ChallengeFriendlyFireProjectileFlags(projectile);
                armed.DamageTypes = (byte)projectile.damageTypes;
                armed.Source.Force = projectile.baseData.force;
                Vector2 velocity = projectile.specRigidbody.Velocity;
                armed.Source.VelocityX = velocity.x;
                armed.Source.VelocityY = velocity.y;
                Vector2 motion = projectile.Direction * projectile.Speed;
                armed.Source.MotionX = motion.x;
                armed.Source.MotionY = motion.y;
                Vector2 knockback = projectile.HasFixedKnockbackDirection
                    ? BraveMathCollege.DegreesToVector(projectile.FixedKnockbackDirection) : projectile.LastVelocity;
                armed.Source.KnockbackX = knockback.x;
                armed.Source.KnockbackY = knockback.y;
                armed.Source.Angle = projectile.transform.eulerAngles.z;
                armed.Source.Flip = (byte)((projectile.sprite.FlipX ? 1 : 0) | (projectile.sprite.FlipY ? 2 : 0));
                armed.Source.Effects = 0;
                if (projectile.AppliesSpeedModifier && projectile.speedEffect.AffectsPlayers)
                    armed.Source.Effects |= ChallengeFriendlyFireWire.SpeedEffect;
                armed.Source.SpeedChance = projectile.SpeedApplyChance;
                if (projectile.AppliesFire && projectile.fireEffect.AffectsPlayers)
                {
                    armed.Source.Effects |= ChallengeFriendlyFireWire.DirectFire;
                    armed.Source.FireChance = projectile.FireApplyChance;
                    if (!ReferenceEquals(armed.FireEffect, projectile.fireEffect) || armed.Source.FireSource == 0)
                    {
                        armed.FireEffect = projectile.fireEffect;
                        armed.Source.FireSource = 0;
                        armed.Source.FireGoop = string.Empty;
                        ModifyProjectileSynergyProcessor synergy = projectile.GetComponent<ModifyProjectileSynergyProcessor>();
                        if (synergy != null && ReferenceEquals(synergy.FireEffect, projectile.fireEffect))
                            armed.Source.FireSource = 1;
                        else
                        {
                            PlayerController owner = projectile.Owner as PlayerController;
                            GoopDefinition goop = owner == null ? null : owner.CurrentGoop;
                            if (goop == null || !ReferenceEquals(goop.fireEffect, projectile.fireEffect))
                                goop = FindFriendlyFireGoop(projectile.fireEffect, true);
                            if (goop != null)
                            {
                                armed.Source.FireSource = 2;
                                armed.Source.FireGoop = goop.name;
                            }
                        }
                    }
                }
                if (projectile.statusEffectsToApply.Exists(effect => effect is GameActorFireEffect && effect.AffectsPlayers))
                    armed.Source.Effects |= ChallengeFriendlyFireWire.FireBullets;
            }
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = (byte)armed.OwnerSlot,
                Kind = ChallengeFriendlyFireWire.Arm,
                Room = armed.RoomKey,
                Generation = armed.Generation,
                ShotId = armed.ShotId,
                Damage = armed.Damage,
                Flags = armed.Flags,
                DamageTypes = armed.DamageTypes,
                HitIndex = armed.HitIndex,
                Source = armed.Source
            };
            byte[] packet = ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, value);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            armed.NextArmAt = Time.unscaledTime + ChallengeFriendlyFireArmReplay;
        }

        private void SendChallengeFriendlyFireRequest(ChallengeFriendlyFireArmedShot armed, byte kind)
        {
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = (byte)armed.OwnerSlot,
                Kind = kind,
                Room = armed.RoomKey,
                Generation = armed.Generation,
                ShotId = armed.ShotId,
                Flags = armed.Flags,
                DamageTypes = armed.DamageTypes,
                HitIndex = armed.HitIndex,
                ContactX = armed.Contact.x,
                ContactY = armed.Contact.y,
                ShotX = armed.HitPosition.x,
                ShotY = armed.HitPosition.y,
                ShotZ = armed.HitPosition.z,
                CenterX = armed.HitCenter.x,
                CenterY = armed.HitCenter.y
            };
            challengeFriendlyFireRequests.Add(new ChallengeFriendlyFireRequest {
                Value = value, NextSend = Time.unscaledTime + ChallengeFriendlyFireRetry
            });
            SendWorldPacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, value), manualPeer);
        }

        private void HandleChallengeFriendlyFirePacket(byte[] packet)
        {
            ChallengeFriendlyFireWire.Event value;
            if (!IsClient || !sessionStarted || !ChallengeFriendlyFireWire.TryRead(packet, out value)) return;
            if (value.Kind == ChallengeFriendlyFireWire.Arm)
            {
                if (value.OwnerSlot == mySlot) return;
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(value.Room, out group)
                    || group.Generation != value.Generation
                    || !group.LocalActive) return;
                ChallengeFriendlyFireRemember(value);
                return;
            }
            if (value.Kind == ChallengeFriendlyFireWire.Hit || value.Kind == ChallengeFriendlyFireWire.Stop)
            {
                ChallengeFriendlyFireApplyResult(value);
                for (int index = challengeFriendlyFireRequests.Count - 1; index >= 0; index--)
                {
                    ChallengeFriendlyFireWire.Event request = challengeFriendlyFireRequests[index].Value;
                    if (request.OwnerSlot != value.OwnerSlot || request.ShotId != value.ShotId
                        || request.Generation != value.Generation || request.Room != value.Room) continue;
                    if (value.Kind == ChallengeFriendlyFireWire.Stop
                        || (value.Flags & ChallengeFriendlyFireWire.Survive) == 0
                        || request.Kind == ChallengeFriendlyFireWire.Claim && value.VictimSlot == mySlot)
                        challengeFriendlyFireRequests.RemoveAt(index);
                }
                value.Kind = value.Kind == ChallengeFriendlyFireWire.Hit
                    ? ChallengeFriendlyFireWire.HitAck : ChallengeFriendlyFireWire.StopAck;
                value.Damage = 0f;
                SendWorldPacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, value), manualPeer);
            }
        }

        private void HandleClientChallengeFriendlyFirePacket(byte[] packet, Peer connection)
        {
            ChallengeFriendlyFireWire.Event value;
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0
                || !ChallengeFriendlyFireWire.TryRead(packet, out value)) return;
            if (value.Kind == ChallengeFriendlyFireWire.HitAck || value.Kind == ChallengeFriendlyFireWire.StopAck)
            {
                byte kind = value.Kind == ChallengeFriendlyFireWire.HitAck
                    ? ChallengeFriendlyFireWire.Hit : ChallengeFriendlyFireWire.Stop;
                for (int index = challengeFriendlyFireDeliveries.Count - 1; index >= 0; index--)
                {
                    ChallengeFriendlyFireDelivery delivery = challengeFriendlyFireDeliveries[index];
                    ChallengeFriendlyFireWire.Event delivered = delivery.Value;
                    uint binding;
                    if (delivered.Kind != kind || delivered.OwnerSlot != value.OwnerSlot
                        || delivered.ShotId != value.ShotId || delivered.Room != value.Room
                        || delivered.Generation != value.Generation || delivered.HitIndex != value.HitIndex
                        || !delivery.Recipients.TryGetValue(connection.handle, out binding)
                        || binding != connection.originBinding) continue;
                    delivery.Recipients.Remove(connection.handle);
                    if (delivery.Recipients.Count == 0) challengeFriendlyFireDeliveries.RemoveAt(index);
                }
                return;
            }
            if (value.Kind == ChallengeFriendlyFireWire.Arm)
            {
                if (value.OwnerSlot != connection.assignedSlot) return;
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(value.Room, out group)
                    || group.Generation != value.Generation
                    || group.ForceStopped
                    || !group.Participants.Exists(member => member.Slot == value.OwnerSlot)) return;
                ChallengeFriendlyFireArmedShot ownerShot = ChallengeFriendlyFireRemember(value);
                if (ownerShot == null) return;
                BroadcastWorldPacket(packet);
                if (!ownerShot.HitPending && ownerShot.PendingVictims.Count > 0)
                {
                    ChallengeFriendlyFireWire.Event pending = ownerShot.PendingVictims.Dequeue();
                    ChallengeFriendlyFireAcceptResult(ownerShot, ChallengeFriendlyFireWire.Hit,
                        pending.VictimSlot, new Vector2(pending.ContactX, pending.ContactY),
                        new Vector3(pending.ShotX, pending.ShotY, pending.ShotZ),
                        new Vector2(pending.CenterX, pending.CenterY));
                }
                return;
            }
            if (value.Kind != ChallengeFriendlyFireWire.Claim && value.Kind != ChallengeFriendlyFireWire.Blank)
                return;
            ulong key = PlayerShotKey(value.OwnerSlot, value.ShotId);
            ChallengeFriendlyFireArmedShot armed;
            ChallengeRoomGroup claimedGroup;
            ChallengeFriendlyFireShotResult result;
            if (challengeFriendlyFireResults.TryGetValue(key, out result) && result.Stopped) return;
            if (!challengeFriendlyFireArmed.TryGetValue(key, out armed)
                || (claimedGroup = ChallengeFriendlyFireGroup(armed.RoomKey, armed.Generation)) == null
                || !claimedGroup.Participants.Exists(member => member.Slot == connection.assignedSlot)) return;
            if (value.Kind == ChallengeFriendlyFireWire.Claim)
            {
                if (value.OwnerSlot == connection.assignedSlot
                    || (armed.ClaimedVictims & (1 << connection.assignedSlot)) != 0) return;
                armed.ClaimedVictims |= (byte)(1 << connection.assignedSlot);
                if (armed.HitPending)
                {
                    value.VictimSlot = (byte)connection.assignedSlot;
                    armed.PendingVictims.Enqueue(value);
                    return;
                }
                ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit,
                    connection.assignedSlot, new Vector2(value.ContactX, value.ContactY),
                    new Vector3(value.ShotX, value.ShotY, value.ShotZ),
                    new Vector2(value.CenterX, value.CenterY));
            }
            else ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Stop, 0);
        }

        // Arm may precede the first pose. A resumed pose keeps its original firstSeen,
        // unlike a new admission after slot turnover or eviction of the silence history.
        private bool ChallengeFriendlyFireVisualCurrent(ChallengeFriendlyFireArmedShot armed, PlayerShot shot)
        {
            NetworkProjectile frame = shot.frame;
            if (armed.VisualEnded || (frame.flags & PlayerShotTerminalReplay) != 0
                || frame.template != armed.Source.Template || frame.module != armed.Source.Module
                || frame.variant != armed.Source.Variant || frame.kind != armed.Source.Kind
                || !PlayerShotOwnerCurrent(shot.ownerLease)) return false;
            if (armed.VisualOwner == null)
            {
                armed.VisualOwner = shot.ownerLease;
                armed.VisualFirstSeen = shot.firstSeen;
            }
            return ReferenceEquals(armed.VisualOwner, shot.ownerLease) && armed.VisualFirstSeen == shot.firstSeen;
        }

        private void TickChallengeFriendlyFire(float dt)
        {
            if (!sessionStarted) return;
            for (int index = challengeFriendlyFireRequests.Count - 1; index >= 0; index--)
            {
                ChallengeFriendlyFireRequest request = challengeFriendlyFireRequests[index];
                if (ChallengeFriendlyFireGroup(request.Value.Room, request.Value.Generation) == null)
                {
                    challengeFriendlyFireRequests.RemoveAt(index);
                    continue;
                }
                if (Time.unscaledTime < request.NextSend) continue;
                SendWorldPacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, request.Value), manualPeer);
                request.NextSend = Time.unscaledTime + ChallengeFriendlyFireRetry;
            }
            for (int index = challengeFriendlyFireDeliveries.Count - 1; index >= 0; index--)
            {
                ChallengeFriendlyFireDelivery delivery = challengeFriendlyFireDeliveries[index];
                if (ChallengeFriendlyFireGroup(delivery.Value.Room, delivery.Value.Generation) == null)
                {
                    challengeFriendlyFireDeliveries.RemoveAt(index);
                    continue;
                }
                challengeFriendlyFireDepartedRecipients.Clear();
                foreach (KeyValuePair<PeerHandle, uint> recipient in delivery.Recipients)
                {
                    Peer current;
                    if (!peers.TryGetValue(recipient.Key, out current) || current.originBinding != recipient.Value)
                        challengeFriendlyFireDepartedRecipients.Add(recipient.Key);
                    else if (Time.unscaledTime >= delivery.NextSend)
                    {
                        bool waiting = false;
                        for (int earlier = 0; earlier < index; earlier++)
                        {
                            ChallengeFriendlyFireDelivery previous = challengeFriendlyFireDeliveries[earlier];
                            if (previous.Value.OwnerSlot == delivery.Value.OwnerSlot
                                && previous.Value.ShotId == delivery.Value.ShotId
                                && previous.Recipients.ContainsKey(recipient.Key)) { waiting = true; break; }
                        }
                        if (!waiting)
                            SendWorldPacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, delivery.Value), recipient.Key);
                    }
                }
                foreach (PeerHandle recipient in challengeFriendlyFireDepartedRecipients)
                    delivery.Recipients.Remove(recipient);
                if (delivery.Recipients.Count == 0) challengeFriendlyFireDeliveries.RemoveAt(index);
                else if (Time.unscaledTime >= delivery.NextSend)
                    delivery.NextSend = Time.unscaledTime + ChallengeFriendlyFireRetry;
            }
            challengeFriendlyFireTickKeys.Clear();
            foreach (KeyValuePair<ulong, ChallengeFriendlyFireArmedShot> pair in challengeFriendlyFireArmed)
                challengeFriendlyFireTickKeys.Add(pair.Key);
            for (int index = 0; index < challengeFriendlyFireTickKeys.Count; index++)
            {
                ulong key = challengeFriendlyFireTickKeys[index];
                ChallengeFriendlyFireArmedShot armed;
                if (!challengeFriendlyFireArmed.TryGetValue(key, out armed)) continue;
                ChallengeRoomGroup group = ChallengeFriendlyFireGroup(armed.RoomKey, armed.Generation);
                if (group == null)
                {
                    challengeFriendlyFireArmed.Remove(key);
                    continue;
                }
                if (armed.VisualEnded) continue;
                int localSlot = IsClient ? mySlot : 0;
                if (armed.OwnerSlot == localSlot)
                {
                    if (Time.unscaledTime >= armed.NextArmAt) ChallengeFriendlyFireSendArm(armed);
                    continue;
                }
                if (armed.ClaimSent || armed.VictimConsumed) continue;
                PlayerShot shot;
                if (!teammateShots.TryGetValue(key, out shot))
                {
                    // An end received while hidden may have no live visual to destroy.
                    armed.VisualEnded = IsTeammateShotEnded(armed.OwnerSlot, armed.ShotId);
                    continue;
                }
                if (!ChallengeFriendlyFireVisualCurrent(armed, shot)) continue;
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (!ChallengeFriendlyFireLocalPlayerEligible(local, group)
                    || !ChallengeFriendlyFireShotTouchesPlayer(armed, shot, local)) continue;
                armed.ClaimSent = true;
                if (IsClient) SendChallengeFriendlyFireRequest(armed, ChallengeFriendlyFireWire.Claim);
                else if (armed.HitPending)
                {
                    armed.ClaimedVictims |= (byte)(1 << localSlot);
                    armed.PendingVictims.Enqueue(new ChallengeFriendlyFireWire.Event
                    {
                        VictimSlot = (byte)localSlot, ContactX = armed.Contact.x, ContactY = armed.Contact.y,
                        ShotX = armed.HitPosition.x, ShotY = armed.HitPosition.y, ShotZ = armed.HitPosition.z,
                        CenterX = armed.HitCenter.x, CenterY = armed.HitCenter.y
                    });
                }
                else ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit, 0,
                    armed.Contact, armed.HitPosition, armed.HitCenter);
            }
        }

        private bool ChallengeFriendlyFireShotTouchesPlayer(ChallengeFriendlyFireArmedShot armed,
            PlayerShot shot, PlayerController local)
        {
            PixelCollider hitbox = local.specRigidbody.HitboxPixelCollider;
            if (hitbox == null || shot.visual == null) return false;
            Projectile prefab = ResolvePlayerShotPrefab(shot.frame);
            if (prefab == null || prefab.specRigidbody == null
                || prefab.specRigidbody.PixelColliders == null) return false;
            if (armed.ContactColliders == null)
            {
                armed.ContactColliders = new List<PixelCollider>();
                foreach (PixelCollider original in prefab.specRigidbody.PixelColliders)
                {
                    if (!original.Enabled) continue;
                    armed.ContactColliders.Add(new PixelCollider
                    {
                        Enabled = original.Enabled,
                        CollisionLayer = original.CollisionLayer,
                        CollisionLayerCollidableOverride = original.CollisionLayerCollidableOverride,
                        CollisionLayerIgnoreOverride = original.CollisionLayerIgnoreOverride,
                        IsTrigger = original.IsTrigger,
                        ColliderGenerationMode = original.ColliderGenerationMode,
                        BagleUseFirstFrameOnly = original.BagleUseFirstFrameOnly,
                        SpecifyBagelFrame = original.SpecifyBagelFrame,
                        BagelColliderNumber = original.BagelColliderNumber,
                        ManualOffsetX = original.ManualOffsetX,
                        ManualOffsetY = original.ManualOffsetY,
                        ManualWidth = original.ManualWidth,
                        ManualHeight = original.ManualHeight,
                        ManualDiameter = original.ManualDiameter,
                        ManualLeftX = original.ManualLeftX,
                        ManualLeftY = original.ManualLeftY,
                        ManualRightX = original.ManualRightX,
                        ManualRightY = original.ManualRightY,
                        Sprite = shot.visual
                    });
                }
            }
            for (int index = 0; index < armed.ContactColliders.Count; index++)
            {
                PixelCollider collider = armed.ContactColliders[index];
                collider.Sprite = shot.visual;
                collider.Regenerate(shot.visual.transform, true, true);
                if (collider.CanCollideWith(hitbox) && collider.Overlaps(hitbox))
                {
                    armed.Contact = (Vector2.Max(collider.UnitBottomLeft, hitbox.UnitBottomLeft)
                        + Vector2.Min(collider.UnitTopRight, hitbox.UnitTopRight)) * 0.5f;
                    armed.HitPosition = shot.visual.transform.position;
                    armed.HitCenter = collider.UnitCenter;
                    return true;
                }
            }
            return false;
        }

        private void ChallengeFriendlyFireAcceptResult(ChallengeFriendlyFireArmedShot armed, byte kind,
            int victimSlot, Vector2 contact = default(Vector2), Vector3 shotPosition = default(Vector3),
            Vector2 shotCenter = default(Vector2))
        {
            ulong key = PlayerShotKey(armed.OwnerSlot, armed.ShotId);
            ChallengeFriendlyFireShotResult result;
            if (challengeFriendlyFireResults.TryGetValue(key, out result) && result.Stopped) return;
            bool survives = (armed.Flags & ChallengeFriendlyFireWire.Survive) != 0;
            if (kind == ChallengeFriendlyFireWire.Hit && survives) armed.HitPending = true;
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = (byte)armed.OwnerSlot,
                Kind = kind,
                Room = armed.RoomKey,
                Generation = armed.Generation,
                ShotId = armed.ShotId,
                Damage = kind == ChallengeFriendlyFireWire.Hit ? armed.Damage : 0f,
                VictimSlot = (byte)victimSlot,
                Flags = armed.Flags,
                DamageTypes = armed.DamageTypes,
                HitIndex = armed.HitIndex,
                Source = armed.Source,
                ContactX = contact.x,
                ContactY = contact.y,
                ShotX = shotPosition.x,
                ShotY = shotPosition.y,
                ShotZ = shotPosition.z,
                CenterX = shotCenter.x,
                CenterY = shotCenter.y
            };
            if (kind == ChallengeFriendlyFireWire.Hit)
            {
                if ((value.Source.Effects & ChallengeFriendlyFireWire.SpeedEffect) != 0
                    && !(UnityEngine.Random.value < value.Source.SpeedChance))
                    value.Source.Effects &= unchecked((byte)~ChallengeFriendlyFireWire.SpeedEffect);
                if ((value.Source.Effects & ChallengeFriendlyFireWire.DirectFire) != 0
                    && !(UnityEngine.Random.value < value.Source.FireChance))
                    value.Source.Effects &= unchecked((byte)~ChallengeFriendlyFireWire.DirectFire);
            }
            ChallengeFriendlyFireApplyResult(value);
            ChallengeFriendlyFireDelivery delivery = new ChallengeFriendlyFireDelivery {
                Value = value, NextSend = Time.unscaledTime + ChallengeFriendlyFireRetry
            };
            foreach (KeyValuePair<PeerHandle, Peer> connection in peers)
                if (connection.Value.assignedSlot > 0)
                    delivery.Recipients.Add(connection.Key, connection.Value.originBinding);
            byte[] packet = ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, value);
            if (!challengeFriendlyFireDeliveries.Exists(earlier =>
                earlier.Value.OwnerSlot == value.OwnerSlot && earlier.Value.ShotId == value.ShotId))
                BroadcastWorldPacket(packet);
            else
                foreach (KeyValuePair<PeerHandle, uint> recipient in delivery.Recipients)
                    if (!challengeFriendlyFireDeliveries.Exists(earlier =>
                        earlier.Value.OwnerSlot == value.OwnerSlot && earlier.Value.ShotId == value.ShotId
                        && earlier.Recipients.ContainsKey(recipient.Key)))
                        SendWorldPacket(packet, recipient.Key);
            if (delivery.Recipients.Count != 0) challengeFriendlyFireDeliveries.Add(delivery);
        }

        private void ChallengeFriendlyFireApplyResult(ChallengeFriendlyFireWire.Event value)
        {
            if (value.Kind != ChallengeFriendlyFireWire.Hit && value.Kind != ChallengeFriendlyFireWire.Stop)
                return;
            ulong key = PlayerShotKey(value.OwnerSlot, value.ShotId);
            ChallengeFriendlyFireShotResult shot;
            if (!challengeFriendlyFireResults.TryGetValue(key, out shot))
            {
                shot = new ChallengeFriendlyFireShotResult();
                challengeFriendlyFireResults.Add(key, shot);
            }
            int localSlot = IsClient ? mySlot : 0;
            if (value.Kind == ChallengeFriendlyFireWire.Stop)
            {
                if (shot.Stopped) return;
                shot.Stopped = true;
                if (value.OwnerSlot == localSlot && !shot.LocalShotStopped)
                {
                    shot.LocalShotStopped = true;
                    ChallengeFriendlyFireStopLocalShot(value.OwnerSlot, value.ShotId);
                }
                ChallengeFriendlyFireFinishShot(key);
                return;
            }
            if (shot.Stopped) return;
            ChallengeFriendlyFireHitResult hit;
            if (!shot.Hits.TryGetValue(value.HitIndex, out hit))
            {
                hit = new ChallengeFriendlyFireHitResult { Value = value };
                shot.Hits.Add(value.HitIndex, hit);
            }
            else value = hit.Value;
            Projectile prefab = ResolvePlayerShotPrefab(new NetworkProjectile
            {
                template = value.Source.Template, module = value.Source.Module,
                variant = value.Source.Variant, kind = value.Source.Kind
            });
            Vector2 velocity = new Vector2(value.Source.VelocityX, value.Source.VelocityY);
            if (value.VictimSlot == localSlot && !hit.LocalDamageApplied)
            {
                hit.LocalDamageApplied = true;
                ChallengeFriendlyFireArmedShot armed;
                if (challengeFriendlyFireArmed.TryGetValue(key, out armed)) armed.VictimConsumed = true;
                ChallengeRoomGroup group = ChallengeFriendlyFireGroup(value.Room, value.Generation);
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (ChallengeFriendlyFireLocalPlayerEligible(local, group))
                {
                    PlayerShot sourceShot;
                    teammateShots.TryGetValue(key, out sourceShot);
                    local.healthHaver.ApplyDamage(value.Damage, velocity,
                        "etgm-friendly-fire-" + value.OwnerSlot, (CoreDamageTypes)value.DamageTypes,
                        (value.Flags & ChallengeFriendlyFireWire.BlackBullet) != 0
                            ? DamageCategory.BlackBullet : DamageCategory.Normal,
                        false, local.specRigidbody.HitboxPixelCollider,
                        (value.Flags & ChallengeFriendlyFireWire.IgnoreDamageCaps) != 0);
                    bool killed = local.healthHaver.IsDead;
                    if (!killed && prefab != null)
                    {
                        if ((value.Source.Effects & ChallengeFriendlyFireWire.SpeedEffect) != 0)
                            local.ApplyEffect(prefab.speedEffect);
                        if ((value.Source.Effects & ChallengeFriendlyFireWire.DirectFire) != 0)
                        {
                            GameActorFireEffect fire = prefab.fireEffect;
                            if (value.Source.FireSource == 1)
                                fire = prefab.GetComponent<ModifyProjectileSynergyProcessor>().FireEffect;
                            else if (value.Source.FireSource == 2)
                            {
                                GoopDefinition goop = ResolveGoopDefinition(value.Source.FireGoop);
                                fire = goop != null ? goop.fireEffect : null;
                            }
                            if (fire != null) local.ApplyEffect(fire);
                        }
                        if ((value.Source.Effects & ChallengeFriendlyFireWire.FireBullets) != 0)
                            local.ApplyEffect(((BulletStatusEffectItem)PickupObjectDatabase.GetById(295)).FireModifierEffect);
                    }
                    KnockbackDoer knockback = local.specRigidbody.knockbackDoer;
                    if (knockback != null)
                        knockback.ApplySourcedKnockback(new Vector2(value.Source.KnockbackX, value.Source.KnockbackY),
                            value.Source.Force * (killed ? knockback.deathMultiplier : 1f),
                            sourceShot != null && sourceShot.visual != null ? sourceShot.visual.gameObject : null);
                }
            }
            if (!hit.ImpactPlayed)
            {
                hit.ImpactPlayed = true;
                SpeculativeRigidbody target;
                if (value.VictimSlot == localSlot) target = GameManager.Instance.PrimaryPlayer.specRigidbody;
                else remoteTargetBodies.TryGetValue(value.VictimSlot, out target);
                if (prefab != null && !prefab.SuppressHitEffects && prefab.hitEffects != null)
                {
                    ProjectileImpactVFXPool pool = prefab.hitEffects;
                    Vector3 position = new Vector2(value.ContactX, value.ContactY).ToVector3ZUp(-1f);
                    Vector2 normal = -velocity.normalized;
                    if (pool.alwaysUseMidair)
                    {
                        if (!pool.suppressMidairDeathVfx)
                        {
                            GameObject visual = SpawnManager.SpawnVFX(pool.overrideMidairDeathVFX,
                                new Vector3(value.ShotX, value.ShotY, value.ShotZ), pool.midairInheritsRotation
                                    ? Quaternion.Euler(0f, 0f, value.Source.Angle) : Quaternion.identity);
                            BraveBehaviour behaviour = visual.GetComponent<BraveBehaviour>();
                            if (pool.midairInheritsFlip)
                            {
                                behaviour.sprite.FlipX = (value.Source.Flip & 1) != 0;
                                behaviour.sprite.FlipY = (value.Source.Flip & 2) != 0;
                            }
                            if (pool.overrideMidairZHeight != -1)
                                behaviour.sprite.HeightOffGround = pool.overrideMidairZHeight;
                            if (pool.midairInheritsVelocity)
                            {
                                if (behaviour.debris != null)
                                    behaviour.debris.Trigger(velocity.ToVector3ZUp(0.5f), 0.1f);
                                else
                                {
                                    SimpleMover mover = visual.GetOrAddComponent<SimpleMover>();
                                    mover.velocity = new Vector2(value.Source.MotionX, value.Source.MotionY) * 0.4f;
                                    if (behaviour.spriteAnimator != null)
                                    {
                                        float duration = behaviour.spriteAnimator.DefaultClip.frames.Length
                                            / behaviour.spriteAnimator.DefaultClip.fps;
                                        mover.acceleration = -mover.velocity / duration;
                                    }
                                }
                            }
                            else if (behaviour.debris != null)
                                behaviour.debris.Trigger(new Vector3(UnityEngine.Random.value * 2f - 1f,
                                    UnityEngine.Random.value * 2f - 1f, 5f), 0.1f);
                            if (behaviour.particleSystem != null)
                                visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                        }
                    }
                    else
                    {
                        Transform parent = target != null ? target.transform : null;
                        GameObject ghost;
                        if (parent == null && ghosts.TryGetValue(value.VictimSlot, out ghost)) parent = ghost.transform;
                        pool.HandleEnemyImpact(position, 0f, parent, normal, velocity,
                            (value.Flags & ChallengeFriendlyFireWire.Survive) == 0);
                    }
                }
                if ((value.Flags & ChallengeFriendlyFireWire.Survive) == 0 && prefab != null
                    && prefab.hitEffects != null && prefab.hitEffects.HasProjectileDeathVFX
                    && (value.OwnerSlot != localSlot
                        || ChallengeFriendlyFireFindLocalShot(value.OwnerSlot, value.ShotId) == null))
                    prefab.hitEffects.HandleProjectileDeathVFX(prefab.hitEffects.CenterDeathVFXOnProjectile
                        ? new Vector2(value.CenterX, value.CenterY) : new Vector2(value.ContactX, value.ContactY),
                        0f, null, -velocity.normalized, velocity);
            }
            if (value.OwnerSlot == localSlot && !hit.LocalShotAdvanced)
            {
                hit.LocalShotAdvanced = true;
                ChallengeFriendlyFireAdvanceOwnerShot(key, value);
            }
            if ((value.Flags & ChallengeFriendlyFireWire.Survive) == 0) shot.Stopped = true;
            if (shot.Stopped) ChallengeFriendlyFireFinishShot(key);
        }

        private void ChallengeFriendlyFireAdvanceOwnerShot(ulong key, ChallengeFriendlyFireWire.Event value)
        {
            ChallengeFriendlyFireArmedShot armed;
            if (!challengeFriendlyFireArmed.TryGetValue(key, out armed)) return;
            Projectile projectile = ChallengeFriendlyFireFindLocalShot(value.OwnerSlot, value.ShotId);
            bool survives = (value.Flags & ChallengeFriendlyFireWire.Survive) != 0;
            if (projectile != null)
            {
                int hitCount = (int)ChallengeFriendlyFireHitCountField.GetValue(projectile);
                ChallengeFriendlyFireHitCountField.SetValue(projectile, hitCount + 1);
                ChallengeFriendlyFireImpactedField.SetValue(projectile, true);
                if (!survives)
                {
                    SpeculativeRigidbody target;
                    remoteTargetBodies.TryGetValue(value.VictimSlot, out target);
                    CollisionData collision = CollisionData.Pool.Allocate();
                    collision.Contact = new Vector2(value.ContactX, value.ContactY);
                    collision.Normal = -new Vector2(value.Source.VelocityX, value.Source.VelocityY).normalized;
                    collision.MyRigidbody = projectile.specRigidbody;
                    collision.OtherRigidbody = target;
                    collision.MyPixelCollider = projectile.specRigidbody.PrimaryPixelCollider;
                    collision.OtherPixelCollider = target != null ? target.HitboxPixelCollider : null;
                    collision.NewPixelsToMove = PhysicsEngine.UnitToPixel(
                        new Vector2(value.CenterX, value.CenterY) - projectile.specRigidbody.UnitCenter);
                    ChallengeFriendlyFireDeathMethod.Invoke(projectile, new object[] { collision, true });
                    CollisionData.Pool.Free(ref collision);
                    return;
                }
                ChallengeFriendlyFirePiercedField.SetValue(projectile, true);
                if (!projectile.BulletScriptSettings.surviveRigidbodyCollisions)
                {
                    PierceProjModifier pierce = projectile.GetComponent<PierceProjModifier>();
                    if (pierce != null
                        && pierce.BeastModeLevel != PierceProjModifier.BeastModeStatus.BEAST_MODE_LEVEL_ONE
                        && !pierce.preventPenetrationOfActors && pierce.penetration > 0)
                        pierce.penetration--;
                }
            }
            else
            {
                if (!survives) return;
                armed.NativeHitCount++;
                if (armed.RemainingPierces != int.MaxValue) armed.RemainingPierces--;
                armed.Damage = ChallengeFriendlyFireRules.PlayerHitDamage(armed.BaseDamage, true,
                    armed.NativeHitCount, GameManager.Instance.PierceDamageScaling);
                armed.Flags = (byte)(armed.Flags & ~ChallengeFriendlyFireWire.Survive);
                if (armed.RemainingPierces > 0) armed.Flags |= ChallengeFriendlyFireWire.Survive;
            }
            armed.HitIndex = value.HitIndex + 1;
            armed.ClaimSent = false;
            armed.HitPending = false;
            armed.NextArmAt = 0f;
            ChallengeFriendlyFireSendArm(armed);
        }

        private Projectile ChallengeFriendlyFireFindLocalShot(int ownerSlot, uint shotId)
        {
            foreach (KeyValuePair<Projectile, PlayerShot> pair in localPlayerShots)
            {
                if (pair.Value == null || pair.Value.frame == null || pair.Value.frame.id != shotId
                    || pair.Value.ownerLease == null || pair.Value.ownerLease.slot != ownerSlot) continue;
                return pair.Key;
            }
            return null;
        }

        private void ChallengeFriendlyFireStopLocalShot(int ownerSlot, uint shotId)
        {
            Projectile projectile = ChallengeFriendlyFireFindLocalShot(ownerSlot, shotId);
            if (projectile != null) projectile.DieInAir();
        }

        private void ChallengeFriendlyFireFinishShot(ulong key)
        {
            MarkTeammateShotEnded((int)(key >> 32), (uint)key);
            ChallengeFriendlyFireForget(key);
            DestroyTeammateShot(key);
        }

        private void ChallengeFriendlyFireVisualEnded(ulong key)
        {
            ChallengeFriendlyFireArmedShot armed;
            if (!challengeFriendlyFireArmed.TryGetValue(key, out armed)) return;
            // HideTeammateShot records silence before removing the visual. A real
            // 0x78 removes that marker first; neither path resets hit settlement.
            if (armed.OwnerSlot != (IsClient ? mySlot : 0)
                && endedTeammateShotsBySlot[armed.OwnerSlot].silent.ContainsKey(armed.ShotId)) return;
            if (armed.SourceProjectile != null) ChallengeFriendlyFireSendArm(armed);
            armed.SourceProjectile = null;
            armed.VisualEnded = true;
        }

        private void ChallengeFriendlyFireForget(ulong key)
        {
            challengeFriendlyFireArmed.Remove(key);
        }

        private void ClearChallengeFriendlyFire()
        {
            challengeFriendlyFireArmed.Clear();
            challengeFriendlyFireResults.Clear();
            challengeFriendlyFireRequests.Clear();
            challengeFriendlyFireDeliveries.Clear();
            challengeFriendlyFireDepartedRecipients.Clear();
            challengeFriendlyFireTickKeys.Clear();
            challengeFriendlyFireBlankCapture.Clear();
            friendlyFireGoops.Clear();
            friendlyFireGoopScanAt = 0f;
            friendlyFireUnresolved.Clear();
            friendlyFireUnresolvedOrder.Clear();
        }
    }
}
