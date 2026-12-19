# #2826: compile the selector and its two Mine Flayer caller branches in memory, without game assemblies.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$selector = Get-Content -Raw -LiteralPath (Join-Path $src 'Presentation/EtgMultiplayerMineFlayerVisuals.cs')
$caller = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/Combat/EtgMultiplayerBossChildren.cs')
if ($selector -cmatch '\bclass\s+EtgMultiplayerPlugin\b') { throw 'Selector file still owns a plugin partial' }

# Project only the actual list and path branches; the rest of BossChildren depends on unrelated bosses.
$id = '566ecca5f3b04945ac6ce1f26dedbf4f'
$list = [regex]::Matches($caller, ('(?ms)^[ \t]*if\s*\(actor\.EnemyGuid == "' + $id + '"\)\s*\{.*?^[ \t]*\}'))
$path = [regex]::Matches($caller, ('(?m)^[ \t]*if\s*\(actor\.EnemyGuid == "' + $id + '" &&[^\r\n]*\)\s*return\s*"[^"]*"\s*;'))
if ($list.Count -ne 1 -or $path.Count -ne 1) { throw 'Expected one Mine Flayer source branch and one path branch' }

$fixture = @'
namespace UnityEngine { internal class Transform { internal Transform parent; internal string name; } }
internal class tk2dSpriteCollectionData { internal string name; }
internal class tk2dBaseSprite
{
    internal UnityEngine.Transform transform = new UnityEngine.Transform();
    internal tk2dSpriteCollectionData Collection;
    internal bool IsOutlineSprite;
}
internal class AIActor
{
    internal string EnemyGuid;
    internal UnityEngine.Transform transform = new UnityEngine.Transform();
    internal tk2dBaseSprite sprite;
    internal tk2dBaseSprite[] children;
    internal int queries;

    // A preallocated array isolates the selector's overhead from Unity's hierarchy query.
    internal T[] GetComponentsInChildren<T>(bool includeInactive)
    {
        if (!includeInactive) throw new System.Exception("Inactive children were excluded");
        queries++;
        return (T[])(object)children;
    }
}
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;

    public static class P3MineFlayerChecks
    {
        static int checks;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            checks++;
        }
        static tk2dBaseSprite Ring(UnityEngine.Transform parent)
        {
            var s = new tk2dBaseSprite { Collection = new tk2dSpriteCollectionData { name = "VFX_Enemy_Collection" } };
            s.transform.parent = parent;
            s.transform.name = "vfx ring";
            return s;
        }
        static void Select(AIActor a, tk2dBaseSprite expected, string label, params tk2dBaseSprite[] children)
        {
            a.children = children;
            int before = a.queries;
            Check(MineFlayerVisuals.FindMineFlayerCountdown(a) == expected && a.queries == before + 1, label);
        }
        static List<tk2dBaseSprite> Sources(AIActor actor)
        {
            // SOURCE_BRANCH
            return null;
        }
        static string PathFor(tk2dBaseSprite source, AIActor actor)
        {
            // PATH_BRANCH
            return null;
        }
        public static string Run()
        {
            checks = 0;
            Type owner = typeof(MineFlayerVisuals);
            Check(owner.FullName == "EtgMultiplayer.MineFlayerVisuals" && owner.IsNotPublic && owner.IsAbstract && owner.IsSealed, "namespace-level internal static owner");
            Check(owner.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Length == 0, "selector gained state");
            Check(MineFlayerVisuals.FindMineFlayerCountdown(null) == null, "null actor");
            const string guid = "566ecca5f3b04945ac6ce1f26dedbf4f";
            var a = new AIActor();
            var ring = Ring(a.transform);
            a.children = new[] { ring };
            Check(MineFlayerVisuals.FindMineFlayerCountdown(a) == null && a.queries == 0, "null GUID queried hierarchy");
            a.EnemyGuid = guid.ToUpperInvariant();
            Check(MineFlayerVisuals.FindMineFlayerCountdown(a) == null && a.queries == 0, "wrong GUID queried hierarchy");
            Check(Sources(a) == null && PathFor(ring, a) == null && a.queries == 0, "other boss entered Mine Flayer branches");

            a.EnemyGuid = guid;
            a.sprite = Ring(a.transform);
            var outline = Ring(a.transform); outline.IsOutlineSprite = true;
            var shadow = Ring(a.transform); shadow.transform.name = "shadow";
            var otherCollection = Ring(a.transform); otherCollection.Collection.name = "vfx_enemy_collection";
            var noCollection = Ring(a.transform); noCollection.Collection = null;
            var nested = Ring(ring.transform);
            var another = Ring(a.transform);
            Select(a, null, "empty hierarchy");
            Select(a, null, "null sprite", (tk2dBaseSprite)null);
            Select(a, null, "actor body", a.sprite);
            Select(a, null, "outline", outline);
            Select(a, null, "non-ring child", shadow);
            Select(a, null, "non-direct descendant", nested);
            Select(a, null, "no collection", noCollection);
            Select(a, null, "wrong collection", otherCollection);
            Select(a, ring, "one authored ring among non-candidates", a.sprite, nested, ring, noCollection, outline);
            Select(a, ring, "same reference repeated", ring, outline, ring);
            Select(a, null, "distinct rings ambiguous", ring, another);
            Select(a, null, "ambiguity order-independent", another, ring);

            a.children = new[] { shadow, ring, outline };
            var list = Sources(a);
            Check(list != null && list.Count == 1 && list[0] == ring, "caller lost ring identity");
            Check(PathFor(ring, a) == "$etgm-mine-flayer/countdown/" && PathFor(shadow, a) == null, "caller path identity");
            a.children = new[] { ring, another };
            Check(Sources(a).Count == 0 && PathFor(ring, a) == null && PathFor(another, a) == null, "ambiguous ring was exported");

            a.children = new[] { shadow, ring, outline };
            for (int i = 0; i < 4096; i++) MineFlayerVisuals.FindMineFlayerCountdown(a);
            int hits = 0, queries = a.queries;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 8192; i++) if (MineFlayerVisuals.FindMineFlayerCountdown(a) == ring) hits++;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(hits == 8192 && a.queries - queries == hits, "warm query/result count");
            Check(bytes == 0L, "selector allocated beyond hierarchy query: " + bytes);
            return "PASS #2826: " + checks + " checks; 2 production caller branches; C#5/CoreCLR; selector " + bytes + " B / 8192 warm calls (preallocated query array)";
        }
    }
}
'@
$fixture = $fixture.Replace('// SOURCE_BRANCH', $list[0].Value).Replace('// PATH_BRANCH', $path[0].Value)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($selector + [Environment]::NewLine + $fixture)
[EtgMultiplayer.P3MineFlayerChecks]::Run()
