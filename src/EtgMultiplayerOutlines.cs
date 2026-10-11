using System;
using System.Collections.Generic;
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
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RemoteOutline
        {
            public tk2dBaseSprite body;
            public tk2dBaseSprite sprite;
            public Material material;      // the instance this mod created for this body
            public Color color;
            public bool visible = true;
            public long created;
        }

        private readonly Dictionary<int, RemoteOutline> remoteOutlines =
            new Dictionary<int, RemoteOutline>();
        private readonly List<int> scratchOutlineSlots = new List<int>();
        // Plan 11.5: "低亮度 slot/participant colorIndex".  The slot colours already exist for
        // ghosts; dimming them keeps a teammate's outline from reading as a game effect.
        private const float OutlineLuminance = 0.55f;
        private long outlineCreated, outlineReleased, outlineToggles, outlineForeignSkipped,
            outlineUnavailable, outlineRebinds, outlineMissingChild, outlineEeveeSkipped;
        private int outlineSpritesLive;
        // CPU budget (plan 11.5: outline CPU p95 <= 0.2ms).  The ring is fixed size and the
        // accounting is allocation-free: the p95 criterion is evaluated as "fewer than 5% of the
        // sampled frames spent more than the budget", which is the same statement.
        // The plan's budget is about the *warm* path, so the ring only takes frames in which no
        // outline was built: a first material/shader build is a cold cost and is reported on its
        // own line instead of being averaged into (or hidden by) the warm samples.
        private const int OutlineCpuRing = 512;
        private readonly float[] outlineCpuMs = new float[OutlineCpuRing];
        private int outlineCpuCount, outlineCpuCursor, outlineCpuOver;
        private long outlineFrames, outlineCpuOverAll, outlineColdFrames;
        private float outlineCpuWorstMs, outlineCreateWorstMs;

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
            Color baseColor = SlotColor(slot);
            return new Color(baseColor.r * OutlineLuminance, baseColor.g * OutlineLuminance,
                baseColor.b * OutlineLuminance, 1f);
        }

        private void RecordOutlineCpu(float ms, bool warm)
        {
            outlineFrames++;
            if (ms > OutlineCpuBudgetMs) outlineCpuOverAll++;
            if (ms > outlineCpuWorstMs) outlineCpuWorstMs = ms;
            if (!warm) { outlineColdFrames++; return; }
            outlineCpuMs[outlineCpuCursor] = ms;
            outlineCpuCursor = (outlineCpuCursor + 1) % OutlineCpuRing;
            if (outlineCpuCount < OutlineCpuRing) outlineCpuCount++;
            if (ms > OutlineCpuBudgetMs) outlineCpuOver++;
        }

        private const float OutlineCpuBudgetMs = 0.2f;

        // Called from the ghost drive the frame a body exists (and again if the body was rebuilt).
        // Idempotent: the manager is asked to add an outline only when this body does not have one
        // of ours yet, so nothing is removed and re-added per frame.
        private void EnsureRemoteOutline(int slot, tk2dBaseSprite body)
        {
            if (body == null) return;
            RemoteOutline existing;
            if (remoteOutlines.TryGetValue(slot, out existing))
            {
                if (existing.body == body && existing.sprite != null && existing.material != null) return;
                // A rebuilt body (identity change, character switch): the old outline belongs to
                // the old body and has to go with it before a new one is made.
                if (existing.body != body) outlineRebinds++;
                ReleaseRemoteOutline(slot, "body-rebuilt", false);
            }
            RemoteOutline binding = new RemoteOutline();
            binding.body = body;
            binding.color = OutlineColorForSlot(slot);
            binding.created = (long)(Time.unscaledTime * 1000f);
            try
            {
                // The native call adds the child, subscribes the manager's SpriteChanged handler
                // and builds the material instance this mod then owns.
                GhostCostume costume;
                if (ghostCostumes.TryGetValue(slot, out costume)
                    && costume.character == (byte)PlayableCharacters.Eevee)
                {
                    // 原生对 Eevee 用的是 OutlineType.EEVEE，它要求身体的父对象上有
                    // CharacterAnimationRandomizer；幽灵体是剥掉逻辑的 prefab，没有这个组件。如实
                    // 跳过并计数，而不是照着 NORMAL 画一条原生不会画的描边。
                    outlineEeveeSkipped++;
                    return;
                }
                long createStart = Stopwatch.GetTimestamp();
                SpriteOutlineManager.AddOutlineToSprite(body, binding.color, NativeOutlineZOffset,
                    NativeOutlineLuminanceCutoff, SpriteOutlineManager.OutlineType.NORMAL);
                float createMs = (float)((Stopwatch.GetTimestamp() - createStart) * 1000.0 / Stopwatch.Frequency);
                if (createMs > outlineCreateWorstMs) outlineCreateWorstMs = createMs;
                tk2dBaseSprite child = FindOutlineChild(body);
                if (child == null)
                {
                    // DISABLE_OUTLINES in the debug settings makes the native call a no-op; a
                    // missing child is reported instead of leaving a binding that pretends to work.
                    outlineUnavailable++;
                    return;
                }
                binding.sprite = child;
                Renderer renderer = child.renderer;
                binding.material = (renderer != null) ? renderer.sharedMaterial : null;
                binding.visible = (renderer != null) ? renderer.enabled : true;
                remoteOutlines[slot] = binding;
                outlineCreated++;
                outlineCreatedThisFrame = true;
                CountOutlineSprites();
            }
            catch (Exception e)
            {
                outlineUnavailable++;
                LogBoth("outline for slot " + slot + " failed: " + e.Message);
            }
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

        private void SetRemoteOutlineVisible(int slot, bool value)
        {
            RemoteOutline binding;
            if (!remoteOutlines.TryGetValue(slot, out binding)) return;
            if (binding.body == null || binding.sprite == null)
            {
                outlineMissingChild++;
                remoteOutlines.Remove(slot);
                return;
            }
            if (binding.visible == value) return;
            try
            {
                // The native toggle, not a bare renderer write: it covers the outline children of
                // everything attached to the body, which is what the game itself does when it
                // hides a player.
                SpriteOutlineManager.ToggleOutlineRenderers(binding.body, value);
            }
            catch (Exception) { }
            binding.visible = value;
            outlineToggles++;
        }

        private void ReleaseRemoteOutline(int slot, string reason, bool count)
        {
            RemoteOutline binding;
            if (!remoteOutlines.TryGetValue(slot, out binding)) return;
            remoteOutlines.Remove(slot);
            try
            {
                Renderer renderer = binding.sprite != null ? binding.sprite.renderer : null;
                bool ours = renderer != null && binding.material != null
                    && renderer.sharedMaterial == binding.material;
                if (binding.sprite != null && ours)
                {
                    // Only what this mod made is removed: the child is destroyed by the native call
                    // and the material instance (created by AddOutlineToSprite for this body) is
                    // destroyed with it, so nothing shared is touched and nothing leaks.
                    SpriteOutlineManager.RemoveOutlineFromSprite(binding.body, false);
                    if (binding.material != null) UnityEngine.Object.Destroy(binding.material);
                    if (count) outlineReleased++;
                }
                else if (binding.sprite != null)
                {
                    // Someone else owns the outline on this body now: leave it alone.
                    outlineForeignSkipped++;
                }
            }
            catch (Exception) { }
            if (binding.sprite != null) binding.sprite = null;
            binding.material = null;
            CountOutlineSprites();
        }

        private void CountOutlineSprites()
        {
            int total = 0;
            foreach (KeyValuePair<int, RemoteOutline> kv in remoteOutlines)
                if (kv.Value.sprite != null) total++;
            outlineSpritesLive = total;
        }

        private string DescribeOutlines()
        {
            int over = 0;
            int sampled = outlineCpuCount == 0 ? 1 : outlineCpuCount;
            for (int i = 0; i < outlineCpuCount; i++)
                if (outlineCpuMs[i] > OutlineCpuBudgetMs) over++;
            // p95 <= budget  <=>  under 5% of the warm samples are over the budget.  The cold
            // builds and the cumulative count are printed beside it so a spike is visible rather
            // than smoothed away.
            bool budgetOk = outlineCpuCount == 0 || (over * 20 <= sampled);
            bool allOk = outlineFrames == 0 || (outlineCpuOverAll * 20 <= outlineFrames);
            return "outlines=live" + outlineSpritesLive + ":made" + outlineCreated + ":rel" + outlineReleased
                + ":tog" + outlineToggles + ":re" + outlineRebinds + ":na" + outlineUnavailable
                + ":foreign" + outlineForeignSkipped + ":miss" + outlineMissingChild
                + ":eevee" + outlineEeveeSkipped
                + " cpu=warm" + outlineCpuCount + ":" + outlineFrames + ":over" + over
                + (budgetOk ? "<=p95budget" : ">p95budget")
                + ":overAll" + outlineCpuOverAll + (allOk ? "<=5pct" : ">5pct")
                + ":cold" + outlineColdFrames + ":cworst" + outlineCreateWorstMs.ToString("F3", CultureInfo.InvariantCulture)
                + ":worst" + outlineCpuWorstMs.ToString("F3", CultureInfo.InvariantCulture);
        }
    }
}
