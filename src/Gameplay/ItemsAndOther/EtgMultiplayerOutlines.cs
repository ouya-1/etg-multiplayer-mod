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
    public partial class EtgMultiplayerPlugin
    {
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

        private readonly OutlineBinding[] remoteOutlines = new OutlineBinding[MaxPeers + 1];
        private OutlineBinding localOutline;
        private PlayerController localOutlineOwner;
        private Color localOutlineOriginal;
        private int localOutlineSlot, localOutlineMissingCount;
        private bool localOutlineFlashing;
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
        private void TickLocalOutline()
        {
            bool client = IsClient;
            PlayerController player = cfgHighlightSelf != null && cfgHighlightSelf.Value
                && (client ? mySlot > 0 && link == LinkState.Connected : hosting)
                && GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            tk2dBaseSprite body = player != null && player.characterIdentity != PlayableCharacters.Eevee
                ? player.sprite : null;
            if (body == null || localOutlineOwner != player || localOutline.body != body)
            {
                RestoreLocalOutline();
                if (body == null) return;
                localOutlineOwner = player;
                localOutline.body = body;
                localOutlineMissingCount = -1;
            }
            // FlashOnHit interpolates the outline itself. Never capture white as
            // the native colour or write over an in-progress flash.
            if (LocalOutlineInHitFlash(player)) { localOutlineFlashing = true; return; }
            bool afterFlash = localOutlineFlashing;
            localOutlineFlashing = false;
            int slot = client ? mySlot : 0;
            if (localOutline.sprite != null && localOutline.sprite.transform.parent == body.transform)
            {
                if (!localOutline.Matches()) return; // material replaced by another effect
                Color current = localOutline.material.GetColor(RemoteOverrideColorId);
                if (current == localOutline.color && slot == localOutlineSlot) return;
                if (current != localOutline.color && !(afterFlash && current == localOutlineOriginal)) return;
            }
            else
            {
                int children = body.transform.childCount;
                if (ReferenceEquals(localOutline.sprite, null) && localOutlineMissingCount == children) return;
                localOutline = default(OutlineBinding);
                localOutline.body = body;
                localOutlineMissingCount = children;
                Transform node = body.transform.Find("BraveOutlineSprite");
                if (node == null) return;
                tk2dBaseSprite child = node.GetComponent<tk2dBaseSprite>();
                if (child == null || !child.IsOutlineSprite || !child.IsBraveOutlineSprite) return;
                Renderer renderer = child.renderer;
                Material material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null || material.shader == null || material.shader.name != "Brave/Internal/SinglePassOutline"
                    || !material.HasProperty(RemoteOverrideColorId)) return;
                Color original = material.GetColor(RemoteOverrideColorId);
                if (original != player.outlineColor) return;
                localOutline.sprite = child;
                localOutline.renderer = renderer;
                localOutline.material = material;
                localOutline.shader = material.shader;
                localOutlineOriginal = original;
                outlineCreatedThisFrame = true;
            }
            localOutlineSlot = slot;
            localOutline.color = OutlineColorForSlot(slot);
            localOutline.material.SetColor(RemoteOverrideColorId, localOutline.color);
            // EndFlashOnHit may replay sourceColors even after the white phase.
            if (player.healthHaver != null)
                player.healthHaver.UpdateCachedOutlineColor(localOutline.material, localOutline.color);
        }

        private void RestoreLocalOutline()
        {
            if (ReferenceEquals(localOutlineOwner, null)) return;
            if (localOutline.Matches())
            {
                bool flashing = localOutlineOwner != null && LocalOutlineInHitFlash(localOutlineOwner);
                if (flashing || localOutline.material.GetColor(RemoteOverrideColorId) == localOutline.color)
                {
                    if (localOutlineOwner != null && localOutlineOwner.healthHaver != null)
                        localOutlineOwner.healthHaver.UpdateCachedOutlineColor(localOutline.material, localOutlineOriginal);
                    if (!flashing) localOutline.material.SetColor(RemoteOverrideColorId, localOutlineOriginal);
                }
            }
            localOutlineOwner = null;
            localOutline = default(OutlineBinding);
            localOutlineFlashing = false;
        }

        private bool HighlightTeammates
        {
            get { return cfgHighlightTeammates == null || cfgHighlightTeammates.Value; }
        }

        private void EnsureRemoteOutline(int slot, tk2dBaseSprite body, byte character)
        {
            OutlineBinding old = remoteOutlines[slot];
            if (!ReferenceEquals(old.body, null))
            {
                if (old.body == body)
                {
                    // Actual null: cold creation skipped or unavailable. Unity fake
                    // null: a previously bound child was destroyed and can be rebuilt.
                    if (ReferenceEquals(old.sprite, null) || old.sprite != null) return;
                    outlineMissingChild++;
                }
                else outlineRebinds++;
                ReleaseRemoteOutline(slot, "body-rebuilt", false);
            }
            if (body == null || !HighlightTeammates) return;
            remoteOutlines[slot].body = body;
            if (character == (byte)PlayableCharacters.Eevee) { outlineEeveeSkipped++; return; }
            // Native Add removes any existing outline first. Do not take one over.
            if (FindOutlineChild(body) != null) { outlineForeignSkipped++; return; }
            outlineCreatedThisFrame = true;
            long start = Stopwatch.GetTimestamp();
            try
            {
                Color color = OutlineColorForSlot(slot);
                SpriteOutlineManager.AddOutlineToSprite(body, color, NativeOutlineZOffset,
                    NativeOutlineLuminanceCutoff, SpriteOutlineManager.OutlineType.NORMAL);
                tk2dBaseSprite child = FindOutlineChild(body);
                if (child == null || !child.IsBraveOutlineSprite) { outlineUnavailable++; return; }
                Renderer renderer = child.renderer;
                Material material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null) { outlineUnavailable++; return; }
                remoteOutlines[slot].sprite = child;
                remoteOutlines[slot].renderer = renderer;
                remoteOutlines[slot].material = material;
                remoteOutlines[slot].shader = material.shader;
                outlineCreated++;
                outlineSpritesLive++;
            }
            catch (Exception e)
            {
                outlineUnavailable++;
                LogBoth("outline for slot " + slot + " failed: " + e.Message);
            }
            float elapsed = (float)((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            if (elapsed > outlineCreateWorstMs) outlineCreateWorstMs = elapsed;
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
            OutlineBinding binding = remoteOutlines[slot];
            if (!binding.Matches() || binding.renderer.enabled == value) return;
            binding.renderer.enabled = value;
            outlineToggles++;
        }

        private void ReleaseRemoteOutline(int slot, string reason, bool count)
        {
            // Orphan cleanup can pass a ghost key after its slot mapping was lost.
            if ((uint)slot >= (uint)remoteOutlines.Length) return;
            OutlineBinding binding = remoteOutlines[slot];
            remoteOutlines[slot] = default(OutlineBinding);
            if (ReferenceEquals(binding.sprite, null)) return;
            outlineSpritesLive--;
            if (!binding.Matches()) { outlineForeignSkipped++; return; }
            // Native RemoveOutlineFromSprite destroys *all* Brave children. Undo
            // our own subscription and child only, including after an external add.
            binding.body.SpriteChanged -= SpriteOutlineManager.HandleSpriteChanged;
            binding.body.DetachRenderer(binding.sprite);
            binding.sprite.transform.parent = null;
            UnityEngine.Object.Destroy(binding.sprite.gameObject);
            UnityEngine.Object.Destroy(binding.material);
            if (count) outlineReleased++;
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
