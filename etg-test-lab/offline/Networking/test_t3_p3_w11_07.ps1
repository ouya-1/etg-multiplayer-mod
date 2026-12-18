#requires -Version 7
# Real helper, Bosses entry points, codec and PacketSlice. Only Unity/game services are doubles.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. "$root/tools/test_input_index.ps1"
$bossPath = "$root/src/Gameplay/Combat/EtgMultiplayerBosses.cs"
$replayPath = "$root/src/Gameplay/Combat/EtgMultiplayerLichCosmic.cs"
$index = New-TestInputIndex -SourceFiles @($bossPath,$replayPath)
$types = @($index.Compilation.SyntaxTrees[1].GetRoot().Members[0].Members)
if ($types.Count -ne 1 -or $types[0].Identifier.ValueText -cne 'LichCosmicMaterialReplay' -or
    $types[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone replay, no plugin partial' }
$boss = $index.Compilation.SyntaxTrees[0].GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$names = 'LichCosmicsState','HasLiveBosses','TickLichCosmic','HandleLichCosmic','ApplyPendingLichCosmics','TryApplyPendingLichCosmic','RestoreLichCosmic','ClearLichCosmic'
$members = @(foreach ($member in $boss.Members) {
    if ($member.Identifier.ValueText -cin $names -or 'lichCosmicsState' -cin @($member.Declaration.Variables.Identifier.ValueText)) { $member.ToString() }
})
if ($members.Count -ne ($names.Count + 1)) { throw 'Missing or duplicate Bosses replay declarations' }

$prod = foreach ($path in $replayPath,"$root/src/Networking/EtgMultiplayerLichCosmicWire.cs","$root/src/Networking/EtgMultiplayerPacketSlice.cs") {
    $source = [IO.File]::ReadAllText($path)
    $source.Substring($source.IndexOf('namespace EtgMultiplayer',[StringComparison]::Ordinal))
}
$protocol = [IO.File]::ReadAllText("$root/src/Networking/EtgMultiplayerProtocol.cs")
$constants = [regex]::Matches($protocol,'public const (?:byte Revision|uint Magic) = [^;]+;').Value -join ' '
$stubs = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    public class Object {
        public int destroys;
        public static void Destroy(Object target) { target.destroys++; }
    }
    public class Texture : Object { public string name; }
    public class Shader : Object { public string name; }
    public static class Time { public static float unscaledTime; }
    public class Material : Object {
        public Shader shader;
        public Material source;
        public bool hasTextureProperty = true;
        private Texture texture;
        private readonly HashSet<string> keywords;
        public Material() { keywords = new HashSet<string>(); }
        public Material(Material original) {
            source = original; shader = original.shader; texture = original.texture;
            hasTextureProperty = original.hasTextureProperty;
            keywords = new HashSet<string>(original.keywords);
        }
        public bool HasProperty(string key) { return key == "_EeveeTex" && hasTextureProperty; }
        public Texture GetTexture(string key) { return HasProperty(key) ? texture : null; }
        public void SetTexture(string key, Texture value) { if (key != "_EeveeTex") throw new Exception(key); texture = value; }
        public bool IsKeywordEnabled(string key) { return keywords.Contains(key); }
        public void EnableKeyword(string key) { keywords.Add(key); }
        public void DisableKeyword(string key) { keywords.Remove(key); }
    }
    public class Renderer { public Material material, sharedMaterial; }
}
public class tk2dBaseSprite { public Renderer renderer = new Renderer(); public bool usesOverrideMaterial; }
public class LichIntroDoer { public Texture CosmicTex; }
public class AIActor {
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public Shader OverrideBlackPhantomShader;
    public LichIntroDoer intro = new LichIntroDoer();
    public int lookups;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class {
        if (!includeInactive) throw new Exception("missed inactive intro");
        lookups++; return intro as T;
    }
}
public static class ShaderCache {
    public static Shader cosmic = new Shader { name = "Brave/PlayerShaderEevee" };
    public static Shader Acquire(string name) { return cosmic != null && name == cosmic.name ? cosmic : null; }
}
'@
$fixture = @'
        private bool IsClient, sessionStarted = true, sendOK = true;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private bool BroadcastWorldPacket(byte[] p) { packets.Add(p); return sendOK; }

        private const string Cosmic = "Brave/PlayerShaderEevee", Off = "BRIGHTNESS_CLAMP_OFF", On = "BRIGHTNESS_CLAMP_ON";
        private static int checks;
        private static void Check(bool value, string reason) {
            if (!value) throw new Exception(reason);
            checks++;
        }
        private static byte[] Packet(int id, uint seq, bool active, string texture, byte keywords) {
            return LichCosmicWire.Build((ushort)id, seq, active, active ? Cosmic : "", texture, keywords, ProtocolRevision);
        }
        private static void Clamp(Material m, bool off) {
            m.EnableKeyword(off ? Off : On); m.DisableKeyword(off ? On : Off);
        }
        private static bool Clamped(Material m, bool off) {
            return m.IsKeywordEnabled(off ? Off : On) && !m.IsKeywordEnabled(off ? On : Off);
        }
        private static AIActor Actor(bool originalOff) {
            var a = new AIActor();
            a.intro.CosmicTex = new Texture { name = "stars" };
            var original = new Material { shader = new Shader { name = "original" } };
            original.SetTexture("_EeveeTex", new Texture { name = "original atlas" });
            Clamp(original, originalOff); original.EnableKeyword("UNRELATED");
            a.sprite.renderer.sharedMaterial = a.sprite.renderer.material = original;
            a.sprite.usesOverrideMaterial = originalOff;
            a.OverrideBlackPhantomShader = originalOff ? new Shader { name = "phantom" } : null;
            return a;
        }
        private static void CheckPacket(byte[] p, int id, uint seq, bool active, string tex, byte keys) {
            Check(LichCosmicWire.Valid(p, ProtocolRevision) && LichCosmicWire.ReadId(p) == id &&
                LichCosmicWire.ReadSequence(p) == seq && LichCosmicWire.IsActive(p) == active &&
                LichCosmicWire.ReadShader(p) == (active ? Cosmic : "") &&
                LichCosmicWire.ReadTexture(p) == tex && LichCosmicWire.ReadKeywords(p) == keys, "published snapshot");
        }

        private void CheckStorage() {
            const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance;
            var f = typeof(EtgMultiplayerPlugin).GetField("lichCosmicsState", declared | BindingFlags.NonPublic);
            Check(f != null && f.IsPrivate && f.IsInitOnly && f.FieldType.IsNestedPrivate && f.FieldType.IsSealed &&
                f.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+LichCosmicsState", "CacheCensus owner");
            var fields = f.FieldType.GetFields(declared | BindingFlags.NonPublic | BindingFlags.Public);
            Check(fields.Length == 8, "eight original slots");
            foreach (string name in new string[] {"lichCosmics","pendingLichCosmics","lichCosmicRetryKeys"}) {
                var field = f.FieldType.GetField(name, declared | BindingFlags.Public);
                Type shape = name == "lichCosmicRetryKeys" ? typeof(List<>) : typeof(Dictionary<,>);
                Check(field != null && field.IsInitOnly && field.FieldType.GetGenericTypeDefinition() == shape &&
                    field.FieldType.GetGenericArguments()[0] == typeof(int), "declared cache leaf: " + name);
            }
            var other = new EtgMultiplayerPlugin().lichCosmicsState;
            Check(other.lichCosmics != lichCosmicsState.lichCosmics && other.pendingLichCosmics != lichCosmicsState.pendingLichCosmics &&
                other.lichCosmicRetryKeys != lichCosmicsState.lichCosmicRetryKeys, "per-plugin ownership");
        }

        private void CheckHost() {
            Time.unscaledTime = 10;
            var a = Actor(true); var m = a.sprite.renderer.sharedMaterial;
            hostBossCandidates[79] = new EnemyState { actor = a }; hostBossCandidates[80] = null;
            TickLichCosmic(0);
            m.shader = ShaderCache.cosmic; var intro = a.intro; a.intro = null; TickLichCosmic(0);
            a.intro = intro; m.hasTextureProperty = false; TickLichCosmic(0);
            m.hasTextureProperty = true; m.SetTexture("_EeveeTex", null); TickLichCosmic(0);
            m.SetTexture("_EeveeTex", new Texture { name = "" }); TickLichCosmic(0);
            Check(lichCosmicsState.lichCosmics.Count == 0 && packets.Count == 0, "non-cosmic host samples");
            HandleLichCosmic(Packet(1, 1, true, "stars", 1));
            Check(lichCosmicsState.lichCosmicReceived == 0, "host ignores inbound replay");
            m.SetTexture("_EeveeTex", a.intro.CosmicTex); sendOK = false; TickLichCosmic(0);
            CheckPacket(packets[0], 79, 1, true, "stars", 1);
            Check(lichCosmicsState.lichCosmicSent == 0, "failed publish is not a send");
            sendOK = true; Time.unscaledTime = 10.499f; TickLichCosmic(999);
            Check(packets.Count == 1, "no early active refresh after refused send");
            Time.unscaledTime = 10.5f; TickLichCosmic(0);
            Check(packets.Count == 2 && lichCosmicsState.lichCosmicSent == 1, "active 0.5s inclusive");
            CheckPacket(packets[1], 79, 1, true, "stars", 1);
            Clamp(m,false); TickLichCosmic(0); CheckPacket(packets[2], 79, 2, true, "stars", 0);
            a.intro.CosmicTex.name = "nebula"; TickLichCosmic(0); CheckPacket(packets[3], 79, 3, true, "nebula", 0);
            lichCosmicsState.lichCosmics[79].sequence = uint.MaxValue; m.shader = null;
            TickLichCosmic(0); CheckPacket(packets[4], 79, 1, false, "", 0);
            Time.unscaledTime = 12.499f; TickLichCosmic(999);
            Check(packets.Count == 5, "no early inactive refresh");
            Time.unscaledTime = 12.5f; TickLichCosmic(0);
            CheckPacket(packets[5], 79, 1, false, "", 0);
            m.shader = ShaderCache.cosmic; TickLichCosmic(0); CheckPacket(packets[6], 79, 2, true, "nebula", 0);
            sessionStarted = false; TickLichCosmic(0);
            Check(lichCosmicsState.lichCosmics.Count == 0 && packets.Count == 7 && m.destroys == 0, "stopped host clears, never destroys sampled material");
        }

        private void CheckMaterial(bool originalOff) {
            Time.unscaledTime = 4; IsClient = true; var box = lichCosmicsState;
            var a = Actor(originalOff); var r = a.sprite.renderer; var original = r.sharedMaterial;
            var originalTex = original.GetTexture("_EeveeTex"); var originalShader = original.shader;
            var originalOverride = a.OverrideBlackPhantomShader;
            enemyStates[5] = new EnemyState { actor = a };
            byte[] wrongRevision = Packet(5,1,true,"stars",1); wrongRevision[7]++;
            HandleLichCosmic(null); HandleLichCosmic(wrongRevision); HandleLichCosmic(Packet(5,0,true,"stars",1));
            HandleLichCosmic(Packet(5,1,true,"stars",2)); HandleLichCosmic(Packet(5,1,false,"bad",0));
            Check(box.lichCosmics.Count == 0 && box.lichCosmicReceived == 0 && r.material == original, "invalid packets have no effects");
            const uint first = 0xfffffffeu;
            HandleLichCosmic(Packet(5, first, true, "stars", 1));
            var clone = r.sharedMaterial;
            Check(box.lichCosmicReceived == 1 && box.lichCosmicApplied == 1 && box.pendingLichCosmics.Count == 0 &&
                box.lichCosmics[5].appliedSequence == first, "first snapshot applied immediately");
            Check(clone != original && clone.source == original && r.material == clone && clone.shader == ShaderCache.cosmic &&
                clone.GetTexture("_EeveeTex") == a.intro.CosmicTex && Clamped(clone,true) && a.sprite.usesOverrideMaterial &&
                a.OverrideBlackPhantomShader == ShaderCache.cosmic, "only the clone has cosmic appearance");
            Check(original.shader == originalShader && original.GetTexture("_EeveeTex") == originalTex && Clamped(original,originalOff), "shared source unmodified");
            HandleLichCosmic(Packet(5, first, false, "", 0)); HandleLichCosmic(Packet(5, first - 1, false, "", 0));
            HandleLichCosmic(Packet(5, 0x7ffffffeu, false, "", 0)); // Signed difference exactly int.MinValue.
            Check(box.lichCosmicReceived == 1 && box.lichCosmicApplied == 1 && clone.destroys == 0 && r.material == clone, "duplicates, stale and half-range rejected");
            HandleLichCosmic(Packet(5, uint.MaxValue, true, "stars", 0));
            Check(r.material == clone && Clamped(clone,false) && box.lichCosmicApplied == 2, "newer keyword update reuses owned clone");
            var foreign = new Material(); r.sharedMaterial = r.material = foreign;
            Clamp(original,!originalOff); // Make the explicit restoration observable.
            HandleLichCosmic(Packet(5, 1, false, "", 0));
            Check(box.lichCosmics[5].appliedSequence == 1 && r.sharedMaterial == original && r.material == original &&
                Clamped(original,originalOff) && original.IsKeywordEnabled("UNRELATED") &&
                a.sprite.usesOverrideMaterial == originalOff && a.OverrideBlackPhantomShader == originalOverride, "wrap and restore exact original bindings");
            Check(clone.destroys == 1 && foreign.destroys == 0 && original.destroys == 0 &&
                originalShader.destroys == 0 && originalTex.destroys == 0 && a.intro.CosmicTex.destroys == 0, "destroy just the owned clone");
            HandleLichCosmic(Packet(5,2,false,"",0)); Check(box.lichCosmicRestored == 1 && clone.destroys == 1, "inactive refresh does not restore twice");
            HandleLichCosmic(Packet(5,3,true,"stars",0)); var next = r.sharedMaterial;
            Check(next != clone && next.source == original && box.lichCosmicApplied == 3, "new active episode gets one new clone");
            RestoreLichCosmic(5); RestoreLichCosmic(5);
            Check(box.lichCosmics.Count == 0 && box.pendingLichCosmics.Count == 0 && next.destroys == 1 &&
                clone.destroys == 1 && original.destroys == 0 && box.lichCosmicRestored == 2, "actor retirement is repeatable");
        }

        private void CheckRetryBudget() {
            Time.unscaledTime = 100; IsClient = true; var box = lichCosmicsState;
            for (int id=1; id<=32; id++) HandleLichCosmic(Packet(id,1,true,"stars",0));
            HandleLichCosmic(Packet(33,1,true,"stars",0));
            Check(box.lichCosmics.Count == 32 && box.pendingLichCosmics.Count == 32 && box.lichCosmicReceived == 32 &&
                !box.lichCosmics.ContainsKey(33), "32 saturated, untracked 33 refused");
            HandleLichCosmic(Packet(7,2,true,"stars",0));
            Check(box.lichCosmicReceived == 33 && box.pendingLichCosmics[7].sequence == 2, "pending identifier can advance at capacity");
            Time.unscaledTime = 101; HandleLichCosmic(Packet(7,2,true,"stars",0));
            Check(box.lichCosmicReceived == 33 && box.pendingLichCosmics[7].pendingUntil == 115, "pending duplicate cannot extend expiry");

            var actors = new List<AIActor>();
            for (int id=1; id<=32; id++) {
                var a = Actor(false); a.intro.CosmicTex.name = "not ready";
                enemyStates[id] = new EnemyState { actor = a }; actors.Add(a);
            }
            Time.unscaledTime = 114.999f;
            for (int tick=1; tick<=8; tick++) {
                TickLichCosmic(999);
                int probes = 0; foreach (var a in actors) probes += a.lookups;
                Check(probes == tick * 4 && box.pendingLichCosmics.Count == 32, "four attempts per tick before deadline");
            }
            foreach (var a in actors) { Check(a.lookups == 1, "bounded rotation visits every identifier"); a.intro.CosmicTex.name = "stars"; }
            Time.unscaledTime = 115;
            for (int tick=1; tick<=8; tick++) {
                TickLichCosmic(0);
                Check(box.pendingLichCosmics.Count == 32 - 4*tick && box.lichCosmics.Count == box.pendingLichCosmics.Count, "15-second inclusive expiry, never-applied evicted");
            }
            foreach (var a in actors) Check(a.lookups == 1, "expired entry not probed");
            Check(box.lichCosmicApplied == 0 && packets.Count == 0, "client does not send while retrying");
            ClearLichCosmic(); Check(box.lichCosmicRetryKeys.Count == 0 && box.lichCosmicRetryCursor == 0, "retry scratch reset");
        }

        private void CheckRepair() {
            Time.unscaledTime = 1; IsClient = true; var box = lichCosmicsState;
            HandleLichCosmic(Packet(5,10,true,"stars",1)); var a = Actor(true);
            var sprite = a.sprite; var renderer = sprite.renderer; var original = renderer.sharedMaterial;
            enemyStates[5] = null; ApplyPendingLichCosmics();
            enemyStates[5] = new EnemyState(); ApplyPendingLichCosmics();
            enemyStates[5].actor = a; a.sprite = null; ApplyPendingLichCosmics();
            a.sprite = sprite; a.sprite.renderer = null; ApplyPendingLichCosmics();
            sprite.renderer = renderer; renderer.sharedMaterial = null; ApplyPendingLichCosmics();
            renderer.sharedMaterial = original; var shader = ShaderCache.cosmic; ShaderCache.cosmic = null; ApplyPendingLichCosmics();
            ShaderCache.cosmic = shader; var doer = a.intro; a.intro = null; ApplyPendingLichCosmics();
            a.intro = doer; var tex = doer.CosmicTex; doer.CosmicTex = null; ApplyPendingLichCosmics();
            Check(box.pendingLichCosmics.Count == 1 && original == renderer.material && box.lichCosmicApplied == 0, "missing actor, resources or renderer waits");
            doer.CosmicTex = tex; ApplyPendingLichCosmics(); var clone = renderer.material;
            Check(clone != original && box.pendingLichCosmics.Count == 0 && box.lichCosmicApplied == 1, "resources become ready without another packet");
            HandleLichCosmic(Packet(5,11,true,"later",0)); Time.unscaledTime = 15.999f; ApplyPendingLichCosmics();
            Check(box.pendingLichCosmics[5].appliedSequence == 10, "older rendering remains during retry");
            Time.unscaledTime = 16; ApplyPendingLichCosmics();
            Check(box.pendingLichCosmics.Count == 0 && box.lichCosmics[5].sequence == 11 &&
                box.lichCosmics[5].appliedSequence == 10 && renderer.material == clone && clone.destroys == 0, "expiry retains previously applied identifier");
            for (int id=32; id<64; id++) HandleLichCosmic(Packet(id,1,true,"stars",0));
            a.intro.CosmicTex.name = "later";
            HandleLichCosmic(Packet(5,11,true,"other",1));
            Check(box.pendingLichCosmics.Count == 32 && box.lichCosmics[5].appliedSequence == 10, "equal retry must not overflow queue");
            RestoreLichCosmic(32);
            long receipts = box.lichCosmicReceived;
            HandleLichCosmic(Packet(5,11,true,"other",1));
            Check(box.lichCosmicReceived == receipts && box.lichCosmicApplied == 2 && box.lichCosmics[5].appliedSequence == 11 &&
                renderer.material == clone && clone.GetTexture("_EeveeTex") == a.intro.CosmicTex && Clamped(clone,false), "equal retry uses retained content, not retransmit content");
            var other = new EtgMultiplayerPlugin(); other.IsClient = true;
            var neighbor = Actor(false); other.enemyStates[5] = new EnemyState { actor = neighbor };
            other.HandleLichCosmic(Packet(5,1,true,"stars",1)); var theirs = neighbor.sprite.renderer.material;
            sessionStarted = false; TickLichCosmic(0); TickLichCosmic(0);
            Check(box.lichCosmics.Count == 0 && box.pendingLichCosmics.Count == 0 && box.lichCosmicRetryKeys.Count == 0 &&
                box.lichCosmicRetryCursor == 0 && clone.destroys == 1 && renderer.material == original && original.destroys == 0, "session teardown restores and clears only own replay");
            Check(theirs.destroys == 0 && other.lichCosmicsState.lichCosmics.Count == 1 && neighbor.sprite.renderer.material == theirs, "second live owner unaffected");
            other.ClearLichCosmic(); Check(theirs.destroys == 1, "second owner tears down independently");
        }

        public static int RunW1107() {
            checks = 0;
            new EtgMultiplayerPlugin().CheckStorage();
            new EtgMultiplayerPlugin().CheckHost();
            new EtgMultiplayerPlugin().CheckMaterial(false);
            new EtgMultiplayerPlugin().CheckMaterial(true);
            new EtgMultiplayerPlugin().CheckRetryBudget();
            new EtgMultiplayerPlugin().CheckRepair();
            return checks;
        }
'@
$code = @"
$stubs
$($prod -join [Environment]::NewLine)
namespace EtgMultiplayer {
    static class WireProtocol { $constants }
    public partial class EtgMultiplayerPlugin {
        $($members -join [Environment]::NewLine)
        $fixture
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::RunW1107()
"W11-07 PASS: $n C#5 in-memory checks; sampling/refresh, signed sequence, capacity/rotation/expiry, material ownership/restore and CacheCensus shape."
