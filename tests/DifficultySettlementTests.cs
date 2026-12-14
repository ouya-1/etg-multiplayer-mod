using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class DifficultySettlementTests
    {
        private static int checks;

        private static void Equal(object expected, object actual, string context)
        {
            if (!object.Equals(expected, actual))
                throw new Exception(context + ": expected " + expected + ", got " + actual);
            checks++;
        }

        public static void Main()
        {
            Equal((byte)1, DifficultySettlementFormat.ModeBitRainbow, "Rainbow");
            Equal((byte)2, DifficultySettlementFormat.ModeBitTurbo, "Turbo");
            Equal((byte)4, DifficultySettlementFormat.ModeBitChallengeStandard, "Standard");
            Equal((byte)8, DifficultySettlementFormat.ModeBitChallengeDouble, "Double");
            Equal((byte)16, DifficultySettlementFormat.ModeBitBlessedHint, "Blessed");

            // Standard and Double are exclusive in the rules: 8 flag sets x 3 challenge levels.
            for (byte flags = 0; flags < 8; flags++)
            for (byte challenge = 0; challenge < 3; challenge++)
            {
                RunDifficultyRules rules = RunDifficultyRules.CreateHell();
                if ((flags & 1) != 0) rules.Flags |= RunDifficultyRules.FlagRainbow;
                if ((flags & 2) != 0) rules.Flags |= RunDifficultyRules.FlagTurbo;
                if ((flags & 4) != 0) rules.Flags |= RunDifficultyRules.FlagBlessedHint;
                rules.ChallengeMode = challenge;
                byte expected = (byte)((flags & 3) | ((flags & 4) << 2) | (challenge << 2));
                Equal(expected, DifficultySettlementFormat.PackModesMask(rules), "pack " + expected);
            }

            foreach (bool chinese in new bool[] { false, true })
            {
                string[] presets = chinese
                    ? new string[] { "普通", "困难", "地狱", "自定义", "未知" }
                    : new string[] { "Normal", "Hard", "Hell", "Custom", "Unknown" };
                string[] names = chinese
                    ? new string[] { "彩虹", "涡轮", "标准挑战", "双倍挑战", "祝福提示" }
                    : new string[] { "Rainbow", "Turbo", "Challenge", "Double Challenge", "Blessed (hint)" };
                foreach (byte id in new byte[] { 0, 1, 2, 3, 4, 255 })
                {
                    string preset = presets[Math.Min((int)id, 4)];
                    Equal(preset, DifficultySettlementFormat.FormatPresetLabel(id, chinese), "preset " + id);
                    for (byte mask = 0; mask < 32; mask++)
                    {
                        List<string> modes = new List<string>();
                        for (int bit = 0; bit < names.Length; bit++)
                            if ((mask & (1 << bit)) != 0) modes.Add(names[bit]);
                        string expected = mask == 0 ? preset : preset + " · " + string.Join(" / ", modes.ToArray());
                        Equal(expected, DifficultySettlementFormat.FormatSettlementBadge(id, mask, chinese),
                            "badge " + id + "/" + mask);
                    }
                }
            }
            Console.WriteLine("DIFFICULTY_SETTLEMENT: {0} checks passed", checks);
        }
    }
}
