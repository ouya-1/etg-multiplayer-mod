"""Check legacy compiler path limits without creating evidence or native files."""
import unittest

import test_recovery_commit_review as review


class RecoveryCommitReviewPathTests(unittest.TestCase):
    def setUp(self):
        self.root = review.PROJECT / "local"

    def root_at_limit(self, maximum):
        initial = review.mutant_layout(self.root, 0)["longestPathUnits"]
        return self.root / ("a" * (maximum - initial - 1))

    def test_short_unique_layouts_preserve_index(self):
        layouts = [review.mutant_layout(self.root, index) for index in range(len(review.MUTANTS))]
        self.assertEqual(len(layouts), len({layout["label"] for layout in layouts}))
        self.assertEqual(layouts[0]["label"], "m00")
        self.assertEqual(layouts[0]["source"], self.root / "m00s")
        self.assertEqual(layouts[0]["runPrefix"], "recovery-journal-income-m00-")
        self.assertEqual(review.mutant_layout(self.root, 63)["label"], "m63")

    def test_maximum_legacy_file_path(self):
        self.assertEqual(review.mutant_layout(self.root_at_limit(259), 0)["longestPathUnits"], 259)

    def test_rejects_legacy_path_overflow_before_execution(self):
        with self.assertRaisesRegex(ValueError, "Legacy Windows path limit exceeded:"):
            review.mutant_layout(self.root_at_limit(260), 0)

    def test_counts_utf16_units_not_codepoints(self):
        root = self.root_at_limit(259)
        root = root.with_name(root.name[:-1] + "\U0001D11E")
        with self.assertRaisesRegex(ValueError, "Legacy Windows path limit exceeded:"):
            review.mutant_layout(root, 0)

    def test_rejects_negative_index(self):
        with self.assertRaisesRegex(ValueError, "Mutation index must be nonnegative"):
            review.mutant_layout(self.root, -1)


if __name__ == "__main__":
    unittest.main()
