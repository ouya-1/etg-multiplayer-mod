using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Object
    {
        public static FoyerCharacterSelectFlag[] flags = new FoyerCharacterSelectFlag[0];
        public static Target[] FindObjectsOfType<Target>() { return (Target[])(object)flags; }
        public static void Destroy(GameObject target) { target.destroyed = true; }
    }
    public struct Vector3 { public float x, y, z; }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject
    {
        public readonly Transform transform = new Transform();
        public bool activeSelf = true, destroyed;
        public string name;
        public GameObject(string label) { name = label; }
        public void SetActive(bool active) { activeSelf = active; }
        public Target AddComponent<Target>() where Target : class, new()
        {
            Target component = new Target();
            FoyerCharacterSelectFlag flag = component as FoyerCharacterSelectFlag;
            if (flag != null) flag.transform = transform;
            return component;
        }
    }
}

public enum PlayableCharacters { Pilot = 0, Eevee = 9, Gunslinger = 10 }
public sealed class PlayerController { public PlayableCharacters characterIdentity; }
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int meta, feeWrites, sessions;
    public void BeginNewSession() { sessions++; }
    public void Debit(int cost) { meta -= cost; feeWrites++; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromIdentity(PlayableCharacters character) { return "Player" + character; }
}
public sealed class FoyerCharacterSelectFlag
{
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public string CharacterPrefabPath;
    public bool IsAlternateCostume, IsEevee, IsGunslinger, unlocked = true, visible = true, rigidbody = true;
    public int availabilityQueries;
    public bool PrerequisitesFulfilled() { return unlocked; }
    public bool CanBeSelected()
    {
        availabilityQueries++;
        return (!IsEevee || GameStatsManager.Instance.meta >= 5)
            && (!IsGunslinger || GameStatsManager.Instance.meta >= 7);
    }
    public void OnSelectedCharacterCallback(PlayerController player)
    {
        if (CharacterPrefabPath == CharacterSelectController.GetCharacterPathFromIdentity(player.characterIdentity))
        {
            visible = false;
            rigidbody = false;
            if (IsEevee) GameStatsManager.Instance.Debit(5);
            if (IsGunslinger) GameStatsManager.Instance.Debit(7);
        }
    }
}
public sealed class Foyer
{
    public static bool DoMainMenu;
    public static Foyer Instance = new Foyer();
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    public int created, uiChanges;
    public IEnumerator OnSelectedCharacter(float delay, FoyerCharacterSelectFlag flag)
    {
        if (delay != 0f) throw new Exception("Recovery selection expected zero delay");
        GameStatsManager.Instance.BeginNewSession();
        PlayerController player = new PlayerController {
            characterIdentity = (PlayableCharacters)Enum.Parse(typeof(PlayableCharacters), flag.CharacterPrefabPath.Substring(6))
        };
        GameManager.Instance.PrimaryPlayer = player;
        CurrentSelectedCharacterFlag = flag;
        created++;
        foreach (FoyerCharacterSelectFlag subscribed in UnityEngine.Object.flags)
            subscribed.OnSelectedCharacterCallback(player);
        uiChanges++;
        yield return null;
        uiChanges++;
    }
    public void StartCoroutine(IEnumerator routine)
    {
        if (routine.MoveNext()) routines.Add(routine);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryInventory { public byte character; }
        private sealed class ClientRecoveryJournal { public RecoveryInventory inventory; }
        private sealed class CheckpointPlayer { public RecoveryInventory inventory; }
        private sealed class HostCheckpoint
        {
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private bool IsClient, hostContinuationPending;
        private HostCheckpoint continuingHostCheckpoint;
        private ClientRecoveryJournal pendingClientJournal;
        private bool recoverySelectingCharacter;
        private string recoveryError = "";
        private void SetRecoveryError(string message) { recoveryError = message; }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static void Check(string name, bool success)
        {
            checks++;
            if (!success) failures++;
            Console.WriteLine((success ? "PASS " : "FAIL ") + name);
        }
        private static FoyerCharacterSelectFlag Flag(PlayableCharacters character, bool unlocked)
        {
            return new FoyerCharacterSelectFlag { CharacterPrefabPath = CharacterSelectController.GetCharacterPathFromIdentity(character),
                IsEevee = character == PlayableCharacters.Eevee, IsGunslinger = character == PlayableCharacters.Gunslinger,
                unlocked = unlocked };
        }
        private static EtgMultiplayerPlugin Fresh(PlayableCharacters character, FoyerCharacterSelectFlag flag, int meta)
        {
            GameManager.Instance = new GameManager();
            GameStatsManager.Instance = new GameStatsManager { meta = meta };
            Foyer.Instance = new Foyer();
            Foyer.DoMainMenu = false;
            UnityEngine.Object.flags = new[] { flag };
            return new EtgMultiplayerPlugin { pendingClientJournal = new ClientRecoveryJournal {
                inventory = new RecoveryInventory { character = (byte)character } } };
        }
        public static int Main()
        {
            FoyerCharacterSelectFlag eevee = Flag(PlayableCharacters.Eevee, true);
            EtgMultiplayerPlugin client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Check("unlocked-low-balance-recovery-flag-admitted", ReferenceEquals(RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag>(UnityEngine.Object.flags), client.pendingClientJournal.inventory), eevee)
                && eevee.availabilityQueries == 0);
            eevee.unlocked = false;
            Check("locked-recovery-flag-still-rejected", RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag>(UnityEngine.Object.flags), client.pendingClientJournal.inventory) == null);
            eevee.unlocked = true;
            eevee.IsAlternateCostume = true;
            FoyerCharacterSelectFlag foreign = Flag(PlayableCharacters.Gunslinger, true);
            Check("alternate-and-foreign-recovery-flags-still-rejected", RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag> { eevee, foreign }, client.pendingClientJournal.inventory) == null);
            eevee.IsAlternateCostume = false;
            client.SelectRecoveredCharacter();
            Check("client-restores-low-balance-eevee-without-fee", GameManager.Instance.PrimaryPlayer.characterIdentity
                == PlayableCharacters.Eevee && GameStatsManager.Instance.meta == 0 && GameStatsManager.Instance.feeWrites == 0
                && eevee.IsEevee && !eevee.IsGunslinger);
            client.SelectRecoveredCharacter();
            Check("client-repeated-selector-does-not-create-or-charge-twice", Foyer.Instance.created == 1
                && GameStatsManager.Instance.feeWrites == 0);
            Check("native-first-segment-creation-and-ui-retained", GameStatsManager.Instance.sessions == 1
                && Foyer.Instance.uiChanges == 1 && !eevee.visible && !eevee.rigidbody);
            Foyer.Instance.routines[0].MoveNext();
            Check("fee-markers-restored-before-next-coroutine-segment", eevee.IsEevee && !eevee.IsGunslinger
                && Foyer.Instance.uiChanges == 2);

            FoyerCharacterSelectFlag locked = Flag(PlayableCharacters.Eevee, false);
            client = Fresh(PlayableCharacters.Eevee, locked, 0);
            client.SelectRecoveredCharacter();
            Check("client-locked-character-not-granted", GameManager.Instance.PrimaryPlayer == null
                && client.recoveryError.Length > 0 && GameStatsManager.Instance.feeWrites == 0);
            UnityEngine.Object.flags = new FoyerCharacterSelectFlag[0];
            client.SelectRecoveredCharacter();
            Check("empty-foyer-waits-without-fee", GameManager.Instance.PrimaryPlayer == null && !client.recoverySelectingCharacter);
            eevee = Flag(PlayableCharacters.Eevee, true);
            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Foyer.Instance.CurrentSelectedCharacterFlag = eevee;
            client.SelectRecoveredCharacter();
            Check("same-selected-client-character-retains-existing-noop", GameManager.Instance.PrimaryPlayer == null
                && Foyer.Instance.created == 0 && !client.recoverySelectingCharacter);
            Foyer.Instance.CurrentSelectedCharacterFlag = null;
            GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Pilot };
            client.SelectRecoveredCharacter();
            Check("existing-player-is-not-reselected", Foyer.Instance.created == 0);
            GameManager.Instance.PrimaryPlayer = null;
            Foyer.DoMainMenu = true;
            client.SelectRecoveredCharacter();
            Check("main-menu-selector-waits", Foyer.Instance.created == 0 && !client.recoverySelectingCharacter);

            FoyerCharacterSelectFlag gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            EtgMultiplayerPlugin host = Fresh(PlayableCharacters.Gunslinger, gunslinger, 0);
            Check("host-selector-restores-gunslinger-without-new-balance-gate", host.SelectCheckpointCharacter(
                (byte)PlayableCharacters.Gunslinger) && GameManager.Instance.PrimaryPlayer.characterIdentity
                == PlayableCharacters.Gunslinger && GameStatsManager.Instance.feeWrites == 0
                && gunslinger.IsGunslinger && !gunslinger.IsEevee && gunslinger.availabilityQueries == 0);
            eevee = Flag(PlayableCharacters.Eevee, true);
            EtgMultiplayerPlugin clientHost = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Check("shared-client-host-selector-restores-eevee-without-fee", clientHost.SelectCheckpointCharacter(
                (byte)PlayableCharacters.Eevee) && GameStatsManager.Instance.meta == 0 && eevee.IsEevee);
            gunslinger = Flag(PlayableCharacters.Gunslinger, false);
            host = Fresh(PlayableCharacters.Gunslinger, gunslinger, 0);
            Check("host-locked-character-not-granted", !host.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                && GameManager.Instance.PrimaryPlayer == null && GameStatsManager.Instance.feeWrites == 0);

            eevee = Flag(PlayableCharacters.Eevee, true);
            Fresh(PlayableCharacters.Eevee, eevee, 5);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, eevee));
            Check("normal-selection-eevee-fee-remains-five", GameStatsManager.Instance.meta == 0
                && GameStatsManager.Instance.feeWrites == 1 && eevee.IsEevee);
            gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            Fresh(PlayableCharacters.Gunslinger, gunslinger, 7);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, gunslinger));
            Check("normal-selection-gunslinger-fee-remains-seven", GameStatsManager.Instance.meta == 0
                && GameStatsManager.Instance.feeWrites == 1 && gunslinger.IsGunslinger);
            GameStatsManager.Instance.meta = 4;
            Check("normal-low-balance-eevee-still-unselectable", !eevee.CanBeSelected());
            GameStatsManager.Instance.meta = 6;
            Check("normal-low-balance-gunslinger-still-unselectable", !gunslinger.CanBeSelected());
            FoyerCharacterSelectFlag core = Flag(PlayableCharacters.Pilot, true);
            Fresh(PlayableCharacters.Pilot, core, 0);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, core));
            Check("normal-core-character-still-free", GameStatsManager.Instance.feeWrites == 0);
            eevee = Flag(PlayableCharacters.Eevee, true);
            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            UnityEngine.Object.flags = new[] { eevee, gunslinger };
            client.SelectRecoveredCharacter();
            Check("fee-scope-does-not-change-other-character-flag", gunslinger.IsGunslinger && gunslinger.visible
                && gunslinger.rigidbody && GameStatsManager.Instance.feeWrites == 0);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
