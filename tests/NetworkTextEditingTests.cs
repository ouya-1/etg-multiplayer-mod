using System;
using EtgMultiplayer;
using UnityEngine;

internal static class NetworkTextEditingTests
{
    private const string Face = "\uD83D\uDE00";
    private static int checks, failures;

    private static void Check(bool result, string label)
    {
        checks++;
        if (!result) { failures++; Console.WriteLine("FAIL " + label); }
    }
    private static NetworkAddressTextbox Box(string value, int cursor)
    {
        Time.frameCount++;
        Time.unscaledTime = Time.frameCount;
        Input.Held.Clear();
        Input.inputString = "";
        NetworkAddressTextbox box = new NetworkAddressTextbox();
        box.Text = value;
        box.CursorIndex = cursor;
        dfGUIManager.ActiveControl = box;
        return box;
    }
    private static void Selection(dfTextbox box, int start, int end)
    {
        box.SelectionEnd = end;
        box.SelectionStart = start;
    }
    private static bool Whole(string value)
    {
        for (int index = 0; index < value.Length; index++)
        {
            if (char.IsLowSurrogate(value[index])) return false;
            if (!char.IsHighSurrogate(value[index])) continue;
            if (index + 1 == value.Length || !char.IsLowSurrogate(value[++index])) return false;
        }
        return true;
    }
    private static void State(NetworkAddressTextbox box, string expected, int cursor, string label)
    {
        Check(box.Text == expected, label + ":text");
        Check(box.CursorIndex == cursor, label + ":cursor");
        Check(Whole(box.Text), label + ":whole");
    }
    private static void DeleteCases()
    {
        NetworkAddressTextbox box = Box("房" + Face, 3);
        box.ApplyEditKey(KeyCode.Backspace, false);
        State(box, "房", 1, "backspace-pair");
        box = Box("房" + Face, 1);
        box.ApplyEditKey(KeyCode.Delete, false);
        State(box, "房", 1, "delete-pair");
        foreach (KeyCode key in new[] { KeyCode.Backspace, KeyCode.Delete })
        {
            box = Box("A" + Face + "B", 2);
            box.ApplyEditKey(key, false);
            State(box, "AB", 1, "middle-pair-" + key);
            foreach (bool control in new[] { false, true })
                foreach (int start in new[] { 1, 2 })
                {
                    box = Box("A" + Face + "B", 3);
                    Selection(box, start, start + 1);
                    box.ApplyEditKey(key, control);
                    State(box, "AB", 1, "partial-selection-" + key + control + start);
                    Check(box.SelectionLength == 0, "selection-cleared");
                }
        }
        box = Box("中文abc", 3);
        box.ApplyEditKey(KeyCode.Backspace, false);
        State(box, "中文bc", 2, "ascii-backspace");
        box = Box("中文abc", 0);
        box.ApplyEditKey(KeyCode.Delete, false);
        State(box, "文abc", 0, "chinese-delete");
        box = Box("abcd", 4);
        box.ApplyEditKey(KeyCode.Backspace, false);
        box.ApplyEditKey(KeyCode.Backspace, false);
        State(box, "abc", 3, "same-frame-dedup");
        box.CursorIndex = 0;
        box.ApplyEditKey(KeyCode.Delete, false);
        State(box, "bc", 0, "same-frame-other-key");
        box = Box("one two", 7);
        box.ApplyEditKey(KeyCode.Backspace, true);
        State(box, "one ", 4, "control-previous-word");
        box = Box("one two", 0);
        box.ApplyEditKey(KeyCode.Delete, true);
        State(box, "two", 0, "control-next-word");
        box = Box("中文", 0);
        box.ApplyEditKey(KeyCode.Delete, true);
        State(box, "", 0, "control-word-native-end-fallback");
        box = Box("A" + Face + "B", 2);
        box.ApplyEditKey(KeyCode.Backspace, true);
        State(box, "B", 0, "control-word-middle-pair");
        box = Box("A" + Face + "B", 2);
        box.ApplyEditKey(KeyCode.Delete, true);
        State(box, "A", 1, "control-next-middle-pair");
        box = Box("ab", 0);
        box.ApplyEditKey(KeyCode.Backspace, false);
        State(box, "ab", 0, "backspace-start");
        box.CursorIndex = 2;
        box.ApplyEditKey(KeyCode.Delete, false);
        State(box, "ab", 2, "delete-end");
        box = Box("abc", 3);
        box.ReadOnly = true;
        Check(!box.ApplyEditKey(KeyCode.Backspace, false), "readonly-refused");
        State(box, "abc", 3, "readonly-unchanged");
        box.ReadOnly = false;
        box.IsEnabled = false;
        Check(!box.ApplyEditKey(KeyCode.Delete, false), "disabled-refused");
    }
    private static void PasteCases()
    {
        NetworkAddressTextbox box = Box(new string('x', 63), 63);
        box.PasteAtCursor(Face);
        State(box, new string('x', 63), 63, "paste-pair-over-capacity");
        box = Box(new string('x', 62), 62);
        box.PasteAtCursor(Face);
        State(box, new string('x', 62) + Face, 64, "paste-pair-exact-capacity");
        box = Box(new string('x', 62) + Face, 0);
        box.PasteAtCursor("y");
        State(box, "y" + new string('x', 62), 1, "paste-clips-existing-pair");
        box = Box("A" + Face + "B", 2);
        box.PasteAtCursor("中");
        State(box, "A中" + Face + "B", 2, "paste-middle-caret");
        box = Box("A" + Face + "B", 3);
        Selection(box, 2, 3);
        box.PasteAtCursor("中");
        State(box, "A中B", 2, "paste-half-selection");
        box = Box("abcd", 2);
        box.MaxLength = 5;
        box.PasteAtCursor("XYZ");
        State(box, "abXYZ", 5, "native-ascii-tail-clipping");
        box = Box("中文", 1);
        box.PasteAtCursor("A\nB\tC");
        State(box, "中ABC文", 4, "native-control-filter");
        box = Box("abcdef", 6);
        Selection(box, 1, 4);
        box.PasteAtCursor("");
        State(box, "aef", 1, "native-empty-selection-paste");
    }
    private static void InputCases()
    {
        EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        NetworkAddressTextbox box = Box(new string('x', 63), 63);
        ClipboardBridge.Value = Face;
        dfKeyEventArgs args = new dfKeyEventArgs { KeyCode = KeyCode.Insert, Shift = true };
        box.DispatchKeyDown(args);
        State(box, new string('x', 63), 63, "synthetic-shift-insert");
        Check(args.Used && box.BaseClipboardPastes == 0, "synthetic-shift-insert-intercepted");
        box = Box("A" + Face + "B", 3);
        Selection(box, 1, 2);
        args = new dfKeyEventArgs { Character = '中' };
        box.DispatchKeyPress(args);
        State(box, "A中B", 2, "native-character-selection");
        Check(args.Used, "native-character-consumed");
        box = Box("A" + Face + "B", 2);
        box.DispatchKeyPress(new dfKeyEventArgs { Character = 'q' });
        State(box, "Aq" + Face + "B", 2, "native-character-middle-caret");
        box = Box("A" + Face + "B", 3);
        Selection(box, 2, 3);
        box.DispatchKeyDown(new dfKeyEventArgs { KeyCode = KeyCode.X, Control = true });
        State(box, "AB", 1, "control-cut-half-selection");
        Check(ClipboardBridge.Value == Face, "cut-copies-whole-pair");
        box = Box("A" + Face + "B", 3);
        Selection(box, 1, 2);
        box.DispatchKeyPress(new dfKeyEventArgs { Character = '\x03' });
        Check(ClipboardBridge.Value == Face && box.SelectionStart == 1 && box.SelectionEnd == 2,
            "copy-half-selection-readonly");
        box = Box("A" + Face + "B", 3);
        Selection(box, 2, 3);
        ClipboardBridge.Accept = false;
        Check(!EtgMultiplayerPlugin.Instance.AddressClipboardShortcut(box, '\x18'), "cut-clipboard-refused");
        State(box, "A" + Face + "B", 3, "cut-refusal-preserves-text");
        Check(box.SelectionStart == 2 && box.SelectionEnd == 3, "cut-refusal-preserves-selection");
        ClipboardBridge.Accept = true;
        box = Box("中", 1);
        ClipboardBridge.Value = "文";
        box.DispatchKeyPress(new dfKeyEventArgs { Character = '\x16' });
        box.DispatchKeyDown(new dfKeyEventArgs { KeyCode = KeyCode.V, Control = true });
        State(box, "中文", 2, "clipboard-frame-dedup");
        box = Box("", 0);
        ClipboardBridge.Value = new string(' ', 64) + new string('x', 31) + Face;
        box.DispatchKeyPress(new dfKeyEventArgs { Character = '\x16' });
        State(box, new string('x', 31), 31, "cleaner-limit-before-trim");
        box = Box("前后", 1);
        ClipboardBridge.Value = new string(' ', 64) + new string('x', 31) + Face;
        box.DispatchKeyPress(new dfKeyEventArgs { Character = '\x16' });
        State(box, "前" + new string('x', 31) + "后", 32, "cleaner-limit-middle-paste");
        box = Box("中文abc", 5);
        box.DispatchKeyDown(new dfKeyEventArgs { KeyCode = KeyCode.A, Control = true });
        Check(box.SelectedText == "中文abc" && box.CursorIndex == 0, "native-select-all");
        box = Box("A" + Face, 3);
        Input.Held.Add(KeyCode.Backspace);
        box.DispatchKeyDown(new dfKeyEventArgs { KeyCode = KeyCode.Backspace });
        box.Update();
        State(box, "A", 1, "keydown-update-dedup");
        box = Box("A" + Face, 3);
        Input.inputString = "\b";
        box.Update();
        State(box, "A", 1, "inputstring-backspace");
        box = Box("abcd", 4);
        Input.Held.Add(KeyCode.Backspace);
        box.Update();
        Time.frameCount++;
        Time.unscaledTime += 0.1f;
        box.Update();
        State(box, "abc", 3, "held-key-before-repeat");
        Time.frameCount++;
        Time.unscaledTime += 0.31f;
        box.Update();
        State(box, "ab", 2, "held-key-repeat");
    }
    private static void ClipboardCleanCases()
    {
        Check(ClipboardText.Clean(null) == "", "cleaner-null");
        Check(ClipboardText.Clean("") == "", "cleaner-empty");
        Check(ClipboardText.Clean("109775241969001753") == "109775241969001753", "cleaner-steam-id");
        Check(ClipboardText.Clean("  192.168.1.5:7777 \r\n") == "192.168.1.5:7777", "cleaner-ip-trim");
        Check(ClipboardText.Clean("ab\tcd\nef\u0007") == "abcdef", "cleaner-controls");
        Check(ClipboardText.Clean(new string('a', 200)) == new string('a', ClipboardText.MaxPasteLength),
            "cleaner-ascii-capacity");
        Check(ClipboardText.Clean("\0\t\r\n\u007F") == "", "cleaner-controls-only");
        Check(ClipboardText.Clean(" 中\u007F文 ") == "中文", "cleaner-chinese-del-trim");
        Check(ClipboardText.Clean(new string(' ', 96) + "abc") == "", "cleaner-capacity-before-trim");
        Check(ClipboardText.Clean(new string('中', 100)) == new string('中', 96), "cleaner-chinese-capacity");
        Check(ClipboardText.Clean(new string('x', 94) + Face) == new string('x', 94) + Face,
            "cleaner-pair-exact-capacity");
        Check(ClipboardText.Clean(new string('x', 95) + Face + "tail") == new string('x', 95),
            "cleaner-pair-straddles-capacity");
        Check(ClipboardText.Clean(new string('x', 95) + "\r\n" + Face) == new string('x', 95),
            "cleaner-filtered-capacity");
        string cleaned = ClipboardText.Clean(new string(' ', 64) + new string('x', 31) + Face);
        Check(cleaned == new string('x', 31), "cleaner-trimmed-pair-boundary");
        Check(Whole(cleaned), "cleaner-trimmed-pair-whole");
    }
    private static void NativeEquivalence()
    {
        foreach (string value in new[] { "", "abc", "中文", "one two", "one,  two", "中文，下一词" })
            for (int cursor = 0; cursor <= value.Length; cursor++)
                for (int start = 0; start <= value.Length; start++)
                    for (int end = start; end <= value.Length; end++)
                        foreach (KeyCode key in new[] { KeyCode.Backspace, KeyCode.Delete })
                            foreach (bool control in new[] { false, true })
                            {
                                NetworkAddressTextbox current = Box(value, cursor);
                                BaselineNetworkTextEditing baseline = new BaselineNetworkTextEditing();
                                baseline.Text = value;
                                baseline.CursorIndex = cursor;
                                Selection(current, start, end);
                                Selection(baseline, start, end);
                                current.CursorSets = baseline.CursorSets = 0;
                                current.ApplyEditKey(key, control);
                                baseline.ApplyEditKey(key, control);
                                bool same = current.Text == baseline.Text && current.CursorIndex == baseline.CursorIndex
                                    && current.SelectionStart == baseline.SelectionStart && current.SelectionEnd == baseline.SelectionEnd
                                    && current.TextChanges == baseline.TextChanges && current.CursorSets == baseline.CursorSets
                                    && string.Join("|", current.NativeCalls.ToArray()) == string.Join("|", baseline.NativeCalls.ToArray());
                                Check(same, "native-delete-equivalence-" + value.Length + ":" + cursor + ":" + start + ":" + end + ":" + key + control);
                            }
        foreach (string value in new[] { "abc", "中文", "one two" })
            foreach (string paste in new[] { "", "XYZ", "中文", "A\nB\tC" })
                for (int cursor = 0; cursor <= value.Length; cursor++)
                    for (int start = 0; start <= value.Length; start++)
                        for (int end = start; end <= value.Length; end++)
                            foreach (int capacity in new[] { value.Length, value.Length + 1, 64 })
                            {
                                NetworkAddressTextbox current = Box(value, cursor);
                                dfTextbox baseline = new dfTextbox();
                                baseline.Text = value;
                                baseline.CursorIndex = cursor;
                                current.MaxLength = baseline.MaxLength = capacity;
                                Selection(current, start, end);
                                Selection(baseline, start, end);
                                current.CursorSets = baseline.CursorSets = 0;
                                current.PasteAtCursor(paste);
                                baseline.PasteAtCursor(paste);
                                bool same = current.Text == baseline.Text && current.CursorIndex == baseline.CursorIndex
                                    && current.SelectionStart == baseline.SelectionStart && current.SelectionEnd == baseline.SelectionEnd
                                    && current.TextChanges == baseline.TextChanges && current.CursorSets == baseline.CursorSets
                                    && string.Join("|", current.NativeCalls.ToArray()) == string.Join("|", baseline.NativeCalls.ToArray());
                                Check(same, "native-paste-equivalence-" + value.Length + ":" + paste.Length + ":" + cursor + ":" + start + ":" + end + ":" + capacity);
                            }
    }
    private static int Main()
    {
        DeleteCases();
        PasteCases();
        InputCases();
        ClipboardCleanCases();
        NativeEquivalence();
        Console.WriteLine("NETWORK_TEXT_EDITING checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
