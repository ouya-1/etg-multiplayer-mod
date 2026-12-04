using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class ThreePlayerAgunimReflectEntry
    {
        public static int Main()
        {
            return EtgMultiplayerPlugin.RunThreePlayerAgunimReflectSuite();
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int agunimSuiteChecks, agunimSuiteFailures;

        private static void CheckAgunimCase(string name, Action body)
        {
            agunimSuiteChecks++;
            try
            {
                body();
                Console.WriteLine("PASS " + name);
            }
            catch (Exception error)
            {
                agunimSuiteFailures++;
                Console.WriteLine("FAIL " + name + ": " + error.GetBaseException().Message);
            }
        }

        private static Projectile CreateAgunimShot(AIActor enemy, int playerReflects)
        {
            Projectile p = new Projectile();
            p.specRigidbody.projectile = p;
            p.Owner = enemy;
            p.Shooter = enemy.specRigidbody;
            p.specRigidbody.RegisterSpecificCollisionException(enemy.specRigidbody);
            p.transform.position = new Vector3(4f, 6f, 0f);
            p.Direction = new Vector2(1f, 0f);
            p.Speed = 12f;
            p.LastVelocity = new Vector2(12f, 0f);
            p.specRigidbody.Velocity = new Vector2(12f, 0f);
            p.baseData.damage = 1f;
            p.collidesWithPlayer = true;
            p.collidesWithEnemies = false;
            p.IsReflectedBySword = false;
            p.agunimComponents = new[] { new AgunimReflectProjectile { TestPlayerReflects = playerReflects } };
            return p;
        }

        private static EtgMultiplayerPlugin SetupThreePlayerHost(int floor, out PlayerController hostPlayer,
            out Peer peer1, out PlayerController shadow1, out Peer peer2, out PlayerController shadow2,
            out AIActor agunimBoss)
        {
            StaticReferenceManager.AllProjectiles.Clear();
            shadowPlayerSet.Clear();
            EtgMultiplayerPlugin h = Plugin();
            h.IsClient = false;
            h.hosting = true;
            h.sessionStarted = true;
            h.hostFloorCounter = floor;
            h.myFloor = 0; // Intentionally differs from hostFloorCounter to verify host floor checks.
            hostPlayer = GameManager.Instance.PrimaryPlayer;
            hostPlayer.transform.position = new Vector3(10f, 10f, 0f);

            PeerHandle h1 = new PeerHandle { id = 101 };
            peer1 = new Peer
            {
                handle = h1,
                participantId = Guid.NewGuid(),
                incarnationId = Guid.NewGuid(),
                originBinding = 31u,
                connectionGeneration = 31u,
                assignedSlot = 1,
                loadedFloor = floor,
                contentVerified = true,
                hasPos = true,
                netPos = new Vector2(20f, 5f)
            };
            h.peers[h1] = peer1;
            shadow1 = new PlayerController();
            shadow1.specRigidbody.enabled = false;
            shadow1.transform.position = new Vector3(-99f, -99f, 0f);
            h.shadowPeers[1] = new ShadowPeerRig { pc = shadow1 };
            shadowPlayerSet.Add(shadow1);

            PeerHandle h2 = new PeerHandle { id = 102 };
            peer2 = new Peer
            {
                handle = h2,
                participantId = Guid.NewGuid(),
                incarnationId = Guid.NewGuid(),
                originBinding = 52u,
                connectionGeneration = 52u,
                assignedSlot = 2,
                loadedFloor = floor,
                contentVerified = true,
                hasPos = true,
                netPos = new Vector2(35f, 18f)
            };
            h.peers[h2] = peer2;
            shadow2 = new PlayerController();
            shadow2.specRigidbody.enabled = false;
            shadow2.transform.position = new Vector3(-88f, -88f, 0f);
            h.shadowPeers[2] = new ShadowPeerRig { pc = shadow2 };
            shadowPlayerSet.Add(shadow2);

            agunimBoss = new AIActor();
            h.enemyStates[7] = new EnemyState { actor = agunimBoss, floor = floor };
            return h;
        }

        private static byte[] BuildClientReflectedState(ProjectileReflectionLease lease,
            ProjectileReflectionParticipant reflectingPlayer, Vector3 pos, Vector2 dir, float speed,
            float damage, int playerReflects, out uint stateHash)
        {
            ProjectileReflectionActor actorId = new ProjectileReflectionActor(
                ProjectileReflectionActorKind.Player, 0, reflectingPlayer);
            ProjectileReflectionObservation obs = new ProjectileReflectionObservation
            {
                Owner = actorId,
                Shooter = actorId,
                X = pos.x,
                Y = pos.y,
                Z = pos.z,
                DirectionX = dir.x,
                DirectionY = dir.y,
                VelocityX = dir.x * speed,
                VelocityY = dir.y * speed,
                LastVelocityX = dir.x * speed,
                LastVelocityY = dir.y * speed,
                Speed = speed,
                Damage = damage,
                Angle = 0f,
                AdditionalScale = 1f,
                ScaleX = 1f,
                ScaleY = 1f,
                ScaleZ = 1f,
                DamageTypes = (int)CoreDamageTypes.None,
                SpriteId = 0,
                PlayerCollision = false,
                EnemyCollision = true,
                ProjectileCollision = false,
                Black = false
            };
            Projectile tmp = CreateAgunimShot(new AIActor(), playerReflects);
            ProjectileReflectionAgunimState agunimState;
            Require(ProjectileReflectionAgunimNative.TryCapture(tmp, out agunimState) && agunimState != null,
                "Failed to build valid Agunim state fixture.");
            byte[] bytes = ProjectileReflectionStateCodec.Encode(lease, obs, agunimState);
            Require(bytes != null, "Failed to encode reflection state.");
            stateHash = ProjectileReflectionObservationCodec.Hash(bytes);
            return bytes;
        }

        private static ProjectileReflectionGrant IssueGrant(HostProjectileReflection entry,
            ProjectileReflectionParticipant requester, ulong seq, uint releasedHash)
        {
            ProjectileReflectionRequest req = new ProjectileReflectionRequest(
                entry.authority.CurrentLease, requester, seq, seq, 0xCAFEBABEu);
            TransactionReceiveResult rx = entry.authority.Receive(req, requester, 10f + seq, true);
            Require(rx.Outcome == ReceiveOutcome.AcceptedInOrder, "Authority Receive must accept request (got " + rx.Outcome + ").");
            ProjectileReflectionGrant grant;
            bool ok = entry.authority.ConfirmReleased(req, entry.authority.Holder, releasedHash, out grant);
            Require(ok && grant != null, "Authority ConfirmReleased must issue grant.");
            return grant;
        }

        internal static int RunThreePlayerAgunimReflectSuite()
        {
            agunimSuiteChecks = 0;
            agunimSuiteFailures = 0;

            // 1. Positive: Host RegisterHostProjectile marks Agunim reflectable bullet IsReflectedBySword before first snapshot.
            CheckAgunimCase("host-register-agunim-sets-sword-flag-before-first-snapshot", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile shot = CreateAgunimShot(boss, 0);
                Require(!shot.IsReflectedBySword, "Precondition: Agunim shot starts with IsReflectedBySword=false.");
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                uint id = h.hostProjectileIds[shot];
                NetworkProjectile state = h.hostProjectiles[id];
                Require(shot.IsReflectedBySword, "Host registration must set IsReflectedBySword=true for Agunim reflectable projectiles.");
                Require((state.flags & 0x40) != 0, "First host snapshot flags must already carry 0x40 sword-reflect bit.");
            });

            // 2. Positive: Client ApplyProjectileVisual sets IsReflectedBySword=true for Agunim reflectable projectile even if wire flag 0x40 is 0.
            CheckAgunimCase("client-apply-visual-agunim-sets-sword-flag-even-when-wire-bit-clear", delegate
            {
                EtgMultiplayerPlugin c = Plugin();
                c.IsClient = true;
                c.hosting = false;
                Projectile replica = CreateAgunimShot(new AIActor(), 0);
                replica.IsReflectedBySword = false;
                NetworkProjectile state = new NetworkProjectile
                {
                    id = 500,
                    projectile = replica,
                    flags = 2, // collidesWithPlayer=true, 0x40 intentionally clear
                    damage = 1f,
                    visualPrimed = false
                };
                c.ApplyProjectileVisual(state);
                Require(replica.IsReflectedBySword, "Client ApplyProjectileVisual must force IsReflectedBySword=true for Agunim reflectable projectiles.");
            });

            // 3. Negative: Ordinary non-Agunim projectile must NOT get IsReflectedBySword=true on host or client when 0x40 is clear.
            CheckAgunimCase("non-agunim-projectile-does-not-get-sword-flag", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile regular = Shot();
                regular.Owner = boss;
                regular.Shooter = boss.specRigidbody;
                regular.IsReflectedBySword = false;
                h.RegisterHostProjectile(regular, 7, 0, 0, 0, 0);
                uint id = h.hostProjectileIds[regular];
                Require(!regular.IsReflectedBySword, "Non-Agunim host projectile must not gain IsReflectedBySword.");
                Require((h.hostProjectiles[id].flags & 0x40) == 0, "Non-Agunim host snapshot must not set 0x40.");

                EtgMultiplayerPlugin c = Plugin();
                c.IsClient = true;
                c.hosting = false;
                Projectile clientRegular = Shot();
                clientRegular.IsReflectedBySword = false;
                NetworkProjectile cState = new NetworkProjectile
                {
                    id = 501,
                    projectile = clientRegular,
                    flags = 2,
                    damage = 1f,
                    visualPrimed = false
                };
                c.ApplyProjectileVisual(cState);
                Require(!clientRegular.IsReflectedBySword, "Non-Agunim client projectile must not gain IsReflectedBySword when 0x40 is clear.");
            });

            // 4. Positive: Agunim lease queries preempt non-Agunim backlog and bypass the 4-per-tick cap.
            CheckAgunimCase("agunim-lease-query-preempts-non-agunim-backlog-and-4-cap", delegate
            {
                LeasePair pair = new LeasePair();
                pair.C.reflectionLeasePrefetch = true;
                // Add 10 ordinary projectiles first, then 2 Agunim projectiles behind them.
                List<uint> ordinaryIds = new List<uint>();
                for (int i = 0; i < 10; i++)
                {
                    Projectile p = pair.AddWorld();
                    ordinaryIds.Add(pair.H.hostProjectileIds[p]);
                }
                List<uint> agunimIds = new List<uint>();
                for (int i = 0; i < 2; i++)
                {
                    Projectile p = pair.AddWorld();
                    uint pid = pair.H.hostProjectileIds[p];
                    agunimIds.Add(pid);
                    pair.C.remoteProjectiles[pid].projectile.agunimComponents =
                        new[] { new AgunimReflectProjectile { TestPlayerReflects = 0 } };
                }
                pair.CP.leaseQueries.Clear();
                pair.CP.leaseQueryCursor = 0;
                ReplicaIn(pair.C, delegate
                {
                    pair.C.QueueProjectileReflectionLeaseQueries(pair.CP, 12.0f);
                });

                foreach (uint aid in agunimIds)
                    Require(pair.CP.leaseQueries.ContainsKey(aid),
                        "Urgent Agunim projectile must be queried immediately despite backlog.");
                int nonAgunimQueued = 0;
                foreach (uint oid in ordinaryIds)
                    if (pair.CP.leaseQueries.ContainsKey(oid)) nonAgunimQueued++;
                Require(nonAgunimQueued <= 4, "Non-Agunim queries must still be capped at 4 per tick (got " + nonAgunimQueued + ").");
            });

            // 5. Positive & Negative: Agunim retry bypasses 50ms retryDue throttle once RetrySeconds elapsed, but never spams within RetrySeconds.
            CheckAgunimCase("agunim-lease-retry-bypasses-50ms-gate-but-respects-retry-seconds", delegate
            {
                LeasePair pair = new LeasePair();
                pair.C.reflectionLeasePrefetch = true;
                Projectile pAgunim = pair.AddWorld();
                uint aid = pair.H.hostProjectileIds[pAgunim];
                NetworkProjectile agunimWorld = pair.C.remoteProjectiles[aid];
                agunimWorld.projectile.agunimComponents = new[] { new AgunimReflectProjectile { TestPlayerReflects = 0 } };

                Projectile pNormal = pair.AddWorld();
                uint nid = pair.H.hostProjectileIds[pNormal];
                NetworkProjectile normalWorld = pair.C.remoteProjectiles[nid];

                // Both previously attempted on this channel at t=10.0, and peer.lastLeaseQuery=11.0 (so at t=11.01 retryDue is false).
                pair.CP.leaseQueries.Clear();
                pair.CP.lastLeaseQuery = 11.0f;
                agunimWorld.reflectionLeaseChannel = pair.CP.delivery;
                agunimWorld.reflectionLeaseAttemptAt = 10.0f; // elapsed 1.01s >= RetrySeconds
                normalWorld.reflectionLeaseChannel = pair.CP.delivery;
                normalWorld.reflectionLeaseAttemptAt = 10.0f; // elapsed 1.01s >= RetrySeconds

                ReplicaIn(pair.C, delegate
                {
                    pair.C.QueueProjectileReflectionLeaseQueries(pair.CP, 11.01f);
                });
                Require(pair.CP.leaseQueries.ContainsKey(aid),
                    "Urgent Agunim retry must bypass 50ms retryDue gate after RetrySeconds.");
                Require(!pair.CP.leaseQueries.ContainsKey(nid), "Non-Agunim retry must still wait for 50ms retryDue gate.");

                // Negative: within RetrySeconds, even urgent Agunim must not be re-queried immediately after removal.
                pair.CP.leaseQueries.Remove(aid);
                ReplicaIn(pair.C, delegate
                {
                    pair.C.QueueProjectileReflectionLeaseQueries(pair.CP, 11.02f);
                });
                Require(!pair.CP.leaseQueries.ContainsKey(aid), "Urgent Agunim must still respect per-object RetrySeconds cooldown.");
            });

            // 6. Positive: 3-player Host reproduces Client Slot 2 Agunim reflection -> live Owner/Shooter migrated to shadowPeers[2], synced to netPos, PassiveReflectItem aims at Slot 2 not Host.
            CheckAgunimCase("host-reproduce-slot2-agunim-migrates-live-owner-shooter-and-position", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                Require(entry != null, "Host reflection entry must be created.");

                // Stop projectile as during an active remote grant.
                shot.enabled = false;
                shot.specRigidbody.enabled = false;
                ProjectileReflectionParticipant slot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding);
                ProjectileReflectionGrant grant = IssueGrant(entry, slot2, 1ul, 0x12345678u);

                uint resultHash;
                byte[] stateBytes = BuildClientReflectedState(grant.Lease, slot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out resultHash);

                int prevRemovals = shot.bulletScriptRemovals;
                int prevMaskUpdates = shot.collisionMaskUpdates;
                bool ok = h.ReproduceGrantedClientReflection(entry, grant, stateBytes, resultHash);
                Require(ok, "Host must reproduce valid Client Slot 2 Agunim reflection.");
                Require(ReferenceEquals(shot.Owner, s2), "Live projectile.Owner must be shadowPeers[2].pc (not Host PrimaryPlayer or boss).");
                Require(!ReferenceEquals(shot.Owner, hostPlayer), "Live projectile.Owner must NOT impersonate Host PrimaryPlayer.");
                Require(ReferenceEquals(shot.Shooter, s2.specRigidbody), "Live projectile.Shooter must be shadowPeers[2].pc.specRigidbody.");
                Require(!shot.allowSelfShooting, "projectile.allowSelfShooting must be false after handover.");
                Require(shot.bulletScriptRemovals == prevRemovals + 1, "RemoveBulletScriptControl must be called.");
                Require(shot.collisionMaskUpdates == prevMaskUpdates + 1, "UpdateCollisionMask must be called.");
                Require(!shot.specRigidbody.exceptions.Contains(boss.specRigidbody), "Old enemy owner collision exception must be deregistered.");
                Require(shot.specRigidbody.exceptions.Contains(s2.specRigidbody), "New shadow owner collision exception must be registered.");
                Require(!entry.adoptedIdentity, "entry.adoptedIdentity must be false so live owner is described directly.");
                Require(entry.applied != null && entry.applied.hash == resultHash, "Host captured live state hash must match client reported resultHash.");

                // Verify PassiveReflectItem direction target: shadow2 transform and rigidbody synced to peer2.netPos (35, 18), not Host (10, 10).
                Require(Math.Abs(s2.transform.position.x - 35f) < 0.001f && Math.Abs(s2.transform.position.y - 18f) < 0.001f,
                    "Shadow2 transform.position must sync to peer2.netPos (35, 18) for PassiveReflectItem direction.");
                Require(Math.Abs(s2.specRigidbody.UnitCenter.x - 35f) < 0.001f && Math.Abs(s2.specRigidbody.UnitCenter.y - 18f) < 0.001f,
                    "Shadow2 rigidbody position must sync to peer2.netPos (35, 18).");
            });

            // 7. Positive: Second rally handover from Client Slot 2 to Client Slot 1 deregisters Slot 2 and migrates live Owner/Shooter to Slot 1.
            CheckAgunimCase("host-second-rally-handover-slot2-to-slot1", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);

                // First reflection by Slot 2.
                shot.enabled = false;
                shot.specRigidbody.enabled = false;
                ProjectileReflectionParticipant slot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding);
                ProjectileReflectionGrant g1 = IssueGrant(entry, slot2, 1ul, 1u);
                uint hash1;
                byte[] bytes1 = BuildClientReflectedState(g1.Lease, slot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash1);
                Require(h.ReproduceGrantedClientReflection(entry, g1, bytes1, hash1), "First handover to Slot 2 must succeed.");
                Require(entry.authority.ReportApplied(g1, slot2, hash1), "ReportApplied first grant.");
                Require(entry.authority.ResumeAuthority(g1, slot2), "ResumeAuthority first grant.");

                // Second reflection by Slot 1 (e.g. 3-player rally).
                ProjectileReflectionParticipant slot1 = new ProjectileReflectionParticipant(1, p1.incarnationId, p1.originBinding);
                ProjectileReflectionGrant g2 = IssueGrant(entry, slot1, 1ul, hash1);
                uint hash2;
                byte[] bytes2 = BuildClientReflectedState(g2.Lease, slot1,
                    new Vector3(18f, 6f, 0f), new Vector2(1f, 0f), 20f, 35f, 2, out hash2);
                Require(h.ReproduceGrantedClientReflection(entry, g2, bytes2, hash2), "Second handover from Slot 2 to Slot 1 must succeed.");
                Require(ReferenceEquals(shot.Owner, s1), "Live Owner must migrate to shadowPeers[1].pc.");
                Require(ReferenceEquals(shot.Shooter, s1.specRigidbody), "Live Shooter must migrate to shadowPeers[1].pc.specRigidbody.");
                Require(!shot.specRigidbody.exceptions.Contains(s2.specRigidbody), "Previous Slot 2 shadow collision exception must be deregistered.");
                Require(shot.specRigidbody.exceptions.Contains(s1.specRigidbody), "Slot 1 shadow collision exception must be registered.");
                Require(Math.Abs(s1.transform.position.x - 20f) < 0.001f && Math.Abs(s1.transform.position.y - 5f) < 0.001f,
                    "Shadow1 transform.position must sync to peer1.netPos (20, 5).");
                Require(entry.applied != null && entry.applied.hash == hash2, "Second rally hash must match.");
            });

            // 8. Positive & Negative: Host enemy resolution uses hostFloorCounter (not myFloor).
            CheckAgunimCase("host-enemy-resolution-uses-hostFloorCounter-not-myFloor", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(3, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                h.myFloor = 1;
                AIActor staleFloorEnemy = new AIActor();
                h.enemyStates[8] = new EnemyState { actor = staleFloorEnemy, floor = 1 };

                GameActor resolved;
                Require(h.TryResolveReflectionActor(new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 7, default(ProjectileReflectionParticipant)), out resolved)
                    && ReferenceEquals(resolved, boss), "Host must resolve enemy on hostFloorCounter=3 even when myFloor=1.");
                Require(!h.TryResolveReflectionActor(new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 8, default(ProjectileReflectionParticipant)), out resolved),
                    "Host must reject enemy on myFloor=1 when hostFloorCounter=3.");
            });

            // 9. Negative: Host rejects remote reflection with wrong incarnation; live Owner/Shooter untouched.
            CheckAgunimCase("negative-host-rejects-wrong-incarnation-leaves-owner-untouched", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                shot.enabled = false;
                shot.specRigidbody.enabled = false;

                ProjectileReflectionParticipant badSlot2 = new ProjectileReflectionParticipant(2, Guid.NewGuid(), p2.originBinding);
                ProjectileReflectionGrant grant = IssueGrant(entry, badSlot2, 1ul, 1u);
                uint hash;
                byte[] bytes = BuildClientReflectedState(grant.Lease, badSlot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash);

                Require(!h.ReproduceGrantedClientReflection(entry, grant, bytes, hash), "Wrong incarnation must be rejected.");
                Require(ReferenceEquals(shot.Owner, boss) && ReferenceEquals(shot.Shooter, boss.specRigidbody),
                    "Rejected reflection must leave live Owner/Shooter untouched.");
            });

            // 10. Negative: Host rejects remote reflection with wrong connectionGeneration (originBinding).
            CheckAgunimCase("negative-host-rejects-wrong-origin-binding", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                shot.enabled = false;
                shot.specRigidbody.enabled = false;

                ProjectileReflectionParticipant badSlot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding + 1u);
                ProjectileReflectionGrant grant = IssueGrant(entry, badSlot2, 1ul, 1u);
                uint hash;
                byte[] bytes = BuildClientReflectedState(grant.Lease, badSlot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash);

                Require(!h.ReproduceGrantedClientReflection(entry, grant, bytes, hash), "Wrong originBinding must be rejected.");
                Require(ReferenceEquals(shot.Owner, boss), "Owner must remain boss.");
            });

            // 11. Negative: Host rejects remote reflection when peer is on a different floor.
            CheckAgunimCase("negative-host-rejects-peer-wrong-floor", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                p2.loadedFloor = 1;
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                shot.enabled = false;
                shot.specRigidbody.enabled = false;

                ProjectileReflectionParticipant slot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding);
                ProjectileReflectionGrant grant = IssueGrant(entry, slot2, 1ul, 1u);
                uint hash;
                byte[] bytes = BuildClientReflectedState(grant.Lease, slot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash);

                Require(!h.ReproduceGrantedClientReflection(entry, grant, bytes, hash), "Peer on wrong floor must be rejected.");
                Require(ReferenceEquals(shot.Owner, boss), "Owner must remain boss.");
            });

            // 12. Negative: Host rejects remote reflection when peer.hasPos is false (cannot safely position shadow for PassiveReflectItem).
            CheckAgunimCase("negative-host-rejects-peer-without-position", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                p2.hasPos = false;
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                shot.enabled = false;
                shot.specRigidbody.enabled = false;

                ProjectileReflectionParticipant slot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding);
                ProjectileReflectionGrant grant = IssueGrant(entry, slot2, 1ul, 1u);
                uint hash;
                byte[] bytes = BuildClientReflectedState(grant.Lease, slot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash);

                Require(!h.ReproduceGrantedClientReflection(entry, grant, bytes, hash), "Peer with hasPos=false must be rejected.");
                Require(ReferenceEquals(shot.Owner, boss), "Owner must remain boss.");
            });

            // 13. Negative: Host rejects remote reflection when shadowPeers rig is missing.
            CheckAgunimCase("negative-host-rejects-missing-shadow-rig", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin h = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                h.shadowPeers.Remove(2);
                Projectile shot = CreateAgunimShot(boss, 0);
                h.RegisterHostProjectile(shot, 7, 0, 0, 0, 0);
                HostProjectileReflection entry = h.EnsureHostProjectileReflection(shot);
                shot.enabled = false;
                shot.specRigidbody.enabled = false;

                ProjectileReflectionParticipant slot2 = new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding);
                ProjectileReflectionGrant grant = IssueGrant(entry, slot2, 1ul, 1u);
                uint hash;
                byte[] bytes = BuildClientReflectedState(grant.Lease, slot2,
                    new Vector3(14f, 9f, 0f), new Vector2(-1f, 0f), 16f, 25f, 1, out hash);

                Require(!h.ReproduceGrantedClientReflection(entry, grant, bytes, hash), "Missing shadowPeers rig must be rejected.");
                Require(ReferenceEquals(shot.Owner, boss), "Owner must remain boss.");
            });

            // 14. Negative: Client must NEVER resolve a remote player via shadowPeers.
            CheckAgunimCase("negative-client-never-resolves-remote-player-via-shadowPeers", delegate
            {
                PlayerController hostPlayer, s1, s2;
                Peer p1, p2;
                AIActor boss;
                EtgMultiplayerPlugin c = SetupThreePlayerHost(2, out hostPlayer, out p1, out s1, out p2, out s2, out boss);
                c.IsClient = true;
                c.hosting = false;
                c.mySlot = 1;
                ProjectileReflectionActor remoteSlot2 = new ProjectileReflectionActor(
                    ProjectileReflectionActorKind.Player, 0,
                    new ProjectileReflectionParticipant(2, p2.incarnationId, p2.originBinding));
                GameActor resolved;
                Require(!c.TryResolveReflectionActor(remoteSlot2, out resolved) && resolved == null,
                    "Client must never resolve a remote player identity via shadowPeers.");
            });

            // 15. M1: IsReflectable must not allocate via GetComponents<T>() on hot path.
            CheckAgunimCase("is-reflectable-zero-alloc-get-component", delegate
            {
                AIActor boss = new AIActor();
                Projectile agunimShot = CreateAgunimShot(boss, 0);
                Projectile normalShot = CreateAgunimShot(boss, 0);
                normalShot.agunimComponents = new AgunimReflectProjectile[0];
                agunimShot.getComponentsCalls = 0;
                normalShot.getComponentsCalls = 0;
                Require(ProjectileReflectionAgunimNative.IsReflectable(agunimShot), "Agunim shot should be reflectable.");
                Require(!ProjectileReflectionAgunimNative.IsReflectable(normalShot), "Normal shot should not be reflectable.");
                Require(!ProjectileReflectionAgunimNative.IsReflectable(null), "Null shot should not be reflectable.");
                Require(agunimShot.getComponentsCalls == 0 && normalShot.getComponentsCalls == 0,
                    "IsReflectable must use GetComponent<T>() instead of array-allocating GetComponents<T>().");
            });

            Console.WriteLine("THREE_PLAYER_AGUNIM_REFLECT checks=" + agunimSuiteChecks + " failures=" + agunimSuiteFailures);
            return agunimSuiteFailures == 0 ? 0 : 1;
        }
    }
}
