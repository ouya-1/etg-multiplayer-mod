using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    /// <summary>
    /// Lightweight per-foyer-instance adapter attached to NPC_FoyerCharacter_Cultist.
    /// Stores only the exact original fields/FSM elements modified by this feature so leaving an
    /// online session cleanly restores the original local co-op entry when safe.
    /// </summary>
    internal sealed class CultistFoyerSelectionAdapter : MonoBehaviour
    {
        internal bool converted;
        internal bool pendingMidFoyerConvert;
        internal bool pendingOfflineRestore;
        internal bool offlineHiddenWaitingSwapOut;

        private bool origIsCoopCharacter;
        private GameObject origOverheadElement;
        private CharacterSelectIdleDoer addedIdleDoer;
        private PlayMakerFSM modifiedFsm;
        private FsmTransition modifiedInteractTransition;
        private string origInteractToState;
        private DialogueBox modifiedDialogueBox;
        private string origDialogue0;
        private FsmState modifiedChangeState;
        private FsmStateAction origChangeAction;
        private int origChangeActionIndex = -1;
        private bool subscribedToPlayerChanged;

        private FoyerCharacterSelectFlag CachedFlag
        {
            get { return GetComponent<FoyerCharacterSelectFlag>(); }
        }

        internal bool PrepareForNormalSelection(Foyer foyer, bool isMidFoyerJoin)
        {
            FoyerCharacterSelectFlag flag = CachedFlag;
            if (flag == null) return false;

            pendingOfflineRestore = false;
            offlineHiddenWaitingSwapOut = false;

            if (converted)
            {
                SyncVisibilityWithCurrentPrimary(flag);
                if (isMidFoyerJoin && foyer != null)
                {
                    EnsureNormalCallbackAndShader(foyer, flag);
                    EtgMultiplayerPlugin.TryInsertCultistIntoActiveCharacterSelect(flag);
                }
                return true;
            }

            // If mid-foyer join happens while the player is currently talking to this NPC,
            // wait until the active conversation finishes before mutating the FSM/instance.
            if (isMidFoyerJoin && flag.talkDoer != null && flag.talkDoer.IsTalking)
            {
                pendingMidFoyerConvert = true;
                return false;
            }
            pendingMidFoyerConvert = false;

            bool wasActive = gameObject.activeSelf;
            origIsCoopCharacter = flag.IsCoopCharacter;
            origOverheadElement = flag.OverheadElement;

            // Synchronous inactive configuration window (no yield).
            if (wasActive) gameObject.SetActive(false);

            if (flag.OverheadElement == null && flag.talkDoer != null
                && flag.talkDoer.OverheadUIElementOnPreInteract != null)
            {
                flag.OverheadElement = flag.talkDoer.OverheadUIElementOnPreInteract;
            }

            CharacterSelectIdleDoer idle = GetComponent<CharacterSelectIdleDoer>();
            if (idle == null)
            {
                idle = gameObject.AddComponent<CharacterSelectIdleDoer>();
                addedIdleDoer = idle;
            }
            idle.coreIdleAnimation = CultistSelectionRules.CultistIdleAnimation;
            idle.onSelectedAnimation = string.Empty;
            idle.phases = new CharacterSelectIdlePhase[0];
            idle.IsEevee = false;

            ApplyFsmConversion();
            flag.IsCoopCharacter = false;
            converted = true;

            bool primaryIsCultist = IsPrimaryPlayerCultist();
            if (primaryIsCultist)
            {
                gameObject.SetActive(false);
                if (flag.specRigidbody != null) flag.specRigidbody.enabled = false;
            }
            else
            {
                gameObject.SetActive(true);
                flag.ToggleSelf(true);
            }

            if (isMidFoyerJoin && foyer != null)
            {
                EnsureNormalCallbackAndShader(foyer, flag);
                EtgMultiplayerPlugin.TryInsertCultistIntoActiveCharacterSelect(flag);
            }
            return true;
        }

        internal void SetupOfflineHiddenWaitForSwapOut(Foyer foyer)
        {
            FoyerCharacterSelectFlag flag = CachedFlag;
            if (flag == null) return;
            offlineHiddenWaitingSwapOut = true;
            gameObject.SetActive(false);
            if (flag.specRigidbody != null) flag.specRigidbody.enabled = false;
            if (foyer != null)
            {
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Combine(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
            }
        }

        private void OnOfflineSwapOutCheck(PlayerController newCharacter)
        {
            if (newCharacter == null || newCharacter.characterIdentity == PlayableCharacters.CoopCultist)
                return;
            Foyer foyer = Foyer.Instance;
            if (foyer != null)
            {
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
            }
            offlineHiddenWaitingSwapOut = false;
            if (converted)
            {
                RestoreOriginalCoopNpc(foyer);
            }
            else
            {
                FoyerCharacterSelectFlag flag = CachedFlag;
                gameObject.SetActive(true);
                if (flag != null)
                {
                    if (flag.sprite != null) SpriteOutlineManager.RemoveOutlineFromSprite(flag.sprite, true);
                    if (flag.specRigidbody != null)
                    {
                        flag.specRigidbody.enabled = true;
                        if (PhysicsEngine.HasInstance && PhysicsEngine.Instance != null)
                            PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(flag.specRigidbody);
                    }
                }
            }
        }

        internal void RequestRestoreForOffline(Foyer foyer)
        {
            pendingMidFoyerConvert = false;
            if (!converted) return;

            FoyerCharacterSelectFlag flag = CachedFlag;
            bool inConversation = flag != null && flag.talkDoer != null && flag.talkDoer.IsTalking;
            bool selecting = (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsSelectingCharacter)
                || Foyer.IsCurrentlyPlayingCharacterSelect;

            if (inConversation || selecting || IsPrimaryPlayerCultist())
            {
                pendingOfflineRestore = true;
                if (IsPrimaryPlayerCultist() && foyer != null)
                {
                    foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                        foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
                    foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Combine(
                        foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
                }
                return;
            }

            RestoreOriginalCoopNpc(foyer);
        }

        private void Update()
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (pendingMidFoyerConvert)
            {
                FoyerCharacterSelectFlag flag = CachedFlag;
                if (flag != null && (flag.talkDoer == null || !flag.talkDoer.IsTalking))
                {
                    if (plugin != null && plugin.IsOnlineCultistSelectionActive())
                    {
                        PrepareForNormalSelection(Foyer.Instance, true);
                    }
                    else
                    {
                        pendingMidFoyerConvert = false;
                    }
                }
            }

            if (pendingOfflineRestore && converted)
            {
                if (plugin != null && plugin.IsOnlineCultistSelectionActive())
                {
                    pendingOfflineRestore = false;
                    return;
                }

                FoyerCharacterSelectFlag flag = CachedFlag;
                bool inConversation = flag != null && flag.talkDoer != null && flag.talkDoer.IsTalking;
                bool selecting = (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsSelectingCharacter)
                    || Foyer.IsCurrentlyPlayingCharacterSelect;

                if (!inConversation && !selecting && !IsPrimaryPlayerCultist())
                {
                    RestoreOriginalCoopNpc(Foyer.Instance);
                }
            }
        }

        internal void RestoreOriginalCoopNpc(Foyer foyer)
        {
            pendingOfflineRestore = false;
            pendingMidFoyerConvert = false;
            if (!converted) return;

            FoyerCharacterSelectFlag flag = CachedFlag;
            if (flag == null)
            {
                converted = false;
                return;
            }

            bool wasActive = gameObject.activeSelf;
            if (wasActive) gameObject.SetActive(false);

            RevertFsmConversion();
            flag.IsCoopCharacter = origIsCoopCharacter;
            flag.OverheadElement = origOverheadElement;

            if (addedIdleDoer != null)
            {
                Destroy(addedIdleDoer);
                addedIdleDoer = null;
            }

            if (foyer != null)
            {
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(flag.OnSelectedCharacterCallback));
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(OnOfflineSwapOutCheck));
                foyer.OnCoopModeChanged = (Action)Delegate.Remove(
                    foyer.OnCoopModeChanged, new Action(flag.OnCoopChangedCallback));
                foyer.OnCoopModeChanged = (Action)Delegate.Combine(
                    foyer.OnCoopModeChanged, new Action(flag.OnCoopChangedCallback));
            }
            subscribedToPlayerChanged = false;
            converted = false;

            gameObject.SetActive(true);
            if (flag.sprite != null) SpriteOutlineManager.RemoveOutlineFromSprite(flag.sprite, true);
            if (flag.specRigidbody != null)
            {
                flag.specRigidbody.enabled = true;
                if (PhysicsEngine.HasInstance && PhysicsEngine.Instance != null)
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(flag.specRigidbody);
            }
        }

        private void SyncVisibilityWithCurrentPrimary(FoyerCharacterSelectFlag flag)
        {
            if (IsPrimaryPlayerCultist())
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                if (flag.specRigidbody != null) flag.specRigidbody.enabled = false;
            }
            else
            {
                if (!gameObject.activeSelf) gameObject.SetActive(true);
                flag.ToggleSelf(true);
            }
        }

        private void EnsureNormalCallbackAndShader(Foyer foyer, FoyerCharacterSelectFlag flag)
        {
            foyer.OnCoopModeChanged = (Action)Delegate.Remove(
                foyer.OnCoopModeChanged, new Action(flag.OnCoopChangedCallback));
            if (!subscribedToPlayerChanged)
            {
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Remove(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(flag.OnSelectedCharacterCallback));
                foyer.OnPlayerCharacterChanged = (Action<PlayerController>)Delegate.Combine(
                    foyer.OnPlayerCharacterChanged, new Action<PlayerController>(flag.OnSelectedCharacterCallback));
                subscribedToPlayerChanged = true;
            }

            tk2dBaseSprite spr = flag.sprite;
            if (spr != null)
            {
                spr.usesOverrideMaterial = true;
                Renderer rend = spr.renderer;
                if (rend != null && rend.material != null && rend.material.shader != null
                    && !rend.material.shader.name.Contains("PlayerPalettized"))
                {
                    Shader target = ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTiltedCutout");
                    if (target != null) rend.material.shader = target;
                }
            }
        }

        private void ApplyFsmConversion()
        {
            PlayMakerFSM[] fsms = GetComponents<PlayMakerFSM>();
            for (int f = 0; f < fsms.Length; f++)
            {
                PlayMakerFSM fsm = fsms[f];
                if (fsm == null || fsm.Fsm == null || fsm.FsmStates == null) continue;

                FsmState sitting = null;
                FsmState switchboard = null;
                FsmState firstSpeech = null;
                FsmState changeState = null;

                for (int s = 0; s < fsm.FsmStates.Length; s++)
                {
                    FsmState st = fsm.FsmStates[s];
                    if (st == null) continue;
                    if (st.Name == CultistSelectionRules.CultistFsmSittingState) sitting = st;
                    else if (st.Name == CultistSelectionRules.CultistFsmSwitchboardState) switchboard = st;
                    else if (st.Name == CultistSelectionRules.CultistFsmFirstSpeechState) firstSpeech = st;
                    else if (st.Name == CultistSelectionRules.CultistFsmChangeState) changeState = st;
                }

                if (sitting == null || switchboard == null || firstSpeech == null || changeState == null)
                    continue;

                // Ensure actions are loaded before mutating.
                changeState.LoadActions();
                firstSpeech.LoadActions();

                int changeActionIdx = -1;
                if (changeState.Actions != null)
                {
                    for (int a = 0; a < changeState.Actions.Length; a++)
                    {
                        if (changeState.Actions[a] is ChangeCoopMode)
                        {
                            changeActionIdx = a;
                            break;
                        }
                    }
                }
                if (changeActionIdx < 0) continue;

                // 1. Sitting Around: playerInteract -> Mode Switchboard
                if (sitting.Transitions != null)
                {
                    for (int t = 0; t < sitting.Transitions.Length; t++)
                    {
                        FsmTransition tr = sitting.Transitions[t];
                        if (tr != null && tr.EventName == "playerInteract")
                        {
                            modifiedInteractTransition = tr;
                            origInteractToState = tr.ToState;
                            tr.ToState = switchboard.Name;
                            break;
                        }
                    }
                }

                // 2. First Speech: #CHARACTER_SELECT_COOP_START -> #CHARACTER_SELECT_CHANGE_QUESTION
                if (firstSpeech.Actions != null)
                {
                    for (int a = 0; a < firstSpeech.Actions.Length; a++)
                    {
                        DialogueBox box = firstSpeech.Actions[a] as DialogueBox;
                        if (box != null && box.dialogue != null && box.dialogue.Length > 0)
                        {
                            modifiedDialogueBox = box;
                            origDialogue0 = box.dialogue[0].Value;
                            box.dialogue[0].Value = CultistSelectionRules.CultistNewDialogueKey;
                            break;
                        }
                    }
                }

                // 3. Do Character Change: replace ChangeCoopMode in-place with ChangeToNewCharacter
                origChangeAction = changeState.Actions[changeActionIdx];
                origChangeActionIndex = changeActionIdx;
                modifiedChangeState = changeState;

                ChangeToNewCharacter replacement = new ChangeToNewCharacter();
                replacement.PlayerPrefabPath = CultistSelectionRules.CultistPrefabPath;
                replacement.Init(changeState);
                changeState.Actions[changeActionIdx] = replacement;

                modifiedFsm = fsm;
                break;
            }
        }

        private void RevertFsmConversion()
        {
            if (modifiedInteractTransition != null)
            {
                modifiedInteractTransition.ToState = origInteractToState;
                modifiedInteractTransition = null;
            }
            if (modifiedDialogueBox != null && modifiedDialogueBox.dialogue != null && modifiedDialogueBox.dialogue.Length > 0)
            {
                modifiedDialogueBox.dialogue[0].Value = origDialogue0;
                modifiedDialogueBox = null;
            }
            if (modifiedChangeState != null && modifiedChangeState.Actions != null
                && origChangeActionIndex >= 0 && origChangeActionIndex < modifiedChangeState.Actions.Length
                && origChangeAction != null)
            {
                modifiedChangeState.Actions[origChangeActionIndex] = origChangeAction;
                modifiedChangeState = null;
                origChangeAction = null;
                origChangeActionIndex = -1;
            }
            modifiedFsm = null;
        }

        private static bool IsPrimaryPlayerCultist()
        {
            return GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.CoopCultist;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static WeakReference activeCharacterSelectIteratorRef;
        private static FoyerCharacterSelectFlag cachedCultistFoyerFlag;
        private static float lastSoloCultistArkNoticeAt = -100f;
        private bool cultistOnlineFoyerApplied;
        private Foyer cultistOnlineFoyerInstance;

        private void InstallCultistSelectionHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);

            harmony.Patch(AccessTools.Method(typeof(Foyer), "SetUpCharacterCallbacks"),
                prefix: new HarmonyMethod(hooks, "CultistFoyerSetUpPrefix"),
                postfix: new HarmonyMethod(hooks, "CultistFoyerSetUpPostfix"));

            harmony.Patch(AccessTools.Method(typeof(Foyer), "HandleCharacterSelect"),
                postfix: new HarmonyMethod(hooks, "CultistFoyerHandleCharacterSelectPostfix"));

            harmony.Patch(AccessTools.Method(typeof(Foyer), "DisableActiveCharacterSelectCharacter"),
                prefix: new HarmonyMethod(hooks, "CultistFoyerDisableActivePrefix"));

            harmony.Patch(AccessTools.Method(typeof(FoyerCharacterSelectFlag), "CreateOverheadElement"),
                postfix: new HarmonyMethod(hooks, "CultistCreateOverheadElementPostfix"));

            harmony.Patch(AccessTools.Method(typeof(FoyerCharacterSelectFlag), "ChangeToAlternateCostume"),
                postfix: new HarmonyMethod(hooks, "CultistChangeToAlternateCostumePostfix"));

            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Awake"),
                transpiler: new HarmonyMethod(hooks, "CultistPlayerAwakeTranspiler"));

            MethodInfo setPrefab = AccessTools.PropertySetter(typeof(GameManager), "PlayerPrefabForNewGame");
            if (setPrefab != null)
            {
                harmony.Patch(setPrefab,
                    prefix: new HarmonyMethod(hooks, "CultistSetPlayerPrefabPrefix"),
                    postfix: new HarmonyMethod(hooks, "CultistSetPlayerPrefabPostfix"));
            }

            harmony.Patch(AccessTools.Method(typeof(CharacterCostumeSwapper), "Update"),
                postfix: new HarmonyMethod(hooks, "CultistCostumeSwapperUpdatePostfix"));

            MethodInfo arkClockhairMoveNext = FindArkHandleClockhairMoveNext();
            if (arkClockhairMoveNext != null)
            {
                // Use ILManipulator instead of Harmony Transpiler so HarmonyX keeps ILLabel operands
                // intact for third-party ILManipulators on the same iterator (e.g. Alexandria).
                harmony.Patch(arkClockhairMoveNext,
                    ilmanipulator: new HarmonyMethod(hooks, "CultistArkHandleClockhairILManipulator"));
            }
            else
            {
                LogBoth("CULTIST: ArkController.HandleClockhair MoveNext not found for solo/team Ark routing.");
            }
        }

        private static MethodInfo FindArkHandleClockhairMoveNext()
        {
            Type[] nested = typeof(ArkController).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < nested.Length; i++)
            {
                if (nested[i].Name.IndexOf("HandleClockhair", StringComparison.Ordinal) >= 0)
                {
                    MethodInfo moveNext = nested[i].GetMethod("MoveNext",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (moveNext != null) return moveNext;
                }
            }
            return null;
        }

        private static FoyerCharacterSelectFlag FindCultistFoyerFlag()
        {
            if (cachedCultistFoyerFlag != null) return cachedCultistFoyerFlag;
            // Include inactive flags via Resources.FindObjectsOfTypeAll in the current scene.
            FoyerCharacterSelectFlag[] activeFlags = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>();
            for (int i = 0; i < activeFlags.Length; i++)
            {
                if (CultistSelectionRules.IsCultistPrefabPath(activeFlags[i].CharacterPrefabPath))
                {
                    cachedCultistFoyerFlag = activeFlags[i];
                    return cachedCultistFoyerFlag;
                }
            }
            FoyerCharacterSelectFlag[] allFlags = Resources.FindObjectsOfTypeAll<FoyerCharacterSelectFlag>();
            for (int i = 0; i < allFlags.Length; i++)
            {
                FoyerCharacterSelectFlag f = allFlags[i];
                if (f != null && f.gameObject != null && f.gameObject.scene.IsValid()
                    && CultistSelectionRules.IsCultistPrefabPath(f.CharacterPrefabPath))
                {
                    cachedCultistFoyerFlag = f;
                    return cachedCultistFoyerFlag;
                }
            }
            return null;
        }

        private static CultistFoyerSelectionAdapter GetOrAddCultistAdapter(FoyerCharacterSelectFlag flag)
        {
            if (flag == null) return null;
            CultistFoyerSelectionAdapter adapter = flag.GetComponent<CultistFoyerSelectionAdapter>();
            if (adapter == null) adapter = flag.gameObject.AddComponent<CultistFoyerSelectionAdapter>();
            return adapter;
        }

        internal bool IsOnlineCultistSelectionActive()
        {
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            return CultistSelectionRules.ShouldEnableOnlineCultistSelection(
                hosting, IsClient, sessionStarted, isLocalCoop);
        }

        internal void PrepareCultistFoyerFlagForRecovery(byte characterIdentity)
        {
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (!CultistSelectionRules.ShouldPrepareCultistForRecovery(characterIdentity, isLocalCoop)
                && !CultistSelectionRules.ShouldEnableOnlineCultistSelection(hosting, IsClient, sessionStarted, isLocalCoop))
                return;
            FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
            if (flag == null) return;
            CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
            if (adapter != null) adapter.PrepareForNormalSelection(Foyer.Instance, false);
        }

        internal void TickCultistFoyerOnlineState()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || !gm.IsFoyer || Foyer.Instance == null)
            {
                cultistOnlineFoyerApplied = false;
                cultistOnlineFoyerInstance = null;
                return;
            }
            bool isLocalCoop = gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            bool shouldEnable = CultistSelectionRules.ShouldEnableOnlineCultistSelection(
                hosting, IsClient, sessionStarted, isLocalCoop);
            if (!shouldEnable)
            {
                cultistOnlineFoyerApplied = false;
                cultistOnlineFoyerInstance = null;
                return;
            }
            if (cultistOnlineFoyerApplied && ReferenceEquals(cultistOnlineFoyerInstance, Foyer.Instance))
                return;
            OnCultistSessionJoinedInFoyer();
        }

        internal void OnCultistSessionJoinedInFoyer()
        {
            if (!GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsFoyer)
                return;
            bool isLocalCoop = GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (!CultistSelectionRules.ShouldEnableOnlineCultistSelection(hosting, IsClient, sessionStarted, isLocalCoop))
                return;
            FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
            if (flag == null) return;
            CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
            if (adapter != null && adapter.PrepareForNormalSelection(Foyer.Instance, true))
            {
                cultistOnlineFoyerApplied = true;
                cultistOnlineFoyerInstance = Foyer.Instance;
            }
        }

        internal void OnCultistSessionLeftInFoyer()
        {
            cultistOnlineFoyerApplied = false;
            cultistOnlineFoyerInstance = null;
            FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
            if (flag == null) return;
            CultistFoyerSelectionAdapter adapter = flag.GetComponent<CultistFoyerSelectionAdapter>();
            if (adapter != null) adapter.RequestRestoreForOffline(Foyer.Instance);
        }

        public static void CultistFoyerSetUpPrefix(Foyer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
            if (flag == null) return;

            if (plugin != null && CultistSelectionRules.ShouldEnableOnlineCultistSelection(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted, isLocalCoop))
            {
                CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
                if (adapter != null) adapter.PrepareForNormalSelection(__instance, false);
            }
            else if (!isLocalCoop && GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.CoopCultist)
            {
                // Offline return to Breach while still playing Cultist: hide NPC and restore on swap-out.
                CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
                if (adapter != null) adapter.SetupOfflineHiddenWaitForSwapOut(__instance);
            }
        }

        public static void CultistFoyerSetUpPostfix(Foyer __instance, List<FoyerCharacterSelectFlag> __result)
        {
            if (GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.CoopCultist)
            {
                FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
                if (flag != null && flag.gameObject.activeSelf)
                {
                    flag.gameObject.SetActive(false);
                    if (flag.specRigidbody != null) flag.specRigidbody.enabled = false;
                }
            }
        }

        public static void CultistFoyerHandleCharacterSelectPostfix(ref IEnumerator __result)
        {
            activeCharacterSelectIteratorRef = __result != null ? new WeakReference(__result) : null;
        }

        public static void CultistFoyerDisableActivePrefix(Foyer __instance)
        {
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (isLocalCoop) return;
            if (!GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.PrimaryPlayer == null
                || GameManager.Instance.PrimaryPlayer.characterIdentity != PlayableCharacters.CoopCultist)
                return;

            FoyerCharacterSelectFlag flag = FindCultistFoyerFlag();
            if (flag == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && CultistSelectionRules.ShouldEnableOnlineCultistSelection(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted, false))
            {
                CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
                if (adapter != null) adapter.PrepareForNormalSelection(__instance, false);
            }
            else
            {
                CultistFoyerSelectionAdapter adapter = GetOrAddCultistAdapter(flag);
                if (adapter != null) adapter.SetupOfflineHiddenWaitForSwapOut(__instance);
            }
        }

        internal static bool TryInsertCultistIntoActiveCharacterSelect(FoyerCharacterSelectFlag cultistFlag)
        {
            if (cultistFlag == null || activeCharacterSelectIteratorRef == null) return false;
            object iterator = activeCharacterSelectIteratorRef.Target;
            if (iterator == null) return false;
            if (!GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsSelectingCharacter)
                return false;

            try
            {
                Type iterType = iterator.GetType();
                FieldInfo storeyField = null;
                FieldInfo[] iterFields = iterType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < iterFields.Length; i++)
                {
                    if (iterFields[i].FieldType.Name.IndexOf("AnonStorey", StringComparison.Ordinal) >= 0)
                    {
                        storeyField = iterFields[i];
                        break;
                    }
                }
                if (storeyField == null) return false;
                object storey = storeyField.GetValue(iterator);
                if (storey == null) return false;

                Type storeyType = storey.GetType();
                FieldInfo listField = storeyType.GetField("sortedByXAxis", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo selectedField = storeyType.GetField("currentSelected", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (listField == null || selectedField == null) return false;

                List<FoyerCharacterSelectFlag> list = listField.GetValue(storey) as List<FoyerCharacterSelectFlag>;
                if (list == null || list.Contains(cultistFlag)) return false;

                int currentSelected = (int)selectedField.GetValue(storey);
                List<float> xs = new List<float>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    xs.Add(list[i] != null ? list[i].transform.position.x : float.MaxValue);

                int insertIndex = CultistSelectionRules.ComputeSortedInsertIndex(
                    xs, cultistFlag.transform.position.x, ref currentSelected);
                list.Insert(insertIndex, cultistFlag);
                selectedField.SetValue(storey, currentSelected);

                // Rebuild overhead panel if needed for the currently selected flag.
                if (currentSelected >= 0 && currentSelected < list.Count && list[currentSelected] != null
                    && list[currentSelected] == cultistFlag)
                {
                    cultistFlag.CreateOverheadElement();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void CultistCreateOverheadElementPostfix(
            FoyerCharacterSelectFlag __instance, FoyerInfoPanelController __result)
        {
            if (__result != null && __result.characterIdentity == PlayableCharacters.CoopCultist)
            {
                __result.offset = new Vector3(0.75f, CultistSelectionRules.CultistOverheadOffsetY, 0f);
            }
        }

        public static void CultistChangeToAlternateCostumePostfix(FoyerCharacterSelectFlag __instance)
        {
            if (__instance == null || !CultistSelectionRules.IsCultistPrefabPath(__instance.CharacterPrefabPath))
                return;
            if (!__instance.IsAlternateCostume && __instance.spriteAnimator != null)
            {
                __instance.spriteAnimator.Play(CultistSelectionRules.CultistIdleAnimation);
            }
        }

        public static IEnumerable<CodeInstruction> CultistPlayerAwakeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo usesRandomField = AccessTools.Field(typeof(PlayerController), "m_usesRandomStartingEquipment");
            MethodInfo suppressMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SuppressStandaloneCultistRandomEquipment");
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            if (usesRandomField == null || suppressMethod == null) return list;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].opcode == OpCodes.Ldfld && ReferenceEquals(list[i].operand, usesRandomField))
                {
                    // Insert right before `if (m_usesRandomStartingEquipment)` read.
                    // The preceding instruction is `ldarg.0`, so keep labels on that `ldarg.0`.
                    int insertAt = i;
                    if (i > 0 && list[i - 1].opcode == OpCodes.Ldarg_0)
                    {
                        CodeInstruction callLdarg = new CodeInstruction(OpCodes.Ldarg_0);
                        callLdarg.labels.AddRange(list[i - 1].labels);
                        list[i - 1].labels.Clear();
                        list.Insert(i - 1, callLdarg);
                        list.Insert(i, new CodeInstruction(OpCodes.Call, suppressMethod));
                    }
                    else
                    {
                        list.Insert(insertAt, new CodeInstruction(OpCodes.Dup));
                        list.Insert(insertAt + 1, new CodeInstruction(OpCodes.Call, suppressMethod));
                    }
                    break;
                }
            }
            return list;
        }

        public static void SuppressStandaloneCultistRandomEquipment(PlayerController player)
        {
            if (player == null) return;
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (CultistSelectionRules.ShouldSuppressRandomStartingEquipment(
                    player.characterIdentity == PlayableCharacters.CoopCultist, isLocalCoop))
            {
                player.m_usesRandomStartingEquipment = false;
            }
        }

        public static void CultistSetPlayerPrefabPrefix(GameObject value, out PlayableCharacters? __state)
        {
            __state = null;
            if (value == null || GameManager.Options == null) return;
            PlayerController pc = value.GetComponent<PlayerController>();
            if (pc != null && CultistSelectionRules.ShouldPreserveLastPlayedCharacter((int)pc.characterIdentity))
            {
                __state = GameManager.Options.LastPlayedCharacter;
            }
        }

        public static void CultistSetPlayerPrefabPostfix(PlayableCharacters? __state)
        {
            if (__state.HasValue && GameManager.Options != null)
            {
                GameManager.Options.LastPlayedCharacter = __state.Value;
            }
        }

        public static void CultistCostumeSwapperUpdatePostfix(CharacterCostumeSwapper __instance)
        {
            if (__instance == null || !GameManager.HasInstance || GameManager.Instance == null) return;
            GameManager gm = GameManager.Instance;
            bool isLocalCoop = gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (!CultistSelectionRules.ShouldResetCultistCostumeSwapper(
                    (int)__instance.TargetCharacter, __instance.m_active, isLocalCoop,
                    GameManager.IsReturningToBreach, gm.IsSelectingCharacter, gm.IsLoadingLevel,
                    gm.PrimaryPlayer != null))
                return;

            if (gm.PrimaryPlayer.characterIdentity != PlayableCharacters.CoopCultist)
            {
                if (__instance.AlternateCostumeSprite != null)
                {
                    SpriteOutlineManager.RemoveOutlineFromSprite(__instance.AlternateCostumeSprite);
                    if (__instance.AlternateCostumeSprite.renderer != null)
                        __instance.AlternateCostumeSprite.renderer.enabled = true;
                }
                if (__instance.CostumeSprite != null)
                {
                    SpriteOutlineManager.RemoveOutlineFromSprite(__instance.CostumeSprite);
                    if (__instance.CostumeSprite.renderer != null)
                        __instance.CostumeSprite.renderer.enabled = false;
                }
            }
            else
            {
                bool wearingAlt = gm.PrimaryPlayer.IsUsingAlternateCostume;
                if (__instance.AlternateCostumeSprite != null && __instance.AlternateCostumeSprite.renderer != null)
                    __instance.AlternateCostumeSprite.renderer.enabled = !wearingAlt;
                if (__instance.CostumeSprite != null && __instance.CostumeSprite.renderer != null)
                    __instance.CostumeSprite.renderer.enabled = wearingAlt;
            }
        }

        public static void CultistArkHandleClockhairILManipulator(MonoMod.Cil.ILContext il)
        {
            if (il == null || il.Instrs == null) return;
            MethodInfo tunnelCheck = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ArkShouldTreatAsCoopPastForTunnel");
            MethodInfo branchCheck = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ArkShouldEnterCoopPastBranch");
            if (tunnelCheck == null || branchCheck == null) return;

            Mono.Cecil.MethodReference tunnelRef = il.Import(tunnelCheck);
            Mono.Cecil.MethodReference branchRef = il.Import(branchCheck);
            Mono.Collections.Generic.Collection<Mono.Cecil.Cil.Instruction> instrs = il.Instrs;

            bool patchedTunnel = false;
            bool patchedBranch = false;
            for (int i = 0; i + 2 < instrs.Count; i++)
            {
                Mono.Cecil.Cil.Instruction ins0 = instrs[i];
                Mono.Cecil.Cil.Instruction ins1 = instrs[i + 1];
                Mono.Cecil.Cil.Instruction ins2 = instrs[i + 2];

                if (ins0.OpCode == Mono.Cecil.Cil.OpCodes.Ldfld
                    && IsPlayerCharacterIdentityField(ins0.Operand as Mono.Cecil.FieldReference)
                    && IsCecilLdcI4Value(ins1, (int)PlayableCharacters.CoopCultist))
                {
                    if (ins2.OpCode == Mono.Cecil.Cil.OpCodes.Beq || ins2.OpCode == Mono.Cecil.Cil.OpCodes.Beq_S)
                    {
                        ins0.OpCode = Mono.Cecil.Cil.OpCodes.Call;
                        ins0.Operand = tunnelRef;
                        ins1.OpCode = Mono.Cecil.Cil.OpCodes.Nop;
                        ins1.Operand = null;
                        ins2.OpCode = ins2.OpCode == Mono.Cecil.Cil.OpCodes.Beq_S
                            ? Mono.Cecil.Cil.OpCodes.Brtrue_S
                            : Mono.Cecil.Cil.OpCodes.Brtrue;
                        patchedTunnel = true;
                    }
                    else if (ins2.OpCode == Mono.Cecil.Cil.OpCodes.Bne_Un || ins2.OpCode == Mono.Cecil.Cil.OpCodes.Bne_Un_S)
                    {
                        ins0.OpCode = Mono.Cecil.Cil.OpCodes.Call;
                        ins0.Operand = branchRef;
                        ins1.OpCode = Mono.Cecil.Cil.OpCodes.Nop;
                        ins1.Operand = null;
                        ins2.OpCode = ins2.OpCode == Mono.Cecil.Cil.OpCodes.Bne_Un_S
                            ? Mono.Cecil.Cil.OpCodes.Brfalse_S
                            : Mono.Cecil.Cil.OpCodes.Brfalse;
                        patchedBranch = true;
                    }
                }
            }
            if (!patchedTunnel || !patchedBranch)
            {
                string msg = "CULTIST: CultistArkHandleClockhairILManipulator anchor mismatch: tunnel="
                    + patchedTunnel + " branch=" + patchedBranch;
                if (Instance != null) Instance.LogBoth(msg);
                else UnityEngine.Debug.LogWarning(msg);
            }
        }

        private static bool IsPlayerCharacterIdentityField(Mono.Cecil.FieldReference field)
        {
            return field != null
                && field.Name == "characterIdentity"
                && field.DeclaringType != null
                && field.DeclaringType.FullName == typeof(PlayerController).FullName;
        }

        private static bool IsCecilLdcI4Value(Mono.Cecil.Cil.Instruction ins, int value)
        {
            if (ins == null) return false;
            if (value == 7 && ins.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_7) return true;
            if (ins.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_S && ins.Operand is sbyte && (sbyte)ins.Operand == value) return true;
            if (ins.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4 && ins.Operand is int && (int)ins.Operand == value) return true;
            return false;
        }

        public static bool ArkShouldTreatAsCoopPastForTunnel(PlayerController shotPlayer)
        {
            if (shotPlayer == null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            bool sessionActive = plugin != null && plugin.sessionStarted;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool isLocalCoop = gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            bool hasSecondary = gm != null && gm.SecondaryPlayer != null;

            if (CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(
                    (int)shotPlayer.characterIdentity, sessionActive, isLocalCoop, hasSecondary))
            {
                ShowSoloCultistPastBlockedNotice();
                return false;
            }
            // Spec §7.1: Online host with any queued team past (including non-Cultist bulletless host
            // launching a teammate's past or fs_coop) uses the short tunnel instead of full credits.
            if (sessionActive && !plugin.IsClient && plugin.HasQueuedSequentialPast())
                return true;
            if (sessionActive && !plugin.IsClient && shotPlayer.characterIdentity == PlayableCharacters.CoopCultist)
                return false; // Alone in online session -> no queued fs_coop.
            return shotPlayer.characterIdentity == PlayableCharacters.CoopCultist;
        }

        public static bool ArkShouldEnterCoopPastBranch(PlayerController shotPlayer)
        {
            if (shotPlayer == null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            bool sessionActive = plugin != null && plugin.sessionStarted;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool isLocalCoop = gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            bool hasSecondary = gm != null && gm.SecondaryPlayer != null;

            if (CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(
                    (int)shotPlayer.characterIdentity, sessionActive, isLocalCoop, hasSecondary))
            {
                ShowSoloCultistPastBlockedNotice();
                return false;
            }
            if (sessionActive && !plugin.IsClient)
            {
                if (plugin.FirstQueuedPastIsCoopPast())
                    return true;
                // Spec §7.1: Redirecting to a non-Cultist past first -> explicitly clear IsCoopPast.
                GameManager.IsCoopPast = false;
                return false;
            }
            return shotPlayer.characterIdentity == PlayableCharacters.CoopCultist;
        }

        private static void ShowSoloCultistPastBlockedNotice()
        {
            float now = Time.unscaledTime;
            if (now - lastSoloCultistArkNoticeAt < 5f) return;
            lastSoloCultistArkNoticeAt = now;
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null
                && GameUIRoot.Instance.notificationController != null)
            {
                GameUIRoot.Instance.notificationController.DoCustomNotification(
                    MenuText("Cultist Past Unavailable Solo", "无法进入异教徒过去"),
                    MenuText("The Cultist's Past requires at least two players.", "异教徒过去需要至少两名玩家。"),
                    null, -1);
            }
        }

        // Signal state is owned by this session, never by the static routing policy.
        private readonly CoopSignalState coopSignals = new CoopSignalState();

        internal struct CoopSignalPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CoopSignalPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal CoopSignalState State { get { return owner.coopSignals; } }
            internal bool SessionActive { get { return owner.sessionStarted && !owner.localSessionLeftNatively; } }
            internal bool LobbyChatActive { get { return owner.IsFoyerLobbyChatActive(); } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Connected { get { return owner.link == LinkState.Connected; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal int ClientFloor { get { return owner.myFloor; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal uint Epoch { get { return owner.sessionEpoch; } }
            internal Guid SessionId { get { return owner.wireSessionId; } }
            internal uint LocalBinding { get { return owner.localOriginBinding; } }
            internal uint Binding { get { return owner.currentEnvelopeBinding; } }
            internal bool ClientReady { get { return !owner.ClientRecoveryBlocked && owner.ClientFloorEstablished(); } }
            internal bool HostReady { get { return !owner.hostFloorLoading && FloorAlreadyStandsHere(owner.currentFloorDescriptor); } }
            internal bool Loading { get { return owner.hostFloorLoading; } }
            internal float Now { get { return Time.unscaledTime; } }
            internal float Timeout { get { return PeerTimeout; } }
            internal Dictionary<PeerHandle, Peer>.ValueCollection Recipients { get { return owner.peers.Values; } }
            internal uint Origin() { return owner.LocalOriginBinding(); }
            internal bool TryAdmit(int slot, uint binding, out Peer player)
            {
                return owner.remotePlayers.TryGetValue(slot, out player) && owner.RemoteIdentityAdmitted(slot, binding, player);
            }
            internal void SendUp(byte[] packet) { owner.SendWorldPacket(packet, owner.manualPeer); }
            internal void SendLobbyUp(byte[] packet) { if (owner.HasManualPeer) owner.SendTo(packet, owner.manualPeer); }
            internal void Send(byte[] packet, Peer peer) { owner.SendTo(packet, peer.handle); }
        }

        internal void SendCoopPing(float x, float y) { CoopSignalRouting.Ping(new CoopSignalPort(this), x, y); }
        internal void SendCoopPhrase(byte id) { CoopSignalRouting.Phrase(new CoopSignalPort(this), id); }
        internal bool SendCoopChat(string text) { return CoopSignalRouting.Chat(new CoopSignalPort(this), text); }
        private int CoopSignalFloor { get { return CoopSignalRouting.Floor(new CoopSignalPort(this)); } }
        internal bool TryGetCoopPing(int slot, out float x, out float y)
        {
            return coopSignals.TryGetPing(slot, CoopSignalFloor, Time.unscaledTime, out x, out y);
        }
        internal bool TryGetCoopPhrase(int slot, out byte id)
        {
            return coopSignals.TryGetPhrase(slot, CoopSignalFloor, Time.unscaledTime, out id);
        }
        internal bool TryGetCoopChatBubble(int slot, out string text, out float age)
        {
            return coopSignals.TryGetChatBubble(slot, Time.unscaledTime, out text, out age);
        }
        internal int CoopChatHistoryCount { get { return coopSignals.ChatHistoryCount; } }
        internal CoopSignalState.ChatMessage GetCoopChatMessage(int index) { return coopSignals.GetChatMessage(index); }
        private void HandleCoopSignal(byte[] packet) { CoopSignalRouting.Downlink(new CoopSignalPort(this), packet); }
        private void HandleCoopSignalUplink(byte[] packet, Peer connection)
        {
            CoopSignalRouting.Uplink(new CoopSignalPort(this), packet, connection);
        }
        private void HandleLobbyCoopChatDownlink(byte[] packet)
        {
            CoopSignalRouting.LobbyChatDownlink(new CoopSignalPort(this), packet);
        }
        private void HandleLobbyCoopChatUplink(byte[] packet, PeerHandle from)
        {
            Peer connection;
            if (!peers.TryGetValue(from, out connection)) return;
            CoopSignalRouting.LobbyChatUplink(new CoopSignalPort(this), packet, connection);
        }

        private readonly FoyerTeamEntryStateCore teamEntry = new FoyerTeamEntryStateCore();
        private bool teamEntryCommitted { get { return teamEntry.Committed; } }
        private float teamLeaveConfirmUntil { get { return teamEntry.LeaveConfirmUntil; } }
        private bool teamRoomJoined { get { return teamEntry.RoomJoined; } }
        private int teamOwnSlot { get { return teamEntry.OwnSlot; } }
        private bool clientTeamEntryGranted { get { return sessionAdmission.ClientTeamEntryGranted; } }

        // Integration boundary: the flow receives only its room state and concrete effects.
        internal struct TeamRoomPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal TeamRoomPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const int MaxGuestSlots = MaxPeers, LeaveCopies = NativeLeaveSendCount;
            internal const float ReconnectHold = LobbyReconnectHoldSeconds;
            internal bool Joined { get { return owner.teamRoomJoined; } }
            internal int OwnSlot { get { return owner.teamOwnSlot; } }
            internal bool Committed { get { return owner.teamEntryCommitted; } }
            internal float LeaveConfirmUntil { get { return owner.teamLeaveConfirmUntil; } }
            internal void ObserveSlot(int slot) { owner.teamEntry.ObserveClientSlot(slot); }
            internal void Join(int slot) { owner.teamEntry.JoinRoom(slot); }
            internal void Commit() { owner.teamEntry.CommitEntry(); }
            internal void BeginLeave(float now) { owner.teamEntry.BeginLeaveConfirmation(now); }

            internal byte Members { get { return owner.lobbyMembers; } }
            internal byte PublishedHolds { get { return owner.lastPublishedLobbyHoldMask; } }
            internal float HostLostAt { get { return owner.lobbyHostLostAt; } }
            internal uint Epoch { get { return owner.lobbyEpoch; } }
            internal float NextName { get { return owner.lobbyNameAt; } }
            internal void BeginHostLoss(float now) { owner.lobbyMembership.BeginHostLoss(now); }
            internal void ClearHostLoss() { owner.lobbyMembership.ClearHostLoss(); }
            internal void ReconcileMembers(byte members) { owner.lobbyMembership.ReconcileMembers(members); }
            internal void PublishHolds(byte holds) { owner.lobbyMembership.PublishHeldSeats(holds); }
            internal void MarkNameSent(float now) { owner.lobbyMembership.TeamNameSent(now); }
            internal float NoticeUntil { get { return owner.steamNoticeCore.Until; } }
            internal string NoticeText { get { return owner.steamNoticeCore.Text; } }
            internal void ClearNotice() { owner.steamNoticeCore.Clear(); }
            internal bool InMainMenu { get { return Foyer.DoMainMenu; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal bool Connected { get { return owner.link == LinkState.Connected; } }
            internal bool HasSteamLobby { get { return owner.SteamHasLobby; } }
            internal bool UsesUdp { get { return owner.UsesUdpTransport; } }
            internal bool SteamConnectionLost
            {
                get
                {
                    return owner.activeTransportKind == TransportKind.Steam && (owner.steamLobby == null
                        || !owner.SteamHasLobby || owner.steamLobby.Phase == SteamLobbyPhase.Suspended
                        || owner.steamLobby.Phase == SteamLobbyPhase.Reconnecting);
                }
            }
            internal float Now { get { return Time.unscaledTime; } }
            internal float NextBroadcast { get { return owner.lobbyBroadcastAt; } }
            internal byte Holds { get { return owner.lobbyHoldMask; } }
            internal byte SteamMask { get { return owner.lobbySteamOriginMask; } }
            internal string LocalName { get { return owner.localPlayerName; } }
            internal string SteamError { get { return owner.steamError; } }
            internal bool CanSelect { get { return GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel; } }
            internal bool HasManualPeer { get { return owner.HasManualPeer; } }

            // Enumerate seats without handing out the mutable map or boxing its enumerator.
            public Dictionary<PeerHandle, Peer>.Enumerator GetEnumerator() { return owner.peers.GetEnumerator(); }
            internal bool IsSteamPeer(PeerHandle key) { return owner.IsSteamPeerHandle(key); }
            internal LobbyBoardEntry[] SteamBoard() { return owner.SteamLobbyBoardEntries(); }
            internal byte ConnectedSteamMask() { return owner.ConnectedLobbySteamOriginMask(); }
            internal byte ConnectedMembers() { return owner.ConnectedLobbyMembers(); }
            internal string NameAt(int slot)
            {
                string name;
                owner.lobbyNames.TryGetValue(slot, out name);
                return name;
            }
            internal static string Text(string english, string chinese) { return MenuText(english, chinese); }

            internal void UpdateHolds() { owner.UpdateLobbyHolds(); }
            internal void BeginHostEpoch()
            {
                owner.lobbyMembership.BeginHostEpoch(unchecked((uint)Environment.TickCount), owner.lobbyRetiredEpoch);
            }
            internal void ResetReadiness() { owner.ResetLobbyReadiness(); }
            internal bool SteamHostSide() { return owner.SteamIsHostSide(); }
            internal void OpenSteamSeats() { owner.SetSteamRoomJoinable(true, "lobby"); }
            internal void SendState() { owner.SendLobbyState(); }
            internal void SendName() { owner.SendOwnLobbyName(); }
            internal bool AdmissionsClear() { return owner.LobbyAdmissionsClear(); }
            internal void CollapseSelection() { owner.foyerLobbySelection.Collapse(); }
            internal void SendGrant(PeerHandle key, Peer peer) { owner.SendTo(owner.BuildSlotAssignment(peer), key); }
            internal void AnnounceRoster() { owner.rosterAnnouncements.AnnounceOnNextTick(); }
            internal void EnterFoyer() { owner.EnterFoyerFromNetworkMenu(); }

            internal bool EnsureMainMenu()
            {
                if (owner.networkMainMenu == null)
                    owner.networkMenuJoinView.BindMainMenu(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>());
                return owner.networkMainMenu != null;
            }
            internal void ShowPanel()
            {
                if (owner.networkMenu == null) owner.CreateNativeNetworkMenu(owner.networkMainMenu);
                owner.SetNativeMenuButtonsVisible(false);
                owner.networkMenu.IsVisible = true;
                if (!dfGUIManager.ModalStackContainsControl(owner.networkMenu)) dfGUIManager.PushModal(owner.networkMenu);
                owner.SetNetworkMenuView(NetworkMenuView.Steam);
            }
            internal byte[] LeavePacket() { return BuildPacket(MsgLeaveSession, 0, Vector3.zero); }
            internal void SendLeave(byte[] leave, PeerHandle key) { owner.SendTo(leave, key); }
            internal void NotifyManual(byte[] leave) { owner.NotifyManualPeerOfLeave(leave); }
            internal void ResetSession() { owner.ResetLocalSessionState(); }
            internal void TeardownSteam(string reason) { owner.SteamSessionTeardown(reason); }
            internal void ClearSteamJoin() { owner.ClearPendingSteamJoin(); }
            internal void ShowClosed(string message)
            {
                owner.connectionState.SetLinkError(message);
                owner.SetNetworkMenuView(NetworkMenuView.Choose);
                owner.networkMenuStatus.Text = message;
            }
        }

        private bool TeamRoomOpen() { return TeamRoomEntryFlow.Open(new TeamRoomPort(this)); }
        private LobbyBoardEntry[] TeamRoomEntries() { return TeamRoomEntryFlow.Entries(new TeamRoomPort(this)); }
        private void TickTeamRoom() { TeamRoomEntryFlow.Tick(new TeamRoomPort(this)); }
        private void ShowTeamRoom() { TeamRoomEntryFlow.Show(new TeamRoomPort(this)); }
        private bool TeamHostDisconnected() { return TeamRoomEntryFlow.HostDisconnected(new TeamRoomPort(this)); }
        private string TeamRoomNoticeText() { return TeamRoomEntryFlow.NoticeText(new TeamRoomPort(this)); }
        private bool StartTeamCharacterSelection() { return TeamRoomEntryFlow.Start(new TeamRoomPort(this)); }
        private void LeaveTeamRoom() { TeamRoomEntryFlow.Leave(new TeamRoomPort(this)); }
        private void ClearPendingSteamJoin() { networkMenuJoinView.ClearSteamJoin(); }
        private void LeaveNetworkSession(string reason, bool notifyPeers)
        {
            TeamRoomEntryFlow.LeaveSession(new TeamRoomPort(this), reason, notifyPeers);
        }
        private void CloseTeamRoom(string message, bool notifyPeers)
        {
            TeamRoomEntryFlow.Close(new TeamRoomPort(this), message, notifyPeers);
        }
    }
}
