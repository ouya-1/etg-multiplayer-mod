using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerWeaponsState
    {
        internal bool localAimDeadzoneLatched;
        internal bool localAimAngleInitialized;
        internal float localAimLatchedDegrees;
        internal int localAimLatchedGunId = -1;
        internal bool localPrimaryHandOffsetLatched;
        internal Vector2 localLastPrimaryHandOffset;
        internal bool localSecondaryHandOffsetLatched;
        internal Vector2 localLastSecondaryHandOffset;

        internal readonly Dictionary<int, float> remoteGunLogAt = new Dictionary<int, float>();

        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteGunVisual> remoteGunVisuals = new Dictionary<int, EtgMultiplayerPlugin.RemoteGunVisual>();
        // Plan #215 C2.1: one operation record per slot, bounded by the slot namespace
        // (0..MaxPeers); an origin change replaces the record, it is never appended beside a key.
        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteGunOperation> remoteGunOperations =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteGunOperation>();

        // #225: the second gun of a native dual pair is its own visual line.  Kept here (not on Peer)
        // so Mod.cs's pose/peer records and the primary gun drive stay byte-for-byte unchanged.
        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteGunVisual> remoteSecondaryGunVisuals =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteGunVisual>();
        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteSecondarySample> remoteSecondarySamples =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteSecondarySample>();
        internal readonly List<int> scratchSecondaryGunSlots = new List<int>();
        internal readonly Dictionary<ushort, EtgMultiplayerPlugin.GunVisualResource> gunVisualResources = new Dictionary<ushort, EtgMultiplayerPlugin.GunVisualResource>();

        internal ushort lastLocalGunId = EtgMultiplayerPlugin.NoRemoteGun;
        internal tk2dSpriteCollectionData lastLocalGunCollection;
        internal long localGunSwitches;
        // #225: the descriptor-level identity of the secondary gun as last written.  A change here
        // (including pair appear/disappear) is what forces a descriptor on its own; the per-sample
        // sprite is not identity and must not churn the equipment revision.
        internal ushort lastLocalSecondaryGunId = EtgMultiplayerPlugin.NoRemoteGun;
        internal ushort lastLocalSecondaryBaseSprite;
        internal ushort lastLocalSecondaryCollectionHash;
        internal ushort lastLocalSecondaryContentHash;
        internal byte lastLocalSecondaryClipCount;
        internal bool lastLocalSecondaryPresent;
        internal long localSecondarySwitches;
        internal long secondaryPresenceSamples;
        internal long secondaryFooterMisses;
        internal long remoteSecondarySamplesReceived;
        internal long remoteSecondaryVisualsCreated, remoteSecondaryVisualsDisposed, remoteSecondaryRetired;
        internal long remoteSecondaryAwaitingDescriptor, remoteSecondarySpriteUpdates, remoteSecondarySpriteFallbacks;
        internal long remoteSecondaryCollectionMismatches;
        internal long remoteGunVisualsCreated, remoteGunVisualsDisposed, remoteGunFooterMisses;
        internal long remoteGunOutOfHandFrames;
        internal long remoteGunSpriteUpdates, remoteGunSpriteFallbacks;
        // Plan #215 C2.3 diagnostics: operation segments rebuilt from the footer, stale operation
        // ids dropped as delayed traffic, records replaced by an origin change, reload windows
        // opened, and Fire phases that arrived without a matching 0x77 shot.  The last number is
        // diagnostic only (momus 口径): it is never read by a pass/failure decision.
        internal long remoteGunOperationSegments, remoteGunOperationStale, remoteGunOperationResets;
        internal long remoteGunReloadWindows, remoteGunEmptyGuardedSamples;

        // These diagnostics accumulate for the lifetime of the weapons state, not the visual lease.
        private readonly DescriptorRefusalCore descriptorRefusals = new DescriptorRefusalCore();
        internal long descriptorCollectionUnresolved { get { return descriptorRefusals.CollectionUnresolved; } }
        internal long descriptorHashMismatch { get { return descriptorRefusals.HashMismatch; } }
        internal EtgMultiplayerPlugin.DescriptorRefusal descriptorLastRefusal { get { return descriptorRefusals.LastRefusal; } }

        internal void RefuseReceivedHash(ushort gun, ushort hash, ushort local, ushort sprite)
        {
            descriptorRefusals.ReceivedHashMismatch(this, gun, hash, local, sprite);
        }

        internal void RefuseReceivedCollection(ushort gun, ushort hash)
        {
            descriptorRefusals.ReceivedUnresolved(this, gun, hash);
        }

        internal void RefusePrimaryDrawHash(ushort gun, ushort hash, ushort local, ushort sprite)
        {
            descriptorRefusals.PrimaryHashMismatch(gun, hash, local, sprite);
        }

        internal void RefusePrimaryDrawCollection(ushort gun, ushort hash)
        {
            descriptorRefusals.PrimaryUnresolved(gun, hash);
        }

        internal void RefuseSecondaryDrawHash(ushort gun, ushort hash, ushort local, ushort sprite)
        {
            remoteSecondaryCollectionMismatches++;
            descriptorRefusals.SecondaryHashMismatch(gun, hash, local, sprite);
        }

        private sealed class DescriptorRefusalCore
        {
            private long descriptorCollectionUnresolved;
            private long descriptorHashMismatch;
            private EtgMultiplayerPlugin.DescriptorRefusal descriptorLastRefusal;

            internal long CollectionUnresolved { get { return descriptorCollectionUnresolved; } }
            internal long HashMismatch { get { return descriptorHashMismatch; } }
            internal EtgMultiplayerPlugin.DescriptorRefusal LastRefusal { get { return descriptorLastRefusal; } }

            // Only receipt also counts a refused packet, before publishing the diagnostic snapshot.
            internal void ReceivedHashMismatch(EtgMultiplayerWeaponsState owner, ushort gun, ushort hash, ushort local, ushort sprite)
            {
                descriptorHashMismatch++;
                owner.RefuseDescriptor();
                descriptorLastRefusal = new EtgMultiplayerPlugin.DescriptorRefusal { label = "gun",
                    gun = gun, hash = hash, local = local, sprite = sprite };
            }

            internal void ReceivedUnresolved(EtgMultiplayerWeaponsState owner, ushort gun, ushort hash)
            {
                descriptorCollectionUnresolved++;
                owner.RefuseDescriptor();
                descriptorLastRefusal = new EtgMultiplayerPlugin.DescriptorRefusal { gun = gun,
                    hash = hash, missing = " unresolved" };
            }

            internal void PrimaryHashMismatch(ushort gun, ushort hash, ushort local, ushort sprite)
            {
                descriptorHashMismatch++;
                descriptorLastRefusal = new EtgMultiplayerPlugin.DescriptorRefusal { label = "draw gun",
                    gun = gun, hash = hash, local = local, sprite = sprite };
            }

            internal void PrimaryUnresolved(ushort gun, ushort hash)
            {
                descriptorCollectionUnresolved++;
                descriptorLastRefusal = new EtgMultiplayerPlugin.DescriptorRefusal { gun = gun,
                    hash = hash, missing = " unresolved at draw" };
            }

            // Secondary failures have their own counter. Only the last observation is shared.
            internal void SecondaryHashMismatch(ushort gun, ushort hash, ushort local, ushort sprite)
            {
                descriptorLastRefusal = new EtgMultiplayerPlugin.DescriptorRefusal { label = "secondary gun",
                    gun = gun, hash = hash, local = local, sprite = sprite };
            }
        }

        internal long descriptorAccepted, descriptorStale, descriptorGated,
            descriptorRequestsSent, descriptorRequestsAnswered;
        // A record whose atlas this process cannot resolve is not drawable; a record whose *id* is
        // unknown here but whose atlas exists is (the mod-asset case).  Both are counted, and the
        // atlas lookup behind the second one is cached, so the search runs at most once per atlas.
        internal long descriptorResolvedByHash, descriptorDrawnFromHash, collectionIndexBuilds;
        internal readonly Dictionary<ushort, EtgMultiplayerPlugin.GunVisualResource> gunVisualResourcesByHash =
            new Dictionary<ushort, EtgMultiplayerPlugin.GunVisualResource>();
        internal readonly List<tk2dSpriteCollectionData> collectionIndex = new List<tk2dSpriteCollectionData>();
        // 同一枪 id 下原生允许的另一种图集形态（TransformGunSynergyProcessor 换图集但保留 id），
        // key=((ulong)gunId<<16)|atlasHash，与 gunVisualResourcesByHash 一样有界、命中时复验。
        internal readonly Dictionary<ulong, EtgMultiplayerPlugin.GunVisualResource> provenFormGunVisuals =
            new Dictionary<ulong, EtgMultiplayerPlugin.GunVisualResource>();
        internal readonly HashSet<ulong> provenFormGunVisualMisses = new HashSet<ulong>();
        internal bool collectionIndexReady;

        internal float gunAtlasRetryAt, gunAtlasPositiveRecheckAt;
        private readonly WeaponDescriptorPublicationCore publication = new WeaponDescriptorPublicationCore();
        internal float weaponFailureLogAt;
        internal ushort localEquipmentRevision { get { return publication.Revision; } }
        internal long descriptorRefused { get { return publication.Refused; } }
        internal bool DescriptorDue(float now) { return publication.Due(now); }
        internal void RefuseDescriptor() { publication.Refuse(); }
        internal void AdvanceEquipmentRevision() { publication.Advance(); }
        internal void InvalidatePublication() { publication.Invalidate(); }
        internal void PublishDescriptor(EtgMultiplayerPlugin plugin, uint? tick) { publication.Publish(this, plugin, tick); }

        internal bool PublishedSecondaryMatches(ushort id, ushort atlas, ushort content, byte count)
        {
            return publication.SecondaryMatches(id, atlas, content, count);
        }

        private sealed class WeaponDescriptorPublicationCore
        {
            private ushort localEquipmentRevision = 1;
            private float descriptorResendAt;
            private readonly byte[] weaponDescriptorScratchA = new byte[EtgMultiplayerPlugin.WeaponDescriptorSize];
            private readonly byte[] weaponDescriptorScratchB = new byte[EtgMultiplayerPlugin.WeaponDescriptorSize];
            private bool weaponDescriptorUseB;
            private int weaponDescriptorFailStreak;
            private int weaponDescriptorFailSuppressed;
            private bool weaponDescriptorHadFailure;
            private byte[] lastBuiltWeaponDescriptor;
            private long descriptorRefused;
            private const float DescriptorRetryMinSeconds = 0.25f;
            private const float DescriptorRetryMaxSeconds = 4.0f;
            private const float DescriptorResendSeconds = 2f;

            internal ushort Revision { get { return localEquipmentRevision; } }
            internal long Refused { get { return descriptorRefused; } }
            internal bool Due(float now) { return now >= descriptorResendAt; }
            internal void Refuse() { descriptorRefused++; }

            internal void Advance()
            {
                unchecked { localEquipmentRevision++; }
                if (localEquipmentRevision == 0) localEquipmentRevision = 1;
            }

            internal void Invalidate()
            {
                lastBuiltWeaponDescriptor = null;
                descriptorResendAt = 0f;
                weaponDescriptorFailStreak = 0;
                weaponDescriptorFailSuppressed = 0;
                weaponDescriptorHadFailure = false;
            }

            internal bool SecondaryMatches(ushort id, ushort atlas, ushort content, byte count)
            {
                byte[] pkt = lastBuiltWeaponDescriptor;
                return pkt != null && pkt.Length == EtgMultiplayerPlugin.WeaponDescriptorSize
                    && pkt[7] == EtgMultiplayerPlugin.WeaponDescriptorKindGun && pkt[57] == 1
                    && BitConverter.ToUInt16(pkt, 40) == id && BitConverter.ToUInt16(pkt, 44) == atlas
                    && BitConverter.ToUInt16(pkt, 46) == content && pkt[56] == count;
            }

            internal void Publish(EtgMultiplayerWeaponsState owner, EtgMultiplayerPlugin plugin, uint? poseTick)
            {
                ushort previousRevision = localEquipmentRevision;
                byte[] previousDescriptor = lastBuiltWeaponDescriptor;
                bool previousUseB = weaponDescriptorUseB;
                float now = Time.unscaledTime;
                float backoff = Mathf.Min(DescriptorRetryMaxSeconds,
                    DescriptorRetryMinSeconds * (1 << Math.Min(weaponDescriptorFailStreak, 4)));
                descriptorResendAt = now + backoff;
                try
                {
                    byte[] pkt = weaponDescriptorUseB ? weaponDescriptorScratchB : weaponDescriptorScratchA;
                    plugin.BuildWeaponDescriptor(pkt);
                    // Native content/character changes can occur without a gun or atlas switch.
                    if (lastBuiltWeaponDescriptor != null && !EtgMultiplayerPlugin.SameWeaponIdentity(lastBuiltWeaponDescriptor, pkt)
                        && BitConverter.ToUInt16(lastBuiltWeaponDescriptor, 8) == localEquipmentRevision)
                    {
                        Advance();
                        ProjectileWire.WriteUInt16(pkt, 8, localEquipmentRevision);
                    }
                    lastBuiltWeaponDescriptor = pkt;
                    weaponDescriptorUseB = !weaponDescriptorUseB;
                    if (poseTick.HasValue) ProjectileWire.WriteUInt32(pkt, 28, poseTick.Value);
                    if (plugin.BroadcastDescriptor(pkt))
                    {
                        if (weaponDescriptorHadFailure)
                        {
                            plugin.LogDescriptor("WEAPON: descriptor send recovered after " + weaponDescriptorFailStreak
                                + " failures (suppressed=" + weaponDescriptorFailSuppressed + ")");
                            weaponDescriptorHadFailure = false;
                            weaponDescriptorFailSuppressed = 0;
                        }
                        weaponDescriptorFailStreak = 0;
                        descriptorResendAt = now + DescriptorResendSeconds;
                        return;
                    }
                    weaponDescriptorFailStreak++;
                    weaponDescriptorHadFailure = true;
                    if (now >= owner.weaponFailureLogAt)
                    {
                        int suppressed = weaponDescriptorFailSuppressed;
                        weaponDescriptorFailSuppressed = 0;
                        owner.weaponFailureLogAt = now + 2f;
                        plugin.LogDescriptor("WEAPON: descriptor failed: send rejected (streak=" + weaponDescriptorFailStreak
                            + (suppressed > 0 ? " suppressed=" + suppressed : "") + ")");
                    }
                    else
                    {
                        weaponDescriptorFailSuppressed++;
                    }
                }
                catch (Exception error)
                {
                    weaponDescriptorFailStreak++;
                    weaponDescriptorHadFailure = true;
                    plugin.LogDescriptorFailure(error);
                }
                localEquipmentRevision = previousRevision;
                lastBuiltWeaponDescriptor = previousDescriptor;
                weaponDescriptorUseB = previousUseB;
            }
        }

        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteWeaponDescriptor> remoteGunDescriptors =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteWeaponDescriptor>();
        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteWeaponDescriptor> remoteWeaponDescriptorHeads =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteWeaponDescriptor>();
        internal readonly List<int> scratchGunSlots = new List<int>();

        internal readonly Dictionary<EtgMultiplayerPlugin.ChargePoolKey, VFXPool> remoteChargePools =
            new Dictionary<EtgMultiplayerPlugin.ChargePoolKey, VFXPool>();
        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteChargeState> remoteChargeStates =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteChargeState>();
        internal readonly List<int> scratchChargeSlots = new List<int>();
        internal long remoteChargeStarts, remoteChargeLevelChanges, remoteChargeSpawns,
            remoteChargeRetires, remoteChargeUnresolved, remoteChargeErrors;
        internal byte remoteChargeLastFlags;
        internal Vector2 remoteChargeLastAnchorOffset;
        internal string remoteChargeLastRetire = "";

        internal EtgMultiplayerPlugin.ShadowShotHand primaryShot, secondaryShot;
        internal ushort localOperationId;
        internal ushort localSecondaryOperationId;
        internal byte lastLocalPhase = EtgMultiplayerPlugin.PhaseIdle;
        internal byte lastSecondaryPhase = EtgMultiplayerPlugin.PhaseIdle;
        internal bool gunSwitchedThisSample;

        internal Gun localSwordGun;
        internal bool localSwordAnimWasPlaying;
        internal float localSlashLatchUntil;
        internal bool localSlashUnobservableLogged;

        internal float localPhaseStartedAt, secondaryPhaseStartedAt;

        internal readonly EtgMultiplayerPlugin.RemoteReloadOrigin[] remoteReloadOrigins = new EtgMultiplayerPlugin.RemoteReloadOrigin[EtgMultiplayerPlugin.MaxPeers + 1];

        internal int remoteReloadLogs;
        internal float remoteReloadLogAt;
        internal long remoteReloadShells, remoteReloadClips, remoteReloadCancelSkips, remoteReloadNoConfig;

        internal readonly Queue<EtgMultiplayerPlugin.GunVfxEvent> gunVfxEvents = new Queue<EtgMultiplayerPlugin.GunVfxEvent>();
        internal readonly Queue<EtgMultiplayerPlugin.GunVfxEvent> secondaryGunVfxEvents = new Queue<EtgMultiplayerPlugin.GunVfxEvent>();
        internal uint gunVfxOverrideAddress;
        // Bounded diagnostics: every count is written here and printed by DescribeRemoteGuns.
        internal long gunVfxCaptured;
        internal long gunVfxSpawned;
        internal long gunVfxFinalSpawned;
        internal long gunVfxCriticalSpawned;
        internal long gunVfxReloadSpawned;
        internal long gunVfxEmptySpawned;
        internal long gunVfxRetired;
        internal long gunVfxDropped;
        internal long gunVfxOverCap;
        // #228 reload-scene wire pending slot.  The native trigger hooks only set these two
        // fields; DrainGunVfxEvents (extracted product subset) publishes them into the footer
        // on the first non-fire sample and clears them.  Only one gun can be pending at a time:
        // a pending event for a gun that has already left the hand is dropped, because the
        // footer cannot name a gun that is not the current one.
        internal Gun reloadScenePendingGun;
        internal byte reloadScenePendingBits;
        // #228 reload-scene evidence counters.  Sender side: captured (native trigger hook) and
        // coalesced (a second event of the same kind while one is still pending).  Receiver
        // side: received events, template/prefab misses, spawned copies, replacements, kept
        // live shields, handoffs to the projectile channel, deduplicated re-samples, dropped
        // and retired copies.  None of these is referenced from extracted code (the offline
        // product subset only sees the two pending fields above).
        internal long reloadSceneCaptured;
        // RF-2 deferred count is incremented inside DrainGunVfxEvents, so this name must be part
        // of the extracted member whitelist together with the two pending fields (3 names total).
        internal long reloadSceneDeferred;
        internal long reloadSceneCoalesced;
        internal long reloadScenePendingDropped;
        internal long reloadSceneRecv;
        internal long reloadSceneSpawned;
        internal long reloadSceneReplaced;
        internal long reloadSceneKept;
        internal long reloadSceneHandoff;
        internal long reloadSceneNoRef;
        internal long reloadSceneDedup;
        internal long reloadSceneDropped;
        internal long reloadSceneRetired;
        internal long reloadSceneLogs;
        // #228 receiver peers: transient VFX copies live with the gun visual lease, placed
        // object copies (Amp/Shield) are per-slot and outlive a gun switch, so they use their
        // own bounded list per slot.
        internal readonly Dictionary<int, List<EtgMultiplayerPlugin.RemoteReloadSceneEntry>> remoteReloadScenes =
            new Dictionary<int, List<EtgMultiplayerPlugin.RemoteReloadSceneEntry>>();

        // The extracted members call only these two seams; InstallGunPresentationHooks wires them
        // to the native implementations below (the module that owns the offline product subset has
        // no VFXPool/SpawnManager stand-ins, so the native calls cannot live in extracted code).
        internal Action<int> remoteGunVfxReplay;
        internal Action<int> remoteGunVfxRetire;

        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteGunVfxLease> remoteGunVfxLeases =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteGunVfxLease>();
        internal readonly Dictionary<GameObject, EtgMultiplayerPlugin.RemoteGunVfxLease> remoteGunVfxOwners =
            new Dictionary<GameObject, EtgMultiplayerPlugin.RemoteGunVfxLease>();
        internal long gunVfxLogs;

        // ---- lane #229: Life Orb (gun 595) soul level, OverheadVFX and OnBurstGunVFX ---------
        //
        // GUN_STATE_FLAGS - the footer's state byte at WeaponFooterOffset + 7 (WeaponFooterOffset
        // is PacketSize + 8, the byte is written right after the aim angle):
        //   bit0 0x01 firing               (GunStateFlags)
        //   bit1 0x02 reloading            (GunStateFlags)
        //   bit2 0x04 charging             (GunStateFlags)
        //   bit3 0x08 dodge-rolling        (GunStateFlags)
        //   bit4 0x10 holstered / no gun   (GunStateFlags)
        //   bit5 0x20 gun not in hand      (GunStateFlags)
        //   bit6 0x40 LifeOrb soul level   1 = a soul is stored (full idle), 0 = none
        //                                  (*this ticket*; set/cleared only by the local
        //                                  LifeOrbGunModifier observation hooks in
        //                                  EtgMultiplayerActiveEffects.cs, written here)
        //   bit7 0x80 actual projectile shot (operation ID), never a held trigger or a VFX pool
        //
        // The level describes the sender's own local gun at this sample. Compatibility 290
        // carries the independent release pulse in phaseFlags bit7; this state byte and all
        // footer offsets retain their layout.
        internal byte lifeOrbStateBits;

        internal readonly Dictionary<int, EtgMultiplayerPlugin.RemoteLifeOrbState> remoteLifeOrbStates =
            new Dictionary<int, EtgMultiplayerPlugin.RemoteLifeOrbState>();
        internal long lifeOrbShown, lifeOrbReleased, lifeOrbRetired, lifeOrbMissed, lifeOrbSamples;
        internal long lifeOrbLogs;
        internal bool lifeOrbTemplateMissingLogged;
    }
}
