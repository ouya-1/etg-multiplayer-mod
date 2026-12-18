#requires -Version 7.0
# W4-07: compile the production rules and the two consumers' shared adapter in memory, without Unity.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$weapons = Join-Path $root 'src/Gameplay/ItemsAndOther/Weapons'
$helper = [IO.File]::ReadAllText((Join-Path $weapons 'EtgMultiplayerGunEffectAnchor.cs'))
$light = [IO.File]::ReadAllText((Join-Path $weapons 'EtgMultiplayerGunLight.cs'))
$talk = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerTalkingGun.cs'))
if ($helper -match '\b(EtgMultiplayerPlugin|RemoteGunVisual|RemoteWeaponDescriptor|weaponsState|DescriptorFor)\b') {
    throw 'The namespace helper depends on plugin-owned state.'
}
function Check-Callers([string]$a, [string]$b) {
    $a = $a -replace '\s+', ''
    $b = $b -replace '\s+', ''
    $a.Contains('if(!TryResolveRemoteGunEffectAnchor(slot,hand!=0,view.Frame.GunId,view.Frame.EquipmentRevision,outanchor,outvisible)){view.Visual.Clear();continue;}view.Visual.Apply(view.Frame,anchor,visible);') -and
        $b.Contains('boolready=TryResolveRemoteGunEffectAnchor(slot,hand!=0,TalkingGunWire.GunId,view.Frame.EquipmentRevision,outanchor,outvisible);view.Visual.Apply(view.Frame,anchor,ready);')
}
if (!(Check-Callers $light $talk)) { throw 'Light must clear on rejection and use visible; speech must use ready including on rejection.' }
if ((Check-Callers ($light.Replace('view.Frame, anchor, visible','view.Frame, anchor, true')) $talk) -or
    (Check-Callers $light ($talk.Replace('view.Frame, anchor, ready','view.Frame, anchor, visible'))) -or
    (Check-Callers ($light.Replace('slot, hand != 0','slot, hand == 0')) $talk) -or
    (Check-Callers $light ($talk.Replace('slot, hand != 0','slot, hand == 0')))) { throw 'A caller mutation went undetected.' }
$adapter = [regex]::Match($light, '(?ms)^        private bool TryResolveRemoteGunEffectAnchor\(.*?^        \}').Value
if (!$adapter) { throw 'Missing caller-side adapter' }
$stubsAndChecks = @'
namespace UnityEngine {
    public sealed class Transform {}
    public sealed class GameObject {
        public readonly Transform Anchor = new Transform();
        public bool Active = true;
        public int AnchorReads, ActiveReads;
        public Transform transform { get { AnchorReads++; return Anchor; } }
        public bool activeInHierarchy { get { ActiveReads++; return Active; } }
    }
    public sealed class Renderer { public bool enabled = true; }
}
public sealed class tk2dBaseSprite {
    public int Reads;
    public readonly UnityEngine.Renderer R = new UnityEngine.Renderer();
    public UnityEngine.Renderer renderer { get { Reads++; return R; } }
}
namespace EtgMultiplayer {
    public sealed class AnchorW407Test {
        private struct RemoteGunVisual {
            public GameObject go; public tk2dBaseSprite sprite; public bool drawReady; public ushort gunId;
        }
        private sealed class RemoteWeaponDescriptor {
            public ushort equipmentRevision, gunId, secondaryGunId; public byte secondaryFlags;
        }
        private sealed class Weapons {
            public readonly System.Collections.Generic.Dictionary<int,RemoteGunVisual> remoteGunVisuals =
                new System.Collections.Generic.Dictionary<int,RemoteGunVisual>();
            public readonly System.Collections.Generic.Dictionary<int,RemoteGunVisual> remoteSecondaryGunVisuals =
                new System.Collections.Generic.Dictionary<int,RemoteGunVisual>();
        }
        private Weapons weaponsState = new Weapons();
        private RemoteWeaponDescriptor d;
        private int lookups, lastSlot;
        private RemoteWeaponDescriptor DescriptorFor(int slot) { lookups++; lastSlot = slot; return d; }
        __ADAPTER__
        private int count;
        private void Check(bool ok, string why) { if (!ok) throw new System.Exception(why); count++; }
        private void Probe(string name, bool hand, ushort gun, bool ready, bool shown, GameObject anchor, int delta) {
            Transform actual; bool visible;
            int n = lookups;
            bool got = TryResolveRemoteGunEffectAnchor(2, hand, gun, 7, out actual, out visible);
            Check(got == ready && visible == shown && object.ReferenceEquals(actual, anchor == null ? null : anchor.Anchor),
                name + ": readiness/visibility/anchor");
            Check(lookups - n == delta && (delta == 0 || lastSlot == 2), name + ": descriptor lookup");
        }
        public static int Run() { return new AnchorW407Test().Cases(); }
        private int Cases() {
            GameObject m = new GameObject(), s = new GameObject();
            tk2dBaseSprite ms = new tk2dBaseSprite(), ss = new tk2dBaseSprite();
            RemoteGunVisual main = new RemoteGunVisual {go=m, sprite=ms, drawReady=true, gunId=11};
            RemoteGunVisual off = new RemoteGunVisual {go=s, sprite=ss, drawReady=true, gunId=22};
            d = new RemoteWeaponDescriptor {equipmentRevision=7, gunId=11, secondaryFlags=3, secondaryGunId=22};
            weaponsState.remoteGunVisuals[1] = main;
            weaponsState.remoteSecondaryGunVisuals[2] = off;
            Probe("other slot is not ours", false, 11, false, false, null, 0);
            Probe("no cross-hand fallback", false, 22, false, false, null, 0);
            RemoteGunVisual bad = main; bad.go = null; weaponsState.remoteGunVisuals[2] = bad;
            Probe("no root", false, 11, false, false, null, 0);
            bad = main; bad.sprite = null; weaponsState.remoteGunVisuals[2] = bad;
            Probe("no sprite", false, 11, false, false, null, 0);
            bad = main; bad.drawReady = false; weaponsState.remoteGunVisuals[2] = bad;
            Probe("not drawn", false, 11, false, false, null, 0);
            weaponsState.remoteGunVisuals[2] = main;
            Probe("wrong visual id", false, 22, false, false, null, 0);
            Check(m.AnchorReads == 0 && m.ActiveReads == 0 && ms.Reads == 0, "Unity properties read on rejected visual");
            RemoteWeaponDescriptor good = d; d = null;
            Probe("descriptor missing retains selected anchor", false, 11, false, false, m, 1);
            d = good; d.equipmentRevision = 6;
            Probe("stale primary", false, 11, false, false, m, 1);
            Probe("stale secondary", true, 22, false, false, s, 1);
            d.equipmentRevision = 7; d.gunId = 22;
            Probe("descriptor primary mismatch", false, 11, false, false, m, 1);
            d.gunId = 11; d.secondaryGunId = 11;
            Probe("descriptor off-hand mismatch", true, 22, false, false, s, 1);
            d.secondaryGunId = 22; d.secondaryFlags = 2;
            Probe("secondary requires bit zero", true, 22, false, false, s, 1);
            Check(m.ActiveReads == 0 && s.ActiveReads == 0 && ms.Reads == 0 && ss.Reads == 0,
                "descriptor rejection must not read visibility");
            Probe("primary independent of secondary flags", false, 11, true, true, m, 1);
            d.gunId = 22; d.secondaryFlags = 3;
            Probe("off-hand accepts bit zero plus other bits", true, 22, true, true, s, 1);
            d.gunId = 11;
            s.Active = false; int reads = ss.Reads;
            Probe("inactive is ready not visible", true, 22, true, false, s, 1);
            Check(ss.Reads == reads, "inactive must short-circuit renderer");
            ms.R.enabled = false;
            Probe("disabled is ready not visible", false, 11, true, false, m, 1);
            // Same gun id in both hands must still select each hand's own root and renderer.
            off.gunId = 11; weaponsState.remoteSecondaryGunVisuals[2] = off;
            d.secondaryGunId = 11; s.Active = true;
            Probe("same id off-hand", true, 11, true, true, s, 1);
            Probe("same id primary", false, 11, true, false, m, 1);
            return count;
        }
    }
}
'@
$types = @(Add-Type -TypeDefinition ($helper + [Environment]::NewLine + $stubsAndChecks.Replace('__ADAPTER__', $adapter)) -CompilerOptions '/langversion:5' -PassThru)
$type = $types[0].Assembly.GetType('EtgMultiplayer.GunEffectAnchor', $true)
if (!$type.IsNotPublic -or !$type.IsAbstract -or !$type.IsSealed -or $type.IsNested -or
    $type.GetFields([Reflection.BindingFlags]'DeclaredOnly,Public,NonPublic,Instance,Static').Count -ne 0) { throw 'Expected a namespace-level internal static helper with no stored state.' }
$count = [EtgMultiplayer.AnchorW407Test]::Run()
"W4-07 PASS: C#5 production helper + caller adapter, $count runtime checks, 2 caller contracts, 4 rejected caller mutations."
