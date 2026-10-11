using System;
using UnityEngine;

namespace UnityEngine
{
    public sealed class Material { }
    public sealed class Renderer { public bool enabled; }
}
public class tk2dBaseSprite
{
    public bool IsOutlineSprite;
    public readonly Renderer renderer = new Renderer();
    public tk2dBaseSprite[] children = new tk2dBaseSprite[0];
    public int scans;
    public bool includedInactive;
    public T[] GetComponentsInChildren<T>(bool inactive)
    {
        scans++; includedInactive = inactive;
        return (T[])(object)children.Clone();
    }
}
public sealed class tk2dSprite : tk2dBaseSprite { }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static void Check(bool value, string message)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + message);
        }
        public static int Main()
        {
            try
            {
                tk2dBaseSprite outline = new tk2dBaseSprite { IsOutlineSprite = true };
                tk2dBaseSprite nested = new tk2dBaseSprite { IsOutlineSprite = true };
                tk2dBaseSprite ordinary = new tk2dBaseSprite();
                tk2dSprite source = new tk2dSprite();
                tk2dBaseSprite nativeOutline = new tk2dBaseSprite { IsOutlineSprite = true };
                BossChildView part = new BossChildView { source = source,
                    outlines = new[] { new tk2dSprite { IsOutlineSprite = true } },
                    sprite = new tk2dSprite { children = new[] { outline, ordinary, nested, null } } };
                source.children = new[] { nativeOutline };
                SetBossChildOutlineVisibility(part, true);
                Check(outline.renderer.enabled && nested.renderer.enabled, "all owned outlines shown");
                Check(!ordinary.renderer.enabled && !nativeOutline.renderer.enabled, "nonoutline and native source unchanged");
                Check(part.sprite.includedInactive, "inactive outlines included");
                for (int frame = 0; frame < 600; frame++)
                {
                    SetBossChildOutlineVisibility(part, frame % 2 == 0);
                    Check(outline.renderer.enabled == (frame % 2 == 0), "visibility every frame");
                }
                Check(part.sprite.scans == 1, "one hierarchy scan per view");
                Check(source.scans == 0, "never scans gameplay source");
                // Removed Unity objects compare null. Clearing the corresponding slot models that case.
                part.replicaOutlineChildren[0] = null;
                SetBossChildOutlineVisibility(part, false);
                Check(!nested.renderer.enabled, "destroyed cached outline tolerated");
                tk2dBaseSprite replacement = new tk2dBaseSprite { IsOutlineSprite = true };
                part.sprite = new tk2dSprite { children = new[] { replacement } };
                SetBossChildOutlineVisibility(part, true);
                Check(replacement.renderer.enabled && part.sprite.scans == 1, "view replacement refreshes cache");
                Check(!nested.renderer.enabled, "replacement leaves old view unchanged");
                part.sprite = new tk2dSprite();
                for (int frame = 0; frame < 600; frame++) SetBossChildOutlineVisibility(part, true);
                Check(part.sprite.scans == 1, "empty view does not rescan");
                Console.WriteLine("BOSS-CHILD-OUTLINE PASS checks=" + checks + " nativeUnityExecution=False");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
