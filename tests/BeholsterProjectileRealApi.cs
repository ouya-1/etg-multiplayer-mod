using System;
using System.Collections.Generic;
using UnityEngine;

// Real API companion for the extracted Beholster projectile source. These members
// already exist in the product's other partials; this file supplies only their compile seam.
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin
{
    private sealed class EnemyState { public AIActor actor; }
    private sealed class NetworkProjectile
    {
        public int owner;
        public byte kind, module, variant;
        public ushort template;
    }
    private AIActor ResolveEnemyTemplate(int owner) { return null; }
    private void RememberBulletTemplate(NetworkProjectile state, Projectile prefab) { }
    private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
    private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
    private readonly Dictionary<Projectile, uint> localPlayerShots = new Dictionary<Projectile, uint>();
    private bool sessionStarted, hosting, IsClient;
    private const int BeholsterChildTentacles = 6;
    private bool IsBeholsterChildActor(AIActor actor) { return false; }
    private bool TryFindEnemyActor(AIActor actor, out int id) { id = 0; return false; }
    private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant) { }
    private static bool ProjectileMatches(Projectile prefab, Projectile live, bool nameOnly) { return false; }
    private void LogBoth(string message) { }
} }
