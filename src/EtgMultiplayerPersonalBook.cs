using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo PersonalBookOpening = AccessTools.Field(typeof(AmmonomiconController), "m_isOpening");
        private static readonly FieldInfo PersonalBookQueued = AccessTools.Field(typeof(AmmonomiconController), "m_transitionIsQueued");
        private static readonly FieldInfo PersonalBookLeft = AccessTools.Field(typeof(AmmonomiconController), "m_ImpendingLeftPageManager");
        private static readonly FieldInfo PersonalBookRight = AccessTools.Field(typeof(AmmonomiconController), "m_ImpendingRightPageManager");
        private static readonly MethodInfo PersonalBookStopClosing = AccessTools.Method(typeof(AmmonomiconController), "ForceTerminateClosing");
        private static readonly MethodInfo PersonalBookClose = AccessTools.Method(typeof(AmmonomiconController), "HandleCloseAmmonomicon");
        private readonly List<KeyValuePair<AmmonomiconController, GameObject>> personalBookCards =
            new List<KeyValuePair<AmmonomiconController, GameObject>>();

        private void InstallPersonalBookHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameManager), "PauseRaw"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalBookPauseRawPostfix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(AmmonomiconController), "HandleQueuedUnlocks_CR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalBookUnlockTranspiler"));
        }

        public static void PersonalBookPauseRawPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (!plugin.personalPauseActive && !plugin.sessionStarted && !plugin.hosting && !plugin.HasManualPeer))
                return;
            plugin.EndPersonalBook();
            plugin.HandoffPersonalPause();
        }

        private void EndPersonalBook()
        {
            if (!AmmonomiconController.HasInstance) return;
            AmmonomiconController book = AmmonomiconController.ForceInstance;
            AmmonomiconPageRenderer left = book.CurrentLeftPageRenderer;
            if (left != null && left.pageType == AmmonomiconPageRenderer.PageType.DEATH_LEFT) return;
            if (book.IsOpen || book.IsOpening || book.IsClosing)
            {
                try
                {
                    book.StopAllCoroutines();
                    if (book.Ammonomicon != null) book.Ammonomicon.StopAllCoroutines();
                    if (PersonalBookOpening != null) PersonalBookOpening.SetValue(book, false);
                    book.HandlingQueuedUnlocks = false;
                    if (PersonalBookQueued != null) PersonalBookQueued.SetValue(book, false);
                    if (PersonalBookStopClosing != null) PersonalBookStopClosing.Invoke(book, null);
                    foreach (AmmonomiconPageRenderer page in new[] { left, book.CurrentRightPageRenderer,
                        book.ImpendingLeftPageRenderer, book.ImpendingRightPageRenderer })
                        if (page != null && page.targetRenderer != null && page.targetRenderer.sharedMaterial != null)
                            page.targetRenderer.sharedMaterial.shader = ShaderCache.Acquire("Custom/AmmonomiconPageShader");
                    IEnumerator closing = PersonalBookClose != null
                        ? (IEnumerator)PersonalBookClose.Invoke(book, new object[] { false }) : null;
                    if (closing != null) closing.MoveNext();
                    if (PersonalBookLeft != null) PersonalBookLeft.SetValue(book, null);
                    if (PersonalBookRight != null) PersonalBookRight.SetValue(book, null);
                    if (book.gameObject != null) AkSoundEngine.PostEvent("Stop_UI_ammonomicon_open_01", book.gameObject);
                }
                catch (System.Exception e) { LogBoth("EndPersonalBook failed: " + e.Message); }
            }
            for (int index = personalBookCards.Count - 1; index >= 0; index--)
            {
                KeyValuePair<AmmonomiconController, GameObject> card = personalBookCards[index];
                if (card.Value == null) personalBookCards.RemoveAt(index);
                else if (card.Key == book)
                {
                    card.Value.SetActive(false);
                    Object.Destroy(card.Value);
                    personalBookCards.RemoveAt(index);
                }
            }
        }

        public static Object PersonalBookCreateUnlock(Object original, Vector3 position, Quaternion rotation,
            AmmonomiconController book)
        {
            Object created = Object.Instantiate(original, position, rotation);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && (plugin.personalPauseActive || plugin.sessionStarted || plugin.hosting || plugin.HasManualPeer))
            {
                plugin.personalBookCards.RemoveAll(card => card.Value == null);
                plugin.personalBookCards.Add(new KeyValuePair<AmmonomiconController, GameObject>(book, (GameObject)created));
            }
            return created;
        }

        public static IEnumerable<CodeInstruction> PersonalBookUnlockTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            FieldInfo owner = null;
            foreach (FieldInfo field in __originalMethod.DeclaringType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType == typeof(AmmonomiconController)) owner = field;
            MethodInfo instantiate = AccessTools.Method(typeof(Object), "Instantiate",
                new[] { typeof(Object), typeof(Vector3), typeof(Quaternion) });
            foreach (CodeInstruction native in original)
            {
                if (native.Calls(instantiate))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(native.labels);
                    load.blocks.AddRange(native.blocks);
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Ldfld, owner);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "PersonalBookCreateUnlock"));
                }
                else yield return new CodeInstruction(native);
            }
        }
    }
}
