using System;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

// R8.4 (plan 11.5): the outline this mod owns for a remote body.
//
// The game's own teammate outlines are the native SpriteOutlineManager kind ("Brave/Internal/
// SinglePassOutline" via AddOutlineToSprite(.., SpriteOutlineManager.OutlineType.NORMAL)): one child
// sprite per body
// whose collection/sprite id are kept in step by the manager's own SpriteChanged handler.  This
// file uses exactly that path instead of hand-rolling a shader, but it keeps a record of what it
// created - the body, the child, the material instance - so that a ghost's outline is released
// with the ghost and never releases something another mod put there.
//
// Two budgets from the plan are measured here rather than asserted by hand: how many outline
// sprites exist per body (NORMAL = 1, so four players are 4 of the 16 the plan allows), and how
// much CPU the per-frame part costs (the outline's own maintenance runs inside the game's
// SpriteChanged handler; what runs per frame is the visibility application below).
namespace EtgMultiplayer
{
    internal sealed class PlayerOutlines
    {
        internal interface IView
        {
            bool HighlightTeammates { get; }
            void MarkCold();
            void LogOutlineError(string message);
        }

        internal long Created { get { return outlineCreated; } }
        internal int Live { get { return outlineSpritesLive; } }
        internal float[] Samples { get { return outlineCpuMs; } }
        internal int SampleCount { get { return outlinesDisplayState.outlineCpuCount; } }
        internal int Cursor { get { return outlinesDisplayState.outlineCpuCursor; } }
        internal long Frames { get { return outlinesDisplayState.outlineFrames; } }
        internal long ColdFrames { get { return outlinesDisplayState.outlineColdFrames; } }

        // A missing/unsupported child is also a cached result for this body.
        private struct OutlineBinding
        {
            public tk2dBaseSprite body, sprite;
            public Renderer renderer;
            public Material material;
            public Shader shader;
            public Color color;

            public bool Matches()
            {
                return body != null && sprite != null && sprite.IsBraveOutlineSprite
                    && sprite.transform.parent == body.transform && renderer != null && material != null
                    && renderer.sharedMaterial == material && material.shader == shader;
            }
        }

        private sealed class OutlinesDisplayState
        {
            internal readonly OutlineBinding[] remoteOutlines = new OutlineBinding[EtgMultiplayerPlugin.MaxPeers + 1];
            internal OutlineBinding localOutline;
            internal PlayerController localOutlineOwner;
            internal Color localOutlineOriginal;
            internal int localOutlineSlot, localOutlineMissingCount;
            internal bool localOutlineFlashing;
            internal long outlineReleased, outlineToggles, outlineForeignSkipped, outlineUnavailable, outlineRebinds, outlineMissingChild, outlineEeveeSkipped;
            internal int outlineCpuCount, outlineCpuCursor, outlineCpuOver;
            internal long outlineFrames, outlineCpuOverAll, outlineColdFrames;
            internal float outlineCpuWorstMs, outlineCreateWorstMs;
        }

        private readonly OutlinesDisplayState outlinesDisplayState = new OutlinesDisplayState();
        // Plan 11.5: "低亮度 slot/participant colorIndex".  The slot colours already exist for
        // ghosts; dimming them keeps a teammate's outline from reading as a game effect.
        private const float OutlineLuminance = 0.55f;
        private long outlineCreated;
        private int outlineSpritesLive;
        // CPU budget (plan 11.5: outline CPU p95 <= 0.2ms).  The ring is fixed size and the
        // accounting is allocation-free: the p95 criterion is evaluated as "fewer than 5% of the
        // sampled frames spent more than the budget", which is the same statement.
        // The plan's budget is about the *warm* path, so the ring only takes frames in which no
        // outline was built: a first material/shader build is a cold cost and is reported on its
        // own line instead of being averaged into (or hidden by) the warm samples.
        private const int OutlineCpuRing = 512;
        private readonly float[] outlineCpuMs = new float[OutlineCpuRing];

        // 原生参数：PlayerController 给每一具玩家身体加描边用的是
        // SpriteOutlineManager.AddOutlineToSprite(sprite, outlineColor, 0.1f, 0f, NORMAL)
        // （decompiled/PlayerController.cs:1344 与 2548）：第三个参数是 z 偏移，第四个是
        // _LuminanceCutoff（亮度阈值）。之前这里传的是 (0f, 0.5f)，阈值 0.5 会把身体上较亮的像素
        // 整片刷成描边颜色——远端队友看上去像换了一个模型，也就是用户报的"异常色块"；z=0 又让描边
        // 拷贝和身体处在同一深度互相覆盖。这里改用原生那一组参数，颜色仍是本槽位的颜色（原生同样按
        // 玩家给颜色，只是这个安装里玩家 prefab 自带的是黑色）。
        private const float NativeOutlineZOffset = 0.1f;
        private const float NativeOutlineLuminanceCutoff = 0f;

        private Color OutlineColorForSlot(int slot)
        {
            // 槽位色只有一个来源：`SlotColor`（P1 绿 / P2 青 / P3 黄 / P4 粉，与左上角队伍 HUD
            // 同一套），描边只是把它按 OutlineLuminance 调暗。以前这里按 `Clamp(slot - 1, 0, 2)`
            // 取 GhostColors——槽位 0（主机）会被夹到槽位 1 的颜色，在客户端上主机与 P2 的描边同色，
            // 四个角色站在一起时无法区分（2026-09-17 新判据实测：C/D 端读到重复色，A/B 端三色互异）。
            Color baseColor = EtgMultiplayerPlugin.SlotColor(slot);
            return new Color(baseColor.r * OutlineLuminance, baseColor.g * OutlineLuminance,
                baseColor.b * OutlineLuminance, 1f);
        }

        internal void RecordOutlineCpu(float ms, bool warm)
        {
            outlinesDisplayState.outlineFrames++;
            if (ms > OutlineCpuBudgetMs) outlinesDisplayState.outlineCpuOverAll++;
            if (ms > outlinesDisplayState.outlineCpuWorstMs) outlinesDisplayState.outlineCpuWorstMs = ms;
            if (!warm) { outlinesDisplayState.outlineColdFrames++; return; }
            outlineCpuMs[outlinesDisplayState.outlineCpuCursor] = ms;
            outlinesDisplayState.outlineCpuCursor = (outlinesDisplayState.outlineCpuCursor + 1) % OutlineCpuRing;
            if (outlinesDisplayState.outlineCpuCount < OutlineCpuRing) outlinesDisplayState.outlineCpuCount++;
            if (ms > OutlineCpuBudgetMs) outlinesDisplayState.outlineCpuOver++;
        }

        private const float OutlineCpuBudgetMs = 0.2f;

        // FlashOnHit holds m_isFlashing through a 0.2s cooldown, but clears
        // the actor override when it restores the outline. Neither flag alone
        // identifies the white phase: the actor flag can be set before any hit.
        private static bool LocalOutlineInHitFlash(PlayerController player)
        {
            if (!player.OverrideColorOverridden) return false;
            HealthHaver health = player.healthHaver;
            return health != null && health.m_isFlashing;
        }

        // Borrow only the native NORMAL child. Never enable the local body or
        // touch its shader, shared atlas, or Eevee's four directional outlines.
        internal void TickLocalOutline(IView view, PlayerController player, int slot, int colorId)
        {
            tk2dBaseSprite body = player != null && player.characterIdentity != PlayableCharacters.Eevee
                ? player.sprite : null;
            if (body == null || outlinesDisplayState.localOutlineOwner != player || outlinesDisplayState.localOutline.body != body)
            {
                RestoreLocalOutline(colorId);
                if (body == null) return;
                outlinesDisplayState.localOutlineOwner = player;
                outlinesDisplayState.localOutline.body = body;
                outlinesDisplayState.localOutlineMissingCount = -1;
            }
            // FlashOnHit interpolates the outline itself. Never capture white as
            // the native colour or write over an in-progress flash.
            if (LocalOutlineInHitFlash(player)) { outlinesDisplayState.localOutlineFlashing = true; return; }
            bool afterFlash = outlinesDisplayState.localOutlineFlashing;
            outlinesDisplayState.localOutlineFlashing = false;
            if (outlinesDisplayState.localOutline.sprite != null && outlinesDisplayState.localOutline.sprite.transform.parent == body.transform)
            {
                if (!outlinesDisplayState.localOutline.Matches()) return; // material replaced by another effect
                Color current = outlinesDisplayState.localOutline.material.GetColor(colorId);
                if (current == outlinesDisplayState.localOutline.color && slot == outlinesDisplayState.localOutlineSlot) return;
                if (current != outlinesDisplayState.localOutline.color && !(afterFlash && current == outlinesDisplayState.localOutlineOriginal)) return;
            }
            else
            {
                int children = body.transform.childCount;
                if (ReferenceEquals(outlinesDisplayState.localOutline.sprite, null) && outlinesDisplayState.localOutlineMissingCount == children) return;
                outlinesDisplayState.localOutline = default(OutlineBinding);
                outlinesDisplayState.localOutline.body = body;
                outlinesDisplayState.localOutlineMissingCount = children;
                Transform node = body.transform.Find("BraveOutlineSprite");
                if (node == null) return;
                tk2dBaseSprite child = node.GetComponent<tk2dBaseSprite>();
                if (child == null || !child.IsOutlineSprite || !child.IsBraveOutlineSprite) return;
                Renderer renderer = child.renderer;
                Material material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null || material.shader == null || material.shader.name != "Brave/Internal/SinglePassOutline"
                    || !material.HasProperty(colorId)) return;
                Color original = material.GetColor(colorId);
                if (original != player.outlineColor) return;
                outlinesDisplayState.localOutline.sprite = child;
                outlinesDisplayState.localOutline.renderer = renderer;
                outlinesDisplayState.localOutline.material = material;
                outlinesDisplayState.localOutline.shader = material.shader;
                outlinesDisplayState.localOutlineOriginal = original;
                view.MarkCold();
            }
            outlinesDisplayState.localOutlineSlot = slot;
            outlinesDisplayState.localOutline.color = OutlineColorForSlot(slot);
            outlinesDisplayState.localOutline.material.SetColor(colorId, outlinesDisplayState.localOutline.color);
            // EndFlashOnHit may replay sourceColors even after the white phase.
            if (player.healthHaver != null)
                player.healthHaver.UpdateCachedOutlineColor(outlinesDisplayState.localOutline.material, outlinesDisplayState.localOutline.color);
        }

        internal void RestoreLocalOutline(int colorId)
        {
            if (ReferenceEquals(outlinesDisplayState.localOutlineOwner, null)) return;
            if (outlinesDisplayState.localOutline.Matches())
            {
                bool flashing = outlinesDisplayState.localOutlineOwner != null && LocalOutlineInHitFlash(outlinesDisplayState.localOutlineOwner);
                if (flashing || outlinesDisplayState.localOutline.material.GetColor(colorId) == outlinesDisplayState.localOutline.color)
                {
                    if (outlinesDisplayState.localOutlineOwner != null && outlinesDisplayState.localOutlineOwner.healthHaver != null)
                        outlinesDisplayState.localOutlineOwner.healthHaver.UpdateCachedOutlineColor(outlinesDisplayState.localOutline.material, outlinesDisplayState.localOutlineOriginal);
                    if (!flashing) outlinesDisplayState.localOutline.material.SetColor(colorId, outlinesDisplayState.localOutlineOriginal);
                }
            }
            outlinesDisplayState.localOutlineOwner = null;
            outlinesDisplayState.localOutline = default(OutlineBinding);
            outlinesDisplayState.localOutlineFlashing = false;
        }

        internal void EnsureRemoteOutline(IView view, int slot, tk2dBaseSprite body, byte character)
        {
            OutlineBinding old = outlinesDisplayState.remoteOutlines[slot];
            if (!ReferenceEquals(old.body, null))
            {
                if (old.body == body)
                {
                    // Actual null: cold creation skipped or unavailable. Unity fake
                    // null: a previously bound child was destroyed and can be rebuilt.
                    if (ReferenceEquals(old.sprite, null) || old.sprite != null) return;
                    outlinesDisplayState.outlineMissingChild++;
                }
                else outlinesDisplayState.outlineRebinds++;
                ReleaseRemoteOutline(slot, "body-rebuilt", false);
            }
            if (body == null || !view.HighlightTeammates) return;
            outlinesDisplayState.remoteOutlines[slot].body = body;
            if (character == (byte)PlayableCharacters.Eevee) { outlinesDisplayState.outlineEeveeSkipped++; return; }
            // Native Add removes any existing outline first. Do not take one over.
            if (FindOutlineChild(body) != null) { outlinesDisplayState.outlineForeignSkipped++; return; }
            view.MarkCold();
            long start = Stopwatch.GetTimestamp();
            try
            {
                Color color = OutlineColorForSlot(slot);
                SpriteOutlineManager.AddOutlineToSprite(body, color, NativeOutlineZOffset,
                    NativeOutlineLuminanceCutoff, SpriteOutlineManager.OutlineType.NORMAL);
                tk2dBaseSprite child = FindOutlineChild(body);
                if (child == null || !child.IsBraveOutlineSprite) { outlinesDisplayState.outlineUnavailable++; return; }
                Renderer renderer = child.renderer;
                Material material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null) { outlinesDisplayState.outlineUnavailable++; return; }
                outlinesDisplayState.remoteOutlines[slot].sprite = child;
                outlinesDisplayState.remoteOutlines[slot].renderer = renderer;
                outlinesDisplayState.remoteOutlines[slot].material = material;
                outlinesDisplayState.remoteOutlines[slot].shader = material.shader;
                outlineCreated++;
                outlineSpritesLive++;
            }
            catch (Exception e)
            {
                outlinesDisplayState.outlineUnavailable++;
                view.LogOutlineError("outline for slot " + slot + " failed: " + e.Message);
            }
            float elapsed = (float)((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            if (elapsed > outlinesDisplayState.outlineCreateWorstMs) outlinesDisplayState.outlineCreateWorstMs = elapsed;
        }

        private static tk2dBaseSprite FindOutlineChild(tk2dBaseSprite body)
        {
            Transform t = body.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                tk2dBaseSprite child = t.GetChild(i).GetComponent<tk2dBaseSprite>();
                if (child != null && child.IsOutlineSprite) return child;
            }
            return null;
        }

        internal void SetRemoteOutlineVisible(int slot, bool value)
        {
            OutlineBinding binding = outlinesDisplayState.remoteOutlines[slot];
            if (!binding.Matches() || binding.renderer.enabled == value) return;
            binding.renderer.enabled = value;
            outlinesDisplayState.outlineToggles++;
        }

        internal void ReleaseRemoteOutline(int slot, string reason, bool count)
        {
            // Orphan cleanup can pass a ghost key after its slot mapping was lost.
            if ((uint)slot >= (uint)outlinesDisplayState.remoteOutlines.Length) return;
            OutlineBinding binding = outlinesDisplayState.remoteOutlines[slot];
            outlinesDisplayState.remoteOutlines[slot] = default(OutlineBinding);
            if (ReferenceEquals(binding.sprite, null)) return;
            outlineSpritesLive--;
            if (!binding.Matches()) { outlinesDisplayState.outlineForeignSkipped++; return; }
            // Native RemoveOutlineFromSprite destroys *all* Brave children. Undo
            // our own subscription and child only, including after an external add.
            binding.body.SpriteChanged -= SpriteOutlineManager.HandleSpriteChanged;
            binding.body.DetachRenderer(binding.sprite);
            binding.sprite.transform.parent = null;
            UnityEngine.Object.Destroy(binding.sprite.gameObject);
            UnityEngine.Object.Destroy(binding.material);
            if (count) outlinesDisplayState.outlineReleased++;
        }

        internal string DescribeOutlines()
        {
            int over = 0;
            int sampled = outlinesDisplayState.outlineCpuCount == 0 ? 1 : outlinesDisplayState.outlineCpuCount;
            for (int i = 0; i < outlinesDisplayState.outlineCpuCount; i++)
                if (outlineCpuMs[i] > OutlineCpuBudgetMs) over++;
            // p95 <= budget  <=>  under 5% of the warm samples are over the budget.  The cold
            // builds and the cumulative count are printed beside it so a spike is visible rather
            // than smoothed away.
            bool budgetOk = outlinesDisplayState.outlineCpuCount == 0 || (over * 20 <= sampled);
            bool allOk = outlinesDisplayState.outlineFrames == 0 || (outlinesDisplayState.outlineCpuOverAll * 20 <= outlinesDisplayState.outlineFrames);
            return "outlines=live" + outlineSpritesLive + ":made" + outlineCreated + ":rel" + outlinesDisplayState.outlineReleased
                + ":tog" + outlinesDisplayState.outlineToggles + ":re" + outlinesDisplayState.outlineRebinds + ":na" + outlinesDisplayState.outlineUnavailable
                + ":foreign" + outlinesDisplayState.outlineForeignSkipped + ":miss" + outlinesDisplayState.outlineMissingChild
                + ":eevee" + outlinesDisplayState.outlineEeveeSkipped
                + " cpu=warm" + outlinesDisplayState.outlineCpuCount + ":" + outlinesDisplayState.outlineFrames + ":over" + over
                + (budgetOk ? "<=p95budget" : ">p95budget")
                + ":overAll" + outlinesDisplayState.outlineCpuOverAll + (allOk ? "<=5pct" : ">5pct")
                + ":cold" + outlinesDisplayState.outlineColdFrames + ":cworst" + outlinesDisplayState.outlineCreateWorstMs.ToString("F3", CultureInfo.InvariantCulture)
                + ":worst" + outlinesDisplayState.outlineCpuWorstMs.ToString("F3", CultureInfo.InvariantCulture);
        }
    }
}
