using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ChallengeFriendlyFireWire
    {
        internal const byte Message = 0xE4;
        internal const byte Arm = 1;
        internal const byte Claim = 2;
        internal const byte Blank = 3;
        internal const byte Hit = 4;
        internal const byte Stop = 5;
        internal const int Size = 32;
        internal const byte BlackBullet = 1;
        internal const byte IgnoreDamageCaps = 2;
        internal const byte Survive = 4;
        internal const byte KnownFlags = BlackBullet | IgnoreDamageCaps | Survive;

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
        }

        internal static byte[] Build(uint magic, byte revision, Event value)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(magic), packet, 4);
            packet[4] = Message;
            packet[5] = value.OwnerSlot;
            packet[6] = value.Kind;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Room), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.Generation), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.ShotId), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Damage), 0, packet, 20, 4);
            packet[24] = value.VictimSlot;
            packet[25] = value.Flags;
            packet[26] = value.DamageTypes;
            Array.Copy(BitConverter.GetBytes(value.HitIndex), 0, packet, 27, 4);
            return packet;
        }

        internal static bool IsComplete(byte[] packet, uint magic, byte revision)
        {
            return packet != null && packet.Length == Size
                && BitConverter.ToUInt32(packet, 0) == magic
                && packet[4] == Message && packet[7] == revision;
        }

        internal static bool TryRead(byte[] packet, out Event value)
        {
            value = new Event();
            if (packet[6] < Arm || packet[6] > Stop
                || packet[5] > 3 || packet[24] > 3
                || (packet[25] & ~KnownFlags) != 0 || packet[31] != 0) return false;
            float damage = BitConverter.ToSingle(packet, 20);
            bool zeroDamage = packet[6] == Claim || packet[6] == Blank || packet[6] == Stop;
            if (BitConverter.ToUInt32(packet, 12) == 0
                || BitConverter.ToUInt32(packet, 16) == 0
                || float.IsNaN(damage) || float.IsInfinity(damage)
                || (zeroDamage ? damage != 0f : damage <= 0f || damage > 1000000f))
                return false;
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
            public bool VictimConsumed;
            public float NextArmAt;
            public Projectile SourceProjectile;
            public List<PixelCollider> ContactColliders;
            public readonly Queue<int> PendingVictims = new Queue<int>();
            public byte ClaimedVictims;
        }

        private sealed class ChallengeFriendlyFireHitResult
        {
            public ChallengeFriendlyFireWire.Event Value;
            public bool LocalDamageApplied;
            public bool LocalShotAdvanced;
        }

        private sealed class ChallengeFriendlyFireShotResult
        {
            public bool Stopped;
            public bool LocalShotStopped;
            public readonly Dictionary<uint, ChallengeFriendlyFireHitResult> Hits =
                new Dictionary<uint, ChallengeFriendlyFireHitResult>();
        }

        private const float ChallengeFriendlyFireArmReplay = 0.25f;
        private static readonly FieldInfo ChallengeFriendlyFirePiercedField =
            typeof(Projectile).GetField("m_hasPierced", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChallengeFriendlyFireHitCountField =
            typeof(Projectile).GetField("m_healthHaverHitCount", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ChallengeFriendlyFireImpactedField =
            typeof(Projectile).GetField("m_hasImpactedEnemy", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly Dictionary<ulong, ChallengeFriendlyFireArmedShot> challengeFriendlyFireArmed =
            new Dictionary<ulong, ChallengeFriendlyFireArmedShot>();
        private readonly Dictionary<ulong, ChallengeFriendlyFireShotResult> challengeFriendlyFireResults =
            new Dictionary<ulong, ChallengeFriendlyFireShotResult>();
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
                || shot == null || shot.frame == null || shot.ownerLease == null) return;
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
                    && shot.visual != null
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
                if (value.HitIndex < armed.HitIndex) return null;
                if (value.HitIndex > armed.HitIndex)
                {
                    armed.HitIndex = value.HitIndex;
                    armed.ClaimSent = false;
                    armed.HitPending = false;
                }
                armed.Damage = value.Damage;
                armed.Flags = value.Flags;
                armed.DamageTypes = value.DamageTypes;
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
                NextArmAt = Time.unscaledTime + ChallengeFriendlyFireArmReplay
            };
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
                HitIndex = armed.HitIndex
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
                HitIndex = armed.HitIndex
            };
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
            if (value.Kind == ChallengeFriendlyFireWire.Hit
                || value.Kind == ChallengeFriendlyFireWire.Stop) ChallengeFriendlyFireApplyResult(value);
        }

        private void HandleClientChallengeFriendlyFirePacket(byte[] packet, Peer connection)
        {
            ChallengeFriendlyFireWire.Event value;
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0
                || !ChallengeFriendlyFireWire.TryRead(packet, out value)) return;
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
                    ChallengeFriendlyFireAcceptResult(ownerShot, ChallengeFriendlyFireWire.Hit,
                        ownerShot.PendingVictims.Dequeue());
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
                    armed.PendingVictims.Enqueue(connection.assignedSlot);
                    return;
                }
                ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit,
                    connection.assignedSlot);
            }
            else ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Stop, 0);
        }

        private void TickChallengeFriendlyFire(float dt)
        {
            if (!sessionStarted) return;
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
                int localSlot = IsClient ? mySlot : 0;
                if (armed.OwnerSlot == localSlot)
                {
                    if (armed.VisualEnded) continue;
                    if (Time.unscaledTime >= armed.NextArmAt) ChallengeFriendlyFireSendArm(armed);
                    continue;
                }
                if (armed.VisualEnded || armed.ClaimSent || armed.VictimConsumed) continue;
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (!ChallengeFriendlyFireLocalPlayerEligible(local, group)) continue;
                PlayerShot shot;
                if (!teammateShots.TryGetValue(key, out shot)
                    || !ChallengeFriendlyFireShotTouchesPlayer(armed, shot, local)) continue;
                armed.ClaimSent = true;
                if (IsClient) SendChallengeFriendlyFireRequest(armed, ChallengeFriendlyFireWire.Claim);
                else if (armed.HitPending)
                {
                    armed.ClaimedVictims |= (byte)(1 << localSlot);
                    armed.PendingVictims.Enqueue(localSlot);
                }
                else ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit, 0);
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
                if (collider.CanCollideWith(hitbox) && collider.Overlaps(hitbox)) return true;
            }
            return false;
        }

        private void ChallengeFriendlyFireAcceptResult(ChallengeFriendlyFireArmedShot armed, byte kind,
            int victimSlot)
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
                HitIndex = armed.HitIndex
            };
            ChallengeFriendlyFireApplyResult(value);
            BroadcastWorldPacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, value));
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
                    Vector2 direction = sourceShot != null && sourceShot.frame != null
                        ? sourceShot.frame.velocity : Vector2.zero;
                    local.healthHaver.ApplyDamage(value.Damage, direction,
                        "etgm-friendly-fire-" + value.OwnerSlot, (CoreDamageTypes)value.DamageTypes,
                        (value.Flags & ChallengeFriendlyFireWire.BlackBullet) != 0
                            ? DamageCategory.BlackBullet : DamageCategory.Normal,
                        false, local.specRigidbody.HitboxPixelCollider,
                        (value.Flags & ChallengeFriendlyFireWire.IgnoreDamageCaps) != 0);
                }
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
                    projectile.DieInAir();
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
            endedTeammateShots.Add(key);
            ChallengeFriendlyFireForget(key);
            DestroyTeammateShot(key);
        }

        private void ChallengeFriendlyFireVisualEnded(ulong key)
        {
            ChallengeFriendlyFireArmedShot armed;
            if (!challengeFriendlyFireArmed.TryGetValue(key, out armed)) return;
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
            challengeFriendlyFireTickKeys.Clear();
            challengeFriendlyFireBlankCapture.Clear();
        }
    }
}
