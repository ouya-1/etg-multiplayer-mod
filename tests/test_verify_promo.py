import unittest

from verify_promo import distance, nearest, percentile, strictly_increasing


class PromoEvidenceTests(unittest.TestCase):
    def test_utc_alignment_not_frame_number(self):
        rows = [{"frame": "0", "utcTicks": "100"}, {"frame": "1", "utcTicks": "250"},
                {"frame": "2", "utcTicks": "300"}]
        self.assertEqual(nearest(rows, 280)["frame"], "2")
        self.assertEqual(nearest(rows, 90)["frame"], "0")

    def test_duplicate_and_reversed_clocks_are_invalid(self):
        self.assertFalse(strictly_increasing([100, 100, 200]))
        self.assertFalse(strictly_increasing([100, 90, 200]))
        self.assertTrue(strictly_increasing([100, 101, 200]))

    def test_displaced_boss_is_not_mistaken_for_sync(self):
        self.assertEqual(distance({"x": 3, "y": 4}, {"x": 0, "y": 0}), 5)
        self.assertEqual(distance({"netX": 3, "netY": 4}, {"x": 3, "y": 4}, "netX", "netY"), 0)

    def test_percentile_retains_outliers(self):
        values = [0] * 94 + [2] * 6
        self.assertEqual(percentile(values, 0.95), 2)
        with self.assertRaises(ValueError):
            percentile([], 0.95)


if __name__ == "__main__":
    unittest.main()
