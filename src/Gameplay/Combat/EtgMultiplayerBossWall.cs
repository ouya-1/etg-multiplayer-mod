using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BossWallBinding
        {
            public BulletKingWallOpenDoer wall;
            public Dungeon dungeon;
            public RoomHandler room;
            public bool completed;
            public float retryAt;
        }

        private const byte BossWallCompletedFlag = 8;
        private const int BossWallCapacity = 256;
        private static readonly MethodInfo NativeBossWallClear = AccessTools.Method(typeof(BulletKingWallOpenDoer), "OnBossKill");
        // The native callback is irreversible; retain completion across a same-dungeon network reset.
        private static readonly List<BossWallBinding> bossWallBindings = new List<BossWallBinding>();
        private static BulletKingWallOpenDoer bossWallReplay;
        private int bossWallCursor;

        private void InstallBossWallHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BulletKingWallOpenDoer), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallStartPostfix"));
            harmony.Patch(NativeBossWallClear,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallClearPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallClearPostfix"));
        }

        private static void PruneBossWallBindings(Dungeon dungeon)
        {
            bossWallBindings.RemoveAll(binding => binding.dungeon != dungeon || dungeon == null
                || dungeon.data == null || !dungeon.data.rooms.Contains(binding.room));
        }

        public static void BossWallStartPostfix(BulletKingWallOpenDoer __instance)
        {
            if (__instance == null || !GameManager.HasInstance) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null || NativeBossWallClear == null) return;
            PruneBossWallBindings(dungeon);
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.wall == __instance) return;
            if (bossWallBindings.Count >= BossWallCapacity) return;
            // Bind the actual native subscription, not a nearby room or a matching object name.
            RoomHandler owner = null;
            foreach (RoomHandler room in dungeon.data.rooms)
            {
                if (room.OnEnemiesCleared == null) continue;
                foreach (Delegate callback in room.OnEnemiesCleared.GetInvocationList())
                    if (ReferenceEquals(callback.Target, __instance) && callback.Method == NativeBossWallClear)
                    {
                        if (owner != null && owner != room) return;
                        owner = room;
                    }
            }
            if (owner != null)
                bossWallBindings.Add(new BossWallBinding { wall = __instance, dungeon = dungeon, room = owner });
        }

        public static bool BossWallClearPrefix(BulletKingWallOpenDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || __instance == bossWallReplay;
        }

        private static bool BossWallNativeOpen(BulletKingWallOpenDoer wall)
        {
            return wall != null && wall.specRigidbody != null && wall.specRigidbody.PixelColliders != null
                && wall.specRigidbody.PixelColliders.Count > 5
                && !wall.specRigidbody.PixelColliders[4].Enabled && !wall.specRigidbody.PixelColliders[5].Enabled;
        }

        public static void BossWallClearPostfix(BulletKingWallOpenDoer __instance)
        {
            if (!BossWallClearPrefix(__instance) || !BossWallNativeOpen(__instance)) return;
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.wall == __instance && GameManager.HasInstance
                    && binding.dungeon == GameManager.Instance.Dungeon)
                {
                    binding.completed = true;
                    EtgMultiplayerPlugin plugin = Instance;
                    if (plugin != null) plugin.PublishNetworkRoom(binding.room);
                    return;
                }
        }

        private static byte BossWallRoomFlag(RoomHandler room)
        {
            if (!GameManager.HasInstance) return 0;
            bool found = false;
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.dungeon == GameManager.Instance.Dungeon && binding.room == room)
                {
                    found = true;
                    if (!binding.completed) return 0;
                }
            return found ? BossWallCompletedFlag : (byte)0;
        }

        private void TickBossWalls()
        {
            if (!sessionStarted || !IsClient || !CanCreateEnemyDummies()) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            int remaining = bossWallBindings.Count, budget = 4;
            while (remaining-- > 0 && budget > 0)
            {
                if (bossWallCursor >= bossWallBindings.Count) bossWallCursor = 0;
                BossWallBinding binding = bossWallBindings[bossWallCursor++];
                if (binding.completed || binding.dungeon != dungeon || binding.wall == null
                    || !dungeon.data.rooms.Contains(binding.room) || binding.retryAt > Time.unscaledTime) continue;
                NetworkRoom state;
                if (!networkRooms.TryGetValue(NetworkRoomKey(binding.room.area.basePosition), out state)
                    || (state.flags & BossWallCompletedFlag) == 0 || (state.flags & 1) != 0 || state.enemies != 0) continue;
                budget--;
                binding.retryAt = Time.unscaledTime + 0.75f;
                BulletKingWallOpenDoer previous = bossWallReplay;
                bossWallReplay = binding.wall;
                try
                {
                    // Only the subscribed wall handler: the room delegate also grants rewards and progress.
                    NativeBossWallClear.Invoke(binding.wall, null);
                    if (BossWallNativeOpen(binding.wall))
                    {
                        binding.completed = true;
                        LogBoth("Boss wall native replay completed in " + binding.room.GetRoomName());
                    }
                }
                catch (Exception error) { EnvironmentLogThrottled("boss-wall-replay", "Boss wall native replay failed: " + error.Message); }
                finally { bossWallReplay = previous; }
            }
        }

        private void ClearBossWalls()
        {
            PruneBossWallBindings(GameManager.HasInstance ? GameManager.Instance.Dungeon : null);
            foreach (BossWallBinding binding in bossWallBindings) binding.retryAt = 0f;
            bossWallCursor = 0;
        }

        private struct ClientBossPlayCandidate
        {
            public EnemyState state;
            public DemonWallController wall;
            public DraGunController dragun;
            public AgunimIntroDoer agunim;
            public HighPriestIntroDoer highPriest;
        }

        private readonly Dictionary<int, ClientBossPlayCandidate> clientBossPlayCandidates =
            new Dictionary<int, ClientBossPlayCandidate>();
        private readonly Dictionary<int, EnemyState> clientGunjurerSpins = new Dictionary<int, EnemyState>();

        private sealed class SpecialBossesState
        {
            internal AdditionalBraveLight clientDragunSpotlight;
            internal GameObject clientDragunSpotlightSprite;
            internal float clientDragunSpotlightElapsed;

            internal SpeculativeRigidbody clientDemonWallBoundBody;
            internal AIActor clientDemonWallActor;
            internal RoomHandler clientDemonWallRoom;
            internal int clientDemonWallCachedCameraMinY;
            internal float clientDemonWallNextKnockbackAt;

            internal SpeculativeRigidbody clientBossArenaBoundBody;
            internal bool clientBossArenaHasMinY, clientBossArenaHasMaxY;
            internal int clientBossArenaMinY, clientBossArenaMaxY;

            internal bool clientAgunimCameraApplied, clientAgunimSavedPreventAimLook;
            internal GameObject clientAgunimFocusPoint;
            internal RoomHandler clientAgunimTorchesClearedRoom;
        }

        private readonly SpecialBossesState specialBossesState = new SpecialBossesState();

        private void TrackClientBossPlayCandidate(EnemyState state)
        {
            AIActor actor = state.actor;
            var candidate = new ClientBossPlayCandidate {
                state = state,
                wall = actor.GetComponent<DemonWallController>(),
                dragun = actor.GetComponent<DraGunController>(),
                agunim = actor.GetComponent<AgunimIntroDoer>(),
                highPriest = actor.GetComponent<HighPriestIntroDoer>()
            };
            SpecialBossReplicaFlow.Track(clientBossPlayCandidates, state.wireId, candidate,
                candidate.wall != null || candidate.dragun != null
                || candidate.agunim != null || candidate.highPriest != null);
            TrackClientGunjurerSpin(state.wireId, state);
        }

        private void DropClientSpecialEnemyReplica(int id)
        {
            clientBossPlayCandidates.Remove(id);
            clientGunjurerSpins.Remove(id);
            enemyFormState.DisplacerOutlineMaterials.Remove(id);
        }

        private void TrackClientGunjurerSpin(int id, EnemyState state)
        {
            SpecialBossReplicaFlow.Track(clientGunjurerSpins, id, state,
                !state.wizardSpinCharmed && (state.wizardSpinPhase == 1 || state.wizardSpinPhase == 2));
        }

        internal static bool ShouldMeduziStoneWaveHit(Vector2 playerCenter, float facingDegrees,
            Vector2 waveCenter, float prevWaveDist, float currentRadius)
        {
            return SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(playerCenter, facingDegrees, waveCenter, prevWaveDist, currentRadius);
        }

        private void TickClientMeduziStoneWaves()
        {
            if (clientMeduziStoneWaves.Count == 0) return;
            if (!IsClient || !sessionStarted || !GameManager.HasInstance)
            {
                clientMeduziStoneWaves.Clear();
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.IsPaused || reconnectWait.Slot != 0) return;
            PlayerController player = gm.PrimaryPlayer;
            float dt = BraveTime.DeltaTime;
            bool canHit = player != null && player.healthHaver != null && !player.healthHaver.IsDead
                && player.healthHaver.IsVulnerable && !IsNetworkGhost(player)
                && player.spriteAnimator != null && !player.spriteAnimator.QueryInvulnerabilityFrame()
                && player.specRigidbody != null;
            Vector2 playerCenter = canHit ? player.specRigidbody.GetUnitCenter(ColliderType.HitBox) : Vector2.zero;

            for (int i = clientMeduziStoneWaves.Count - 1; i >= 0; i--)
            {
                ClientMeduziStoneWave wave = clientMeduziStoneWaves[i];
                wave.remaining -= dt;
                float progress = 1f - Mathf.Clamp01(wave.remaining / wave.duration);
                float currentRadius = BraveMathCollege.LinearToSmoothStepInterpolate(0f, wave.maxRadius, progress);
                if (canHit && ShouldMeduziStoneWaveHit(playerCenter, player.FacingDirection,
                    wave.center, wave.prevWaveDist, currentRadius))
                    player.CurrentStoneGunTimer = wave.stoneDuration;
                wave.prevWaveDist = currentRadius;
                if (wave.remaining <= 0f) clientMeduziStoneWaves.RemoveAt(i);
            }
        }

        private void TickClientDragunSpotlight(GameManager gm)
        {
            bool active = IsClient && sessionStarted && bossHostSpotlight
                && Time.unscaledTime - bossReceivedAt <= 3f
                && gm != null && !gm.IsLoadingLevel && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null;
            if (active)
            {
                RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
                DraGunController dragun = null;
                BossFrame matched = null;
                foreach (BossFrame candidate in bossFrames.Values)
                {
                    if (room.area == null || candidate.room != room.area.basePosition) continue;
                    EnemyState state;
                    if (!enemyStates.TryGetValue(candidate.id, out state) || state.actor == null) continue;
                    DraGunController d = state.actor.GetComponent<DraGunController>();
                    if (d != null && d.SpotlightMaterial != null)
                    {
                        dragun = d;
                        matched = candidate;
                        break;
                    }
                }
                if (dragun != null && matched != null)
                {
                    if (!gm.IsPaused) specialBossesState.clientDragunSpotlightElapsed += BraveTime.DeltaTime;
                    if (specialBossesState.clientDragunSpotlight == null)
                    {
                        GameObject go = new GameObject("etgmDragunSpotlight");
                        specialBossesState.clientDragunSpotlight = go.AddComponent<AdditionalBraveLight>();
                        specialBossesState.clientDragunSpotlight.CustomLightMaterial = dragun.SpotlightMaterial;
                        specialBossesState.clientDragunSpotlight.UsesCustomMaterial = true;
                        specialBossesState.clientDragunSpotlight.LightColor = new Color(1f, 0.28627452f, 0.41960785f);
                        if (dragun.SpotlightSprite != null)
                        {
                            specialBossesState.clientDragunSpotlightSprite = UnityEngine.Object.Instantiate(dragun.SpotlightSprite);
                            specialBossesState.clientDragunSpotlightSprite.transform.parent = go.transform;
                            specialBossesState.clientDragunSpotlightSprite.transform.localPosition = Vector3.zero;
                        }
                    }
                    else if (!specialBossesState.clientDragunSpotlight.gameObject.activeSelf)
                        specialBossesState.clientDragunSpotlight.gameObject.SetActive(true);

                    float targetIntensity = GameManager.Options.LightingQuality != 0 ? 92f : 50f;
                    specialBossesState.clientDragunSpotlight.LightIntensity = Mathf.Lerp(0f, targetIntensity,
                        Mathf.Clamp01(specialBossesState.clientDragunSpotlightElapsed / 5f));
                    specialBossesState.clientDragunSpotlight.LightRadius = dragun.SpotlightRadius * 2f + 1.25f;
                    Vector2 origin = dragun.headShootPoint != null
                        ? (Vector2)dragun.headShootPoint.transform.position
                        : (Vector2)dragun.transform.position;
                    if (specialBossesState.clientDragunSpotlight.CustomLightMaterial != null)
                        specialBossesState.clientDragunSpotlight.CustomLightMaterial.SetVector("_LightOrigin",
                            new Vector4(origin.x, origin.y, 0f, 0f));
                    Vector2 pos = new Vector2(matched.introPosition.x, matched.introPosition.y);
                    specialBossesState.clientDragunSpotlight.transform.position = pos.ToVector3ZisY();
                    if (specialBossesState.clientDragunSpotlightSprite != null)
                    {
                        float shrink = Mathf.Clamp(matched.introPosition.z, 0f, 2f);
                        specialBossesState.clientDragunSpotlightSprite.transform.localScale = new Vector3(shrink, shrink, 1f);
                    }
                    return;
                }
            }
            specialBossesState.clientDragunSpotlightElapsed = 0f;
            if (specialBossesState.clientDragunSpotlight != null && specialBossesState.clientDragunSpotlight.gameObject.activeSelf)
                specialBossesState.clientDragunSpotlight.gameObject.SetActive(false);
        }

        private void ClearClientDragunSpotlight()
        {
            specialBossesState.clientDragunSpotlightElapsed = 0f;
            if (specialBossesState.clientDragunSpotlight != null)
            {
                UnityEngine.Object.Destroy(specialBossesState.clientDragunSpotlight.gameObject);
                specialBossesState.clientDragunSpotlight = null;
            }
            specialBossesState.clientDragunSpotlightSprite = null;
        }

        internal static bool CanClientBeHitByBeam(PlayerController player)
        {
            return SpecialBossReplicaFlow.CanClientBeHitByBeam(player);
        }

        internal static DamageCategory ClientBeamDamageCategory(AIActor attacker)
        {
            return SpecialBossReplicaFlow.ClientBeamDamageCategory(attacker);
        }

        internal static void ApplyClientBeamDamage(PlayerController player, PixelCollider hitbox,
            Vector2 direction, string sourceName, AIActor attacker)
        {
            SpecialBossReplicaFlow.ApplyClientBeamDamage(player, hitbox, direction, sourceName, attacker);
        }

        private bool TryDamageClientFromBeamMesh(PlayerController player, PixelCollider hitbox, Vector2 boxCenter,
            Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, Mesh mesh, Transform tf,
            AIActor attacker, string sourceName)
        {
            if (!BeamMeshOverlapsWorldBox(mesh, tf, c0, c1, c2, c3)) return false;
            Vector2 dir = boxCenter - new Vector2(tf.position.x, tf.position.y);
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
            else dir.Normalize();
            ApplyClientBeamDamage(player, hitbox, dir,
                string.IsNullOrEmpty(sourceName) ? "Enemy Beam" : sourceName, attacker);
            return true;
        }

        private void TickClientEnemyBeamDamage()
        {
            if (!IsClient || !sessionStarted || !GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.IsPaused || reconnectWait.Slot != 0) return;
            PlayerController player = gm.PrimaryPlayer;
            if (!CanClientBeHitByBeam(player) || IsNetworkGhost(player)
                || player.specRigidbody == null || player.specRigidbody.HitboxPixelCollider == null) return;
            if (mimicBeamViews.Count == 0 && enemyBeamHolds.Count == 0) return;

            PixelCollider hitbox = player.specRigidbody.HitboxPixelCollider;
            Vector2 boxMin = hitbox.UnitBottomLeft;
            Vector2 boxMax = hitbox.UnitTopRight;
            Vector2 boxCenter = (boxMin + boxMax) * 0.5f;
            Vector3 c0 = new Vector3(boxMin.x, boxMin.y, 0f);
            Vector3 c1 = new Vector3(boxMax.x, boxMin.y, 0f);
            Vector3 c2 = new Vector3(boxMax.x, boxMax.y, 0f);
            Vector3 c3 = new Vector3(boxMin.x, boxMax.y, 0f);

            foreach (KeyValuePair<int, MimicBeamView> pair in mimicBeamViews)
            {
                MimicBeamView view = pair.Value;
                if (view == null || !view.damaging || view.renderer == null || !view.renderer.enabled) continue;
                EnemyState state;
                AIActor attacker = enemyStates.TryGetValue(view.enemyId, out state) ? state.actor : null;
                string sourceName = attacker != null ? attacker.GetActorName() : "Enemy Beam";
                if (TryDamageClientFromBeamMesh(player, hitbox, boxCenter, c0, c1, c2, c3,
                    view.mesh, view.transform, attacker, sourceName))
                    return;
            }

            foreach (EnemyBeamHold hold in enemyBeamHolds.Values)
            {
                if (hold == null || hold.slots == null) continue;
                string sourceName = hold.actor != null ? hold.actor.GetActorName() : "Resourceful Rat";
                for (int i = 0; i < hold.slots.Length; i++)
                {
                    EnemyBeamSlot slot = hold.slots[i];
                    if (slot == null || slot.beam == null || slot.beam.gameObject == null
                        || !slot.beam.gameObject.activeInHierarchy
                        || slot.beam.State != BasicBeamController.BeamState.Firing) continue;
                    MeshFilter filter = slot.beam.GetComponent<MeshFilter>();
                    MeshRenderer renderer = slot.beam.GetComponent<MeshRenderer>();
                    if (renderer == null || !renderer.enabled || filter == null) continue;
                    if (TryDamageClientFromBeamMesh(player, hitbox, boxCenter, c0, c1, c2, c3,
                        filter.sharedMesh, filter.transform, hold.actor, sourceName))
                        return;
                }
            }
        }

        internal static bool ShouldDemonWallCrushHit(float playerTopY, float playerMinX, float playerMaxX,
            float wallMinY, float wallMinX, float wallMaxX)
        {
            return SpecialBossReplicaFlow.ShouldDemonWallCrushHit(playerTopY, playerMinX, playerMaxX, wallMinY, wallMinX, wallMaxX);
        }

        private void ClientDemonWallMovementRestrictor(SpeculativeRigidbody playerSpecRigidbody,
            IntVector2 prevPixelOffset, IntVector2 pixelOffset, ref bool validLocation)
        {
            if (!validLocation || specialBossesState.clientDemonWallActor == null || specialBossesState.clientDemonWallActor.specRigidbody == null
                || specialBossesState.clientDemonWallRoom == null || specialBossesState.clientDemonWallRoom.area == null
                || playerSpecRigidbody == null || playerSpecRigidbody.PixelColliders == null
                || playerSpecRigidbody.PixelColliders.Count == 0)
                return;
            // Sibling of #20261129-11: Never restrict a player who is no longer inside the Demon Wall room.
            PlayerController localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (localPlayer != null && localPlayer.specRigidbody == playerSpecRigidbody
                && localPlayer.CurrentRoom != null && localPlayer.CurrentRoom != specialBossesState.clientDemonWallRoom)
                return;

            PixelCollider playerHit = playerSpecRigidbody.PixelColliders.Count > 1
                ? playerSpecRigidbody.PixelColliders[1]
                : playerSpecRigidbody.HitboxPixelCollider;
            PixelCollider wallHit = specialBossesState.clientDemonWallActor.specRigidbody.PixelColliders != null
                && specialBossesState.clientDemonWallActor.specRigidbody.PixelColliders.Count > 1
                ? specialBossesState.clientDemonWallActor.specRigidbody.PixelColliders[1]
                : specialBossesState.clientDemonWallActor.specRigidbody.HitboxPixelCollider;
            if (playerHit != null && wallHit != null
                && playerHit.MaxY + pixelOffset.y >= wallHit.MinY
                && pixelOffset.y > prevPixelOffset.y)
            {
                validLocation = false;
                return;
            }

            IntVector2 delta = pixelOffset - prevPixelOffset;
            CellArea area = specialBossesState.clientDemonWallRoom.area;
            PixelCollider baseCollider = playerSpecRigidbody.PixelColliders[0];
            if (delta.x < 0)
            {
                int minX = baseCollider.MinX + pixelOffset.x;
                int leftWall = area.basePosition.x * 16;
                if (minX < leftWall) { validLocation = false; return; }
            }
            else if (delta.x > 0)
            {
                int maxX = baseCollider.MaxX + pixelOffset.x;
                int rightWall = (area.basePosition.x + area.dimensions.x) * 16 - 1;
                if (maxX > rightWall) { validLocation = false; return; }
            }
            if (delta.y < 0 && bossCameraLeaseApplied && bossHostManualCamera
                && specialBossesState.clientDemonWallActor.healthHaver != null && !specialBossesState.clientDemonWallActor.healthHaver.IsDead)
            {
                int minY = baseCollider.MinY + pixelOffset.y;
                int roomFloorMinY = area.basePosition.y * 16;
                int effectiveMinY = Mathf.Max(roomFloorMinY, specialBossesState.clientDemonWallCachedCameraMinY);
                if (baseCollider.MinY >= effectiveMinY && minY < effectiveMinY) validLocation = false;
            }
        }

        private void TickClientDemonWallPlay(GameManager gm)
        {
            if (clientBossPlayCandidates.Count == 0 || !IsClient || !sessionStarted
                || gm == null || gm.IsLoadingLevel || gm.IsPaused || clientBossIntro)
            {
                ClearClientDemonWallPlay();
                return;
            }

            PlayerController player = gm.PrimaryPlayer;
            if (player == null || IsNetworkGhost(player) || player.healthHaver == null || !player.healthHaver.IsAlive
                || player.specRigidbody == null || player.CurrentRoom == null || player.CurrentRoom.area == null)
            {
                ClearClientDemonWallPlay();
                return;
            }

            AIActor wall = null;
            foreach (ClientBossPlayCandidate candidate in clientBossPlayCandidates.Values)
            {
                if (candidate.wall == null) continue;
                EnemyState st = candidate.state;
                if (!SpecialBossReplicaFlow.IsActiveActor(st.actor, st.floor == myFloor))
                    continue;
                if (st.actor.ParentRoom == player.CurrentRoom || HasActiveBossFrameInRoom(player.CurrentRoom))
                {
                    wall = st.actor;
                    break;
                }
            }

            if (wall == null || wall.specRigidbody == null)
            {
                ClearClientDemonWallPlay();
                return;
            }

            specialBossesState.clientDemonWallActor = wall;
            specialBossesState.clientDemonWallRoom = wall.ParentRoom != null ? wall.ParentRoom : player.CurrentRoom;
            if (gm.MainCameraController != null && gm.MainCameraController.Camera != null)
                specialBossesState.clientDemonWallCachedCameraMinY = PhysicsEngine.UnitToPixel(
                    BraveUtility.ViewportToWorldpoint(new Vector2(0.5f, 0f), ViewportType.Camera).y);

            if (!ReferenceEquals(specialBossesState.clientDemonWallBoundBody, player.specRigidbody))
                SpecialBossReplicaFlow.BindRestrictor(ref specialBossesState.clientDemonWallBoundBody, player.specRigidbody,
                    ClientDemonWallMovementRestrictor);

            if (reconnectWait.Slot != 0 || player.IsDodgeRolling || wall.IsFrozen) return;
            PixelCollider pHit = player.specRigidbody.HitboxPixelCollider;
            PixelCollider wHit = wall.specRigidbody.PixelColliders != null && wall.specRigidbody.PixelColliders.Count > 1
                ? wall.specRigidbody.PixelColliders[1]
                : wall.specRigidbody.HitboxPixelCollider;
            if (pHit == null || wHit == null) return;
            if (!ShouldDemonWallCrushHit(pHit.UnitTop, pHit.UnitLeft, pHit.UnitRight,
                wHit.UnitBottom, wHit.UnitLeft, wHit.UnitRight))
                return;

            string wallName = wall.GetActorName();
            if (string.IsNullOrEmpty(wallName)) wallName = "Wallmonger";
            IntVector2 cell = player.specRigidbody.UnitBottomCenter.ToIntVector2(VectorConversions.Floor);
            if (gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.isTopWall(cell.x, cell.y))
            {
                player.healthHaver.ApplyDamage(1000f, -Vector2.up, wallName,
                    CoreDamageTypes.None, DamageCategory.Collision, true, pHit, false);
                return;
            }

            float dmg = wall.CollisionDamage > 0f ? wall.CollisionDamage : 0.5f;
            if (player.healthHaver.IsVulnerable)
                player.healthHaver.ApplyDamage(dmg, -Vector2.up, wallName,
                    CoreDamageTypes.None, DamageCategory.Collision, false, pHit, false);
            if (player.knockbackDoer != null && Time.unscaledTime >= specialBossesState.clientDemonWallNextKnockbackAt)
            {
                float kb = wall.CollisionKnockbackStrength > 0f ? wall.CollisionKnockbackStrength : 50f;
                player.knockbackDoer.ApplySourcedKnockback(-Vector2.up, kb, wall.gameObject, true);
                specialBossesState.clientDemonWallNextKnockbackAt = Time.unscaledTime + 0.25f;
            }
        }

        private void ClearClientDemonWallPlay()
        {
            if (specialBossesState.clientDemonWallBoundBody != null)
                SpecialBossReplicaFlow.BindRestrictor(ref specialBossesState.clientDemonWallBoundBody, null,
                    ClientDemonWallMovementRestrictor);
            specialBossesState.clientDemonWallActor = null;
            specialBossesState.clientDemonWallRoom = null;
            specialBossesState.clientDemonWallCachedCameraMinY = 0;
            specialBossesState.clientDemonWallNextKnockbackAt = 0f;
        }

        internal static bool IsBossArenaMoveBlocked(int prevOffsetY, int offsetY,
            int colliderMinY, int colliderMaxY, bool hasMinY, int minLimitY, bool hasMaxY, int maxLimitY)
        {
            return SpecialBossReplicaFlow.IsBossArenaMoveBlocked(prevOffsetY, offsetY, colliderMinY, colliderMaxY, hasMinY, minLimitY, hasMaxY, maxLimitY);
        }

        private void ClientBossArenaMovementRestrictor(SpeculativeRigidbody playerSpecRigidbody,
            IntVector2 prevPixelOffset, IntVector2 pixelOffset, ref bool validLocation)
        {
            if (!validLocation || playerSpecRigidbody == null || playerSpecRigidbody.PixelColliders == null
                || playerSpecRigidbody.PixelColliders.Count == 0)
                return;
            PixelCollider baseCol = playerSpecRigidbody.PixelColliders[0];
            // Sibling of #20261129-11: If the player is still in the prep hallway below clientBossArenaMinY
            // (e.g. Dragun hall before crossing HallHeight), do not enforce minY until they enter the arena.
            bool enforceMinY = specialBossesState.clientBossArenaHasMinY && baseCol.MinY >= specialBossesState.clientBossArenaMinY;
            if (IsBossArenaMoveBlocked(prevPixelOffset.y, pixelOffset.y, baseCol.MinY, baseCol.MaxY,
                enforceMinY, specialBossesState.clientBossArenaMinY, specialBossesState.clientBossArenaHasMaxY, specialBossesState.clientBossArenaMaxY))
                validLocation = false;
        }

        private void ReleaseClientAgunimCameraFocus()
        {
            if (!specialBossesState.clientAgunimCameraApplied) return;
            specialBossesState.clientAgunimCameraApplied = false;
            if (GameManager.HasInstance && GameManager.Instance.MainCameraController != null)
            {
                CameraController cam = GameManager.Instance.MainCameraController;
                cam.PreventAimLook = specialBossesState.clientAgunimSavedPreventAimLook;
                if (specialBossesState.clientAgunimFocusPoint != null) cam.RemoveFocusPoint(specialBossesState.clientAgunimFocusPoint);
            }
            specialBossesState.clientAgunimFocusPoint = null;
        }

        private void TickClientBossArenaPlay(GameManager gm)
        {
            if (clientBossPlayCandidates.Count == 0 || !IsClient || !sessionStarted
                || gm == null || gm.IsLoadingLevel || gm.IsPaused || clientBossIntro)
            {
                ClearClientBossArenaPlay();
                return;
            }
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || IsNetworkGhost(player) || player.healthHaver == null || !player.healthHaver.IsAlive
                || player.specRigidbody == null || player.CurrentRoom == null || player.CurrentRoom.area == null)
            {
                ClearClientBossArenaPlay();
                return;
            }

            RoomHandler room = player.CurrentRoom;
            bool hasBossFrame = HasActiveBossFrameInRoom(room);
            bool hasBossBar = HasActiveBossHealthBarInRoom(room);
            bool hasMinY = false, hasMaxY = false, matchedAgunim = false;
            int minY = 0, maxY = 0;

            foreach (ClientBossPlayCandidate candidate in clientBossPlayCandidates.Values)
            {
                EnemyState st = candidate.state;
                if (!SpecialBossReplicaFlow.IsActiveActor(st.actor, st.floor == myFloor))
                    continue;
                AIActor actor = st.actor;
                if (actor.ParentRoom != room && !hasBossFrame) continue;

                if (candidate.dragun != null)
                {
                    if (!hasBossBar) continue;
                    hasMinY = true;
                    minY = (room.area.basePosition.y + DraGunRoomPlaceable.HallHeight) * 16 + 8;
                    hasMaxY = true;
                    maxY = (room.area.basePosition.y + room.area.dimensions.y - 1) * 16;
                    break;
                }

                AgunimIntroDoer agunim = candidate.agunim;
                if (agunim != null && hasBossFrame)
                {
                    matchedAgunim = true;
                    if (gm.MainCameraController != null && gm.MainCameraController.Camera != null)
                    {
                        hasMinY = true;
                        minY = PhysicsEngine.UnitToPixel(
                            BraveUtility.ViewportToWorldpoint(new Vector2(0.5f, 0f), ViewportType.Camera).y) + 20;
                    }
                    if (!ReferenceEquals(specialBossesState.clientAgunimTorchesClearedRoom, room))
                    {
                        specialBossesState.clientAgunimTorchesClearedRoom = room;
                        List<TorchController> torches = room.GetComponentsInRoom<TorchController>();
                        if (torches != null)
                            for (int i = 0; i < torches.Count; i++)
                                if (torches[i] != null && torches[i].specRigidbody != null)
                                    torches[i].specRigidbody.CollideWithOthers = false;
                    }
                    if (agunim.cameraPoint != null && gm.MainCameraController != null && !specialBossesState.clientAgunimCameraApplied)
                    {
                        specialBossesState.clientAgunimSavedPreventAimLook = gm.MainCameraController.PreventAimLook;
                        gm.MainCameraController.PreventAimLook = true;
                        gm.MainCameraController.AddFocusPoint(agunim.cameraPoint);
                        specialBossesState.clientAgunimFocusPoint = agunim.cameraPoint;
                        specialBossesState.clientAgunimCameraApplied = true;
                    }
                    break;
                }

                if (candidate.highPriest != null && hasBossFrame)
                {
                    hasMinY = true;
                    minY = room.area.basePosition.y * 16 + 8;
                    break;
                }
            }

            if (!matchedAgunim) ReleaseClientAgunimCameraFocus();
            if (!hasMinY && !hasMaxY)
            {
                ClearClientBossArenaPlay();
                return;
            }

            specialBossesState.clientBossArenaHasMinY = hasMinY;
            specialBossesState.clientBossArenaMinY = minY;
            specialBossesState.clientBossArenaHasMaxY = hasMaxY;
            specialBossesState.clientBossArenaMaxY = maxY;
            if (!ReferenceEquals(specialBossesState.clientBossArenaBoundBody, player.specRigidbody))
                SpecialBossReplicaFlow.BindRestrictor(ref specialBossesState.clientBossArenaBoundBody, player.specRigidbody,
                    ClientBossArenaMovementRestrictor);
        }

        private void ClearClientBossArenaPlay()
        {
            if (specialBossesState.clientBossArenaBoundBody != null)
                SpecialBossReplicaFlow.BindRestrictor(ref specialBossesState.clientBossArenaBoundBody, null,
                    ClientBossArenaMovementRestrictor);
            specialBossesState.clientBossArenaHasMinY = false;
            specialBossesState.clientBossArenaHasMaxY = false;
            specialBossesState.clientBossArenaMinY = 0;
            specialBossesState.clientBossArenaMaxY = 0;
            specialBossesState.clientAgunimTorchesClearedRoom = null;
            ReleaseClientAgunimCameraFocus();
        }

        private void TickClientBossBlankLimiter(GameManager gm)
        {
            bool want = IsClient && sessionStarted && gm != null && !gm.IsLoadingLevel && !gm.IsPaused
                && bossHostBlankLimited && Time.unscaledTime - bossReceivedAt <= 3f
                && gm.PrimaryPlayer != null && HasActiveBossFrameInRoom(gm.PrimaryPlayer.CurrentRoom);
            if (want)
            {
                SilencerInstance.s_MaxRadiusLimiter = 8f;
                clientBossBlankLimitApplied = true;
            }
            else if (clientBossBlankLimitApplied) ClearClientBossBlankLimiter();
        }

        private void ClearClientBossBlankLimiter()
        {
            if (!clientBossBlankLimitApplied) return;
            clientBossBlankLimitApplied = false;
            SilencerInstance.s_MaxRadiusLimiter = null;
        }

        internal static bool IsWithinGunjurerCatchRadius(Vector2 bulletPos, Vector2 shootPoint, float catchRadius)
        {
            return SpecialBossReplicaFlow.IsWithinGunjurerCatchRadius(bulletPos, shootPoint, catchRadius);
        }

        private void TickClientGunjurerBulletAbsorb()
        {
            if (clientGunjurerSpins.Count == 0 || !IsClient || !sessionStarted || !GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.IsPaused) return;

            for (int i = StaticReferenceManager.AllProjectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = StaticReferenceManager.AllProjectiles[i];
                if (p == null || p.gameObject == null || !p.gameObject.activeInHierarchy
                    || !p.CanBeCaught || p.specRigidbody == null)
                    continue;
                PlayerController owner = p.Owner as PlayerController;
                if (owner == null || IsNetworkGhost(owner)) continue;
                Vector2 bulletPos = p.specRigidbody.UnitCenter;

                foreach (EnemyState st in clientGunjurerSpins.Values)
                {
                    AIActor actor = st.actor;
                    if (!SpecialBossReplicaFlow.IsActiveActor(actor, st.floor == myFloor))
                        continue;
                    WizardSpinShootBehavior wiz = EnemyFormReplication.FindBehavior<WizardSpinShootBehavior>(actor.behaviorSpeculator);
                    if (wiz == null) continue;
                    Vector2 center = wiz.ShootPoint != null
                        ? (Vector2)wiz.ShootPoint.position
                        : (actor.specRigidbody != null ? actor.specRigidbody.UnitCenter : (Vector2)actor.transform.position);
                    float radius = wiz.BulletCircleRadius > 0f ? wiz.BulletCircleRadius : 2.5f;
                    if (IsWithinGunjurerCatchRadius(bulletPos, center, radius))
                    {
                        p.DieInAir(true, false, true, false);
                        break;
                    }
                    if (!p.gameObject.activeInHierarchy) break;
                }
            }
        }
    }
}
