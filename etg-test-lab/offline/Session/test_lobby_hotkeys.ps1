$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../../..'
. (Join-Path $repo 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $repo 'src/Runtime/EtgMultiplayerMod.cs')
$tick = Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.TickFrameInput(System.Single)'

# Run the production input phase with independent keyboard and UI focus sources.
$code = @"
using System;
using System.Collections.Generic;

public class LobbyHotkeys
{
    class dfTextbox { }
    class NetworkAddressTextbox : dfTextbox { }
    static class dfGUIManager { public static object ActiveControl; }
    static class Input
    {
        public static char Pressed;
        public static bool GetKeyDown(char key) { return key == Pressed; }
    }
    class Binding { public char Value; }
    readonly Binding cfgToggleKey = new Binding { Value = 'P' };
    readonly Binding cfgInviteKey = new Binding { Value = 'I' };
    readonly Binding cfgDropInfoToggleKey = new Binding { Value = 'D' };
    int nativeRebindTarget = -1;

    string actions;
    void ToggleNetworkUi() { actions += "panel "; }
    void SteamInviteFromGame() { actions += "invite "; }
    void ToggleDropInfoPanelEnabled() { actions += "info "; }
    void TryConsumeNetworkPanelEscape() { actions += "escape "; }
    void SyncNetworkPanelInputLock() { actions += "lock "; }

    class FrameWorkGovernor
    {
        public const int PhaseOther = 0;
        public void Enter(int phase, double time) { }
        public void Exit(double time) { }
    }
    readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
    class Hud { public void Tick(LobbyHotkeys host) { } }
    readonly Hud coopChatHud = new Hud();
    bool chatActive;
    bool IsChatInputActive() { return chatActive; }
    void TickTeamEquipmentOverlay(bool allowHotkeys) { }
    readonly Hud coopCommsHud = new Hud();
    const int TickAllocSlotWindow = 0, TickAllocSlotKeyConflictNotice = 1, TickAllocSlotGodMode = 2;
    bool tickSectionAllocEnabled = false;
    long TickSectionBegin() { return 0; }
    void TickSectionEnd(int slot, long mark) { }
    void EnforceWindowArrangement() { }
    void TickKeyConflictNotice() { }
    void TickGodMode(float dt) { }
    void ProfileMark(string phase) { }

    $($tick.Source)

    readonly List<string> failures = new List<string>();
    void Press(char key, string expected)
    {
        Input.Pressed = key;
        actions = "";
        TickFrameInput(0.016f);
        if (actions.Trim() != expected)
            failures.Add(key + " expected " + expected + ", got " + actions.Trim());
    }

    public void Run()
    {
        dfGUIManager.ActiveControl = new NetworkAddressTextbox();
        foreach (char key in "PID") Press(key, "escape lock");

        dfGUIManager.ActiveControl = new object();
        Press('P', "panel escape lock");
        dfGUIManager.ActiveControl = null;
        Press('I', "escape lock invite");
        Press('D', "escape lock info");

        chatActive = true;
        foreach (char key in "PID") Press(key, "escape lock");
        chatActive = false;
        nativeRebindTarget = 0;
        foreach (char key in "PID") Press(key, "escape lock");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[LobbyHotkeys]::new().Run()
Write-Host 'PASS lobby hotkeys: textbox focus, focus release, rebinding and input maintenance'
