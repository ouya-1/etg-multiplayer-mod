using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DeathSummaryHookAvailabilityCore
    {
        private bool deathSummaryLifecycleHooked;

        internal bool Available { get { return deathSummaryLifecycleHooked; } }

        internal void BeginInstallation() { deathSummaryLifecycleHooked = false; }

        internal void FinishInstallation(MethodInfo right, MethodInfo left, MethodInfo initialize)
        {
            deathSummaryLifecycleHooked = right != null && left != null && initialize != null;
        }

        internal void PageRegistrationFailed() { deathSummaryLifecycleHooked = false; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly EtgMultiplayerDeathSummaryPagesCore deathSummaryPages =
            new EtgMultiplayerDeathSummaryPagesCore();
        private readonly DeathSummaryHookAvailabilityCore deathSummaryHooks = new DeathSummaryHookAvailabilityCore();
        private bool deathSummaryLifecycleHooked { get { return deathSummaryHooks.Available; } }

        private void RegisterDeathSummaryPage(AmmonomiconDeathPageController page)
        {
            if (page == null) return;
            try
            {
                // The inactive numbers page belongs to the same native book.
                Transform root = page.transform.root;
                AmmonomiconDeathPageController[] siblings =
                    root.GetComponentsInChildren<AmmonomiconDeathPageController>(true);
                for (int i = 0; i < siblings.Length; i++)
                    RememberDeathSummaryPage(siblings[i]);
                RememberDeathSummaryPage(page);
            }
            catch (Exception e)
            {
                deathSummaryHooks.PageRegistrationFailed();
                LogBoth("Death summary discovery fallback: " + e.Message);
            }
        }

        private void RememberDeathSummaryPage(AmmonomiconDeathPageController page)
        {
            deathSummaryPages.Remember(page);
        }

        private void DiscoverDeathSummaryPages()
        {
            // Seed pages predating hooks once; failed hooks retain legacy discovery.
            if (!deathSummaryPages.BeginDiscovery(deathSummaryLifecycleHooked)) return;
            AmmonomiconDeathPageController[] pages =
                UnityEngine.Object.FindObjectsOfType<AmmonomiconDeathPageController>();
            for (int i = 0; i < pages.Length; i++) RegisterDeathSummaryPage(pages[i]);
        }

        private bool SelectDeathSummaryPages()
        {
            AmmonomiconDeathPageController left, right;
            if (!deathSummaryPages.TryFindPair(out left, out right)) return false;
            if (left != deathSummaryPages.Left || right != deathSummaryPages.Right)
                UnbindDeathSummary("page-changed");
            return deathSummaryPages.Select(left, right);
        }

        public static void DeathSummaryLeftPagePostfix()
        {
            if (Instance != null) Instance.TickDeathSummary(0f);
        }

        public static Exception DeathSummaryInitFinalizer(Exception __exception)
        {
            if (Instance != null) Instance.RestoreDeathSummaryGameType();
            return __exception;
        }
    }
}
