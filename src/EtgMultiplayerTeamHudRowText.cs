namespace EtgMultiplayer
{
    // Each slot owns one row; drawing a stable row reuses its two formatted strings.
    internal struct TeamHudRowText
    {
        private string lastName, label, value;
        private float lastHealth, lastMaximum;

        internal string Label(string prefix, string name)
        {
            if (label == null || lastName != name)
            {
                lastName = name;
                label = name == prefix ? prefix : prefix + " " + EtgMultiplayerPlugin.FitHudLabel(name, 9);
            }
            return label;
        }

        internal string Value(float health, float maximum, bool connected, bool down)
        {
            if (down) return System.AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null ? "DOWN" : "倒地";
            if (!connected) return "--";
            if (value == null || lastHealth != health || lastMaximum != maximum)
            {
                lastHealth = health;
                lastMaximum = maximum;
                value = health.ToString("0.#") + "/" + maximum.ToString("0.#");
            }
            return value;
        }
    }
}
