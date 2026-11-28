using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatShadowCharacterRegistry ShadowCharacters =
            new CompatShadowCharacterRegistry();

        /// <summary>Register a visual presentation prefab for a custom character identity (>10).
        /// Vanilla character slots (0..10), negative/out-of-range identities, null/destroyed
        /// prefabs, prefabs without PlayerController, and conflicting re-registrations are rejected.</summary>
        public static bool RegisterShadowCharacterPrefab(int characterIdentity, GameObject prefab)
        {
            return ShadowCharacters.Register(characterIdentity, prefab);
        }

        /// <summary>Look up a registered presentation prefab for a custom character identity (>10).</summary>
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
        internal const int MaxWireCharacterIdentity = byte.MaxValue;
        internal const PlayableCharacters FallbackVanillaCharacter = PlayableCharacters.Pilot;

        internal static bool IsVanillaIdentity(int characterIdentity)
        {
            return characterIdentity >= MinVanillaCharacterIdentity
                && characterIdentity <= MaxVanillaCharacterIdentity;
        }

        internal static bool IsCustomIdentity(int characterIdentity)
        {
            return characterIdentity > MaxVanillaCharacterIdentity
                && characterIdentity <= MaxWireCharacterIdentity;
        }

        // Resolve the prefab used to instantiate a purely visual shadow PlayerController rig.
        // Vanilla identities (0..10) keep the original resource lookup path; custom identities
        // (>10) prefer a registered CompatApi presentation prefab and otherwise fall back to
        // the standard vanilla shell (Pilot) while callers preserve the real character identity.
        // Negative or out-of-wire-range identities also fall back safely without calling
        // CharacterSelectController with an invalid enum value.
        internal static GameObject ResolvePrefab(int characterIdentity)
        {
            if (IsVanillaIdentity(characterIdentity))
            {
                GameObject vanilla = LoadVanillaPrefab((PlayableCharacters)characterIdentity);
                if (vanilla != null) return vanilla;
                return characterIdentity == (int)FallbackVanillaCharacter
                    ? null
                    : LoadVanillaPrefab(FallbackVanillaCharacter);
            }

            if (IsCustomIdentity(characterIdentity))
            {
                GameObject registered;
                if (CompatApi.TryGetShadowCharacterPrefab(characterIdentity, out registered))
                    return registered;
            }

            return LoadVanillaPrefab(FallbackVanillaCharacter);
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
