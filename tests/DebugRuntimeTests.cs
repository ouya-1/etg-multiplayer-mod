using System;
using System.Reflection;
using BepInEx.Configuration;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestDebugGodModeControl()
    {
        ConfigEntry<bool> option = (ConfigEntry<bool>)typeof(EtgMultiplayerPlugin).GetField("cfgGodMode", Hidden).GetValue(mod);
        object debug = typeof(EtgMultiplayerPlugin).GetField("debugModeOverride", Hidden).GetValue(mod);
        object god = typeof(EtgMultiplayerPlugin).GetField("godModeOverride", Hidden).GetValue(mod);
        bool oldValue = option.Value;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        float health = player.healthHaver.GetCurrentHealth(), armor = player.healthHaver.Armor;
        bool vulnerable = player.healthHaver.IsVulnerable;
        try
        {
            Check((bool)option.DefaultValue, "a fresh debug invulnerability option defaults to checked");
            SetField(mod, "debugModeOverride", (bool?)false);
            SetField(mod, "godModeOverride", (bool?)true);
            Invoke("TickGodMode", 1f);
            Check(!(bool)typeof(EtgMultiplayerPlugin).GetProperty("DebugModeEnabled", Hidden).GetValue(mod, null)
                && !player.healthHaver.PreventAllDamage,
                "normal mode hides the debug control and ignores legacy GodMode=true");
            Invoke("SetDebugGodMode", false);
            Check((bool)typeof(EtgMultiplayerPlugin).GetProperty("DebugGodModeSelected", Hidden).GetValue(mod, null),
                "the debug-only checkbox command cannot mutate its selection from normal mode");
            SetField(mod, "debugModeOverride", (bool?)true);
            Invoke("SetDebugGodMode", true);
            Check(player.healthHaver.PreventAllDamage, "checking the debug control immediately protects the native player");
            Invoke("SetDebugGodMode", false);
            Check(!player.healthHaver.PreventAllDamage, "unchecking the debug control immediately releases its protection");
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
            player.healthHaver.IsVulnerable = true;
            float before = player.healthHaver.GetCurrentHealth();
            player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "etgm-debug-checkbox",
                CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            Check(player.healthHaver.GetCurrentHealth() == before - 0.5f,
                "the unchecked debug control permits actual native health damage");
            player.healthHaver.PreventAllDamage = true;
            Invoke("TickGodMode", 1f);
            Check(player.healthHaver.PreventAllDamage, "disabled debug protection does not clear invulnerability owned by the native game");
            player.healthHaver.PreventAllDamage = false;
            Invoke("SetDebugGodMode", true);
            Invoke("ProtectForRecovery");
            Invoke("SetDebugGodMode", false);
            Check(player.healthHaver.PreventAllDamage,
                "unchecking debug invulnerability while reconnecting retains the active reconnect protection");
            Invoke("ReleaseRecoveryProtection");
            Check(!player.healthHaver.PreventAllDamage,
                "finishing reconnection cannot restore a debug flag that was unchecked while offline");
            Invoke("ProtectForRecovery");
            Invoke("SetDebugGodMode", true);
            Invoke("ReleaseRecoveryProtection");
            Check(player.healthHaver.PreventAllDamage,
                "checking debug invulnerability during reconnection takes effect without a vulnerable handover frame");
            Invoke("SetDebugGodMode", false);
            Check(!player.healthHaver.PreventAllDamage,
                "debug protection enabled during reconnection remains owned by the checkbox and can be released");
            player.healthHaver.PreventAllDamage = true;
            Invoke("ProtectForRecovery");
            Invoke("SetDebugGodMode", true);
            Invoke("SetDebugGodMode", false);
            Invoke("ReleaseRecoveryProtection");
            Check(player.healthHaver.PreventAllDamage,
                "debug toggles during recovery do not clear protection originally owned by the native game");
            player.healthHaver.PreventAllDamage = false;
        }
        finally
        {
            Invoke("ReleaseRecoveryProtection");
            option.Value = oldValue;
            SetField(mod, "debugModeOverride", debug);
            SetField(mod, "godModeOverride", god);
            player.healthHaver.ForceSetCurrentHealth(health);
            player.healthHaver.Armor = armor;
            player.healthHaver.IsVulnerable = vulnerable;
            Invoke("TickGodMode", 1f);
        }
    }
}
