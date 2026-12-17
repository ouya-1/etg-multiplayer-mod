namespace EtgMultiplayer
{
    internal sealed class SteamNoticeCore
    {
        private string text = "";
        private float until;

        internal string Text { get { return text; } }
        internal float Until { get { return until; } }

        internal void Show(string value, float now, float seconds)
        {
            if (string.IsNullOrEmpty(value)) return;
            text = value;
            until = now + seconds;
        }

        internal void Clear()
        {
            text = "";
            until = 0f;
        }
    }
}
