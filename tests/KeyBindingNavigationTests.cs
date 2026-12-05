using System;
using EtgMultiplayer;

namespace UnityEngine { }

public class UIKeyControls
{
    public dfControl up, down;
}

public class dfControl
{
    public readonly UIKeyControls keys = new UIKeyControls();
    public T GetComponent<T>() where T : class { return keys as T; }
}

public class KeyboardBindingMenuOption
{
    public readonly dfControl KeyButton = new dfControl();
    public readonly dfControl AltKeyButton = new dfControl();
}

public class BindingPanel
{
    public KeyboardBindingMenuOption[] rows;
    public T[] GetComponentsInChildren<T>(bool includeInactive) { return rows as T[]; }
}

public class FullOptionsMenuController
{
    public readonly BindingPanel TabKeyboardBindings = new BindingPanel();
    public readonly dfControl PrimaryConfirmButton = new dfControl();
    public readonly dfControl PrimaryCancelButton = new dfControl();
    public readonly dfControl PrimaryResetDefaultsButton = new dfControl();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private KeyboardBindingMenuOption multiplayerKeyPanelRow = new KeyboardBindingMenuOption();
        private KeyboardBindingMenuOption multiplayerKeyShareRow = new KeyboardBindingMenuOption();
        private KeyboardBindingMenuOption multiplayerKeyInviteRow = new KeyboardBindingMenuOption();
        private KeyboardBindingMenuOption multiplayerKeyCycleRow = new KeyboardBindingMenuOption();
        private KeyboardBindingMenuOption multiplayerKeyDropInfoRow = new KeyboardBindingMenuOption();

        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            FullOptionsMenuController options = new FullOptionsMenuController();
            KeyboardBindingMenuOption native = new KeyboardBindingMenuOption();
            options.TabKeyboardBindings.rows = new[] { native, plugin.multiplayerKeyPanelRow,
                plugin.multiplayerKeyShareRow, plugin.multiplayerKeyInviteRow,
                plugin.multiplayerKeyCycleRow, plugin.multiplayerKeyDropInfoRow };
            for (int index = 1; index < 5; index++)
            {
                options.TabKeyboardBindings.rows[index].KeyButton.keys.down = options.TabKeyboardBindings.rows[index + 1].KeyButton;
                options.TabKeyboardBindings.rows[index + 1].KeyButton.keys.up = options.TabKeyboardBindings.rows[index].KeyButton;
            }
            int failures = 0;
            for (int rebuild = 0; rebuild < 3; rebuild++)
            {
                native.KeyButton.keys.down = options.PrimaryConfirmButton;
                native.AltKeyButton.keys.down = options.PrimaryConfirmButton;
                options.PrimaryConfirmButton.keys.up = native.KeyButton;
                options.PrimaryCancelButton.keys.up = native.KeyButton;
                options.PrimaryResetDefaultsButton.keys.up = native.KeyButton;
                plugin.LinkMultiplayerKeyRows(options);
                dfControl cursor = native.KeyButton;
                for (int index = 1; index <= 5; index++)
                {
                    cursor = cursor.keys.down;
                    if (!ReferenceEquals(cursor, options.TabKeyboardBindings.rows[index].KeyButton)) failures++;
                }
                if (!ReferenceEquals(cursor.keys.down, options.PrimaryConfirmButton)) failures++;
                foreach (dfControl button in new[] { options.PrimaryConfirmButton, options.PrimaryCancelButton, options.PrimaryResetDefaultsButton })
                    if (!ReferenceEquals(button.keys.up, plugin.multiplayerKeyDropInfoRow.KeyButton)) failures++;
                cursor = plugin.multiplayerKeyDropInfoRow.KeyButton;
                for (int index = 4; index >= 0; index--)
                {
                    cursor = cursor.keys.up;
                    if (!ReferenceEquals(cursor, options.TabKeyboardBindings.rows[index].KeyButton)) failures++;
                }
                if (!ReferenceEquals(native.AltKeyButton.keys.down, plugin.multiplayerKeyPanelRow.KeyButton)) failures++;
            }
            Console.WriteLine("KEY_BINDING_NAVIGATION checks=45 failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
