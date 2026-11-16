using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NpcWinchesterShotDistance =
            AccessTools.Field(typeof(Projectile), "m_distanceElapsed");

        private sealed class NpcWinchesterShot
        {
            public int gunIndex, bounces;
            public bool last;
            public Vector3 position;
            public Vector2 direction;
            public float speed, distance, range, rotation;
            public Projectile projectile;
        }

        partial void InstallNpcWinchesterShotHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PostShootProjectileModifier), "PostProcessProjectile", new Type[] {
                typeof(Projectile) }), postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcWinchesterShotFired"));
        }

        public static void NpcWinchesterShotFired(PostShootProjectileModifier __instance, Projectile obj)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Gun gun = __instance.GetComponent<Gun>();
            if (plugin == null || !plugin.sessionStarted || obj == null || gun == null) return;
            NpcWinchesterGame game = plugin.npcWinchesterGames.Find(record =>
                record.gun != null && record.gun == gun);
            if (game == null) return;
            game.shotsInFlight.Add(new NpcWinchesterShot { projectile = obj,
                last = obj == game.gun.LastProjectile, position = obj.transform.position });
            obj.PossibleSourceGun = gun;
            if (plugin.ClientRecoveryBlocked) obj.gameObject.SetActive(false);
        }

        private List<NpcWinchesterShot> CaptureNpcWinchesterShots(NpcWinchesterGame game)
        {
            List<NpcWinchesterShot> saved = new List<NpcWinchesterShot>();
            foreach (NpcWinchesterShot runtime in game.shotsInFlight)
            {
                Projectile projectile = runtime.projectile;
                if (projectile == null) continue;
                BounceProjModifier bounce = projectile.GetComponent<BounceProjModifier>();
                NpcWinchesterShot copy = new NpcWinchesterShot {
                    gunIndex = game.gunIndex,
                    bounces = bounce == null ? 0 : bounce.numberOfBounces,
                    last = game.lastProjectile == projectile,
                    position = projectile.transform.position, direction = projectile.Direction,
                    speed = projectile.Speed,
                    distance = projectile.GetElapsedDistance(), rotation = projectile.transform.eulerAngles.z,
                    range = projectile.baseData.range };
                saved.Add(copy);
            }
            return saved;
        }

        private static void WriteNpcWinchesterShots(BinaryWriter writer, List<NpcWinchesterShot> shots)
        {
            writer.Write(shots.Count);
            foreach (NpcWinchesterShot shot in shots)
            {
                writer.Write(shot.gunIndex); writer.Write(shot.bounces);
                writer.Write(shot.last); writer.Write(shot.position.x); writer.Write(shot.position.y);
                writer.Write(shot.position.z); writer.Write(shot.direction.x); writer.Write(shot.direction.y);
                writer.Write(shot.speed); writer.Write(shot.distance); writer.Write(shot.rotation);
                writer.Write(shot.range);
            }
        }

        private static List<NpcWinchesterShot> ReadNpcWinchesterShots(BinaryReader reader)
        {
            List<NpcWinchesterShot> shots = new List<NpcWinchesterShot>();
            int count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= 251
                && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 45,
                "Invalid Winchester shot count.");
            for (int index = 0; index < count; index++)
            {
                NpcWinchesterShot shot = new NpcWinchesterShot {
                    gunIndex = reader.ReadInt32(), bounces = reader.ReadInt32(),
                    last = reader.ReadBoolean(), position = new Vector3(reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle()), direction = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                    speed = reader.ReadSingle(), distance = reader.ReadSingle(), rotation = reader.ReadSingle(),
                    range = reader.ReadSingle() };
                RequireRecovery(shot.gunIndex >= -1
                    && shot.bounces >= 0 && shot.bounces <= 10 && IsFinite(shot.position.x)
                    && IsFinite(shot.position.y) && IsFinite(shot.position.z) && IsFinite(shot.direction.x)
                    && IsFinite(shot.direction.y) && IsFinite(shot.speed) && shot.speed >= 0f
                    && IsFinite(shot.distance) && shot.distance >= 0f && IsFinite(shot.rotation)
                    && IsFinite(shot.range) && shot.range > 0f, "Invalid Winchester shot record.");
                shots.Add(shot);
            }
            RequireRecovery(shots.FindAll(shot => shot.last).Count <= 1, "Multiple Winchester last shots.");
            return shots;
        }

        private static void RestoreNpcWinchesterShots(NpcWinchesterGame game, NpcWinchesterGame previous,
            ClientJournalRestore restore)
        {
            List<NpcWinchesterShot> live = new List<NpcWinchesterShot>();
            if (previous != null) foreach (NpcWinchesterShot shot in previous.shotsInFlight)
                if (shot.projectile != null && shot.projectile.gameObject != null) live.Add(shot);
            game.lastProjectile = previous != null && previous.lastProjectile != null
                && previous.lastProjectile.gameObject != null ? previous.lastProjectile : null;
            if (live.Count == 0)
            {
                RecreateNpcWinchesterShots(game, restore);
                return;
            }
            game.shotsInFlight = live;
            if (game.lastProjectile == null)
                game.lastProjectile = live[live.Count - 1].projectile;
        }

        private static void RecreateNpcWinchesterShots(NpcWinchesterGame game, ClientJournalRestore restore)
        {
            if (game.controller == null) return;
            List<Projectile> created = new List<Projectile>();
            foreach (NpcWinchesterShot saved in game.shotsInFlight)
            {
                Projectile prefab = NpcWinchesterShotPrefab(game.gun);
                RequireRecovery(prefab != null && prefab.gameObject != null,
                    "Winchester projectile prefab is unavailable.");
                GameObject root = SpawnManager.SpawnProjectile(prefab.gameObject, saved.position,
                    Quaternion.Euler(0f, 0f, saved.rotation), true);
                Projectile projectile = root == null ? null : root.GetComponent<Projectile>();
                RequireRecovery(projectile != null, "Winchester projectile could not be created.");
                projectile.Owner = restore.player;
                projectile.PossibleSourceGun = game.gun;
                BounceProjModifier bounce = root.GetComponent<BounceProjModifier>();
                if (bounce != null) bounce.numberOfBounces = saved.bounces;
                projectile.baseData.range = saved.range;
                projectile.Speed = saved.speed;
                projectile.SendInDirection(saved.direction, false);
                NpcWinchesterShotDistance.SetValue(projectile, saved.distance);
                if (Instance != null && Instance.ClientRecoveryBlocked) root.SetActive(false);
                created.Add(projectile);
                saved.projectile = projectile;
                restore.created.Add(root);
            }
            game.lastProjectile = null;
            foreach (NpcWinchesterShot saved in game.shotsInFlight)
                if (saved.last) game.lastProjectile = saved.projectile;
            if (game.lastProjectile == null && created.Count != 0)
                game.lastProjectile = created[created.Count - 1];
        }

        private static Projectile NpcWinchesterShotPrefab(Gun gun)
        {
            if (gun == null || gun.DefaultModule == null)
                gun = PickupObjectDatabase.GetById(251) as Gun;
            ProjectileModule module = gun == null ? null : gun.DefaultModule;
            return module == null ? null : module.GetCurrentProjectile();
        }

        private static IEnumerator ResumeNpcWinchesterShots(NpcWinchesterGame game)
        {
            if (game != null) foreach (NpcWinchesterShot shot in game.shotsInFlight)
                if (shot.projectile != null && shot.projectile.gameObject != null)
                {
                    BounceProjModifier bounce = shot.projectile.GetComponent<BounceProjModifier>();
                    if (bounce != null) bounce.numberOfBounces = shot.bounces;
                    shot.projectile.baseData.range = shot.range;
                    shot.projectile.Speed = shot.speed;
                    shot.projectile.gameObject.SetActive(true);
                }
            yield break;
        }
    }
}
