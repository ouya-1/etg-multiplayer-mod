$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$combat = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerCombat.cs'))
function Slice([string]$first, [string]$after) {
    $i = $combat.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $first" }
    $j = $combat.IndexOf($after, $i, [StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $after" }
    $combat.Substring($i, $j - $i)
}
# Compile the production scope, codec and host marker with offline game stand-ins.
$helpers = Slice 'private static class GlitterProjectileHit' 'private void InstallCombatHooks('
$write = Slice 'private static void WriteCombatUInt32(' 'private static void WriteCombatSingle('
foreach ($hook in @('typeof(GlitterProjectileHit), "Prefix"', 'typeof(GlitterProjectileHit), "Finalizer"',
        'GlitterProjectileHit.Matches(health)', 'WriteCombatUInt32(packet, 28, EncodeEnemyHitEffects(damageTypes, glitter))',
        'TryReadEnemyHitEffects(packet, connection.assignedSlot, damage, out damageTypes, out glitter)',
        'deferred.damageTypes = damageTypes;', 'deferred.glitter = glitter;')) {
    if (!$combat.Contains($hook)) { throw "Missing hook: $hook" }
}
$inline = Slice 'private void HandleEnemyHit(byte[]' 'private void DrainDeferredHostHits('
$queued = Slice 'private void DrainDeferredHostHits(' 'private static byte[] BuildHitAck('
foreach ($part in @($inline, $queued)) {
    $mark = $part.IndexOf('ApplyRemoteGlitter(enemy.actor, ')
    if ($mark -lt 0 -or $mark -ge $part.IndexOf('ApplyRemoteEnemyDamage(')) { throw 'Glitter must precede lethal damage' }
}
$code = @"
using System;
public class EtgMultiplayerPlugin {
    const byte EnemyHitFreeze = 0x2C, EnemyHitDevolver = 0x28;
    enum CoreDamageTypes { None = 0 }
    enum DamageCategory { Normal = 0, BlackBullet = 4 }
    class HealthHaver {}
    class AIActor {
        public bool HasBeenGlittered { get; set; }
        public bool HasSourcedOverrideColor(string s) { return false; }
    }
    class SpeculativeRigidbody {
        public HealthHaver healthHaver = new HealthHaver();
        public AIActor aiActor = new AIActor();
        public AIActor gameActor { get { return aiActor; } }
    }
    class ShaderProjModifier {
        public bool IsGlitter, OnDeath = false, ColorAttribute = false, GlobalSparksRepeat = false;
        public string ShaderProperty = "";
        public void Hit(Projectile p, SpeculativeRigidbody b, bool killed) {}
    }
    class Projectile {
        public int Owner = 0;
        public ShaderProjModifier shader = new ShaderProjModifier();
        public Action<Projectile,SpeculativeRigidbody,bool> OnHitEnemy;
        public T GetComponent<T>() where T : class { return shader as T; }
    }
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool IsClient = true, sessionStarted = true;
    int mySlot = 1;
    int LocalCombatOwnerSlot(int owner) { return owner; }
    bool PlayerShotTrackedByWorld(Projectile p) { return false; }
    $write
    $helpers
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    public static void Run() {
        Projectile p = new Projectile();
        p.OnHitEnemy = p.shader.Hit;
        SpeculativeRigidbody b = new SpeculativeRigidbody();
        HealthHaver previous, nested;
        p.shader.IsGlitter = true;
        GlitterProjectileHit.Prefix(p, b, out previous);
        Check(GlitterProjectileHit.Matches(b.healthHaver) && !GlitterProjectileHit.Matches(new HealthHaver()), "target");
        p.shader.IsGlitter = false;
        GlitterProjectileHit.Prefix(p, b, out nested);
        Check(!GlitterProjectileHit.Matches(b.healthHaver), "plain nested hit");
        GlitterProjectileHit.Finalizer(nested);
        Check(GlitterProjectileHit.Matches(b.healthHaver), "restore");
        GlitterProjectileHit.Finalizer(previous);
        Check(!GlitterProjectileHit.Matches(b.healthHaver), "leak");
        p.shader.IsGlitter = true; p.Owner = 1;
        GlitterProjectileHit.Prefix(p, b, out previous);
        Check(!GlitterProjectileHit.Matches(b.healthHaver), "foreign owner");
        GlitterProjectileHit.Finalizer(previous);
        int decoded; bool marked;
        byte[] packet = new byte[32]; packet[5] = 1;
        for (int mask = 0; mask < 256; mask++)
        for (int flags = 0; flags < 4; flags++)
        for (int n = 0; n < 2; n++) {
            packet[6] = (byte)flags; packet[7] = (byte)((mask & 1) * 4);
            WriteCombatUInt32(packet, 28, EncodeEnemyHitEffects((CoreDamageTypes)mask, n == 1));
            Check(n != 0 || BitConverter.ToInt32(packet,28) == mask, "legacy bytes");
            Check(TryReadEnemyHitEffects(packet,1,2f,out decoded,out marked)
                && decoded == mask && marked == (n == 1) && packet[6] == flags, "round trip");
            AIActor actor = new AIActor();
            ApplyRemoteGlitter(actor, marked);
            Check(actor.HasBeenGlittered == marked, "host mark");
            ApplyRemoteGlitter(actor, false);
            Check(actor.HasBeenGlittered == marked, "sticky");
        }
        Check(!TryReadEnemyHitEffects(packet,2,2f,out decoded,out marked), "wrong peer");
        Check(!TryReadEnemyHitEffects(packet,1,0f,out decoded,out marked), "zero damage");
        packet[6] = 0x80;
        Check(!TryReadEnemyHitEffects(packet,1,2f,out decoded,out marked), "sword");
        foreach (byte kind in new byte[] { EnemyHitFreeze, EnemyHitDevolver }) {
            byte[] extended = new byte[kind == EnemyHitFreeze ? 52 : 48];
            Array.Copy(packet, extended, 32); extended[6] = kind;
            Check(TryReadEnemyHitEffects(extended,1,2f,out decoded,out marked) && marked && decoded == 255, "status");
        }
        ApplyRemoteGlitter(null, true);
    }
}
"@
Add-Type -TypeDefinition $code
[EtgMultiplayerPlugin]::Run()
Write-Output 'PASS #6: 2048 effect round trips, legacy bytes, owner/target scope, host marker, inline/deferred order, status combinations.'
