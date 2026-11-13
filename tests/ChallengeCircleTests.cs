using System;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;
using ChallengeBinding = EtgMultiplayer.EtgMultiplayerPlugin.ChallengeBinding;
using ChallengeRoomGroup = EtgMultiplayer.EtgMultiplayerPlugin.ChallengeRoomGroup;

internal static class ChallengeCircleTests
{
    private static int checks;

    public static int Main()
    {
        TestTellWire();
        TestSinglePacketLinks();
        TestHostUsesNativeRingAndRealIds();
        TestHostRegistersUnmappedProjectilesAtCallback();
        TestHostReplayAndTellEnd();
        TestHostZeroTellWave();
        TestHostOnBulletWaveTracking();
        TestHostSendsCapturedIdsAfterLateMappingDrop();
        TestClientBindsBodiesWithoutCreatingProjectiles();
        TestClientBindsExistingAndLateBodies();
        TestClientFillsLateMiddleNeighbor();
        TestClientKeepsRetiredGap();
        TestClientReplayAndTellOrder();
        TestClientTellWaitsForLocalEnd();
        TestClientEndedTellDoesNotSpawn();
        TestProjectileAndGroupCleanup();
        TestInstallInterfaces();
        Console.WriteLine("CHALLENGE-CIRCLE-CHECKS " + checks);
        return checks > 0 ? 0 : 1;
    }

    private static void TestTellWire()
    {
        byte[] packet = ChallengeCircleWire.WriteTell(255, 42, 7u, 9u, 3,
            1.25f, -2.5f, 0.5f, 0f, 0f, 0f, 1f, true);
        Check(packet.Length == ChallengeCircleWire.TellSize && packet[4] == 0xEE && packet[7] == 255, "tell-size");
        ChallengeCircleWire.Packet parsed;
        Check(ChallengeCircleWire.TryRead(packet, 255, out parsed), "tell-read");
        Check(ChallengeCircleWire.IsShapeValid(packet, 255), "tell-shape-valid");
        Check(parsed.TellActive, "tell-active");
        Check(parsed.Kind == ChallengeCircleWire.Tell, "tell-kind");
        Check(parsed.Room == 42 && parsed.Generation == 7u && parsed.Wave == 9u
            && parsed.CatalogId == 3, "tell-identity");
        Check(Math.Abs(parsed.X - 1.25f) < 0.0001f && Math.Abs(parsed.Y + 2.5f) < 0.0001f
            && Math.Abs(parsed.Z - 0.5f) < 0.0001f, "tell-position");
        Check(parsed.RotationW == 1f, "tell-rotation");
        Check(!ChallengeCircleWire.TryRead(packet, 254, out parsed), "tell-revision-gate");
        packet[26] = 1;
        Check(!ChallengeCircleWire.TryRead(packet, 255, out parsed), "tell-reserved-gate");
        packet[26] = 0;
        Array.Resize(ref packet, ChallengeCircleWire.TellSize - 1);
        Check(!ChallengeCircleWire.TryRead(packet, 255, out parsed), "tell-length-gate");
        byte[] shapeOnly = ChallengeCircleWire.WriteTell(255, 42, 7u, 9u, 3,
            1f, 2f, 0f, 0f, 0f, 0f, 1f, false);
        Array.Resize(ref shapeOnly, ChallengeCircleWire.HeaderSize);
        Check(ChallengeCircleWire.IsShapeValid(shapeOnly, 255), "outer-shape-minimal");
        Check(!ChallengeCircleWire.TryRead(shapeOnly, 255, out parsed), "handler-full-read");
        Check(ChallengeCircleWire.IsShapeValid(new byte[ChallengeCircleWire.HeaderSize], 255),
            "outer-shape-length-only");
        Check(!ChallengeCircleWire.IsShapeValid(new byte[ChallengeCircleWire.HeaderSize - 1], 255),
            "outer-shape-minimum");
    }

    private static void TestSinglePacketLinks()
    {
        uint[] ids = new uint[12];
        for (int index = 0; index < ids.Length; index++) ids[index] = (uint)(index + 1);
        ChallengeCircleWire.LinkWave source = new ChallengeCircleWire.LinkWave
        {
            Room = 12,
            Generation = 4u,
            Wave = 8u,
            CatalogId = 2,
            ProjectileIds = ids
        };
        byte[] packet = ChallengeCircleWire.WriteLinks(255, source);
        Check(packet != null && packet.Length <= WireProtocol.MaxInnerPayload, "links-single-mtu");
        Check(packet.Length == ChallengeCircleWire.HeaderSize + ids.Length * 4, "links-single-size");
        Check(BitConverter.ToUInt16(packet, 22) == ids.Length && packet[24] == 0 && packet[25] == 1,
            "links-single-header");
        ChallengeCircleWire.Packet parsed;
        Check(ChallengeCircleWire.TryRead(packet, 255, out parsed), "links-read");
        Check(parsed.ProjectileIds.Length == ids.Length, "links-single-count");
        for (int index = 0; index < ids.Length; index++)
            Check(parsed.ProjectileIds[index] == ids[index], "links-order-" + index);
        byte[] shortPacket = (byte[])packet.Clone();
        Array.Resize(ref shortPacket, shortPacket.Length - 4);
        ChallengeCircleWire.Packet ignored;
        Check(!ChallengeCircleWire.TryRead(shortPacket, 255, out ignored), "links-short-packet");
    }

    private static void TestHostUsesNativeRingAndRealIds()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        ChallengeRoomGroup group = NewGroup(plugin, 42, 7u, 9, out modifier);
        Projectile[] projectiles = NewUnregisteredHostProjectiles(4);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        GameObject tell = new GameObject();
        EtgMultiplayerPlugin.CircleBurstTellSpawned(modifier.tellVFX,
            new Vector3(3f, 4f, 0f), new Quaternion(0f, 0f, 0f, 1f), tell);
        Check(plugin.SentPackets.Count == 1, "host-tell-sent");
        ChallengeCircleWire.Packet tellPacket;
        Check(ChallengeCircleWire.TryRead(plugin.SentPackets[0], 255, out tellPacket)
            && tellPacket.Kind == ChallengeCircleWire.Tell, "host-tell-packet");
        Check(tellPacket.Room == 42 && tellPacket.Generation == 7u && tellPacket.CatalogId == 9,
            "host-tell-group");
        Check(tellPacket.X == 3f && tellPacket.Y == 4f, "host-tell-pose");
        Bullet[] bullets = AddCircleBankEntries(modifier, projectiles, "ring");
        ChainLightningModifier[] links = AddNativeCircleBurstBullets(modifier, projectiles, bullets);
        for (int index = 0; index < links.Length; index++)
        {
            Check(links[index].ForcedLinkProjectile == projectiles[(index + links.Length - 1) % links.Length],
                "host-native-forward-" + index);
            Check(links[index].BackLinkProjectile == projectiles[(index + 1) % links.Length],
                "host-native-back-" + index);
        }
        uint[] expectedIds = HostIds(plugin, projectiles);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(plugin.SentPackets.Count == 2, "host-links-sent");
        ChallengeCircleWire.Packet linkPacket;
        Check(ChallengeCircleWire.TryRead(plugin.SentPackets[1], 255, out linkPacket)
            && linkPacket.Kind == ChallengeCircleWire.Links, "host-links-packet");
        Check(linkPacket.ProjectileIds.Length == 4, "host-links-count");
        for (int index = 0; index < expectedIds.Length; index++)
            Check(linkPacket.ProjectileIds[index] == expectedIds[index], "host-real-id-order-" + index);
        Check(plugin.HostProjectileRegistrations.Count == 4, "host-four-registrations");
        for (int index = 0; index < plugin.HostProjectileRegistrations.Count; index++)
        {
            EtgMultiplayerPlugin.HostProjectileRegistration registration =
                plugin.HostProjectileRegistrations[index];
            Check(registration.kind == 4 && registration.template == 9
                && registration.module == (byte)index
                && registration.variant == (byte)ChallengeModeType.ChallengeMode,
                "host-registration-parameters-" + index);
        }
        Check(group.Bindings[0].Modifier == modifier, "host-binding-identity");
    }

    private static void TestHostRegistersUnmappedProjectilesAtCallback()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 42, 7u, 9, out modifier);
        modifier.tellVFX = null;
        Projectile[] projectiles = NewUnregisteredHostProjectiles(3);
        Check(plugin.hostProjectileIds.Count == 0, "host-callback-bodies-unregistered");
        Bullet[] bullets = AddCircleBankEntries(modifier, projectiles, "unmapped");
        AddNativeCircleBurstBullets(modifier, projectiles, bullets);
        Check(plugin.hostProjectileIds.Count == 3, "host-callback-registers-every-body");
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChallengeCircleWire.Packet linksPacket = LastPacket(plugin, ChallengeCircleWire.Links);
        Check(linksPacket != null && linksPacket.ProjectileIds.Length == 3,
            "host-callback-builds-links-from-registration");
    }

    private static void TestHostReplayAndTellEnd()
    {
        ResetFakes();
        Time.unscaledTime = 10f;
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 44, 7u, 9, out modifier);
        Projectile[] projectiles = NewUnregisteredHostProjectiles(3);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        GameObject tell = new GameObject();
        EtgMultiplayerPlugin.CircleBurstTellSpawned(modifier.tellVFX,
            new Vector3(3f, 4f, 0f), new Quaternion(0f, 0f, 0f, 1f), tell);
        Bullet[] bullets = AddCircleBankEntries(modifier, projectiles, "replay");
        AddNativeCircleBurstBullets(modifier, projectiles, bullets);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(plugin.SentPackets.Count == 2, "host-initial-tell-and-links");
        Time.unscaledTime = 10.49f;
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(plugin.SentPackets.Count == 2, "host-replay-not-early");
        Time.unscaledTime = 10.51f;
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(plugin.SentPackets.Count == 4, "host-replays-current-fact");
        tell.activeSelf = false;
        Time.unscaledTime = 11.02f;
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChallengeCircleWire.Packet lastTell = LastPacket(plugin, ChallengeCircleWire.Tell);
        Check(lastTell != null && !lastTell.TellActive, "host-real-tell-end");
    }

    private static void TestHostZeroTellWave()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 47, 7u, 9, out modifier);
        modifier.tellVFX = null;
        Projectile[] projectiles = NewUnregisteredHostProjectiles(3);
        Bullet[] bullets = AddCircleBankEntries(modifier, projectiles, "zero-tell");
        AddNativeCircleBurstBullets(modifier, projectiles, bullets);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(plugin.SentPackets.Count == 1, "zero-tell-wave-packet");
        ChallengeCircleWire.Packet linksPacket;
        Check(ChallengeCircleWire.TryRead(plugin.SentPackets[0], 255, out linksPacket)
            && linksPacket.Kind == ChallengeCircleWire.Links, "zero-tell-builds-links");
    }

    private static void TestHostOnBulletWaveTracking()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 50, 7u, 9, out modifier);
        modifier.tellVFX = null;
        Projectile[] first = NewUnregisteredHostProjectiles(3);
        Bullet[] firstBullets = AddCircleBankEntries(modifier, first, "first-wave");
        AddNativeCircleBurstBullets(modifier, first, firstBullets);
        plugin.SentPackets.Clear();
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChallengeCircleWire.Packet firstWave = LastPacket(plugin, ChallengeCircleWire.Links);
        Check(firstWave != null && firstWave.Wave == 1u, "native-bullets-share-wave");
        modifier.ResetNativeLinks();
        Projectile[] second = NewUnregisteredHostProjectiles(3);
        Bullet[] secondBullets = AddCircleBankEntries(modifier, second, "second-wave");
        AddNativeCircleBurstBullets(modifier, second, secondBullets);
        plugin.SentPackets.Clear();
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChallengeCircleWire.Packet secondWave = LastPacket(plugin, ChallengeCircleWire.Links);
        Check(secondWave != null && secondWave.Wave == 2u, "native-cleanup-starts-next-wave");
    }

    private static void TestHostSendsCapturedIdsAfterLateMappingDrop()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 54, 13u, 10, out modifier);
        modifier.tellVFX = null;
        Projectile[] projectiles = NewUnregisteredHostProjectiles(12);
        Check(plugin.hostProjectileIds.Count == 0, "host-captured-bodies-unregistered");
        Bullet[] bullets = AddCircleBankEntries(modifier, projectiles, "captured");
        AddNativeCircleBurstBullets(modifier, projectiles, bullets);
        Check(plugin.HostProjectileRegistrations.Count == 12, "host-captured-twelve-registrations");
        for (int index = 0; index < plugin.HostProjectileRegistrations.Count; index++)
        {
            EtgMultiplayerPlugin.HostProjectileRegistration registration =
                plugin.HostProjectileRegistrations[index];
            Check(registration.kind == 4 && registration.template == 10
                && registration.module == (byte)index
                && registration.variant == (byte)ChallengeModeType.ChallengeMode,
                "host-captured-registration-" + index);
        }
        uint[] expectedIds = HostIds(plugin, projectiles);
        plugin.hostProjectileIds.Remove(projectiles[11]);
        Check(plugin.hostProjectileIds.Count == 11, "host-captured-late-mapping-retired");
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChallengeCircleWire.Packet linksPacket = LastPacket(plugin, ChallengeCircleWire.Links);
        Check(linksPacket != null, "host-captured-links-sent-after-late-mapping-drop");
        Check(linksPacket.ProjectileIds.Length == 12, "host-captured-links-keep-all-twelve-ids");
        for (int index = 0; index < linksPacket.ProjectileIds.Length; index++)
            Check(linksPacket.ProjectileIds[index] == expectedIds[index],
                "host-captured-link-id-" + index);
    }

    private static void TestClientBindsBodiesWithoutCreatingProjectiles()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        ChallengeRoomGroup group = NewGroup(plugin, 42, 7u, 9, out modifier);
        Projectile[] projectiles = NewRemoteProjectiles(plugin, 300u, 4);
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(42, 7u, 9, 3f, 4f));
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(42, 7u, 9,
            new uint[] { 300u, 301u, 302u, 303u }));
        Check(SpawnManager.SpawnVfxCalls == 1, "client-real-tell-spawn");
        Check(SpawnManager.LastSpawnedVfx.name == modifier.tellVFX.name, "client-tell-identity");
        Check(SpawnManager.SpawnProjectileCalls == 0, "client-no-second-ring");
        Check(plugin.remoteProjectiles.Count == 4, "client-existing-bodies-only");
        ChainLightningModifier[] links = new ChainLightningModifier[4];
        for (int index = 0; index < projectiles.Length; index++)
        {
            links[index] = projectiles[index].gameObject.GetComponent<ChainLightningModifier>();
            Check(links[index] != null, "client-native-chain-" + index);
            Check(links[index].DamagesPlayers && !links[index].DamagesEnemies, "client-player-only-" + index);
            Check(links[index].damagePerHit == 0.5f && links[index].damageCooldown == 1f,
                "client-damage-config-" + index);
            Check(links[index].damageTypes == CoreDamageTypes.Electric, "client-electric-" + index);
            Check(links[index].UseForcedLinkProjectile, "client-forced-link-" + index);
            Check(links[index].LinkVFXPrefab == modifier.ChainLightningVFX, "client-vfx-" + index);
            Check(links[index].ForcedLinkProjectile == projectiles[(index + 3) % 4],
                "client-forward-" + index);
            Check(links[index].BackLinkProjectile == projectiles[(index + 1) % 4],
                "client-back-" + index);
        }
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        tk2dBaseSprite tellSprite = SpawnManager.LastSpawnedVfx.GetComponent<tk2dBaseSprite>();
        Check(tellSprite != null && tellSprite.PlaceCalls == 1, "client-tell-anchor-tick");
        Check(tellSprite.AnchoredPosition.x == 3f && tellSprite.AnchoredPosition.y == 4f,
            "client-tell-real-position");
        Check(group.Bindings[0].CatalogId == 9u, "client-catalog-binding");
    }

    private static void TestClientBindsExistingAndLateBodies()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 45, 8u, 4, out modifier);
        Projectile[] projectiles = NewRemoteProjectiles(plugin, 400u, 3);
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(45, 8u, 4, 5f, 6f));
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(45, 8u, 4,
            new uint[] { 400u, 401u, 402u, 403u }));
        ChainLightningModifier first = projectiles[0].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier second = projectiles[1].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier third = projectiles[2].gameObject.GetComponent<ChainLightningModifier>();
        Check(first != null && second != null && third != null, "client-binds-existing-bodies");
        Check(first.ForcedLinkProjectile == null && first.BackLinkProjectile == projectiles[1],
            "client-missing-last-forward-null");
        Check(third.ForcedLinkProjectile == projectiles[1] && third.BackLinkProjectile == null,
            "client-missing-last-back-null");
        Projectile fourth = NewRemoteProjectile(plugin, 403u);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChainLightningModifier late = fourth.gameObject.GetComponent<ChainLightningModifier>();
        Check(late != null, "client-binds-late-body");
        Check(first.ForcedLinkProjectile == fourth && third.BackLinkProjectile == fourth,
            "client-restores-late-ring-neighbors");
        Check(late.ForcedLinkProjectile == projectiles[2] && late.BackLinkProjectile == projectiles[0],
            "client-late-body-links-original-neighbors");
    }

    private static void TestClientFillsLateMiddleNeighbor()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 51, 10u, 6, out modifier);
        Projectile[] projectiles = new Projectile[4];
        projectiles[0] = NewRemoteProjectile(plugin, 920u);
        projectiles[2] = NewRemoteProjectile(plugin, 922u);
        projectiles[3] = NewRemoteProjectile(plugin, 923u);
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(51, 10u, 6, 5f, 6f));
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(51, 10u, 6,
            new uint[] { 920u, 921u, 922u, 923u }));
        ChainLightningModifier first = projectiles[0].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier third = projectiles[2].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier fourth = projectiles[3].gameObject.GetComponent<ChainLightningModifier>();
        Check(first != null && third != null && fourth != null, "client-middle-gap-existing-links");
        Check(first.BackLinkProjectile == null && third.ForcedLinkProjectile == null,
            "client-middle-gap-not-crossed");
        projectiles[1] = NewRemoteProjectile(plugin, 921u);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChainLightningModifier middle = projectiles[1].gameObject.GetComponent<ChainLightningModifier>();
        Check(middle != null, "client-late-middle-bound");
        Check(first.BackLinkProjectile == projectiles[1] && third.ForcedLinkProjectile == projectiles[1],
            "client-late-middle-fills-original-neighbors");
        Check(middle.ForcedLinkProjectile == projectiles[0] && middle.BackLinkProjectile == projectiles[2],
            "client-late-middle-own-neighbors");
        Check(fourth.ForcedLinkProjectile == projectiles[2] && fourth.BackLinkProjectile == projectiles[0],
            "client-late-middle-keeps-other-adjacency");
    }

    private static void TestClientKeepsRetiredGap()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 52, 11u, 7, out modifier);
        Projectile[] projectiles = NewRemoteProjectiles(plugin, 910u, 12);
        uint[] ids = new uint[12];
        for (int index = 0; index < ids.Length; index++) ids[index] = 910u + (uint)index;
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(52, 11u, 7, 3f, 4f));
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(52, 11u, 7, ids));
        int retires = 5;
        ChainLightningModifier retired = projectiles[retires].gameObject.GetComponent<ChainLightningModifier>();
        plugin.remoteProjectiles.Remove(ids[retires]);
        plugin.removedProjectileIds.Add(ids[retires]);
        EtgMultiplayerPlugin.CircleBurstProjectileDespawned(projectiles[retires]);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        ChainLightningModifier first = projectiles[0].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier left = projectiles[retires - 1].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier right = projectiles[retires + 1].gameObject.GetComponent<ChainLightningModifier>();
        ChainLightningModifier last = projectiles[11].gameObject.GetComponent<ChainLightningModifier>();
        Check(retired.Destroyed && !retired.enabled, "client-retired-link-released");
        Check(left.BackLinkProjectile == null && right.ForcedLinkProjectile == null,
            "client-retired-gap-not-crossed");
        Check(left.ForcedLinkProjectile == projectiles[retires - 2]
            && right.BackLinkProjectile == projectiles[retires + 2],
            "client-retired-gap-keeps-adjacent-live-links");
        Check(first.ForcedLinkProjectile == projectiles[11] && first.BackLinkProjectile == projectiles[1],
            "client-retired-first-keeps-ring-neighbors");
        Check(last.ForcedLinkProjectile == projectiles[10] && last.BackLinkProjectile == projectiles[0],
            "client-retired-gap-keeps-live-ring");
        for (int index = 0; index < projectiles.Length; index++)
        {
            ChainLightningModifier link = projectiles[index].gameObject.GetComponent<ChainLightningModifier>();
            Check(index == retires ? link.Destroyed : link != null && link.enabled,
                "client-twelve-live-neighbor-" + index);
        }
        Projectile replayed = NewRemoteProjectile(plugin, ids[retires]);
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(replayed.gameObject.GetComponent<ChainLightningModifier>() == null,
            "client-retired-id-does-not-rebind");
        Check(left.BackLinkProjectile == null && right.ForcedLinkProjectile == null,
            "client-retired-id-does-not-cross-gap");
    }

    private static void TestClientReplayAndTellOrder()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 48, 7u, 9, out modifier);
        NewRemoteProjectiles(plugin, 600u, 3);
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(48, 7u, 9,
            new uint[] { 600u, 601u, 602u }));
        Check(SpawnManager.SpawnVfxCalls == 0, "links-first-does-not-tell");
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(48, 7u, 9, 3f, 4f));
        Check(SpawnManager.SpawnVfxCalls == 0, "expired-active-tell-after-links-ignored");
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 2u, 9, 3f, 4f, true));
        Check(SpawnManager.SpawnVfxCalls == 1, "same-wave-tell-replay-no-spawn");
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 2u, 9, 7f, 8f, true));
        Check(SpawnManager.SpawnVfxCalls == 1, "same-wave-tell-once");
        Check(SpawnManager.LastSpawnedVfx.transform.position.x == 7f
            && SpawnManager.LastSpawnedVfx.transform.position.y == 8f, "same-wave-tell-updates-pose");
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 1u, 9, 11f, 12f, true));
        Check(SpawnManager.SpawnVfxCalls == 1, "older-wave-ignored");
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 3u, 9, 9f, 10f, true));
        Check(SpawnManager.SpawnVfxCalls == 2, "newer-wave-replaces");
        GameObject currentTell = SpawnManager.LastSpawnedVfx;
        int despawnsBeforeEnd = SpawnManager.DespawnCalls;
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 3u, 9, 9f, 10f, false));
        Check(SpawnManager.DespawnCalls == despawnsBeforeEnd + 1 && !currentTell.activeSelf,
            "ended-tell-consumes-current");
        Invoke(plugin, "HandleCircleBurstChallengePacket",
            TellPacketWave(48, 7u, 3u, 9, 13f, 14f, true));
        Check(SpawnManager.SpawnVfxCalls == 2, "ended-tell-not-relit");
    }

    private static void TestClientEndedTellDoesNotSpawn()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 49, 7u, 9, out modifier);
        NewRemoteProjectiles(plugin, 700u, 3);
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(49, 7u, 9,
            new uint[] { 700u, 701u, 702u }));
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(49, 7u, 9, 1f, 2f, false));
        Check(SpawnManager.SpawnVfxCalls == 0, "ended-tell-late-no-spawn");
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(49, 7u, 9, 1f, 2f, true));
        Check(SpawnManager.SpawnVfxCalls == 0, "active-after-ended-ignored");
    }

    private static void TestClientTellWaitsForLocalEnd()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        NewGroup(plugin, 53, 12u, 8, out modifier);
        NewRemoteProjectiles(plugin, 940u, 3);
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(53, 12u, 8, 3f, 4f));
        GameObject tell = SpawnManager.LastSpawnedVfx;
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(53, 12u, 8,
            new uint[] { 940u, 941u, 942u }));
        Check(SpawnManager.DespawnCalls == 0 && tell.activeSelf,
            "client-links-keeps-local-live-tell");
        tell.activeSelf = false;
        Invoke(plugin, "TickCircleBurstChallenge", new object[0]);
        Check(SpawnManager.DespawnCalls == 1 && !tell.activeSelf,
            "client-local-tell-end-consumes-instance");
    }

    private static void TestProjectileAndGroupCleanup()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(true, true);
        CircleBurstChallengeModifier modifier;
        ChallengeRoomGroup group = NewGroup(plugin, 46, 9u, 5, out modifier);
        Projectile[] projectiles = NewRemoteProjectiles(plugin, 500u, 3);
        Invoke(plugin, "HandleCircleBurstChallengePacket", TellPacket(46, 9u, 5, 1f, 2f));
        Invoke(plugin, "HandleCircleBurstChallengePacket", LinksPacket(46, 9u, 5,
            new uint[] { 500u, 501u, 502u }));
        ChainLightningModifier first = projectiles[0].gameObject.GetComponent<ChainLightningModifier>();
        EtgMultiplayerPlugin.CircleBurstProjectileDespawned(projectiles[0]);
        Check(first.Destroyed && !first.enabled, "client-projectile-terminal-release");
        Invoke(plugin, "ClearCircleBurstChallenge", group);
        Check(SpawnManager.DespawnCalls == 1, "client-group-tell-cleanup");
        for (int index = 1; index < projectiles.Length; index++)
        {
            ChainLightningModifier link = projectiles[index].gameObject.GetComponent<ChainLightningModifier>();
            Check(link != null && link.Destroyed, "client-group-link-cleanup-" + index);
        }
    }

    private static void TestInstallInterfaces()
    {
        ResetFakes();
        EtgMultiplayerPlugin plugin = NewPlugin(false, true);
        Harmony harmony = new Harmony();
        Invoke(plugin, "InstallCircleBurstChallengeHooks", harmony);
        Check(harmony.Patches.Count == 3, "install-three-native-hooks");
        Check(harmony.PatchMethods.Contains("CircleBurstTellSpawned"), "install-tell-hook");
        Check(harmony.PatchMethods.Contains("CircleBurstBulletCreated"), "install-bullet-hook");
        Check(harmony.PatchMethods.Contains("CircleBurstProjectileDespawned"), "install-despawn-hook");
        Invoke(plugin, "ClearAllCircleBurstChallenge", new object[0]);
        Check(plugin.challengeRoomGroups.Count == 0, "clear-all-without-room-mutation");
    }

    private static EtgMultiplayerPlugin NewPlugin(bool client, bool session)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        plugin.IsClient = client;
        plugin.sessionStarted = session;
        return plugin;
    }

    private static ChallengeRoomGroup NewGroup(EtgMultiplayerPlugin plugin, int roomKey, uint generation,
        ushort catalogId, out CircleBurstChallengeModifier modifier)
    {
        RoomHandler room = new RoomHandler();
        room.area.basePosition = new IntVector2(roomKey, 0);
        FakeRoomLookup.Room = room;
        ChallengeRoomGroup group = new ChallengeRoomGroup
        {
            Room = room,
            Manager = new GameObject().AddComponent<ChallengeManager>(),
            Generation = generation
        };
        GameObject modifierObject = new GameObject();
        modifierObject.AddComponent<AIBulletBank>();
        modifier = modifierObject.AddComponent<CircleBurstChallengeModifier>();
        modifier.tellVFX = new GameObject();
        modifier.tellVFX.name = "circle-tell-" + roomKey;
        modifier.tellVFX.AddComponent<tk2dBaseSprite>();
        modifier.ChainLightningVFX = new GameObject();
        modifier.ChainLightningVFX.name = "circle-chain-" + roomKey;
        ChallengeBinding binding = new ChallengeBinding
        {
            Group = group,
            Modifier = modifier,
            CatalogId = catalogId,
            Started = true
        };
        group.Bindings.Add(binding);
        plugin.challengeRoomGroups[roomKey] = group;
        plugin.challengeModifierBindings[modifier] = binding;
        return group;
    }

    private static Projectile[] NewUnregisteredHostProjectiles(int count)
    {
        Projectile[] projectiles = new Projectile[count];
        for (int index = 0; index < projectiles.Length; index++)
        {
            GameObject gameObject = new GameObject();
            gameObject.name = "host-callback-" + index;
            projectiles[index] = gameObject.AddComponent<Projectile>();
        }
        return projectiles;
    }

    private static Bullet[] AddCircleBankEntries(CircleBurstChallengeModifier modifier,
        Projectile[] projectiles, string prefix)
    {
        AIBulletBank bank = modifier.GetComponent<AIBulletBank>();
        Bullet[] bullets = new Bullet[projectiles.Length];
        for (int index = 0; index < projectiles.Length; index++)
        {
            string bankName = prefix + "-" + index;
            bank.Bullets.Add(new AIBulletBank.Entry
            {
                Name = bankName,
                BulletObject = projectiles[index].gameObject
            });
            bullets[index] = new Bullet { BankName = bankName };
        }
        return bullets;
    }

    private static Projectile NewRemoteProjectile(EtgMultiplayerPlugin plugin, uint id)
    {
        GameObject go = new GameObject();
        go.name = "remote-" + id;
        Projectile projectile = go.AddComponent<Projectile>();
        plugin.remoteProjectiles[id] = new EtgMultiplayerPlugin.NetworkProjectile
        {
            id = id,
            projectile = projectile
        };
        return projectile;
    }

    private static Projectile[] NewRemoteProjectiles(EtgMultiplayerPlugin plugin, uint firstId, int count)
    {
        Projectile[] projectiles = new Projectile[count];
        for (int index = 0; index < count; index++)
            projectiles[index] = NewRemoteProjectile(plugin, firstId + (uint)index);
        return projectiles;
    }

    private static ChainLightningModifier[] AddNativeCircleBurstBullets(
        CircleBurstChallengeModifier modifier, Projectile[] projectiles, Bullet[] bullets)
    {
        ChainLightningModifier[] links = new ChainLightningModifier[projectiles.Length];
        for (int index = 0; index < projectiles.Length; index++)
        {
            links[index] = modifier.AddNativeBullet(projectiles[index]);
            EtgMultiplayerPlugin.CircleBurstBulletCreated(modifier, bullets[index], projectiles[index]);
        }
        modifier.CloseNativeRing();
        return links;
    }

    private static uint[] HostIds(EtgMultiplayerPlugin plugin, Projectile[] projectiles)
    {
        uint[] ids = new uint[projectiles.Length];
        for (int index = 0; index < projectiles.Length; index++)
            ids[index] = plugin.hostProjectileIds[projectiles[index]];
        return ids;
    }

    private static byte[] TellPacket(int room, uint generation, ushort catalogId, float x, float y)
    {
        return TellPacket(room, generation, catalogId, x, y, true);
    }

    private static byte[] TellPacket(int room, uint generation, ushort catalogId, float x, float y, bool active)
    {
        return TellPacketWave(room, generation, 1u, catalogId, x, y, active);
    }

    private static byte[] TellPacketWave(int room, uint generation, uint wave, ushort catalogId,
        float x, float y, bool active)
    {
        return ChallengeCircleWire.WriteTell(255, room, generation, wave, catalogId,
            x, y, 0f, 0f, 0f, 0f, 1f, active);
    }

    private static byte[] LinksPacket(int room, uint generation, ushort catalogId, uint[] ids)
    {
        ChallengeCircleWire.LinkWave wave = new ChallengeCircleWire.LinkWave
        {
            Room = room,
            Generation = generation,
            Wave = 1u,
            CatalogId = catalogId,
            ProjectileIds = ids
        };
        return ChallengeCircleWire.WriteLinks(255, wave);
    }

    private static ChallengeCircleWire.Packet LastPacket(EtgMultiplayerPlugin plugin, byte kind)
    {
        for (int index = plugin.SentPackets.Count - 1; index >= 0; index--)
        {
            ChallengeCircleWire.Packet packet;
            if (ChallengeCircleWire.TryRead(plugin.SentPackets[index], 255, out packet)
                && packet.Kind == kind) return packet;
        }
        return null;
    }

    private static void ResetFakes()
    {
        EtgMultiplayerPlugin.Instance = null;
        FakeRoomLookup.Room = null;
        SpawnManager.SpawnVfxCalls = 0;
        SpawnManager.SpawnProjectileCalls = 0;
        SpawnManager.DespawnCalls = 0;
        SpawnManager.LastSpawnedVfx = null;
        Time.unscaledTime = 0f;
    }

    private static object Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException(target.GetType().FullName, name);
        return method.Invoke(target, arguments);
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("CHECK FAILED: " + name);
        checks++;
    }
}
