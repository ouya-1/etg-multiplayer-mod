using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly List<AmmonomiconDeathPageController> deathSummaryKnownPages =
            new List<AmmonomiconDeathPageController>();
        private bool deathSummaryLifecycleHooked;
        private bool deathSummaryDiscoverySeeded;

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
                deathSummaryLifecycleHooked = false;
                LogBoth("Death summary discovery fallback: " + e.Message);
            }
        }

        private void RememberDeathSummaryPage(AmmonomiconDeathPageController page)
        {
            if (page != null && !deathSummaryKnownPages.Contains(page))
                deathSummaryKnownPages.Add(page);
        }

        private void DiscoverDeathSummaryPages()
        {
            // Seed pages predating hooks once; failed hooks retain legacy discovery.
            if (deathSummaryDiscoverySeeded && deathSummaryLifecycleHooked) return;
            deathSummaryDiscoverySeeded = true;
            deathSummaryScanCount++;
            AmmonomiconDeathPageController[] pages =
                UnityEngine.Object.FindObjectsOfType<AmmonomiconDeathPageController>();
            for (int i = 0; i < pages.Length; i++) RegisterDeathSummaryPage(pages[i]);
        }

        private bool SelectDeathSummaryPages()
        {
            AmmonomiconDeathPageController active = null;
            for (int i = deathSummaryKnownPages.Count - 1; i >= 0; i--)
            {
                AmmonomiconDeathPageController page = deathSummaryKnownPages[i];
                if (page == null) { deathSummaryKnownPages.RemoveAt(i); continue; }
                if (active == null && page.gameObject.activeInHierarchy) active = page;
            }
            if (active == null) return false;
            Transform root = active.transform.root;
            AmmonomiconDeathPageController left = null, right = null;
            for (int i = 0; i < deathSummaryKnownPages.Count; i++)
            {
                AmmonomiconDeathPageController page = deathSummaryKnownPages[i];
                if (page.transform.root != root) continue;
                if (page.isRightPage) right = page;
                else left = page;
            }
            // Never mix an old book's numbers with a replacement's equipment.
            if (left != deathSummaryLeftPage || right != deathSummaryRightPage)
                UnbindDeathSummary("page-changed");
            deathSummaryLeftPage = left;
            deathSummaryRightPage = right;
            deathSummaryPage = right != null ? right : left;
            return deathSummaryPage != null;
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
