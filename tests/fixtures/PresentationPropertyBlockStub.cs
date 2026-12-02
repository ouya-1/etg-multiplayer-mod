using System.Collections.Generic;

namespace UnityEngine
{
    public sealed class MaterialPropertyBlock
    {
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public bool isEmpty { get { return colors.Count == 0; } }
        public void Clear() { colors.Clear(); }
        public void SetColor(string name, Color color) { colors[name] = color; }
        public Color GetColor(string name) { Color color; return colors.TryGetValue(name, out color) ? color : default(Color); }
        internal bool TryRead(string name, out Color color) { return colors.TryGetValue(name, out color); }
        internal void CopyFrom(MaterialPropertyBlock source)
        {
            colors.Clear();
            if (source != null) foreach (KeyValuePair<string, Color> pair in source.colors) colors.Add(pair.Key, pair.Value);
        }
    }
}
