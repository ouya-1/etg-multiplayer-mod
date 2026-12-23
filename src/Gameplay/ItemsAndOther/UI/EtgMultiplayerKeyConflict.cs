using System;
using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace EtgMultiplayer
{
    // Pure binding comparison: reads configured controls, never consumes input or
    // edits native bindings. A bare Mod key also overlaps a native chord using it.
    internal static class MultiplayerKeyConflict
    {
        private static readonly Dictionary<Key, KeyCode> NamedKeys = BuildNamedKeys();
        private static Dictionary<Key, KeyCode> BuildNamedKeys()
        {
            Dictionary<Key, KeyCode> result = new Dictionary<Key, KeyCode>();
            foreach (Key native in Enum.GetValues(typeof(Key)))
            {
                string name = native.ToString();
                if (name.Length == 4 && name.StartsWith("Key")) name = "Alpha" + name.Substring(3);
                else if (name.StartsWith("Pad")) name = "Keypad" + name.Substring(3);
                if (Enum.IsDefined(typeof(KeyCode), name)) result[native] = (KeyCode)Enum.Parse(typeof(KeyCode), name);
            }
            result[Key.Backquote] = KeyCode.BackQuote;
            return result;
        }
        internal static bool Matches(Key native, KeyCode key)
        {
            if (key == KeyCode.None || native == Key.None) return false;
            if (native == Key.Shift) return key == KeyCode.LeftShift || key == KeyCode.RightShift;
            if (native == Key.Control) return key == KeyCode.LeftControl || key == KeyCode.RightControl;
            if (native == Key.Alt) return key == KeyCode.LeftAlt || key == KeyCode.RightAlt;
            if (native == Key.Command) return key == KeyCode.LeftCommand || key == KeyCode.RightCommand;
            KeyCode mapped;
            return NamedKeys.TryGetValue(native, out mapped) && mapped == key;
        }

        internal static bool Overlaps(KeyCombo combo, KeyCode key)
        {
            for (int i = 0; i < combo.ExcludeCount; i++)
                if (Matches(combo.GetExclude(i), key)) return false;
            for (int i = 0; i < combo.IncludeCount; i++)
                if (Matches(combo.GetInclude(i), key)) return true;
            return false;
        }
    }
}
