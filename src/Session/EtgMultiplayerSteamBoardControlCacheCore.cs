namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The menu owns its widgets; neither the backing arrays nor the build flag leave the cache.
        private sealed class SteamBoardControlCacheCore
        {
            private dfTextureSprite[] steamBoardSlotBg;
            private dfTextureSprite[] steamBoardSlotIcon;
            private dfLabel[] steamBoardSlotName;
            private dfLabel[] steamBoardSlotRole;
            private dfLabel teamRoomNotice;
            private bool steamBoardControlsBuilt;

            // Mark the attempt before any widget is created, including on reentry or failure.
            public bool TryBeginBuild(dfPanel menu)
            {
                if (steamBoardControlsBuilt || menu == null) return false;
                steamBoardControlsBuilt = true;
                return true;
            }

            public dfLabel Notice { get { return teamRoomNotice; } }

            public void InstallNotice(dfLabel notice)
            {
                teamRoomNotice = notice;
                teamRoomNotice.IsVisible = false;
            }

            public void HideNotice()
            {
                if (teamRoomNotice != null) teamRoomNotice.IsVisible = false;
            }

            public void AllocateSlots()
            {
                steamBoardSlotBg = new dfTextureSprite[SteamLobbySession.Capacity];
                steamBoardSlotIcon = new dfTextureSprite[SteamLobbySession.Capacity];
                steamBoardSlotName = new dfLabel[SteamLobbySession.Capacity];
                steamBoardSlotRole = new dfLabel[SteamLobbySession.Capacity];
            }

            public bool HasSlots { get { return steamBoardSlotBg != null; } }
            public int SlotCount { get { return steamBoardSlotBg.Length; } }
            public void InstallBackground(int slot, dfTextureSprite fill) { steamBoardSlotBg[slot] = fill; }
            public void InstallIcon(int slot, dfTextureSprite icon) { steamBoardSlotIcon[slot] = icon; }
            public void InstallName(int slot, dfLabel name) { steamBoardSlotName[slot] = name; }
            public void InstallRole(int slot, dfLabel role) { steamBoardSlotRole[slot] = role; }
            public dfTextureSprite IconAt(int slot) { return steamBoardSlotIcon[slot]; }
            public dfLabel NameAt(int slot) { return steamBoardSlotName[slot]; }
            public dfLabel RoleAt(int slot) { return steamBoardSlotRole[slot]; }

            public void HideBackgrounds()
            {
                if (steamBoardSlotBg != null)
                    for (int slot = 0; slot < steamBoardSlotBg.Length; slot++)
                        if (steamBoardSlotBg[slot] != null) steamBoardSlotBg[slot].IsVisible = false;
            }

            public void HideSlotLabelsAndIcons()
            {
                if (steamBoardSlotName != null)
                    for (int slot = 0; slot < steamBoardSlotName.Length; slot++)
                        if (steamBoardSlotName[slot] != null) steamBoardSlotName[slot].IsVisible = false;
                if (steamBoardSlotIcon != null)
                    foreach (dfTextureSprite icon in steamBoardSlotIcon)
                        if (icon != null) icon.IsVisible = false;
                if (steamBoardSlotRole != null)
                    foreach (dfLabel role in steamBoardSlotRole)
                        if (role != null) role.IsVisible = false;
            }

            public void ClearForRebuild()
            {
                steamBoardControlsBuilt = false;
                steamBoardSlotBg = null;
                steamBoardSlotIcon = null;
                steamBoardSlotName = null;
                steamBoardSlotRole = null;
                teamRoomNotice = null;
            }
        }
    }
}
