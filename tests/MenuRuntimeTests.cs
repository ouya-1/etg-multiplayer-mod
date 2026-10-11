using System;
using System.Net;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestNativeMultiplayerMenu()
    {
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        object oldHost = typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        string oldError = (string)GetModField("linkError");
        object oldLink = GetModField("link");
        bool oldHosting = (bool)GetModField("hosting"), oldSession = (bool)GetModField("sessionStarted");
        byte oldSlot = (byte)GetModField("mySlot");
        uint oldEpoch = (uint)GetModField("sessionEpoch");
        object oldFloor = GetModField("currentFloorDescriptor"), oldAvailable = GetModField("availableClientJournal");
        object oldPending = GetModField("pendingClientJournal");
        bool oldRequired = (bool)GetModField("clientRecoveryRequired");
        string oldRecoveryError = (string)GetModField("recoveryError");
        object oldHostCheckpoint = GetModField("availableHostCheckpoint");
        string oldHostCheckpointError = (string)GetModField("hostCheckpointError");
        try
        {
            Check(menu != null, "native main menu exists for multiplayer entry");
            if (menu == null) return;
            Invoke("ConfigureNetworkMenuEntry", menu);
            Check(menu.XboxLiveButton.IsEnabled && menu.XboxLiveButton.IsVisible,
                "multiplayer entry is visible in the native main menu");
            Check(menu.NewGameButton.RelativePosition.y < menu.XboxLiveButton.RelativePosition.y
                && menu.XboxLiveButton.RelativePosition.y < menu.ControlsButton.RelativePosition.y,
                "multiplayer entry is directly below New Game and above Options");
            Check(menu.NewGameButton.GetComponent<UIKeyControls>().down == menu.XboxLiveButton
                && menu.ControlsButton.GetComponent<UIKeyControls>().up == menu.XboxLiveButton,
                "native keyboard and controller navigation include multiplayer");
            Invoke("OpenNativeNetworkMenu", menu);
            dfPanel panel = (dfPanel)GetModField("networkMenu");
            dfButton host = (dfButton)GetModField("networkHostButton");
            dfButton join = (dfButton)GetModField("networkJoinButton");
            dfButton back = (dfButton)GetModField("networkBackButton");
            Check(panel != null && dfGUIManager.GetModalControl() == panel && host.HasFocus,
                "multiplayer submenu owns the native modal focus");
            Check(!menu.NewGameButton.IsVisible && host.IsVisible && join.IsVisible,
                "native root buttons are hidden while host and join choices are open");
            dfButton continueHost = (dfButton)GetModField("networkContinueHostButton");
            Check(!continueHost.IsVisible, "host continuation is absent when no complete checkpoint exists");
            object hostCheckpoint = NewRecoveryObject("HostCheckpoint");
            object savedFloor = NewRecoveryObject("FloorDescriptor");
            SetField(savedFloor, "generation", 2);
            SetField(hostCheckpoint, "floor", savedFloor);
            SetField(mod, "availableHostCheckpoint", hostCheckpoint);
            SetField(mod, "availableClientJournal", NewRecoveryObject("ClientRecoveryJournal"));
            Invoke("OpenNativeNetworkMenu", menu);
            dfButton rejoin = (dfButton)GetModField("networkReconnectButton");
            Check(continueHost.IsVisible && rejoin.IsVisible
                && join.GetComponent<UIKeyControls>().down == continueHost
                && continueHost.GetComponent<UIKeyControls>().down == rejoin
                && rejoin.GetComponent<UIKeyControls>().down == back,
                "host continuation and client rejoin have separate native commands and navigation");
            Check(continueHost.RelativePosition.y + continueHost.Height <= rejoin.RelativePosition.y
                && rejoin.RelativePosition.y + rejoin.Height <= ((dfLabel)GetModField("networkMenuStatus")).RelativePosition.y
                && ((dfLabel)GetModField("networkMenuStatus")).Text.Contains("2"),
                "the continuation menu displays its floor boundary without overlapping other commands");
            SetField(mod, "availableHostCheckpoint", null);
            SetField(mod, "availableClientJournal", null);
            SetField(mod, "recoveryError", "Malformed recovery test file.");
            Invoke("OpenNativeNetworkMenu", menu);
            Check(((dfLabel)GetModField("networkMenuStatus")).Text.Length > 0
                && !((dfButton)GetModField("networkReconnectButton")).IsVisible && host.HasFocus,
                "an unreadable recovery file has visible feedback without exposing a broken rejoin command");
            SetField(mod, "recoveryError", "");
            join.DoClick();
            dfTextbox address = (dfTextbox)GetModField("networkAddressInput");
            dfButton connect = (dfButton)GetModField("networkConnectButton");
            Write("Menu textbox atlas=" + address.Atlas.name + " sprites=" + address.Atlas.Count
                + " background=" + address.BackgroundSprite + " font=" + address.Font.name);
            foreach (dfAtlas.ItemInfo item in address.Atlas.Items)
                if (item.name.ToLowerInvariant().Contains("white") || item.name.ToLowerInvariant().Contains("blank")
                    || item.name.ToLowerInvariant().Contains("pixel")) Write("Menu atlas candidate: " + item.name);
            Check(address.IsVisible && address.HasFocus && !host.IsVisible,
                "join view focuses the native editable address textbox");
            EtgMultiplayerPlugin.NetworkMenuUpdatePrefix(menu);
            Check(address.HasFocus, "native main-menu update does not steal address focus");
            address.Text = "127.0.0.1:0";
            connect.DoClick();
            Check(((dfLabel)GetModField("networkMenuStatus")).Text.Length > 0
                && Equals(typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod), oldHost),
                "invalid address shows an error without changing the existing connection");
            dfGUIManager modal = panel.GUIManager;
            Vector2 viewport = modal.GetScreenSize();
            Check(panel.RelativePosition.x >= 0f && panel.RelativePosition.y >= 0f
                && panel.RelativePosition.x + panel.Width <= viewport.x + 1f
                && panel.RelativePosition.y + panel.Height <= viewport.y + 1f,
                "native multiplayer form is constrained to its GUI viewport");
            Check(address.GetComponent<UIKeyControls>().down == connect
                && connect.GetComponent<UIKeyControls>().down == back,
                "native join form has address, connect and back navigation");
            address.Text = "127.0.0.1:17877";
            connect.DoClick();
            Check(address.ReadOnly && !address.IsInteractive && back.HasFocus,
                "connecting keeps the native address readable but read-only with Cancel focused");
            byte[] rejection = Packet(0x08, 24);
            rejection[6] = 1;
            Invoke("HandlePacket", rejection, new IPEndPoint(IPAddress.Loopback, 17877));
            EtgMultiplayerPlugin.NetworkMenuUpdatePrefix(menu);
            Check(((dfLabel)GetModField("networkMenuStatus")).Text.Contains("4/4")
                && panel.IsVisible && (byte)GetModField("mySlot") == 0,
                "a real full-session rejection remains visible without entering character selection");
            byte[] assignment = Packet(0x03, 24);
            assignment[5] = 1; assignment[6] = 1;
            Put(assignment, 8, ((Guid)GetModField("participantId")).ToByteArray());
            SetField(mod, "pendingClientJournal", null);
            Invoke("HandlePacket", assignment, new IPEndPoint(IPAddress.Loopback, 17877));
            EtgMultiplayerPlugin.NetworkMenuUpdatePrefix(menu);
            Check(((dfLabel)GetModField("networkMenuStatus")).Text.Length > 0 && panel.IsVisible
                && Foyer.DoMainMenu && back.HasFocus && (bool)GetModField("clientRecoveryRequired"),
                "a restarted participant without a journal stays in the cancellable native menu");
            object journal = NewRecoveryObject("ClientRecoveryJournal");
            SetField(journal, "identity", GetModField("participantId"));
            SetField(journal, "slot", (byte)1); SetField(journal, "epoch", 700u);
            SetField(journal, "floor", 1); SetField(journal, "host", Guid.NewGuid());
            SetField(mod, "pendingClientJournal", journal);
            SetField(mod, "currentFloorDescriptor", null);
            EtgMultiplayerPlugin.NetworkMenuUpdatePrefix(menu);
            Check((float)GetModField("networkConnectedAt") < 0f && panel.IsVisible && Foyer.DoMainMenu,
                "rejoin cannot enter character selection before receiving host identity and run metadata");
            SetField(mod, "sessionStarted", true); SetField(mod, "sessionEpoch", 700u);
            SetField(mod, "currentFloorDescriptor", NewRecoveryObject("FloorDescriptor"));
            byte[] identity = Packet(0x06, 24);
            Put(identity, 8, Guid.NewGuid().ToByteArray());
            Invoke("HandlePacket", identity, new IPEndPoint(IPAddress.Loopback, 17877));
            EtgMultiplayerPlugin.NetworkMenuUpdatePrefix(menu);
            Check(((dfLabel)GetModField("networkMenuStatus")).Text.Length > 0
                && (float)GetModField("networkConnectedAt") < 0f && panel.IsVisible && Foyer.DoMainMenu,
                "a different host cannot start native recovery from a mismatched journal");
            back.DoClick();
            Check(GetModField("manualPeer") == null && !address.ReadOnly && address.HasFocus,
                "native Cancel clears the attempted connection and restores the editable form");
            Invoke("CloseNativeNetworkMenu", true);
            Check(menu.XboxLiveButton.HasFocus && menu.NewGameButton.IsVisible
                && !dfGUIManager.ModalStackContainsControl(panel),
                "return restores native main menu focus and releases only our modal");
            Invoke("OpenNativeNetworkMenu", menu);
            Check((dfPanel)GetModField("networkMenu") == panel, "reopening the menu reuses controls without duplication");
            EtgMultiplayerPlugin.NetworkMenuDisabledPrefix(menu);
            Check(!panel.IsVisible && !dfGUIManager.ModalStackContainsControl(panel),
                "native character-selection transition hides multiplayer controls and releases focus");
        }
        catch (Exception e) { Check(false, "native multiplayer menu exception: " + e); }
        finally
        {
            Invoke("CloseNativeNetworkMenu", true);
            SetField(mod, "manualPeer", oldHost);
            SetField(mod, "link", oldLink);
            SetField(mod, "hosting", oldHosting);
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "mySlot", oldSlot);
            SetField(mod, "linkError", oldError);
            SetField(mod, "sessionEpoch", oldEpoch);
            SetField(mod, "currentFloorDescriptor", oldFloor);
            SetField(mod, "availableClientJournal", oldAvailable);
            SetField(mod, "pendingClientJournal", oldPending);
            SetField(mod, "clientRecoveryRequired", oldRequired);
            SetField(mod, "recoveryError", oldRecoveryError);
            SetField(mod, "availableHostCheckpoint", oldHostCheckpoint);
            SetField(mod, "hostCheckpointError", oldHostCheckpointError);
        }
    }
}
