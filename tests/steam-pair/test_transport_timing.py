from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_transport_timing import timing_summary


class TransportTimingTests(unittest.TestCase):
    def row(self, **changes):
        row = dict(seconds=1, steamPingMs=0, realtimeOk=1, steamQueueUsec=2500,
                   pendingReliable=10, sentUnacked=20, ipcBacklogBytes=30, sent=3, received=2)
        row.update(changes)
        return row

    def test_valid_zero_rtt_and_queue_units(self):
        result = timing_summary([self.row()])
        self.assertEqual(result['sdkRttMs']['p50'], 0)
        self.assertEqual(result['sdkWorstLaneQueueEstimateMs']['p50'], 2.5)

    def test_unavailable_sdk_does_not_create_zero_rtt(self):
        result = timing_summary([self.row(realtimeOk=0), self.row(seconds=2, steamPingMs=12)])
        self.assertEqual(result['sdkRttMs']['count'], 1)
        self.assertEqual(result['sdkRttMs']['p50'], 12)
        self.assertEqual(result['unavailableSdkSamples'], 1)
        self.assertEqual(result['ipcBacklogBytes']['count'], 2)

    def test_unknown_estimates_are_counted(self):
        result = timing_summary([self.row(steamPingMs=-1, steamQueueUsec=-1)])
        self.assertEqual(result['sdkRttMs']['count'], 0)
        self.assertEqual(result['sdkWorstLaneQueueEstimateMs']['count'], 0)
        self.assertEqual(result['unavailableQueueSamples'], 1)

    def test_invalid_values_rejected(self):
        for changes in (dict(seconds=float('nan')), dict(seconds=-1), dict(realtimeOk=2),
                        dict(steamPingMs=-2), dict(steamQueueUsec=-2),
                        dict(steamQueueUsec=(1 << 63) - 1), dict(pendingReliable=-1)):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                timing_summary([self.row(**changes)])

    def test_clock_and_delivery_regressions_rejected(self):
        for changes in (dict(seconds=1), dict(sent=2), dict(received=1)):
            row = self.row(seconds=2)
            row.update(changes)
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                timing_summary([self.row(), row])

    def test_all_unavailable_and_empty(self):
        result = timing_summary([self.row(realtimeOk=0)])
        self.assertEqual(result['pendingReliableBytes']['count'], 0)
        with self.assertRaises(ValueError):
            timing_summary([])


if __name__ == '__main__':
    unittest.main()
