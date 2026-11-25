using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public enum KeyCode { None, Backspace, Delete, LeftControl, RightControl, V, A, C, X, Insert, LeftArrow, RightArrow }
    public static class Time { public static int frameCount; public static float unscaledTime; }
    public static class Input
    {
        public static string inputString = "";
        public static readonly HashSet<KeyCode> Held = new HashSet<KeyCode>();
        public static bool GetKey(KeyCode key) { return Held.Contains(key); }
    }
}

public class dfList<T> : List<T> { }
public class dfRenderData { public object Material; }
public class dfFontBase { public object Material = new object(); }
public interface IDFMultiRender { dfList<dfRenderData> RenderMultiple(); }
public static class dfGUIManager { public static dfTextbox ActiveControl; }
public class dfKeyEventArgs
{
    public UnityEngine.KeyCode KeyCode;
    public char Character;
    public bool Control, Shift, Used;
    public void Use() { Used = true; }
}

public class dfTextbox
{
    protected string text = "";
    private int cursor, selectionStart, selectionEnd;
    public bool ReadOnly, IsEnabled = true, IsVisible = true;
    public int MaxLength = 64, TextChanges, BaseClipboardPastes, CursorSets;
    public readonly List<string> NativeCalls = new List<string>();
    public dfFontBase Font = new dfFontBase();
    public int CursorIndex { get { return cursor; } set { CursorSets++; cursor = Math.Max(0, Math.Min(value, text.Length)); } }
    public int SelectionStart
    {
        get { return selectionStart; }
        set { selectionStart = Math.Max(0, Math.Min(value, text.Length)); selectionEnd = Math.Max(selectionEnd, selectionStart); }
    }
    public int SelectionEnd
    {
        get { return selectionEnd; }
        set { selectionEnd = Math.Max(0, Math.Min(value, text.Length)); selectionStart = Math.Max(selectionStart, selectionEnd); }
    }
    public int SelectionLength { get { return selectionEnd - selectionStart; } }
    public string SelectedText { get { return text.Substring(selectionStart, SelectionLength); } }
    public string Text
    {
        get { return text; }
        set { text = value.Substring(0, Math.Min(value.Length, MaxLength)).Replace('\t', ' '); cursor = 0; }
    }
    public virtual void Update() { }
    public dfList<dfRenderData> RenderMultiple()
    {
        return new dfList<dfRenderData> { new dfRenderData(), new dfRenderData() };
    }
    public void ClearSelection() { selectionStart = selectionEnd = 0; }
    public void SelectAll() { selectionStart = 0; selectionEnd = text.Length; CursorIndex = 0; }
    public void DeleteSelection()
    {
        NativeCalls.Add("DeleteSelection");
        if (SelectionLength == 0) return;
        text = text.Remove(selectionStart, SelectionLength);
        CursorIndex = selectionStart;
        ClearSelection();
        OnTextChanged();
    }
    public void DeletePreviousChar()
    {
        NativeCalls.Add("DeletePreviousChar");
        if (SelectionLength > 0) { DeleteSelection(); return; }
        ClearSelection();
        if (cursor == 0) return;
        text = text.Remove(--cursor, 1);
        OnTextChanged();
    }
    public void DeleteNextChar()
    {
        NativeCalls.Add("DeleteNextChar");
        ClearSelection();
        if (cursor == text.Length) return;
        text = text.Remove(cursor, 1);
        OnTextChanged();
    }
    private static bool Separator(char character)
    {
        return char.IsWhiteSpace(character) || char.IsSeparator(character) || char.IsPunctuation(character);
    }
    private int PreviousWord()
    {
        int target = cursor;
        while (target > 0 && Separator(text[target - 1])) target--;
        while (target > 0 && !Separator(text[target - 1])) target--;
        return target;
    }
    private int NextWord()
    {
        int target = cursor;
        while (target < text.Length && !Separator(text[target])) target++;
        if (target == text.Length) return cursor;
        while (target < text.Length && Separator(text[target])) target++;
        return target;
    }
    public void MoveCursorToPreviousWord() { ClearSelection(); CursorIndex = PreviousWord(); }
    public void MoveCursorToNextWord() { ClearSelection(); CursorIndex = NextWord(); }
    public void DeletePreviousWord()
    {
        NativeCalls.Add("DeletePreviousWord");
        ClearSelection();
        int target = PreviousWord();
        if (target == cursor) target = 0;
        if (cursor == 0) return;
        text = text.Remove(target, cursor - target);
        CursorIndex = target;
        OnTextChanged();
    }
    public void DeleteNextWord()
    {
        NativeCalls.Add("DeleteNextWord");
        ClearSelection();
        int target = NextWord();
        if (target == cursor) target = text.Length;
        if (cursor == text.Length) return;
        text = text.Remove(cursor, target - cursor);
        OnTextChanged();
    }
    public void PasteAtCursor(string value)
    {
        NativeCalls.Add("PasteAtCursor");
        BaseClipboardPastes++;
        DeleteSelection();
        int inserted = 0;
        foreach (char character in value)
        {
            if (character < ' ') continue;
            text = text.Insert(cursor + inserted, character.ToString());
            inserted++;
        }
        int target = cursor + inserted;
        text = text.Substring(0, Math.Min(MaxLength, text.Length));
        CursorIndex = target;
        OnTextChanged();
    }
    protected virtual void OnKeyPress(dfKeyEventArgs args)
    {
        if (ReadOnly || args.Used || char.IsControl(args.Character)) return;
        DeleteSelection();
        if (text.Length < MaxLength)
        {
            text = text.Insert(cursor, args.Character.ToString());
            cursor++;
            OnTextChanged();
        }
        args.Use();
    }
    protected virtual void OnKeyDown(dfKeyEventArgs args)
    {
        if (ReadOnly || args.Used) return;
        if (args.KeyCode == UnityEngine.KeyCode.Insert && args.Shift) PasteAtCursor("native clipboard");
        else if (args.KeyCode == UnityEngine.KeyCode.LeftArrow) { ClearSelection(); CursorIndex--; }
        else if (args.KeyCode == UnityEngine.KeyCode.RightArrow) { ClearSelection(); CursorIndex++; }
        else return;
        args.Use();
    }
    protected virtual void OnTextChanged() { TextChanges++; }
    protected void Invalidate() { }
    public void DispatchKeyDown(dfKeyEventArgs args) { OnKeyDown(args); }
    public void DispatchKeyPress(dfKeyEventArgs args) { OnKeyPress(args); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
    }
    public static class ClipboardBridge
    {
        public static string Value;
        public static bool Accept = true;
        public static string GetText() { return Value; }
        public static bool SetText(string value)
        {
            if (!Accept) return false;
            Value = value;
            return true;
        }
    }
}
