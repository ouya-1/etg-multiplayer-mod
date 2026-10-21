// #268 / lane #269-A1：test-only 离线红→绿 witness（无 Unity、无游戏、无产品改动）。
//
// 模型（全部取自仓库原文，非臆造）：
//   tests/LocalGunRenderWitnesses.cs 的 OverridableBool 镜像 decompiled/OverridableBool.cs:17,85-97
//   （Value = overrides<=0 ? Base : !Base；SetOverride 在 value==Base 时只 RemoveOverride）。
//   ToggleGunRenderers 镜像 decompiled/PlayerController.cs:7565-7593：空 reason ⇒ ClearOverrides +
//   (value==false ? SetOverride("generic",true) : 无)；非空 reason ⇒ RemoveOverride("generic") +
//   SetOverride(reason, !value)；之后按 Value 反写 CurrentGun/CurrentSecondaryGun 的 renderer。
//   CurrentRestore = 产品当前救起路径 src/EtgMultiplayerLifecycle.cs:646-667 的 gun/hand 语句序列
//   （先 CoopDownInput 再 generic；只清这两个键）。
//   PlannedRestore = plan §4.2/F1（metis addendum §b.3）语义：在 CurrentRestore 之后再清
//   {dodgeroll, postdodgeroll} 白名单键；未命中不预加，合法键（katana/bullet veil/face…）保留。
//
// 契约：
//   mode=prefix  红契约：模拟 dodge 起滚设 dodgeroll → 倒地（etgm-down）→ 当前救起
//                 ⇒ Value=true / HasOverride("dodgeroll")=true / renderer=false（预期 RED_CONFIRMED）；
//   mode=postfix 绿契约：同输入+PlannedRestore ⇒ Value=false / 无 dodgeroll / renderer=true
//                 （GREEN_CONFIRMED），且合法键保留、空 override 幂等、hand 表同构。
//
// 注意边界：这里证明的是语义模型的红→绿，不是实机红；native 像素可见性/原生时序仍由 probe 判定。
using System;
using System.Collections.Generic;
using System.Text;

public sealed class OverridableBool
{
    private sealed class OverrideData
    {
        public string key;
    }

    private readonly List<OverrideData> m_overrides = new List<OverrideData>();
    public bool BaseValue;

    public OverridableBool(bool defaultValue)
    {
        BaseValue = defaultValue;
    }

    public bool Value
    {
        get { return m_overrides.Count <= 0 ? BaseValue : !BaseValue; }
    }

    public int OverrideCount
    {
        get { return m_overrides.Count; }
    }

    public bool HasOverride(string key)
    {
        for (int i = 0; i < m_overrides.Count; i++)
        {
            if (m_overrides[i].key == key) return true;
        }
        return false;
    }

    public void ClearOverrides()
    {
        m_overrides.Clear();
    }

    // 镜像 decompiled/OverridableBool.cs: AddOverride/RemoveOverride 合并后的效果：
    // 目标值与 BaseValue 相同时是"删除键"（幂等），否则是"加键"。
    public void SetOverride(string key, bool value)
    {
        int index = IndexOf(key);
        if (value == BaseValue)
        {
            if (index >= 0) m_overrides.RemoveAt(index);
            return;
        }
        if (index < 0)
        {
            OverrideData entry = new OverrideData();
            entry.key = key;
            m_overrides.Add(entry);
        }
    }

    public void RemoveOverride(string key)
    {
        int index = IndexOf(key);
        if (index >= 0) m_overrides.RemoveAt(index);
    }

    public string Keys
    {
        get
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < m_overrides.Count; i++)
            {
                if (text.Length > 0) text.Append(',');
                text.Append(m_overrides[i].key);
            }
            return text.ToString();
        }
    }

    private int IndexOf(string key)
    {
        for (int i = 0; i < m_overrides.Count; i++)
        {
            if (m_overrides[i].key == key) return i;
        }
        return -1;
    }
}

public sealed class WitnessGun
{
    public bool rendererEnabled = true;
    public string name = "witness-gun";
}

public sealed class WitnessPlayer
{
    public readonly OverridableBool hideGun = new OverridableBool(false);
    public readonly OverridableBool hideHand = new OverridableBool(false);
    public readonly WitnessGun currentGun = new WitnessGun();
    public readonly WitnessGun secondaryGun = new WitnessGun();

    // 镜像 decompiled/PlayerController.cs:7565-7593（省略与判据无关的 END_TIMES 分支）。
    public void ToggleGunRenderers(bool value, string reason)
    {
        if (string.IsNullOrEmpty(reason))
        {
            hideGun.ClearOverrides();
            if (!value) hideGun.SetOverride("generic", true);
        }
        else
        {
            hideGun.RemoveOverride("generic");
            hideGun.SetOverride(reason, !value);
        }
        bool visible = !hideGun.Value;
        currentGun.rendererEnabled = visible;
        secondaryGun.rendererEnabled = visible;
    }

    // 镜像 decompiled/PlayerController.cs:7595+（hand 表同构；本 witness 只断言键集合）。
    public void ToggleHandRenderers(bool value, string reason)
    {
        if (string.IsNullOrEmpty(reason))
        {
            hideHand.ClearOverrides();
            if (!value) hideHand.SetOverride("generic", true);
        }
        else
        {
            hideHand.RemoveOverride("generic");
            hideHand.SetOverride(reason, !value);
        }
    }
}

public static class LocalGunRenderWitness
{
    public const string CoopDownInput = "etgm-down";
    public const string CurrentRestoreSource = "src/EtgMultiplayerLifecycle.cs:646-667";
    public static readonly string[] StrandedWhitelist = { "dodgeroll", "postdodgeroll" };

    // 当前产品救起路径里与枪/手可见性相关的语句（Lifecycle.cs:655-667），逐条镜像。
    public static void CurrentRestore(WitnessPlayer player)
    {
        player.ToggleGunRenderers(true, CoopDownInput);
        player.ToggleHandRenderers(true, CoopDownInput);
        player.ToggleGunRenderers(true, "generic");
        player.ToggleHandRenderers(true, "generic");
    }

    // plan §4.2/F1：只清白名单里实测命中的残留键；未命中键不动。
    public static void PlannedRestore(WitnessPlayer player)
    {
        CurrentRestore(player);
        ClearStrandedGunHideReasons(player);
    }

    public static int ClearStrandedGunHideReasons(WitnessPlayer player)
    {
        int cleared = 0;
        for (int i = 0; i < StrandedWhitelist.Length; i++)
        {
            if (!CoopGunHideHasOverride(player.hideGun, StrandedWhitelist[i])) continue;
            player.ToggleGunRenderers(true, StrandedWhitelist[i]);
            cleared++;
        }
        for (int i = 0; i < StrandedWhitelist.Length; i++)
        {
            if (!CoopGunHideHasOverride(player.hideHand, StrandedWhitelist[i])) continue;
            player.ToggleHandRenderers(true, StrandedWhitelist[i]);
        }
        return cleared;
    }

    public static bool CoopGunHideHasOverride(OverridableBool map, string key)
    {
        return map != null && map.HasOverride(key);
    }

    // 进入倒地前：dodge 起滚（原生 7081-7085）→ 倒地（产品 ApplyCoopDowningNative 529-531）。
    public static void EnterDodgeThenDown(WitnessPlayer player)
    {
        player.ToggleGunRenderers(false, "dodgeroll");
        player.ToggleHandRenderers(false, "dodgeroll");
        player.ToggleGunRenderers(false, CoopDownInput);
        player.ToggleHandRenderers(false, CoopDownInput);
    }

    public static int Main(string[] args)
    {
        string mode = args != null && args.Length > 0 ? args[0] : "";
        if (mode == "prefix") return RunPrefix();
        if (mode == "postfix") return RunPostfix();
        Console.WriteLine("WITNESS FAIL unknown-mode:" + mode);
        return 2;
    }

    private static int RunPrefix()
    {
        WitnessPlayer player = new WitnessPlayer();
        EnterDodgeThenDown(player);
        CurrentRestore(player);
        bool leaked = player.hideGun.HasOverride("dodgeroll");
        bool hidden = !player.currentGun.rendererEnabled;
        bool valueTrue = player.hideGun.Value;
        Console.WriteLine("WITNESS prefix keys=" + player.hideGun.Keys + " value=" + (valueTrue ? "1" : "0")
            + " rendererEnabled=" + (player.currentGun.rendererEnabled ? "1" : "0") + " dodgerollLeaked=" + (leaked ? "1" : "0"));
        if (!leaked || !hidden || !valueTrue)
        {
            Console.WriteLine("WITNESS prefix FAIL red contract not reproduced (expected dodgeroll kept, Value=true, renderer=false)");
            return 1;
        }
        Console.WriteLine("WITNESS RED_CONFIRMED source=" + CurrentRestoreSource + " key=dodgeroll");
        return 0;
    }

    private static int RunPostfix()
    {
        int failures = 0;
        // 1) 绿契约：dodge+倒地+当前救起+白名单清键 ⇒ 可见、无残留键。
        WitnessPlayer player = new WitnessPlayer();
        EnterDodgeThenDown(player);
        PlannedRestore(player);
        bool greenKeys = !player.hideGun.HasOverride("dodgeroll") && !player.hideGun.HasOverride("postdodgeroll");
        bool greenVisible = player.currentGun.rendererEnabled && !player.hideGun.Value;
        bool handClean = !player.hideHand.HasOverride("dodgeroll");
        if (!greenKeys || !greenVisible || !handClean)
        {
            Console.WriteLine("WITNESS postfix FAIL green contract keys=" + player.hideGun.Keys
                + " rendererEnabled=" + (player.currentGun.rendererEnabled ? "1" : "0")
                + " handKeys=" + player.hideHand.Keys);
            failures++;
        }
        // 2) postdodgeroll 同构。
        WitnessPlayer post = new WitnessPlayer();
        post.ToggleGunRenderers(false, "postdodgeroll");
        post.ToggleGunRenderers(false, CoopDownInput);
        PlannedRestore(post);
        if (post.hideGun.HasOverride("postdodgeroll") || !post.currentGun.rendererEnabled) failures++;
        // 3) 合法键保留：清理后仍隐藏（不误显）。
        WitnessPlayer legal = new WitnessPlayer();
        legal.ToggleGunRenderers(false, "katana");
        legal.ToggleGunRenderers(false, CoopDownInput);
        PlannedRestore(legal);
        bool legalKept = legal.hideGun.HasOverride("katana") && !legal.currentGun.rendererEnabled && legal.hideGun.Value;
        if (!legalKept) failures++;
        // 4) 空 override 幂等：无残留时清理不改变可见性。
        WitnessPlayer empty = new WitnessPlayer();
        PlannedRestore(empty);
        if (empty.hideGun.OverrideCount != 0 || !empty.currentGun.rendererEnabled) failures++;
        // 5) 当前路径清 generic（#242 语义）：generic 隐藏应被现有救起清掉。
        WitnessPlayer generic = new WitnessPlayer();
        generic.ToggleGunRenderers(false, "");
        PlannedRestore(generic);
        if (generic.hideGun.HasOverride("generic") || !generic.currentGun.rendererEnabled) failures++;
        Console.WriteLine("WITNESS postfix failures=" + failures
            + " greenKeys=" + (greenKeys ? "1" : "0") + " greenVisible=" + (greenVisible ? "1" : "0")
            + " legalKept=" + (legalKept ? "1" : "0"));
        if (failures != 0)
        {
            Console.WriteLine("WITNESS postfix FAIL");
            return 1;
        }
        Console.WriteLine("WITNESS GREEN_CONFIRMED whitelist=" + string.Join(",", StrandedWhitelist));
        return 0;
    }
}
