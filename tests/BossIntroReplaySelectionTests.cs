// #317 offline fixture: pure-function tests for the client boss-intro replay material.
// The runner tests/test_boss_intro_replay_selection.ps1 extracts the product pure functions
// (no Unity types) from src/EtgMultiplayerBosses.cs, compiles them with this file under csc
// -langversion:5, runs the baseline, then mutates one product line at a time and requires the
// expected FAIL to appear (mutation negative control).
using System;

public partial class EtgMultiplayerPlugin
{
    private static int checks;
    private static int failures;

    private static void Check(bool value, string name)
    {
        checks++;
        if (value) Console.WriteLine("PASS " + name);
        else { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static void MaterialChecks()
    {
        BossIntroMaterialSelection has = SelectBossIntroMaterial(true, false, true, 42,
            1.5f, -2.5f, 3.5f, 4.5f, true, false, -1, false);
        Check(has.active, "running with sprite is active");
        Check(has.recordMissing == false, "running with sprite is not a missing record");
        Check(has.introSprite == 42, "running with sprite sends the boss sprite id");
        Check(has.x == 1.5f && has.y == -2.5f && has.z == 3.5f && has.introHeight == 4.5f,
            "running with sprite sends the sprite world position and height");
        Check(has.flags == 24, "visible material sets bit3 and bit4");
        Check((has.flags & 8) != 0, "running with sprite sets bit3 (has replayable material)");
        Check(has.gunSprite == -1 && (has.flags & 32) == 0,
            "unconfirmed accessory is never sent (gunSprite=-1, bit5=0)");

        BossIntroMaterialSelection hidden = SelectBossIntroMaterial(true, false, true, 7,
            0f, 0f, 0f, 0f, false, false, -1, false);
        Check(hidden.active && (hidden.flags & 8) != 0 && (hidden.flags & 16) == 0,
            "hidden material keeps bit3 and clears bit4");
        Check(hidden.gunSprite == -1, "hidden material still sends the -1 gun field");

        BossIntroMaterialSelection missing = SelectBossIntroMaterial(true, false, false, -1,
            0f, 0f, 0f, 0f, false, false, -1, false);
        Check(!missing.active, "missing sprite is not active");
        Check(missing.recordMissing, "missing sprite records an explicit missing event");
        Check(missing.introSprite == -1 && missing.gunSprite == -1 && missing.flags == 0,
            "missing sprite sends explicit -1 fields and no flags");

        BossIntroMaterialSelection idle = SelectBossIntroMaterial(false, false, true, 5,
            0f, 0f, 0f, 0f, true, false, -1, false);
        Check(!idle.active && !idle.recordMissing && idle.flags == 0 && idle.introSprite == -1,
            "not running is not an intro and is not recorded");

        BossIntroMaterialSelection dedicated = SelectBossIntroMaterial(true, true, true, 5,
            0f, 0f, 0f, 0f, true, false, -1, false);
        Check(!dedicated.active && !dedicated.recordMissing && dedicated.introSprite == -1,
            "dedicated channel (Gull/Meduzi) keeps its own material and is not recorded as missing");

        BossIntroMaterialSelection root = SelectBossIntroMaterial(true, true, true, 42,
            1f, 2f, 3f, 4f, true, false, -1, false);
        Check(!root.active && root.flags == 0 && !root.recordMissing,
            "owned root sends metadata without a second visible clone");
        BossIntroMaterialSelection child = SelectBossIntroMaterial(true, true, true, 58,
            1f, 2f, 3f, 4f, true, false, -1, false);
        Check(!child.active && child.introSprite == -1 && !child.recordMissing,
            "already mirrored child does not add an intro clone or missing event");
        BossIntroMaterialSelection accessory = SelectBossIntroMaterial(true, false, true, 5,
            0f, 0f, 0f, 0f, true, true, 9, true);
        Check(accessory.gunSprite == 9 && (accessory.flags & 32) != 0,
            "confirmed visible accessory is sent with bit5");

        BossIntroMaterialSelection accessoryHidden = SelectBossIntroMaterial(true, false, true, 5,
            0f, 0f, 0f, 0f, true, true, 9, false);
        Check(accessoryHidden.gunSprite == -1 && (accessoryHidden.flags & 32) == 0,
            "confirmed hidden accessory is not sent (bit5=0 and gunSprite=-1)");
    }

    private static void DrawStateChecks()
    {
        BossIntroDrawState idle = SelectBossIntroDrawState(0);
        Check(!idle.draw && !idle.recordMissing, "idle frame draws nothing and records nothing");

        BossIntroDrawState runningNoMaterial = SelectBossIntroDrawState(1);
        Check(!runningNoMaterial.draw, "running without material does not draw");
        Check(runningNoMaterial.recordMissing, "running without material is an explicit missing record");

        BossIntroDrawState ownedRoot = SelectBossIntroDrawState(1, true);
        Check(!ownedRoot.draw && !ownedRoot.recordMissing,
            "owned source without generic material is not a no-material diagnostic");
        BossIntroDrawState runningMaterial = SelectBossIntroDrawState(9);
        Check(runningMaterial.draw && !runningMaterial.recordMissing,
            "running with material draws and is not a missing record");

        BossIntroDrawState gullTail = SelectBossIntroDrawState(8);
        Check(!gullTail.draw && !gullTail.recordMissing,
            "gull tail (bit3 only) is not drawn and is not a missing record");

        BossIntroDrawState visibleMaterial = SelectBossIntroDrawState(25);
        Check(visibleMaterial.draw, "running material with bit4 still draws");

        BossIntroDrawState gunMaterial = SelectBossIntroDrawState(41);
        Check(gunMaterial.draw, "running material with bit5 still draws");
    }

    private static void ContractChecks()
    {
        Check(BossIntroFieldsValid(0, -1, -1), "idle frame without material is valid");
        Check(BossIntroFieldsValid(1, -1, -1), "running frame without material is valid at the wire-contract level");
        Check(BossIntroFieldsValid(9, 12, -1), "running material frame is valid");
        Check(BossIntroFieldsValid(8, -1, -1), "gull tail frame bit0=0 bit3=1 intro=-1 is accepted");
        Check(BossIntroFieldsValid(8, 0, -1), "gull tail frame with introSprite=0 is accepted");
        Check(!BossIntroFieldsValid(9, -1, -1), "bit3 with introSprite=-1 is rejected");
        Check(!BossIntroFieldsValid(1, 5, -1), "unset bit3 with nonnegative introSprite is rejected");
        Check(!BossIntroFieldsValid(0, -1, 5), "unset bit5 with nonnegative gunSprite is rejected");
        Check(!BossIntroFieldsValid(0, -2, -1), "introSprite below -1 is rejected");
        Check(!BossIntroFieldsValid(0, -1, -2), "gunSprite below -1 is rejected");
        Check(!BossIntroFieldsValid(41, -1, 9), "bit5 with negative gunSprite is rejected");
        Check(BossIntroFieldsValid(41, 12, 9), "bit3+bit5 material frame is valid");
        Check(BossIntroFieldsValid(0, 0, 0), "gull legacy zero fields are accepted");
        Check(BossIntroFieldsValid(8, 0, 0), "gull tail legacy zero fields are accepted");
        Check(BossIntroFieldsValid(1, 0, 0), "running without material may carry the legacy zero defaults");
        Check(!BossIntroFieldsValid(33, 12, -1), "bit0+bit5 without bit3 rejects a non-legacy introSprite");
        BossIntroMaterialSelection gullOwn = SelectBossIntroMaterial(true, false, true, 0, 1f, 2f, 3f, 4f, true, false, -1, false);
        Check(gullOwn.active && gullOwn.introSprite == 0 && (gullOwn.flags & 8) != 0, "gull own sprite id 0 is replayable material");
    }

    // Optional actual source path for the narrow ownership/flags run; no native framework.
    private static void SourceChecks(string path)
    {
        string source = System.IO.File.ReadAllText(path);
        byte dummy = byte.Parse(System.Text.RegularExpressions.Regex.Match(source,
            @"BossIntroFlagDummySource = (\d+);").Groups[1].Value);
        Check(dummy == 128 && (dummy & 64) == 0, "actual dummy flag is separate from shadow64");
        Check(source.Contains("frame.flags |= 64;") && source.Contains("(frame.flags & 64) != 0"),
            "actual shadow send and draw still use bit6");
        Check(!source.Contains("(frame.flags & ~127)"), "actual frame validator accepts dummy bit7");
        Check(SelectBossIntroDrawState((byte)(1 | 64), true).draw == false,
            "shadow bit alone does not create an intro clone");
        Check(SelectBossIntroDrawState((byte)(9 | dummy)).draw,
            "independent dummy flag retains replayable material draw");
    }

    public static int Main(string[] args)
    {
        MaterialChecks();
        DrawStateChecks();
        ContractChecks();
        if (args.Length > 0) SourceChecks(args[0]);
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
