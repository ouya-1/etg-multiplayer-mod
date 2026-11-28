using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatShadowCharacterRegistry ShadowCharacters =
            new CompatShadowCharacterRegistry();

        /// <summary>Register a local source of body artwork and animation for identity 11..254.
        /// The template is never cloned. Vanilla slots, the unknown sentinel 255, out-of-range
        /// IDs, null/destroyed or non-player prefabs, and conflicting registrations are rejected.</summary>
        public static bool RegisterShadowCharacterPrefab(int characterIdentity, GameObject prefab)
        {
            return ShadowCharacters.Register(characterIdentity, prefab);
        }

        /// <summary>Look up a registered presentation prefab for a custom character identity (11..254).</summary>
        public static bool TryGetShadowCharacterPrefab(int characterIdentity, out GameObject prefab)
        {
            return ShadowCharacters.TryGet(characterIdentity, out prefab);
        }
    }

    internal sealed class CompatShadowCharacterRegistry
    {
        private readonly Dictionary<int, GameObject> prefabs = new Dictionary<int, GameObject>();

        internal bool Register(int characterIdentity, GameObject prefab)
        {
            if (!CompatShadowCharacter.IsCustomIdentity(characterIdentity)) return false;
            if (prefab == null || prefab.GetComponent<PlayerController>() == null) return false;
            GameObject existing;
            if (prefabs.TryGetValue(characterIdentity, out existing))
                return object.ReferenceEquals(existing, prefab);
            prefabs.Add(characterIdentity, prefab);
            return true;
        }

        internal bool TryGet(int characterIdentity, out GameObject prefab)
        {
            prefab = null;
            if (!CompatShadowCharacter.IsCustomIdentity(characterIdentity)) return false;
            GameObject registered;
            if (!prefabs.TryGetValue(characterIdentity, out registered)) return false;
            if (registered == null || registered.GetComponent<PlayerController>() == null) return false;
            prefab = registered;
            return true;
        }

        internal void Clear()
        {
            prefabs.Clear();
        }
    }

    internal static class CompatShadowCharacter
    {
        internal const int MinVanillaCharacterIdentity = 0;
        internal const int MaxVanillaCharacterIdentity = 10;
        internal const PlayableCharacters FallbackVanillaCharacter = PlayableCharacters.Pilot;

        internal static bool IsVanillaIdentity(int characterIdentity)
        {
            return characterIdentity >= MinVanillaCharacterIdentity
                && characterIdentity <= MaxVanillaCharacterIdentity;
        }

        internal static bool IsCustomIdentity(int characterIdentity)
        {
            return characterIdentity > MaxVanillaCharacterIdentity
                && characterIdentity < byte.MaxValue;
        }

        // Only controlled vanilla prefabs may be instantiated as gun owners.
        internal static GameObject ResolvePrefab(int characterIdentity)
        {
            if (!IsVanillaIdentity(characterIdentity))
                return IsCustomIdentity(characterIdentity) ? LoadVanillaPrefab(FallbackVanillaCharacter) : null;
            GameObject vanilla = LoadVanillaPrefab((PlayableCharacters)characterIdentity);
            return vanilla != null || characterIdentity == (int)FallbackVanillaCharacter
                ? vanilla : LoadVanillaPrefab(FallbackVanillaCharacter);
        }

        private static GameObject LoadVanillaPrefab(PlayableCharacters character)
        {
            string path = CharacterSelectController.GetCharacterPathFromIdentity(character);
            if (string.IsNullOrEmpty(path)) return null;
            GameObject prefab = BraveResources.Load(path) as GameObject;
            if (prefab == null || prefab.GetComponent<PlayerController>() == null) return null;
            return prefab;
        }
    }
}
