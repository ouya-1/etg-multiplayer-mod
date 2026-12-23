#requires -Version 7.0
# Offline: compile the restore block and the two production cosmic methods in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$recovery = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $src 'Session/EtgMultiplayerRecoveryState.cs')
$cosmic = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerCosmic.cs')
$wire = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerPlayerCosmicWire.cs')

function Extract-One([string]$source, [string]$pattern) {
    $found = [regex]::Matches($source, '(?ms)' + $pattern)
    if ($found.Count -ne 1) { throw "Expected one source match: $pattern" }
    return $found[0].Groups[1].Value
}

$apply = Extract-One $recovery '(private void ApplyRecoveryInventory\(.*?^        \})'
$restore = Extract-One $apply 'player\.CharacterUsesRandomGuns = [^;]+;(.+?player\.IsTemporaryEeveeForUnlock = temporaryEevee;)'
$hostPath = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerGhostEquipment.cs')
if ($hostPath.Count -ne 1) { throw 'Expected one cosmic port host' }
$hostCode = [IO.File]::ReadAllText($hostPath[0].FullName)
$cache = Extract-One $hostCode '(private \w+ playerCosmicTexture;)'
$portBacking = (Extract-One $hostCode '(private readonly EtgMultiplayerPlugin p;)\s*internal PlayerCosmicPort\(EtgMultiplayerPlugin owner\)').Replace('EtgMultiplayerPlugin', 'Probe')
$portCtor = (Extract-One $hostCode '(internal PlayerCosmicPort\(EtgMultiplayerPlugin owner\) \{ p = owner; \})').Replace('EtgMultiplayerPlugin', 'Probe')
$portTexture = Extract-One $hostCode '(internal Texture2D Texture \{ get \{ return p\.playerCosmicTexture; \} set \{ p\.playerCosmicTexture = value; \} \})'
$resolveHost = Extract-One $hostCode '(private Texture2D ResolvePlayerCosmicTexture\(\) \{ return PlayerCosmicReplication\.ResolvePlayerCosmicTexture\(new PlayerCosmicPort\(this\)\); \})'
$captureHost = Extract-One $hostCode '(private PlayerCosmicWire\.Frame CapturePlayerCosmic\(PlayerController player\) \{ return PlayerCosmicReplication\.CapturePlayerCosmic\(new PlayerCosmicPort\(this\), player\); \})'
$resolve = (Extract-One $cosmic '(internal static \w+ ResolvePlayerCosmicTexture\(Port port\).*?^        \})').Replace('Port port', 'PlayerCosmicPort port')
$capture = (Extract-One $cosmic '(internal static PlayerCosmicWire\.Frame CapturePlayerCosmic\(Port port, PlayerController player\).*?^        \})').Replace('Port port', 'PlayerCosmicPort port')
$frame = Extract-One $wire '(internal const byte CanonicalRoot.*?internal sealed class Frame.*?^        \})'

$code = @"
using System;
namespace Plan7Recovery
{
    // Slot and Sequence are assigned by the sender, not the captured methods.
#pragma warning disable 0649
    static class PlayerCosmicWire { $frame }
#pragma warning restore 0649

    class Texture {}
    class Texture2D : Texture {}
    class ParadoxPortalController { public Texture2D CosmicTex; }
    class GameObject
    {
        public ParadoxPortalController Portal;
        public T GetComponent<T>() where T : class { return Portal as T; }
    }
    static class BraveResources
    {
        public static GameObject Prefab;
        public static int Loads;
        public static object Load(string path)
        {
            if (path != "Global Prefabs/VFX_ParadoxPortal") throw new Exception("Unexpected portal path");
            Loads++;
            return Prefab;
        }
    }
    class Shader { public string name = PlayerCosmicWire.EeveeShader; }
    class Material
    {
        public Shader shader = new Shader();
        private Texture bound;
        public bool HasProperty(string key) { return key == "_EeveeTex"; }
        public Texture GetTexture(string key) { return HasProperty(key) ? bound : null; }
        public void SetTexture(string key, Texture value)
        {
            if (!HasProperty(key)) throw new Exception("Wrong material property");
            bound = value;
        }
    }
    class Renderer { public Material material = new Material(); }
    class Sprite { public Renderer renderer = new Renderer(); }
    class PlayerController
    {
        public Texture2D portalEeveeTex;
        public Sprite sprite = new Sprite();
        private bool active;
        public bool IsTemporaryEeveeForUnlock
        {
            get { return active; }
            set
            {
                active = value;
                // Native PlayerController binds the field at setter time, not on a later tick.
                if (value) sprite.renderer.material.SetTexture("_EeveeTex", portalEeveeTex);
            }
        }
    }
    class RecoveryInventory { public byte flags; }
    public class Probe
    {
        $cache
        internal struct PlayerCosmicPort { $portBacking $portCtor $portTexture }
        static class PlayerCosmicReplication { $resolve $capture }
        $resolveHost
        $captureHost
        private void Restore(PlayerController player, byte flags)
        {
            RecoveryInventory inventory = new RecoveryInventory { flags = flags };
            $restore
        }
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        private void CheckFrame(PlayerController player)
        {
            PlayerCosmicWire.Frame frame = CapturePlayerCosmic(player);
            Check(frame.Flags == (PlayerCosmicWire.CanonicalRoot | PlayerCosmicWire.CanonicalBinding)
                && frame.Shader == PlayerCosmicWire.EeveeShader, "Expected canonical root and material binding");
        }
        public static void Run()
        {
            Texture2D canonical = new Texture2D();
            GameObject prefab = new GameObject { Portal = new ParadoxPortalController { CosmicTex = canonical } };
            BraveResources.Prefab = prefab;
            Probe plugin = new Probe();
            PlayerController normal = new PlayerController();
            plugin.Restore(normal, 31);
            Check(!normal.IsTemporaryEeveeForUnlock && normal.portalEeveeTex == null
                && plugin.CapturePlayerCosmic(normal).Flags == 0 && BraveResources.Loads == 0,
                "Non-Paradox recovery must not assign or resolve a texture");

            PlayerController fresh = new PlayerController();
            plugin.Restore(fresh, 32);
            Check(fresh.IsTemporaryEeveeForUnlock && fresh.portalEeveeTex == canonical, "Missing restored texture");
            Check(fresh.sprite.renderer.material.GetTexture("_EeveeTex") == canonical, "Texture set too late");
            plugin.CheckFrame(fresh);
            plugin.CheckFrame(fresh);
            Check(BraveResources.Loads == 1, "Resolver was not shared");

            Texture2D custom = new Texture2D();
            PlayerController existing = new PlayerController { portalEeveeTex = custom };
            plugin.Restore(existing, 32);
            Check(existing.portalEeveeTex == custom && plugin.CapturePlayerCosmic(existing).Flags == 0,
                "Do not overwrite or advertise a foreign texture");

            BraveResources.Prefab = null;
            Probe late = new Probe();
            PlayerController waiting = new PlayerController();
            late.Restore(waiting, 34);
            Check(waiting.IsTemporaryEeveeForUnlock && waiting.portalEeveeTex == null
                && late.CapturePlayerCosmic(waiting).Flags == 0, "Missing prefab should defer capture");
            BraveResources.Prefab = prefab;
            late.CheckFrame(waiting);
            Check(waiting.portalEeveeTex == canonical, "Late portal texture not repaired");

            // Texture arrives while shader is temporarily overridden, then Eevee shader restores later.
            BraveResources.Prefab = null;
            Probe lateShader = new Probe();
            PlayerController delayedMat = new PlayerController();
            lateShader.Restore(delayedMat, 32);
            delayedMat.sprite.renderer.material.shader = new Shader { name = "Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive" };
            BraveResources.Prefab = prefab;
            PlayerCosmicWire.Frame mid = lateShader.CapturePlayerCosmic(delayedMat);
            Check(delayedMat.portalEeveeTex == canonical && (mid.Flags & PlayerCosmicWire.CanonicalRoot) != 0
                && (mid.Flags & PlayerCosmicWire.CanonicalBinding) == 0, "Temp shader must not bind _EeveeTex early");
            delayedMat.sprite.renderer.material.shader = new Shader { name = PlayerCosmicWire.EeveeShader };
            lateShader.CheckFrame(delayedMat);
            Check(delayedMat.sprite.renderer.material.GetTexture("_EeveeTex") == canonical,
                "Restored Eevee shader must bind _EeveeTex on subsequent capture");
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[Plan7Recovery.Probe]::Run()
Write-Output 'PASS: bit 32, native setter order, canonical frames, ordinary player, foreign texture and late availability (C# 5).'
