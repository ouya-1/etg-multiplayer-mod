using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public bool activeInHierarchy;
        public tk2dSpriteAnimator Animator = new tk2dSpriteAnimator();
        public void SetActive(bool active) { activeInHierarchy = active; }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        { return Animator as T; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
    }
}
public class tk2dSpriteAnimationClip { public float BaseClipLength = 0.5f; }
public class tk2dSpriteAnimation
{
    public tk2dSpriteAnimationClip GetClipByName(string name) { return new tk2dSpriteAnimationClip(); }
}
public class tk2dSpriteAnimator
{
    public readonly tk2dSpriteAnimation Library = new tk2dSpriteAnimation();
    public readonly List<string> Plays = new List<string>();
    public bool Playing;
    public string Current;
    public void Play(string name) { Plays.Add(name); Current = name; Playing = true; }
    public bool IsPlaying(string name) { return Playing && Current == name; }
    public void Complete() { Playing = false; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool identityCurrent = true;
        private int retired;
        private bool ReloadSceneIdentityCurrent(RemoteReloadSceneEntry entry) { return identityCurrent; }
        private void RetireRemoteReloadSceneEntry(int slot, RemoteReloadSceneEntry entry)
        {
            entry.holder.SetActive(false);
            entry.holder = null;
            retired++;
        }
        private static int checks, failures;
        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static RemoteReloadSceneEntry Entry(string intro, string idle)
        {
            return new RemoteReloadSceneEntry { slot = 1, holder = new GameObject(), introClip = intro, idleClip = idle };
        }
        private static void PlaybackCompletion()
        {
            foreach (string kind in new string[] { "shield", "amp" })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                RemoteReloadSceneEntry entry = Entry(kind + "_intro", kind + "_idle");
                entry.shield = kind == "shield";
                tk2dSpriteAnimator animator = entry.holder.Animator;
                Time.unscaledTime = 0f;
                IEnumerator routine = plugin.DriveRemoteReloadScenePlaced(entry);
                Check(kind + " defers activation by one frame", routine.MoveNext()
                    && !entry.holder.activeInHierarchy && animator.Plays.Count == 0);
                Check(kind + " starts the actual intro", routine.MoveNext()
                    && entry.holder.activeInHierarchy && animator.IsPlaying(entry.introClip));
                Time.unscaledTime = 120f;
                routine.MoveNext();
                Check(kind + " paused animation is not cut short by wall time",
                    animator.Plays.Count == 1 && animator.IsPlaying(entry.introClip));
                for (int frame = 0; frame < 10; frame++)
                {
                    Time.unscaledTime += 1f;
                    routine.MoveNext();
                }
                Check(kind + " slow animation remains the source of completion",
                    animator.Plays.Count == 1 && animator.IsPlaying(entry.introClip));
                animator.Complete();
                routine.MoveNext();
                Check(kind + " completion starts idle once", animator.Plays.Count == 2
                    && animator.IsPlaying(entry.idleClip));
                routine.MoveNext();
                Check(kind + " idle is not restarted every frame", animator.Plays.Count == 2);
            }
        }
        private static void ImmediateCompletion()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            RemoteReloadSceneEntry entry = Entry("intro", "idle");
            IEnumerator routine = plugin.DriveRemoteReloadScenePlaced(entry);
            Time.unscaledTime = 0f;
            routine.MoveNext();
            routine.MoveNext();
            entry.holder.Animator.Complete();
            routine.MoveNext();
            Check("completion does not wait for an estimated wall deadline",
                entry.holder.Animator.Plays.Count == 2 && entry.holder.Animator.IsPlaying("idle"));
        }
        private static void MissingClipsAndRetirement()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            RemoteReloadSceneEntry entry = Entry(null, "idle");
            IEnumerator routine = plugin.DriveRemoteReloadScenePlaced(entry);
            routine.MoveNext();
            routine.MoveNext();
            routine.MoveNext();
            Check("no intro starts idle directly", entry.holder.Animator.Plays.Count == 1
                && entry.holder.Animator.IsPlaying("idle"));
            plugin = new EtgMultiplayerPlugin();
            entry = Entry("intro", null);
            routine = plugin.DriveRemoteReloadScenePlaced(entry);
            routine.MoveNext();
            routine.MoveNext();
            entry.holder.Animator.Complete();
            routine.MoveNext();
            Check("no idle does not invent another clip", entry.holder.Animator.Plays.Count == 1);
            plugin = new EtgMultiplayerPlugin();
            entry = Entry("intro", "idle");
            tk2dSpriteAnimator animator = entry.holder.Animator;
            routine = plugin.DriveRemoteReloadScenePlaced(entry);
            routine.MoveNext();
            routine.MoveNext();
            plugin.identityCurrent = false;
            Check("identity retirement during intro ends the iterator", !routine.MoveNext()
                && entry.holder == null && plugin.retired == 1 && animator.Plays.Count == 1);
            Check("retired iterator cannot restart idle", !routine.MoveNext() && plugin.retired == 1);
            plugin = new EtgMultiplayerPlugin();
            entry = Entry("intro", "idle");
            animator = entry.holder.Animator;
            routine = plugin.DriveRemoteReloadScenePlaced(entry);
            routine.MoveNext();
            plugin.identityCurrent = false;
            Check("invalidation during staging does not activate the clone", !routine.MoveNext()
                && entry.holder == null && animator.Plays.Count == 0);
        }
        public static int RunReloadSceneIntroTests()
        {
            try
            {
                PlaybackCompletion();
                ImmediateCompletion();
                MissingClipsAndRetirement();
            }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
            Console.WriteLine("CHECKS=" + checks + " FAILURES=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class ReloadSceneIntroTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunReloadSceneIntroTests(); }
}
