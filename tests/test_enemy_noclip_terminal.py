"""#370 无剪辑终局分析器的合成回归：只验判据，不充当原生证据。

每个用例都是一段**手写**的 `ROSTER-*` 日志文本，没有任何真实运行数据；它们证明分析器在
「正控 / 负控 / 观测不足 / 登记矛盾」上会给出预期的 verdict，不证明游戏里发生过什么。

v2 补的是 v1 被独立核验 refuted 的身份门：wireId 相同但 GUID 不同、`dead=0`、owner 晚于击杀、
错误 role、`polls=0`、`lastDrawnTc`/`LIFE` 时标在未来、`LIFE-END` 与 `GONE` 矛盾、
`LIFE-BIND` 的合法/恶意用法、重复与冲突行。v1 的正控全部保留，只补齐真实字段与一致的 `END`。
"""
import importlib.util
import unittest
from pathlib import Path

PATH = Path(__file__).resolve().parent / 'analyze_enemy_noclip_terminal.py'
SPEC = importlib.util.spec_from_file_location('noclip_terminal', str(PATH))
terminal = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(terminal)

MOUSER = 'be0683affb0e41bbb699cb7125fdded6'
MOUSER_LABEL = '205:Mouser'
CHICKEN = '76bc43539fc24648bff4568c75c686d1'
CHICKEN_LABEL = '212:Chicken'
NOCLIP = {MOUSER: MOUSER_LABEL}


def host(kill_tc, wire=7, method='health', index=0, guid=MOUSER, owner=True, spawn=True,
         dead=1, owner_tc=None, owner_role='A', owner_guid=None, kill_guid=None, spawn_guid=None,
         extra=''):
    lines = []
    if spawn:
        lines.append('ROSTER-SPAWN idx=%d guid=%s label=%s name=Mouser'
                     % (index, spawn_guid or guid, MOUSER_LABEL))
    if owner:
        lines.append('ROSTER-DEATH-OWNER idx=%d guid=%s role=%s wireId=%d instance=555 '
                     'method=%s tc=%d'
                     % (index, owner_guid or guid, owner_role, wire,
                        method, kill_tc if owner_tc is None else owner_tc))
    lines.append('ROSTER-KILL idx=%d guid=%s tc=%d dead=%d dir=0.00,1.00'
                 % (index, kill_guid or guid, kill_tc, dead))
    if extra:
        lines.append(extra)
    return '\n'.join(lines) + '\n'


def life_only(guid=MOUSER, label=MOUSER_LABEL, wire=7, instance=42, tc=1000, role='B',
              key=None):
    key = ('id=%d' % max(wire, 0)) if key is None else key
    return ('ROSTER-ROOT-LIFE role=%s guid=%s label=%s key=%s wireId=%d instance=%d tc=%d\n'
            % (role, guid, label, key, wire, instance, tc))


def gone_only(guid=MOUSER, label=MOUSER_LABEL, wire=7, instance=42, tc=1200,
              last_alive=1199, last_drawn=1100, polls=120, role='B'):
    return ('ROSTER-ROOT-GONE role=%s guid=%s label=%s key=id=%d wireId=%d instance=%d '
            'tc=%d lastAliveTc=%d lastDrawnTc=%d polls=%d\n'
            % (role, guid, label, max(wire, 0), wire, instance, tc, last_alive, last_drawn, polls))


def end_only(guid=MOUSER, label=MOUSER_LABEL, wire=7, instance=42, tc=1800, gone=0, polls=120,
             last_alive=1790, last_drawn=1700, role='B'):
    return ('ROSTER-ROOT-LIFE-END role=%s guid=%s label=%s key=id=%d wireId=%d instance=%d '
            'gone=%d polls=%d lastAliveTc=%d lastDrawnTc=%d tc=%d\n'
            % (role, guid, label, max(wire, 0), wire, instance, gone, polls,
               last_alive, last_drawn, tc))


def bind_only(guid=MOUSER, label=MOUSER_LABEL, wire=7, instance=42, tc=1050, role='B'):
    return ('ROSTER-ROOT-LIFE-BIND role=%s guid=%s label=%s key=id=%d wireId=%d instance=%d tc=%d\n'
            % (role, guid, label, max(wire, 0), wire, instance, tc))


def client(life_tc=1000, gone_tc=None, wire=7, instance=42, end_tc=None, end_gone=None,
           polls=120, last_alive=None, last_drawn=None, guid=MOUSER, label=MOUSER_LABEL,
           role='B', body=None):
    lines = life_only(guid=guid, label=label, wire=wire, instance=instance, tc=life_tc, role=role)
    if gone_tc is not None:
        lines += gone_only(guid=guid, label=label, wire=wire, instance=instance, tc=gone_tc,
                           last_alive=gone_tc - 1 if last_alive is None else last_alive,
                           last_drawn=1100 if last_drawn is None else last_drawn, polls=polls,
                           role=role)
    if end_tc is not None:
        lines += end_only(guid=guid, label=label, wire=wire, instance=instance, tc=end_tc,
                          gone=end_gone, polls=polls,
                          last_alive=gone_tc - 1 if last_alive is None else last_alive,
                          last_drawn=1100 if last_drawn is None else last_drawn, role=role)
    if body:
        lines += body
    return lines


def run(host_text, client_text, noclip=NOCLIP):
    return terminal.analyze_logs(host_text, client_text, wanted=[MOUSER], noclip=noclip)


def verdict(report, guid=MOUSER):
    return report['perGuid'][guid]['verdict']


class NoClipTerminalTests(unittest.TestCase):
    # ---------------------------------------------------------- v1 保留的正/负控
    def test_positive_control_exactly_500ms_passes(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1500,
                                        last_alive=1499, last_drawn=1400))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(entry['deltaMs'], 500)
        self.assertEqual(report['status'], 'passed')
        self.assertFalse(report['productAcceptance'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['ticketAutoPass'])

    def test_negative_control_501ms_is_late(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1501,
                                        last_alive=1500, last_drawn=1450))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'LATE')
        self.assertEqual(entry['deltaMs'], 501)
        self.assertEqual(report['status'], 'failed')

    def test_state_rows_alone_are_not_evidence(self):
        client_text = ('ROSTER-ROOT-STATE role=B guid=%s label=%s id=7 live=1 frame=90 tc=1010 '
                       'clip=idle frameIndex=0 playing=1 animEnabled=1 spriteEnabled=1 instance=42\n'
                       % (MOUSER, MOUSER_LABEL))
        report = run(host(1000), client_text)
        self.assertEqual(verdict(report), 'NO_CLIENT_WATCH')
        self.assertEqual(report['status'], 'blocked')

    def test_cross_process_instance_ids_are_not_compared(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1300, instance=42,
                                        last_alive=1299, last_drawn=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['ownerInstance'], 555)
        self.assertEqual(entry['clientInstance'], 42)
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(report['status'], 'passed')

    def test_tick_count_wrap_is_not_read_as_forty_days(self):
        kill = 0xFFFFFF00
        gone = 0x00000050                      # 回绕后 336 ms
        report = run(host(kill), client(life_tc=kill, gone_tc=gone,
                                        last_alive=(gone - 1) & 0xFFFFFFFF,
                                        last_drawn=(gone - 40) & 0xFFFFFFFF))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['deltaMs'], 336)
        self.assertEqual(entry['verdict'], 'OK')

    # ------------------------------------------------------------ 主反例（核验 refuted v1）
    def test_same_wire_different_guid_is_not_the_same_body(self):
        # 主机 Mouser idx0/wire7/instance555 kill1000；客机同 wire7 但那是 Chicken。
        # v1 只看 wire 就判 OK —— 这正是被 refuted 的身份门。
        client_text = client(life_tc=900, gone_tc=1200, last_alive=1199, last_drawn=1100,
                             polls=2, guid=CHICKEN, label=CHICKEN_LABEL)
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'CLIENT_IDENTITY_MISMATCH')
        self.assertEqual(report['status'], 'blocked')

    # ---------------------------------------------------------------- 主机侧严格合同
    def test_dead_zero_has_no_death_terminal(self):
        report = run(host(1000, dead=0), client(life_tc=1000, gone_tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'KILL_NOT_DEAD')
        self.assertEqual(entry['killDead'], False)
        self.assertEqual(report['status'], 'blocked')

    def test_owner_after_kill_is_not_a_valid_binding(self):
        report = run(host(1000, owner_tc=1400), client(life_tc=1000, gone_tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OWNER_AFTER_KILL')
        self.assertEqual(entry['ownerTc'], 1400)
        self.assertEqual(report['status'], 'blocked')

    def test_wrong_owner_role_is_rejected(self):
        report = run(host(1000, owner_role='B'), client(life_tc=1000, gone_tc=1200))
        self.assertEqual(verdict(report), 'WRONG_ROLE')
        self.assertEqual(report['status'], 'blocked')

    def test_unknown_method_is_rejected(self):
        report = run(host(1000, method='explode'), client(life_tc=1000, gone_tc=1200))
        self.assertEqual(verdict(report), 'UNKNOWN_METHOD')

    def test_spawn_kill_owner_guid_must_agree(self):
        report = run(host(1000, kill_guid=CHICKEN), client(life_tc=1000, gone_tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'IDENTITY_MISMATCH')
        self.assertEqual(entry['killGuid'], CHICKEN)

    def test_duplicate_host_rows_fail_closed(self):
        host_text = host(1000) + ('ROSTER-KILL idx=0 guid=%s tc=1300 dead=1 dir=0.00,1.00\n'
                                  % MOUSER)
        report = run(host_text, client(life_tc=1000, gone_tc=1200))
        self.assertEqual(verdict(report), 'DUPLICATE_HOST_ROW')

    def test_missing_owner_is_blocked_not_guessed(self):
        report = run(host(1000, owner=False), client(life_tc=1000, gone_tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'NO_WIRE_ID')
        self.assertEqual(report['status'], 'blocked')

    def test_owner_wire_id_minus_one_is_explicitly_unpaired(self):
        report = run(host(1000, wire=-1), client(life_tc=1000, gone_tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'NO_WIRE_ID')
        self.assertEqual(entry['ownerWireId'], -1)

    # -------------------------------------------------- wire id 0 是合法键（不猜）
    def test_wire_id_zero_is_a_legal_key(self):
        # src/EtgMultiplayerEntityIds.cs：0..65535 全部合法，0 不是哨兵。
        report = run(host(1000, wire=0), client(life_tc=1000, gone_tc=1300, wire=0,
                                                last_alive=1299, last_drawn=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(entry['ownerWireId'], 0)
        self.assertEqual(report['status'], 'passed')

    # -------------------------------------------------------------- GONE 可信度
    def test_gone_with_zero_polls_is_not_evidence(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, polls=0))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'FIELD_CONFLICT')
        self.assertEqual(entry['polls'], 0)
        self.assertEqual(report['status'], 'blocked')

    def test_last_drawn_after_gone_is_contradictory(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200,
                                        last_alive=1199, last_drawn=1300))
        self.assertEqual(verdict(report), 'FIELD_CONFLICT')

    def test_last_drawn_after_last_alive_is_contradictory(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200,
                                        last_alive=1150, last_drawn=1180))
        self.assertEqual(verdict(report), 'FIELD_CONFLICT')

    def test_life_in_the_future_of_gone_is_contradictory(self):
        report = run(host(1000), client(life_tc=1300, gone_tc=1200))
        self.assertEqual(verdict(report), 'FIELD_CONFLICT')

    def test_last_alive_after_gone_is_a_field_conflict(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200,
                                        last_alive=1250, last_drawn=1100))
        self.assertEqual(verdict(report), 'FIELD_CONFLICT')

    def test_gone_before_the_host_kill_is_a_pairing_error(self):
        report = run(host(1000), client(life_tc=900, gone_tc=950,
                                        last_alive=949, last_drawn=940))
        self.assertEqual(verdict(report), 'PRECEDES_KILL')
        self.assertEqual(report['status'], 'blocked')

    def test_client_role_must_be_b(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, role='A'))
        self.assertEqual(verdict(report), 'WRONG_CLIENT_ROLE')

    def test_gone_guid_must_match_its_life(self):
        client_text = (life_only() + gone_only(guid=CHICKEN, label=CHICKEN_LABEL))
        report = run(host(1000), client_text)
        self.assertEqual(verdict(report), 'CLIENT_IDENTITY_MISMATCH')

    def test_gone_wire_must_match_the_owner_wire(self):
        client_text = (life_only() + gone_only(wire=8))
        report = run(host(1000), client_text)
        self.assertEqual(verdict(report), 'CLIENT_IDENTITY_MISMATCH')

    def test_gone_instance_must_match_the_watched_instance(self):
        client_text = (life_only() + gone_only(instance=77))
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        # 同一 wire 上 LIFE(42) 与 GONE(77)：后者没有对应 lifetime，按孤儿处理，这一具仍无终点，
        # 所以是「未核验」而不是「那具副本已消失」。
        self.assertEqual(entry['verdict'], 'NO_LIFECYCLE_END')
        self.assertEqual(report['status'], 'blocked')
        orphans = [row for row in report['clientOrphanGones'] if row['instance'] == 77]
        self.assertEqual(len(orphans), 1)

    def test_orphan_gone_alone_cannot_stand_in_for_a_lifetime(self):
        report = run(host(1000), gone_only(instance=42, tc=1200))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'NO_CLIENT_WATCH')
        self.assertEqual(len(report['clientOrphanGones']), 1)
        self.assertEqual(report['status'], 'blocked')

    # ------------------------------------------------------------- LIFE-END 合同
    def test_missing_gone_with_full_window_is_unverifiable(self):
        report = run(host(1000), client(life_tc=1000, end_tc=1800, end_gone=0,
                                        last_alive=1790, last_drawn=1700))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'NO_GONE_IN_WINDOW')
        self.assertEqual(entry['observationBracketMs'], 800)
        self.assertEqual(report['status'], 'blocked')

    def test_window_closing_before_500ms_is_not_a_pass(self):
        report = run(host(1000), client(life_tc=1000, end_tc=1300, end_gone=0,
                                        last_alive=1290, last_drawn=1200))
        self.assertEqual(verdict(report), 'WINDOW_TOO_SHORT')
        self.assertEqual(report['status'], 'blocked')

    def test_no_gone_and_no_end_is_unverifiable(self):
        report = run(host(1000), client(life_tc=1000))
        self.assertEqual(verdict(report), 'NO_LIFECYCLE_END')
        self.assertEqual(report['status'], 'blocked')

    def test_end_with_gone_zero_after_a_gone_is_contradictory(self):
        body = end_only(gone=0, polls=120, last_alive=1199, last_drawn=1100, tc=1800)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        self.assertEqual(verdict(report), 'END_INCONSISTENT')

    def test_end_polls_must_match_the_gone(self):
        body = end_only(gone=1, polls=91, last_alive=1199, last_drawn=1100, tc=1800)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        self.assertEqual(verdict(report), 'END_INCONSISTENT')

    def test_end_before_gone_is_contradictory(self):
        body = end_only(gone=1, polls=120, last_alive=1199, last_drawn=1100, tc=1100)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        self.assertEqual(verdict(report), 'END_INCONSISTENT')

    def test_consistent_end_keeps_the_pass(self):
        body = end_only(gone=1, polls=120, last_alive=1199, last_drawn=1100, tc=1800)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(entry['lifeEndTc'], 1800)

    # ------------------------------------------------------------------ bind 合同
    def test_legal_late_bind_completes_an_object_less_life(self):
        # 合法：obj 来源先登记 wire=-1，随后同 instance 补 7，再 GONE(7)。
        client_text = (life_only(wire=-1, instance=42, tc=1000, key='obj=42')
                       + bind_only(wire=7, instance=42, tc=1050)
                       + gone_only(wire=7, instance=42, tc=1200))
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(entry['ownerWireId'], 7)
        self.assertEqual(report['status'], 'passed')

    def test_bind_to_a_different_wire_is_a_conflict(self):
        client_text = (life_only(wire=7, instance=42, tc=1000)
                       + bind_only(wire=9, instance=42, tc=1050)
                       + gone_only(wire=7, instance=42, tc=1200))
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'BIND_CONFLICT')
        self.assertEqual(report['status'], 'blocked')

    def test_bind_for_an_unknown_instance_is_rejected(self):
        body = bind_only(wire=7, instance=999, tc=1050)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')      # 恶意 bind 不能破坏合法那一具
        rejected = [row for row in report['clientRejectedRows']
                    if row['kind'] == 'unknown-instance' and row['row']['instance'] == 999]
        self.assertEqual(len(rejected), 1)

    def test_bind_guid_mismatch_is_rejected_not_applied(self):
        body = bind_only(guid=CHICKEN, wire=9, instance=42, tc=1050)
        client_text = life_only(wire=-1, instance=42, tc=1000, key='obj=42') + body
        report = run(host(1000), client_text)
        # 没有任何一具绑到 wire 7：不猜，判未观测。
        self.assertEqual(verdict(report), 'NO_CLIENT_WATCH')

    # ------------------------------------------------------------ 重复与歧义
    def test_duplicate_lifetime_for_one_instance_fails_closed(self):
        client_text = (life_only(tc=1000) + life_only(tc=1100) + gone_only(tc=1200))
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'DUPLICATE_LIFETIME')
        self.assertEqual(report['status'], 'blocked')

    def test_two_lifetimes_on_one_wire_fail_closed(self):
        body = life_only(instance=43, tc=1010)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, body=body))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'AMBIGUOUS_WIRE_ID')
        self.assertEqual(entry['instances'], [42, 43])

    def test_same_guid_other_wire_id_does_not_substitute(self):
        other = life_only(wire=99, instance=43, tc=1000)
        report = run(host(1000), client(life_tc=1000, gone_tc=1200, wire=99, instance=42,
                                        body=other))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'NO_CLIENT_WATCH')
        self.assertEqual(entry.get('sameGuidWireIds'), [99])
        self.assertEqual(report['status'], 'blocked')

    # --------------------------------------------------- erase / control 不自动通过
    def test_erase_is_reported_separately_and_never_passes_the_ticket(self):
        report = run(host(1000, method='erase'),
                     client(life_tc=1000, end_tc=1800, end_gone=0, last_alive=1790))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'METHOD_ERASE')
        self.assertTrue(entry['observationOnly'])
        self.assertEqual(report['erase'], [MOUSER])
        self.assertEqual(report['criterionEntries'], 0)
        self.assertEqual(report['status'], 'partial')      # 空集不能当通过

    def test_control_with_death_clip_is_observation_only(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=9000,
                                        last_alive=8990, last_drawn=8000), noclip={})
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'CONTROL')
        self.assertEqual(entry['deltaMs'], 8000)
        self.assertTrue(entry['observationOnly'])
        self.assertEqual(report['control'], [MOUSER])
        self.assertEqual(report['status'], 'partial')

    def test_terminal_gone_without_a_wire_is_rejected(self):
        # v2 反例 1：`_client_identity_problem` 只在 row.wireId >= 0 时才比较 wire，于是
        # LIFE(wire7) + GONE(wire=-1) 同一 instance 会被判 OK。终点证据必须带确定 wire。
        client_text = life_only(wire=7, instance=42, tc=1000) + gone_only(
            wire=-1, instance=42, tc=1200, last_alive=1199, last_drawn=1100, polls=5)
        report = run(host(1000), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'CLIENT_IDENTITY_MISMATCH')
        self.assertEqual(entry['reason'], 'terminal-row-without-wire')
        self.assertEqual(report['status'], 'blocked')

    def test_terminal_end_without_a_wire_is_rejected(self):
        body = end_only(wire=-1, instance=42, tc=1800, gone=0, polls=120,
                        last_alive=1790, last_drawn=1700)
        report = run(host(1000), client(life_tc=1000, body=body))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'CLIENT_IDENTITY_MISMATCH')
        self.assertEqual(entry['kind'], 'end')

    def test_legal_bind_across_tick_wrap_is_accepted(self):
        # v2 反例 2：bind 次序用原始 tc 比较，回绕时把合法 bind 误拒。
        # LIFE wire=-1 tc=0xFFFFFF00 → BIND wire=7 tc=0x10 → GONE tc=0x50，delta = 336 ms。
        k = 0xFFFFFF00
        client_text = (
            life_only(wire=-1, instance=42, tc=k, key='obj=42')
            + bind_only(wire=7, instance=42, tc=0x10)
            + gone_only(wire=7, instance=42, tc=0x50, last_alive=0x4F, last_drawn=0x28, polls=5))
        report = run(host(k), client_text)
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')
        self.assertEqual(entry['deltaMs'], 336)
        self.assertEqual(entry['ownerWireId'], 7)
        self.assertEqual(report['status'], 'passed')

    def test_no_active_draw_evidence_is_not_a_pixel_pass(self):
        report = run(host(1000), client(life_tc=1000, gone_tc=1200,
                                        last_alive=1199, last_drawn=-1))
        entry = report['perGuid'][MOUSER]
        self.assertEqual(entry['verdict'], 'OK')       # 生命周期成立
        self.assertEqual(entry['drawnEvidence'], 'none')
        self.assertFalse(report['pixelAcceptance'])


ROSTER_SOURCE = Path(__file__).resolve().parent / 'RealPlayEnemyRoster.cs'


def _poll_body(text):
    """抽出 `EnemyRosterRootLifePoll` 的方法体，用于静态接线断言。

    这是**源码文本**检查，不是运行证据：它只证明夹具把一次 poll 记成一次采样事务，
    不证明游戏里 Poll 被调用过、也不证明任何一具副本真的消失。
    注释行会被去掉，避免说明文字里的示例调用被当成真实调用计数。
    """
    marker = 'private void EnemyRosterRootLifePoll()'
    start = text.index(marker)
    # 方法体以第一个顶格 `    }` 结束（4 空格缩进的类成员边界）。
    end = text.index('\n    }\n', start)
    body = text[start:end]
    return '\n'.join(line for line in body.splitlines()
                     if not line.lstrip().startswith('//'))


class PollSamplingTransactionWiringTests(unittest.TestCase):
    """v3：同一次 poll 的 lastAlive/lastDrawn/GONE.tc 必须来自**一次**时钟读取。

    背景：`EnemyRosterClock()` 是 `Environment.TickCount`（约 15.6 ms 一跳）。旧实现每写一个
    字段就调一次，同一次采样跨过跳变会合法地产生 `lastDrawnTc > lastAliveTc`，而分析器的字段门
    会把它判成 FIELD_CONFLICT。v3 把记录协议定为「一次 poll = 一次采样事务」。
    """

    @classmethod
    def setUpClass(cls):
        cls.text = ROSTER_SOURCE.read_text(encoding='utf-8-sig')
        cls.body = _poll_body(cls.text)

    def test_roster_source_is_the_one_beside_this_test(self):
        self.assertTrue(ROSTER_SOURCE.exists(), str(ROSTER_SOURCE))

    def test_poll_captures_exactly_one_clock_read(self):
        self.assertEqual(self.body.count('EnemyRosterClock()'), 1,
                         '同一次 poll 只允许一次 EnemyRosterClock()')
        self.assertIn('long sampleTc = EnemyRosterClock();', self.body)

    def test_sample_tc_is_bound_to_all_three_fields(self):
        self.assertIn('life.lastAliveTc = sampleTc;', self.body)
        self.assertIn('life.lastDrawnTc = sampleTc;', self.body)
        # GONE 行的 tc 也只能用同一个采样值，不能再单独读一次时钟。
        self.assertIn('" tc=" + sampleTc', self.body)

    def test_no_field_writes_its_own_clock_read(self):
        self.assertNotIn('lastAliveTc = EnemyRosterClock()', self.body)
        self.assertNotIn('lastDrawnTc = EnemyRosterClock()', self.body)
        self.assertNotIn('" tc=" + EnemyRosterClock()', self.body)

    def test_drawn_still_gated_by_the_read_only_draw_check(self):
        # 采样事务化没有改变「是否在绘制」的判据本身。
        self.assertIn('if (EnemyRosterRootDrawn(life.actor)) life.lastDrawnTc = sampleTc;', self.body)

    def test_gone_flag_still_set_once_and_poll_count_unchanged(self):
        self.assertEqual(self.body.count('life.polls++;'), 1)
        self.assertEqual(self.body.count('life.gone = true;'), 1)
        self.assertEqual(self.body.count('if (life.gone) continue;'), 1)


if __name__ == '__main__':
    unittest.main(verbosity=2)
