using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerDeathSummaryPagesCore
    {
        private readonly List<AmmonomiconDeathPageController> deathSummaryKnownPages =
            new List<AmmonomiconDeathPageController>();
        private bool deathSummaryDiscoverySeeded;
        private long deathSummaryScanCount;
        private AmmonomiconDeathPageController deathSummaryPage;
        private AmmonomiconDeathPageController deathSummaryLeftPage;
        private AmmonomiconDeathPageController deathSummaryRightPage;
        private bool deathSummaryBound;

        internal int Count { get { return deathSummaryKnownPages.Count; } }
        internal long ScanCount { get { return deathSummaryScanCount; } }
        internal AmmonomiconDeathPageController Page { get { return deathSummaryPage; } }
        internal AmmonomiconDeathPageController Left { get { return deathSummaryLeftPage; } }
        internal AmmonomiconDeathPageController Right { get { return deathSummaryRightPage; } }
        internal bool Bound { get { return deathSummaryBound; } }

        internal void Remember(AmmonomiconDeathPageController page)
        {
            if (page != null && !deathSummaryKnownPages.Contains(page))
                deathSummaryKnownPages.Add(page);
        }

        internal bool BeginDiscovery(bool hooked)
        {
            if (deathSummaryDiscoverySeeded && hooked) return false;
            deathSummaryDiscoverySeeded = true;
            deathSummaryScanCount++;
            return true;
        }

        // Unity destroyed objects compare equal to null. Keep pruning even after finding an active page.
        private AmmonomiconDeathPageController Prune()
        {
            AmmonomiconDeathPageController active = null;
            for (int i = deathSummaryKnownPages.Count - 1; i >= 0; i--)
            {
                AmmonomiconDeathPageController page = deathSummaryKnownPages[i];
                if (page == null) { deathSummaryKnownPages.RemoveAt(i); continue; }
                if (active == null && page.gameObject.activeInHierarchy) active = page;
            }
            return active;
        }

        // Inspect both pages before the caller tears down the previous binding.
        internal bool TryFindPair(out AmmonomiconDeathPageController left,
            out AmmonomiconDeathPageController right)
        {
            left = right = null;
            AmmonomiconDeathPageController active = Prune();
            if (active == null) return false;
            Transform root = active.transform.root;
            for (int i = 0; i < deathSummaryKnownPages.Count; i++)
            {
                AmmonomiconDeathPageController page = deathSummaryKnownPages[i];
                if (page.transform.root != root) continue;
                if (page.isRightPage) right = page;
                else left = page;
            }
            return true;
        }

        internal bool Select(AmmonomiconDeathPageController left, AmmonomiconDeathPageController right)
        {
            deathSummaryLeftPage = left;
            deathSummaryRightPage = right;
            deathSummaryPage = right != null ? right : left;
            return deathSummaryPage != null;
        }

        internal bool MarkBound()
        {
            if (deathSummaryBound) return false;
            deathSummaryBound = true;
            return true;
        }

        internal bool Unbind()
        {
            if (deathSummaryPage == null && deathSummaryLeftPage == null
                && deathSummaryRightPage == null && !deathSummaryBound) return false;
            deathSummaryPage = null;
            deathSummaryLeftPage = null;
            deathSummaryRightPage = null;
            deathSummaryBound = false;
            return true;
        }

        internal void ResetDiscovery()
        {
            deathSummaryKnownPages.Clear();
            deathSummaryDiscoverySeeded = false;
        }
    }
}
