"""S7: actual analyze() replay and isolated, process-local voice evidence."""
import unittest

import analyze_sweep as az
from test_analyze_align_3328 import replay

POST = "audio_post_attempt"
EVENT = "audio_event"
TAG = "gun_10_host"
GEN = "Stop_WPN_gun_loop_01"
NAMED = "Play_WPN_tachyon_loop_01"
SHOT = "Play_WPN_gun_shot_01"
ENV = "Play_ENV_acidsizzle_loop_01"
PROJ = "Play_WPN_projectile_loop"


def attempt(name, pid, comp="Gun", em=-7, **kw):
    p = dict(op="stop_name" if name.startswith("Stop_") else "post", eventName=name,
             playingId=pid, executedOriginal=True, emitterComponents=["Transform", comp], emitterId=em)
    return POST, dict(p, **kw)


def filtered(row):
    _, p = row
    return EVENT, {k: p[k] for k in ("op", "eventName", "playingId", "emitterId")}


def stop(pid):
    return POST, dict(op="stop_id", executedOriginal=True, playingId=pid)


def window(events):
    return [dict(type=k, seq=n, frame=n//10, payload=dict({"caseId": TAG}, **p))
            for n, (k, p) in enumerate([("case_begin", {})] + events + [("case_end", {})])]


def full(factory, audio=False, mutate=None):
    def edit(actor, streams):
        for listener, rr in streams.items():
            at = next(n for n, r in enumerate(rr) if r["type"] == "case_end")
            anchor = rr[at]
            comp = "Gun" if actor == listener else "OwnedAudioEmitter"
            events = []
            for k, p in factory(comp):
                p = dict({"caseId": anchor["payload"]["caseId"]}, **p)
                if actor == "client" and p.get("playingId"):
                    p["playingId"] += 1000  # unique per process across firing windows
                events.append(dict(anchor, type=k, payload=p))
            if mutate:
                mutate(events)
            rr[at:at] = events
    return replay("hidden", audio=audio, edit_stream=edit)


class Ledger(unittest.TestCase):
    def test_projectile_open_is_still_red_even_with_same_object_generic_stop(self):
        def rows(c):
            a, b = attempt(PROJ, 34, "Projectile"), attempt(GEN, 58, c)
            return [a, filtered(a), b, filtered(b)]
        self.assertEqual(full(rows), ("RED", {"U6_UNCLOSED_LOOP"}))

    def test_environment_attribution_requires_actual_player_post(self):
        def check(comp, executed, want):
            def rows(c):
                a = attempt(ENV, 37, comp, executedOriginal=executed)
                return [a, filtered(a), stop(37), (EVENT, dict(op="stop_id", playingId=37)),
                        a, filtered(a)]
            self.assertEqual(full(rows), want)
        check("PlayerController", True, ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"}))
        check("Gun", True, ("RED", {"U6_UNCLOSED_LOOP"}))
        check("PlayerController", False, ("RED", {"U6_UNCLOSED_LOOP"}))

    def test_named_voice_and_other_projectile_not_cleared_by_generic(self):
        def rows(comp):
            a, b, s = attempt(NAMED, 31, comp), attempt(PROJ, 35, "Projectile"), attempt(GEN, 42, comp)
            return [a, filtered(a), b, filtered(b), s, filtered(s)]
        level, codes = full(rows, True)
        self.assertEqual(level, "RED")
        self.assertEqual(codes, {"U6_UNCLOSED_LOOP", "U6_GENERIC_STOP_UNPROVEN", "AUDIO_GENERIC_STOP_UNPROVEN"})

    def test_nonliteral_loop_real_pair_and_exact_end(self):
        def rows(c):
            return [attempt(SHOT, 51, c), attempt(GEN, 62, c)]
        self.assertEqual(full(rows, True), ("YELLOW", {"AUDIO_GENERIC_STOP_UNPROVEN"}))
        self.assertEqual(full(lambda c: rows(c)+[stop(51)], True), ("GREEN", set()))
        self.assertEqual(full(lambda c: rows(c)+[stop(62)], True),
                         ("YELLOW", {"AUDIO_GENERIC_STOP_UNPROVEN"}))
        proof = []
        self.assertEqual(az.case_audio(window(rows("Gun")), TAG, "host", proof)[0], "AUDIO_GENERIC_STOP_UNPROVEN")
        self.assertEqual(proof, [dict(playingId=51, emitterId=-7, startSeq=1, genericStopSeq=2)])

    def test_no_cross_scope_or_fake_pair(self):
        for start, end in (
                (attempt("play_state_volume_lower_01", 1), attempt(GEN, 2)),
                (attempt("Play_WPN_magic_impact_01", 1), attempt(GEN, 2)),
                (attempt(SHOT, 1, "Projectile"), attempt(GEN, 2)),
                (attempt(SHOT, 1, executedOriginal=False), attempt(GEN, 2)),
                (attempt(SHOT, 0), attempt(GEN, 2)),
                (attempt(SHOT, 1), attempt(GEN, 2, em=-9)),
                (attempt(SHOT, 1), attempt(GEN, 0)),
                (attempt(SHOT, 1), attempt(GEN, 2, executedOriginal=False)),
                (attempt(SHOT, 1), attempt(GEN, 2, caseId="other")),
                (attempt(SHOT, 1, "OwnedAudioEmitter"), attempt(GEN, 2, "OwnedAudioEmitter")),
                (attempt(GEN, 2), attempt(SHOT, 1))):
            with self.subTest(start=start, end=end):
                self.assertEqual(az.case_audio(window([start, end]), TAG, "host")[0], "AUDIO_LOOP_PAIR_UNPROVEN")

    def test_two_successful_voices_one_pid_stop_leaves_the_other_open(self):
        def rows(c):
            a, b, s = attempt(NAMED, 71, c), attempt("Play_WPN_other_loop_01", 72, c), attempt(GEN, 81, c)
            return [a, filtered(a), b, filtered(b), s, filtered(s), stop(71),
                    (EVENT, dict(op="stop_id", playingId=71))]
        self.assertEqual(full(rows, True), ("YELLOW", {"U6_GENERIC_STOP_UNPROVEN", "AUDIO_GENERIC_STOP_UNPROVEN"}))
        self.assertEqual(full(rows, False), ("RED", {"U6_UNCLOSED_LOOP"}))
        proof = []
        code, labels = az.case_audio(window(rows("Gun")), TAG, "host", proof)
        self.assertEqual(code, "AUDIO_GENERIC_STOP_UNPROVEN")
        self.assertEqual([e["playingId"] for e in proof], [72])

    def test_unpaired_second_emitter_preserves_both_findings(self):
        def rows(c):
            return [attempt(SHOT, 41, c), attempt(GEN, 63, c), attempt(SHOT, 51, c, em=-12)]
        self.assertEqual(full(rows, True), ("YELLOW", {"AUDIO_GENERIC_STOP_UNPROVEN", "AUDIO_LOOP_PAIR_UNPROVEN"}))

    def test_raw_only_open_loop_and_exact_terminal(self):
        for comp in ("Projectile", "UnrecognizedEmitter"):
            with self.subTest(comp=comp):
                rows = lambda c: [attempt(PROJ, 45, comp)]
                self.assertEqual(full(rows), ("RED", {"U6_UNCLOSED_LOOP"}))
                self.assertEqual(full(lambda c: rows(c) + [stop(45)]), ("GREEN", set()))
        self.assertEqual(full(lambda c: [attempt(PROJ, 45, "UnrecognizedEmitter", em=None)]),
                         ("RED", {"U6_UNCLOSED_LOOP"}))

    def test_raw_and_filtered_are_joined_per_instance_not_by_adjacency(self):
        def rows(c):
            env = attempt(ENV, 45, "PlayerController")
            other = attempt(PROJ, 46, "Projectile")
            return [env, other, filtered(env), filtered(other),
                    (POST, dict(op="stop_id", playingId=46, emitterId=None, executedOriginal=True))]
        self.assertEqual(full(rows), ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"}))
        def exact(c):
            return [attempt(PROJ, 46, "Projectile"), attempt("Stop_WPN_projectile_loop", 77, "Projectile")]
        self.assertEqual(full(exact), ("GREEN", set()))

    def test_env_cannot_cross_case_frame_or_a_reused_instance(self):
        env, later = attempt(ENV, 45, "PlayerController"), attempt(ENV, 45, "Projectile")
        def wrong_case(c):
            _, p = filtered(env)
            return [env, (EVENT, dict(p, caseId="other"))]
        self.assertEqual(full(wrong_case), ("RED", {"AUDIO_POST_CASE_CONFLICT", "U6_UNCLOSED_LOOP"}))
        self.assertEqual(full(lambda c: wrong_case(c) + [stop(45)]), ("RED", {"AUDIO_POST_CASE_CONFLICT"}))
        for terminal in (stop(45), (EVENT, dict(op="stop_id", playingId=45))):
            self.assertEqual(full(lambda c: [env, terminal, later, filtered(later)]),
                             ("RED", {"U6_UNCLOSED_LOOP"}))
        # Even without an intervening stop the new call cannot inherit an ENV label.
        code, labels = az.case_audio(window([env, later, filtered(later)]), TAG)
        self.assertEqual(labels, {})
        level, codes = full(lambda c: [env, filtered(env), later, filtered(later)])
        self.assertEqual(level, "RED")
        self.assertIn("U6_UNCLOSED_LOOP", codes)
        self.assertNotIn("ENV_LOOP_TAIL_UNPROVEN", codes)
        for frame in (None, True, -1, "0"):
            rows = window([env, filtered(env)])
            for row in rows[1:3]:
                if frame is None:
                    row.pop("frame")
                else:
                    row["frame"] = frame
            self.assertEqual(az.case_audio(rows, TAG)[1], {})

    def test_filtered_contradictory_stop_does_not_close_voice(self):
        for extras in (dict(caseId="wrong"), dict(executedOriginal=False)):
            def events(c):
                return [attempt(SHOT, 51, c), (EVENT, dict(op="stop_id", playingId=51, **extras))]
            self.assertEqual(full(events, True), ("YELLOW", {"AUDIO_LOOP_PAIR_UNPROVEN"}))
            def literal(c):
                a = attempt(PROJ, 51, "Projectile")
                return [a, filtered(a), events(c)[1]]
            self.assertEqual(full(literal), ("RED", {"U6_UNCLOSED_LOOP"}))
        def old(rows):
            rows[-1]["payload"].pop("caseId")
        self.assertEqual(full(lambda c: [attempt(SHOT, 51, c), (EVENT, dict(op="stop_id", playingId=51))],
                              True, old), ("GREEN", set()))

    def test_unknown_impact_collision_and_hits_are_not_firing_routes(self):
        for cue in ("Play_WPN_magic_impact01", "Play_WPN_bullet_collision01", "Play_WPN_bullet_hit01",
                    "Play_WPN_bullet_hit_01", "Play_WPN_shot_impact01", "Play_WPN_unknown_cue_01"):
            with self.subTest(cue=cue):
                self.assertEqual(full(lambda c: [attempt(cue, 51, c), attempt(GEN, 52, c)], True),
                                 ("YELLOW", {"AUDIO_LOOP_PAIR_UNPROVEN"}))
        self.assertEqual(full(lambda c: [attempt(SHOT, 51, c), attempt(GEN, 52, c)], True),
                         ("YELLOW", {"AUDIO_GENERIC_STOP_UNPROVEN"}))

    def test_post_case_conflict_is_symmetric_and_survives_exact_stop(self):
        env = attempt(ENV, 45, "PlayerController")
        for side in (0, 1):
            pair = [env, filtered(env)]
            kind, p = pair[side]
            pair[side] = kind, dict(p, caseId="other")
            with self.subTest(conflicting_side=kind):
                self.assertEqual(full(lambda c: pair), ("RED", {"AUDIO_POST_CASE_CONFLICT", "U6_UNCLOSED_LOOP"}))
                self.assertEqual(full(lambda c: pair + [stop(45)]), ("RED", {"AUDIO_POST_CASE_CONFLICT"}))
        self.assertEqual(full(lambda c: [env, filtered(env), stop(45)]), ("GREEN", set()))

    def test_valid_same_id_one_shot_revokes_env_not_other_or_failed_posts(self):
        env = attempt(ENV, 45, "PlayerController")
        for comp in ("Projectile", "Gun", "UnrecognizedEmitter"):
            for pid, executed, want in ((45, True, ("RED", {"U6_UNCLOSED_LOOP"})),
                                        (46, True, ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"})),
                                        (45, False, ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"}))):
                with self.subTest(comp=comp, pid=pid, executed=executed):
                    other = attempt("Play_WPN_other_shot_01", pid, comp, executedOriginal=executed)
                    self.assertEqual(full(lambda c: [env, filtered(env), other]), want)

    def test_invalid_stop_between_raw_and_filtered_preserves_single_start(self):
        env = attempt(ENV, 45, "PlayerController")
        for kind in (POST, EVENT, "audio_stop"):
            for override in ({"executedOriginal": False}, {"caseId": "other"}):
                terminal = kind, dict({"op": "stop_id", "playingId": 45, "executedOriginal": True}, **override)
                with self.subTest(kind=kind, override=override):
                    self.assertEqual(full(lambda c: [env, terminal, filtered(env)]),
                                     ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"}))
        # A real stop invalidates the raw candidate; a subsequent filtered-only start is unaffiliated.
        self.assertEqual(full(lambda c: [env, stop(45), filtered(env)]), ("RED", {"U6_UNCLOSED_LOOP"}))

    def test_invalid_scoped_stops_do_not_split_raw_from_its_filtered_copy(self):
        env = attempt(ENV, 83, "PlayerController")
        warning = ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"})
        def check(stops, expected):
            self.assertEqual(full(lambda c: [env, *stops, filtered(env)]), expected)
        named = attempt("Stop_ENV_acidsizzle_loop_01", 0, "PlayerController")
        global_bad = POST, dict(op="stop_all", emitterId=-7, executedOriginal=True)
        for mask in ("raw", "filtered", "both"):
            def witnesses(row):
                return ([row] if mask != "filtered" else []) + ([(EVENT, dict(row[1]))] if mask != "raw" else [])
            with self.subTest(mask=mask):
                check(witnesses(named), warning)
                check(witnesses(global_bad), warning if mask == "raw" else
                      ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN", "BAD_AUDIO_SCOPE"}))
                check(witnesses(attempt("Stop_ENV_acidsizzle_loop_01", 58, "PlayerController", em=-9)), warning)
                # These actually retire the voice; the later filtered-only start is new and unproven.
                red = ("RED", {"U6_UNCLOSED_LOOP"})
                check(witnesses(attempt("Stop_ENV_acidsizzle_loop_01", 58, "PlayerController")), red)
                check(witnesses((POST, dict(op="stop_all", executedOriginal=True))), red)
                check(witnesses((POST, dict(op="stop_all_go", emitterId=-7, executedOriginal=True))), red)
        # The raw global form serializes a null emitter; a filtered global must omit that field.
        check([(POST, dict(op="stop_all", executedOriginal=True, emitterId=None))], ("RED", {"U6_UNCLOSED_LOOP"}))
        check([(EVENT, dict(op="stop_all", emitterId=None))],
              ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN", "BAD_AUDIO_SCOPE"}))
        # A generic Stop with its own PID is not termination evidence even for a literal gun_loop.
        gun = attempt("Play_WPN_gun_loop_01", 83)
        generic = attempt(GEN, 58)
        self.assertEqual(full(lambda c: [gun, generic, filtered(generic), filtered(gun)]),
                         ("RED", {"U6_UNCLOSED_LOOP"}))

    def test_explicit_failed_filtered_post_cannot_create_or_relabel_voice(self):
        env = attempt(ENV, 83, "PlayerController")
        warning = ("YELLOW", {"ENV_LOOP_TAIL_UNPROVEN"})
        for pid in (83, 84):
            other = attempt(SHOT, pid, "Projectile", executedOriginal=False)
            failed = EVENT, dict(filtered(other)[1], executedOriginal=False)
            with self.subTest(pid=pid):
                for noise in ([failed], [other, failed]):
                    self.assertEqual(full(lambda c: [env, filtered(env), *noise]), warning)
                    self.assertEqual(full(lambda c: [env, *noise, filtered(env)]), warning)
                self.assertEqual(full(lambda c: [failed]), ("GREEN", set()))
                self.assertEqual(full(lambda c: [(EVENT, dict(failed[1], caseId="other"))]),
                                 ("RED", {"AUDIO_POST_CASE_CONFLICT"}))
        # Legacy filtered start with no execution flag still carries the voice obligation.
        self.assertEqual(full(lambda c: [filtered(attempt(PROJ, 84, "Projectile"))]),
                         ("RED", {"U6_UNCLOSED_LOOP"}))

    @staticmethod
    def empty_emitter_pair(name="Play_WPN_spark_loop"):
        raw = attempt(name, 69, em=None, emitterComponents=None)
        return [raw, (EVENT, dict(filtered(raw)[1], emitterId=0))]

    def test_empty_emitter_mirror_is_one_unattributed_open_voice(self):
        red = ("RED", {"U6_UNCLOSED_LOOP"})
        self.assertEqual(full(lambda c: self.empty_emitter_pair()), red)
        self.assertEqual(full(lambda c: self.empty_emitter_pair(ENV)), red)
        # Only the probe's explicit raw null and filtered integer zero are aliases.
        for attrs, filtered_em in (({}, 0), ({"emitterId": False}, 0),
                                   ({"emitterId": 0.0}, 0), ({"emitterId": "0"}, 0),
                                   ({"emitterId": -7}, -8), ({"emitterId": -7.0}, -7)):
            def different(c):
                raw, copy = self.empty_emitter_pair()
                raw[1].pop("emitterId")
                raw[1].update(attrs)
                copy[1]["emitterId"] = filtered_em
                return [raw, copy]
            with self.subTest(attrs=attrs, filtered_em=filtered_em):
                self.assertEqual(full(different), ("RED", {"U6_UNCLOSED_LOOP", "DUPLICATE_AUDIO_ID"}))

    def test_empty_emitter_mirror_real_global_or_exact_stop_is_green(self):
        for ends in ([(POST, dict(op="stop_all", emitterId=None, executedOriginal=True)),
                      (EVENT, dict(op="stop_all"))],
                     [stop(69), (EVENT, dict(op="stop_id", playingId=69))]):
            with self.subTest(ends=ends):
                self.assertEqual(full(lambda c: self.empty_emitter_pair() + ends), ("GREEN", set()))

    def test_empty_emitter_mirror_requires_exact_probe_spelling(self):
        for raw_name, other in (("Play_WPN_spark_loop", "PLAY_WPN_SPARK_LOOP"),
                                ("Play_WPN_groß_loop", "Play_WPN_gross_loop")):
            with self.subTest(raw=raw_name, filtered=other):
                raw, copy = self.empty_emitter_pair(raw_name)
                copy[1]["eventName"] = other
                self.assertEqual(full(lambda c: [raw, copy, stop(69)]),
                                 ("YELLOW", {"DUPLICATE_AUDIO_ID"}))

    def test_empty_emitter_alias_requires_an_active_window(self):
        # The exact same untagged start pair and real stop precede the first case on each process.
        events = self.empty_emitter_pair() + [stop(69)]
        rows = [dict(type=k, seq=i, frame=1, payload=p) for i, (k, p) in enumerate(events, 1)]
        self.assertEqual(az._unmirrored_loops(rows), {rows[0]["seq"]})

        def before_first_case(actor, streams):
            if actor == "host":
                for rr in streams.values():
                    at = next(i for i, r in enumerate(rr) if r["type"] == "case_begin")
                    anchor = rr[at]
                    rr[at:at] = [dict(anchor, type=k, payload=dict(p)) for k, p in events]
        self.assertEqual(replay("hidden", edit_stream=before_first_case), ("YELLOW", {"DUPLICATE_AUDIO_ID"}))

    def test_empty_emitter_mirror_accepts_old_filtered_in_window(self):
        def old(events):
            del events[1]["payload"]["caseId"]
        self.assertEqual(full(lambda c: self.empty_emitter_pair() + [stop(69)], mutate=old),
                         ("GREEN", set()))

    def test_legacy_public_interfaces(self):
        a = attempt("Play_test_loop", 3)
        rows = window([filtered(a), (EVENT, dict(op="stop_id", playingId=3))])
        self.assertIs(az.loop_closed(rows, TAG), True)
        self.assertIs(az.loop_closed(rows[:2], TAG), False)
        p = {}
        self.assertIsNone(az.audio_step(p, filtered(a)[1], TAG, 8))
        self.assertEqual(p[3], (TAG, 8, "Play_test_loop", -7))


if __name__ == "__main__":
    unittest.main()
