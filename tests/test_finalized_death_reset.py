"""#370 静态接线回归：终局死亡捕获候选（finalizedHostDeaths）的楼层级清理边界。

这是**源码结构测试**，不是 Unity/实机时序测试：它只读 src/EtgMultiplayerMod.cs，
断言唯一的 `ClearEnemies` 方法体内确实有一处 `finalizedHostDeaths.Clear()`，且位置在
`enemyStates.Clear()` 之后、`nextEnemyId = 0` 之前，同时 TTL 清理与 capture/sweep 的
取用路径保持原样。它不执行产品代码，也不能证明运行时没有跨层残留；那条运行时结论
（v-capture-reset）在本次改动前仍是 unverifiable。负控（删除该 clear 行、把它移到
id 重置之后）在内存中的源码文本上做，期望全部判定为不合规，用来证明本测试会红。
"""
import hashlib
import unittest
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[1]
SOURCE = PROJECT / "src" / "EtgMultiplayerMod.cs"

CLEAR_ENEMIES = "private void ClearEnemies()"
PRUNE = "private void PruneFinalizedHostDeaths()"
CAPTURE = "private void CaptureFinalizedDeath(HealthHaver health)"
SWEEP = "private void BroadcastEnemySnap()"

CACHE_CLEAR = "finalizedHostDeaths.Clear();"
ENEMY_STATES_CLEAR = "enemyStates.Clear();"
ID_RESET = "nextEnemyId = 0;"

# 旧注释把 TTL 说成“id 不会再回来”，该描述不成立：换层时 id 会从 0 重新分配。
STALE_CLAIM = "身体已经销毁、id 不会再回来"


def _skip_literal(text, index):
    """index 指向字面量/注释的起始位置，返回它之后的下标。"""
    char = text[index]
    if char == "/":
        if text.startswith("//", index):
            end = text.find("\n", index)
            return len(text) if end < 0 else end
        if text.startswith("/*", index):
            end = text.find("*/", index + 2)
            return len(text) if end < 0 else end + 2
        raise AssertionError("not a literal: " + repr(text[index:index + 8]))
    if char == "@" and text.startswith('@"', index):
        cursor = index + 2
        while cursor < len(text):
            if text[cursor] == '"':
                if text.startswith('""', cursor):
                    cursor += 2
                    continue
                return cursor + 1
            cursor += 1
        return len(text)
    if char == '"':
        cursor = index + 1
        while cursor < len(text):
            if text[cursor] == "\\":
                cursor += 2
                continue
            if text[cursor] == '"':
                return cursor + 1
            cursor += 1
        return len(text)
    if char == "'":
        cursor = index + 1
        while cursor < len(text):
            if text[cursor] == "\\":
                cursor += 2
                continue
            if text[cursor] == "'":
                return cursor + 1
            cursor += 1
        return len(text)
    raise AssertionError("not a literal: " + repr(text[index:index + 8]))


def method_body(text, signature):
    """返回唯一方法签名的花括号体内文；签名必须恰好出现一次。"""
    if text.count(signature) != 1:
        raise AssertionError("方法签名不唯一: " + signature)
    index = text.index(signature) + len(signature)
    while index < len(text) and text[index] not in "{;":
        index += 1
    if index >= len(text) or text[index] != "{":
        raise AssertionError("找不到方法体: " + signature)
    depth = 0
    start = index
    while index < len(text):
        char = text[index]
        if char in '"' or (char == "@" and text.startswith('@"', index)):
            index = _skip_literal(text, index)
            continue
        if char == "/" and (text.startswith("//", index) or text.startswith("/*", index)):
            index = _skip_literal(text, index)
            continue
        if char == "{":
            depth += 1
        elif char == "}":
            depth -= 1
            if depth == 0:
                return text[start + 1:index]
        index += 1
    raise AssertionError("花括号不平衡: " + signature)


def one_of(body, snippet):
    if body.count(snippet) != 1:
        raise AssertionError("应恰好出现一次: %r (实际 %d)" % (snippet, body.count(snippet)))
    return body.index(snippet)


def reset_is_wired(text):
    """唯一 ClearEnemies 体内：先清 enemyStates，再清捕获，最后才归零 id。"""
    body = method_body(text, CLEAR_ENEMIES)
    states = one_of(body, ENEMY_STATES_CLEAR)
    cache = one_of(body, CACHE_CLEAR)
    reset = one_of(body, ID_RESET)
    return states < cache < reset


def require_wired(text):
    if not reset_is_wired(text):
        raise AssertionError("ClearEnemies 的捕获清理不在 enemyStates 之后 / id 重置之前")


def prune_keeps_ttl(text):
    body = method_body(text, PRUNE)
    return ("DeathDescriptorTtl" in body
            and "kv.Value.at" in body
            and "finalizedHostDeaths.Remove" in body)


def capture_and_sweep_still_use_cache(text):
    capture = method_body(text, CAPTURE)
    sweep = method_body(text, SWEEP)
    return ("finalizedHostDeaths[id] = record;" in capture
            and "finalizedHostDeaths.ContainsKey(id)" in capture
            and "finalizedHostDeaths.TryGetValue(kv.Key, out finalized)" in sweep
            and "finalizedHostDeaths.Remove(kv.Key)" in sweep)


class FinalizedDeathResetTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = SOURCE.read_text(encoding="utf-8-sig")
        cls.digest = hashlib.sha256(SOURCE.read_bytes()).hexdigest()

    def test_static_only(self):
        # 边界声明：本文件不启动子进程、不加载 Unity、不构建也不运行产品；
        # 它只读上面这条源码路径。运行时跨层行为据此并未被验证。
        self.assertFalse({"subprocess", "shutil", "multiprocessing"} & set(globals()))
        self.assertTrue(SOURCE.is_file())
        self.assertGreater(len(self.text), 0)

    def test_single_clear_enemies_body(self):
        self.assertEqual(self.text.count(CLEAR_ENEMIES), 1)

    def test_clear_runs_after_enemy_states_and_before_id_reset(self):
        self.assertTrue(reset_is_wired(self.text))

    def test_clear_is_unique_in_floor_reset(self):
        self.assertEqual(method_body(self.text, CLEAR_ENEMIES).count(CACHE_CLEAR), 1)
        # 楼层级清理之外不许再多出一条“顺手清空”，否则 capture 与 sweep 的窗口会被改写。
        self.assertEqual(self.text.count(CACHE_CLEAR), 1)

    def test_prune_keeps_ttl(self):
        self.assertTrue(prune_keeps_ttl(self.text))
        # TTL 清理必须仍挂在世界 tick 的 prune 段里，才谈得上“同层残条由 TTL 兜底”。
        self.assertIn("PruneFinalizedHostDeaths();", self.text)

    def test_capture_and_sweep_still_use_cache(self):
        self.assertTrue(capture_and_sweep_still_use_cache(self.text))

    def test_stale_id_claim_removed(self):
        self.assertNotIn(STALE_CLAIM, self.text)

    def test_negative_control_without_clear_is_red(self):
        mutated = self.text.replace(CACHE_CLEAR, "// removed by negative control", 1)
        self.assertNotEqual(mutated, self.text)
        with self.assertRaises(AssertionError):
            require_wired(mutated)

    def test_negative_control_clear_after_id_reset_is_red(self):
        mutated = self.text.replace(CACHE_CLEAR + "\n", "", 1)
        self.assertNotEqual(mutated, self.text)
        mutated = mutated.replace(ID_RESET, ID_RESET + "\n            " + CACHE_CLEAR, 1)
        self.assertEqual(mutated.count(CACHE_CLEAR), 1)
        with self.assertRaises(AssertionError):
            require_wired(mutated)

    def test_negative_control_clear_before_enemy_states_is_red(self):
        mutated = self.text.replace(CACHE_CLEAR + "\n", "", 1)
        self.assertNotEqual(mutated, self.text)
        mutated = mutated.replace(ENEMY_STATES_CLEAR,
                                  CACHE_CLEAR + "\n            " + ENEMY_STATES_CLEAR, 1)
        self.assertEqual(mutated.count(CACHE_CLEAR), 1)
        with self.assertRaises(AssertionError):
            require_wired(mutated)


if __name__ == "__main__":
    unittest.main()
