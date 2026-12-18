using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    using GhostCorpseState = EtgMultiplayerPlugin.GhostCorpseState;
    using GhostCorpseView = EtgMultiplayerPlugin.GhostCorpseView;

    internal static class GhostCorpsePresentation
    {
        internal static void Tick(GhostCorpseState state, EtgMultiplayerPlugin host, bool ready)
        {
            if (!ready)
            {
                ClearGhostCorpses(state);
                return;
            }
            state.scratchGhostCorpseLive.Clear();
            host.CollectGhostCorpseInputs();
            if (state.ghostCorpseViews.Count == state.scratchGhostCorpseLive.Count) return;

            state.scratchGhostCorpseStale.Clear();
            foreach (KeyValuePair<int, GhostCorpseView> pair in state.ghostCorpseViews)
                if (!state.scratchGhostCorpseLive.Contains(pair.Key)) state.scratchGhostCorpseStale.Add(pair.Key);
            for (int i = 0; i < state.scratchGhostCorpseStale.Count; i++)
                ReleaseGhostCorpse(state, state.scratchGhostCorpseStale[i]);
        }

        internal static void MarkLive(GhostCorpseState state, int slot)
        {
            if (!state.scratchGhostCorpseLive.Contains(slot)) state.scratchGhostCorpseLive.Add(slot);
        }

        internal static GhostCorpseView EnsureGhostCorpse(GhostCorpseState state, int slot, Guid identity, int deaths, int floor,
            tk2dBaseSprite body, Vector3 bodyRootPosition, tk2dSpriteAnimation library,
            string clipName, Vector2 anchor, Vector2 hitboxOffset)
        {
            tk2dSpriteAnimationClip clip = library != null ? library.GetClipByName(clipName) : null;
            tk2dSpriteAnimationFrame frame = clip != null && clip.frames != null && clip.frames.Length > 0
                ? clip.frames[clip.frames.Length - 1] : null;
            GhostCorpseView view;
            if (state.ghostCorpseViews.TryGetValue(slot, out view) && view.corpse != null
                && view.identity == identity && view.deaths == deaths && view.floor == floor
                && (view.anchor - anchor).sqrMagnitude <= 0.01f)
            {
                if (!view.hasDeathFrame && frame != null && frame.spriteCollection != null)
                {
                    view.sprite.SetSprite(frame.spriteCollection, frame.spriteId);
                    view.hasDeathFrame = true;
                }
                return view;
            }
            ReleaseGhostCorpse(state, slot);
            if (body == null) return null;

            view = EtgMultiplayerPlugin.CreateGhostCorpseNative(slot, identity, deaths, floor, body,
                bodyRootPosition, frame, anchor, hitboxOffset);
            if (view != null) state.ghostCorpseViews[slot] = view;
            return view;
        }

        internal static void ReleaseGhostCorpse(GhostCorpseState state, int slot)
        {
            GhostCorpseView view;
            if (!state.ghostCorpseViews.TryGetValue(slot, out view)) return;
            state.ghostCorpseViews.Remove(slot);
            EtgMultiplayerPlugin.RetireGhostCorpseNative(view);
        }

        internal static void ClearGhostCorpses(GhostCorpseState state)
        {
            state.scratchGhostCorpseStale.Clear();
            foreach (KeyValuePair<int, GhostCorpseView> kv in state.ghostCorpseViews)
                state.scratchGhostCorpseStale.Add(kv.Key);
            for (int i = 0; i < state.scratchGhostCorpseStale.Count; i++)
                ReleaseGhostCorpse(state, state.scratchGhostCorpseStale[i]);
        }
    }
}
