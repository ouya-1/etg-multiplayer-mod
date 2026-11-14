using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class NpcInteractionNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    {
        checks++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        if (!value) failures++;
    }
    private static MethodDefinition Method(TypeDefinition type, string name, params string[] parameters)
    {
        return type.Methods.Single(m => m.Name == name
            && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameters));
    }
    private static bool Calls(MethodDefinition method, string type, string name)
    {
        return method.HasBody && method.Body.Instructions.Any(i => {
            MethodReference target = i.Operand as MethodReference;
            return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
                && target != null && target.DeclaringType.FullName == type && target.Name == name;
        });
    }
    private static int CallCount(MethodDefinition method, string type, string name)
    {
        return method.Body.Instructions.Count(i => {
            MethodReference target = i.Operand as MethodReference;
            return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
                && target != null && target.DeclaringType.FullName == type && target.Name == name;
        });
    }
    private static bool Field(TypeDefinition type, string name, string fieldType, bool isStatic)
    {
        return type.Fields.Any(f => f.Name == name && f.FieldType.FullName == fieldType
            && f.IsStatic == isStatic);
    }
    private static bool Literal(MethodDefinition method, string value)
    {
        return method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == value);
    }
    private static bool Iterator(MethodDefinition method)
    {
        return !method.IsStatic && method.ReturnType.FullName == "System.Collections.IEnumerator";
    }
    private static MethodDefinition IteratorBody(MethodDefinition factory)
    {
        TypeDefinition state = factory.Body.Instructions.Where(i => i.OpCode == OpCodes.Newobj)
            .Select(i => ((MethodReference)i.Operand).DeclaringType.Resolve())
            .Single(t => t.DeclaringType == factory.DeclaringType
                && t.Methods.Any(m => m.Name == "MoveNext"));
        return Method(state, "MoveNext");
    }
    private static Instruction[] RewardCalls(MethodDefinition method)
    {
        return method.Body.Instructions.Where(i => {
            MethodReference target = i.Operand as MethodReference;
            return i.OpCode == OpCodes.Call && target != null
                && target.DeclaringType.FullName == "LootEngine" && target.Name == "SpawnItem";
        }).ToArray();
    }
    private static void CheckRewardCallsite(AssemblyDefinition native, string owner, string name,
        params string[] parameters)
    {
        MethodDefinition factory = Method(native.MainModule.GetType(owner), name, parameters);
        MethodDefinition body = IteratorBody(factory);
        Check(body.DeclaringType.Name.StartsWith("<" + name + ">", StringComparison.Ordinal)
            && body.DeclaringType.Fields.Count(f => f.FieldType.FullName == owner) == 1,
            owner + " iterator has one typed owner for the runtime origin hook");
        if (owner == "GunberMuncherController")
            Check(body.DeclaringType.Fields.Count(f => f.FieldType.FullName == "PlayerController") == 1,
                "Muncher iterator has one typed native player; Witch payer remains unknown");
        Instruction[] calls = RewardCalls(body);
        Check(Iterator(factory) && !Calls(factory, "LootEngine", "SpawnItem"),
            owner + "." + name + " factory does not spawn synchronously");
        Check(calls.Length == 1, owner + "." + name + " actual iterator has exactly one reward call");
        if (calls.Length != 1) return;
        MethodReference call = (MethodReference)calls[0].Operand;
        Check(!call.HasThis && call.ReturnType.FullName == "DebrisObject"
            && call.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] {
                "UnityEngine.GameObject", "UnityEngine.Vector3", "UnityEngine.Vector2",
                "System.Single", "System.Boolean", "System.Boolean", "System.Boolean" }),
            owner + "." + name + " reward call signature matches the static seven-argument overload");
        Console.WriteLine("REWARD-CALLSITE " + body.FullName + " IL_" + calls[0].Offset.ToString("x4"));
        Instruction duplicate = Instruction.Create(OpCodes.Call, call);
        body.Body.Instructions.Add(duplicate);
        Check(RewardCalls(body).Length != 1, owner + " duplicate-call metadata counterexample rejected");
        body.Body.Instructions.Remove(duplicate);
    }

    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        using (AssemblyDefinition playMaker = AssemblyDefinition.ReadAssembly(args[2]))
        {
            TypeDefinition door = native.MainModule.GetType("CrestDoorController");
            TypeDefinition ui = native.MainModule.GetType("GameUIRoot");
            TypeDefinition giver = native.MainModule.GetType("BasicInteractItemGiver");
            TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition[] methodsWithoutBody = plugin.Methods.Where(method => !method.HasBody).ToArray();
            Check(methodsWithoutBody.Length > 0 && methodsWithoutBody.All(method =>
                !Calls(method, plugin.FullName, "NpcCheckpointMatches")),
                "counterexample rejects calls from actual product methods without IL bodies");
            TypeDefinition talk = native.MainModule.GetType("TalkDoerLite");
            MethodDefinition talkEntry = Method(talk, "Interact", "PlayerController");
            Check(talkEntry.ReturnType.FullName == "System.Void" && !talkEntry.IsStatic
                && talkEntry.Body.ExceptionHandlers.Count == 0, "native talk entry is void without protected regions");
            Check(CallCount(talkEntry, "TalkDoerLite", "set_TalkingPlayer") == 1
                && CallCount(talkEntry, "BraveBehaviour", "SendPlaymakerEvent") == 1
                && Literal(talkEntry, "playerInteract"), "native talk association and event callsites match transpiler");
            Check(Method(talk, "set_TalkingPlayer", "PlayerController").ReturnType.FullName == "System.Void"
                && Method(talk, "set_TalkingPlayer", "PlayerController").Body.Instructions.Any(i =>
                    i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).DeclaringType.FullName == "PlayerController"
                    && ((FieldReference)i.Operand).Name == "TalkPartner"),
                "native talk setter owns reciprocal player association");
            Check(Method(native.MainModule.GetType("BraveBehaviour"), "SendPlaymakerEvent", "System.String")
                .ReturnType.FullName == "System.Void", "native inherited event observer target verified");
            Check(Field(talk, "ForceNonInteractable", "System.Boolean", false)
                && Field(talk, "PreventInteraction", "System.Boolean", false),
                "native availability flags have actual field types");
            Check(Calls(Method(plugin, "InstallNpcInteractionHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallNpcTalkAdmissionHooks"), "common NPC installer includes talk admission");
            Check(Calls(Method(plugin, "NpcTalkAdmissionPrefix", "TalkDoerLite", "PlayerController", "System.Object&"),
                plugin.FullName, "CanUseLocalNpc"), "talk prefix reaches actual local admission dependency");
            Check(Calls(Method(plugin, "NpcTalkAdmissionCurrent", plugin.FullName + "/NpcTalkAdmission"),
                plugin.FullName, "CanUseLocalNpc"), "talk continuation rechecks actual admission dependency");
            Check(Calls(Method(plugin, "NpcTalkAssociate", "TalkDoerLite", "PlayerController"),
                "TalkDoerLite", "set_TalkingPlayer"), "talk association wrapper preserves native setter");
            Check(Calls(Method(plugin, "NpcTalkAdmittedEvent", "TalkDoerLite", "System.String"),
                "BraveBehaviour", "SendPlaymakerEvent"), "admitted talk event invokes native FSM entry");
            Check(!Calls(Method(plugin, "NpcTalkAdmissionFinalizer", "System.Object", "System.Exception"),
                "HutongGames.PlayMaker.Actions.EndConversation", "ForceEndConversation"),
                "talk finalizer does not force-end native conversation");
            TypeDefinition munchAction = native.MainModule.GetType("HutongGames.PlayMaker.Actions.MunchCurrentGun");
            TypeDefinition witchAction = native.MainModule.GetType("HutongGames.PlayMaker.Actions.TossCurrentGunInPot");
            Check(CallCount(Method(munchAction, "OnEnter"), "GunberMuncherController", "TossPlayerEquippedGun") == 1
                && CallCount(Method(witchAction, "OnEnter"), "WitchCauldronController", "TossPlayerEquippedGun") == 1,
                "native caller entries each have exactly one payment call");
            Check(Calls(Method(munchAction, "OnUpdate"), "GunberMuncherController", "get_ShouldGiveReward")
                && Calls(Method(witchAction, "OnEnter"), "HutongGames.PlayMaker.Fsm", "Event"),
                "native caller reward flag and Witch event branch verified");
            Check(Field(munchAction, "rewardGivenEvent", "HutongGames.PlayMaker.FsmEvent", false)
                && Field(munchAction, "noRewardEvent", "HutongGames.PlayMaker.FsmEvent", false)
                && Field(witchAction, "SuccessEvent", "HutongGames.PlayMaker.FsmEvent", false),
                "native caller event field types verified");
            TypeDefinition actionBase = playMaker.MainModule.GetType("HutongGames.PlayMaker.FsmStateAction");
            TypeDefinition fsm = playMaker.MainModule.GetType("HutongGames.PlayMaker.Fsm");
            TypeDefinition beginConversation = native.MainModule.GetType("HutongGames.PlayMaker.Actions.BeginConversation");
            TypeDefinition endConversation = native.MainModule.GetType("HutongGames.PlayMaker.Actions.EndConversation");
            foreach (MethodDefinition entry in new[] { Method(beginConversation, "OnEnter"),
                Method(endConversation, "OnEnter"), Method(endConversation, "ForceEndConversation", "TalkDoerLite") })
            {
                Check(entry.ReturnType.FullName == "System.Void" && entry.Body.ExceptionHandlers.Count == 0,
                    "conversation lock entry is unprotected void " + entry.Name + "/" + entry.DeclaringType.Name);
                Check(entry.Body.Instructions.Count(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "conversation") == 3,
                    "conversation lock entry has three native reasons " + entry.Name + "/" + entry.DeclaringType.Name);
                Check(CallCount(entry, "TalkDoerLite", "set_HasPlayerLocked") == 1,
                    "conversation lock entry has one flag write " + entry.Name + "/" + entry.DeclaringType.Name);
            }
            MethodDefinition lockSetter = Method(talk, "set_HasPlayerLocked", "System.Boolean");
            Check(lockSetter.Body.Instructions.Count(i => i.OpCode == OpCodes.Stfld) == 1
                && ((FieldReference)lockSetter.Body.Instructions.Single(i => i.OpCode == OpCodes.Stfld).Operand).Name == "m_hasPlayerLocked"
                && CallCount(lockSetter, "TalkDoerLite", "UpdateOutlines") == 1,
                "native lock setter writes its field and then refreshes outlines");
            Check(Field(ui, "CoreUIHidden", "OverridableBool", false)
                && Field(ui, "ForceLowerPanelsInvisibleOverride", "OverridableBool", false)
                && Field(native.MainModule.GetType("PlayerController"), "m_disableInput", "OverridableBool", false),
                "owned input and UI override reflection fields match native types");
            Check(Calls(Method(plugin, "InstallNpcInteractionHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallNpcConversationLockHooks"), "common NPC installer includes conversation lock ownership");
            Check(new[] { "Update", "ResetLocalSessionState", "OnDestroy" }.All(name =>
                Calls(Method(plugin, name), plugin.FullName, "TickNpcConversationLocks")),
                "conversation lock lifetime includes update and both teardown paths");
            Check(Calls(Method(plugin, "NpcConversationLockCurrent", plugin.FullName + "/NpcConversationLock", "System.Boolean"),
                plugin.FullName, "CanUseLocalNpc"), "conversation lock continuation checks actual local admission");
            Check(Calls(Method(plugin, "SetNpcConversationNativeLock", "TalkDoerLite", "System.Boolean"),
                "TalkDoerLite", "set_HasPlayerLocked"), "conversation flag wrapper preserves the native setter");
            Check(Literal(Method(plugin, "InstallNpcConversationLockHooks", "HarmonyLib.Harmony"),
                "NpcConversationNativeLockPrefix"), "external flag writes are observed by the built installer");
            MethodDefinition closeLock = Method(plugin, "CloseNpcConversationLock", plugin.FullName + "/NpcConversationLock");
            Check(!Calls(closeLock, endConversation.FullName, "ForceEndConversation")
                && !Calls(closeLock, fsm.FullName, "Stop") && !Calls(closeLock, "PlayerController", "ClearAllInputOverrides"),
                "lock cleanup does not force-end, stop FSM, or clear unrelated input reasons");
            Check(Method(endConversation, "ClearAlternativeTalkerFromPrevious").ReturnType.FullName == "System.Void"
                && Calls(Method(endConversation, "OnEnter"), "TextBoxManager", "ClearTextBox"),
                "native end has the text and alternative-talker callback boundaries guarded by the batch");
            TypeDefinition dialogue = native.MainModule.GetType("HutongGames.PlayMaker.Actions.DialogueBox");
            MethodDefinition responseUpdate = Method(dialogue, "OnUpdate");
            MethodDefinition responseShow = Method(dialogue, "ShowResponses");
            Check(Field(dialogue, "m_talkDoer", "TalkDoerLite", false)
                && Field(dialogue, "m_rawResponses", "System.String[]", false),
                "response reflection fields match native types");
            Check(Field(dialogue, "events", "HutongGames.PlayMaker.FsmEvent[]", false),
                "response events are exact native event objects");
            Check(responseUpdate.ReturnType.FullName == "System.Void"
                && responseUpdate.Body.ExceptionHandlers.Count == 0,
                "native response update has no protected regions");
            Check(CallCount(responseUpdate, dialogue.FullName, "ShowResponses") == 1,
                "native response update has one allocation call");
            Check(CallCount(responseUpdate, "GameUIRoot", "GetPlayerConversationResponse") == 1
                && CallCount(responseUpdate, "PlayerController", "ClearInputOverride") == 1,
                "native response update has one read and input release");
            Check(CallCount(responseUpdate, fsm.FullName, "Event") == 1
                && CallCount(responseUpdate, actionBase.FullName, "Finish") == 2,
                "native response update has one dispatch and two Finish branches");
            Check(responseShow.Body.Instructions.Any(i => i.Operand is MethodReference
                && ((MethodReference)i.Operand).Name == "DisplayPlayerConversationOptions"
                && ((MethodReference)i.Operand).ReturnType.FullName == "System.Boolean"
                && i.Next != null && i.Next.OpCode == OpCodes.Pop),
                "native ShowResponses discards allocation result");
            Check(Calls(Method(actionBase, "Finish"), "HutongGames.PlayMaker.FsmState", "FinishAction"),
                "native Finish marks state action complete before the selected event");
            MethodDefinition finishAction = Method(playMaker.MainModule.GetType("HutongGames.PlayMaker.FsmState"),
                "FinishAction", actionBase.FullName);
            Check(!Calls(finishAction, fsm.FullName, "Event")
                && finishAction.Body.Instructions.Where(i => i.OpCode == OpCodes.Call
                    || i.OpCode == OpCodes.Callvirt).Select(i => (MethodReference)i.Operand)
                    .All(m => (m.Name == "get_finishedActions" && m.DeclaringType.FullName == finishAction.DeclaringType.FullName)
                        || (m.Name == "Add" && m.DeclaringType.FullName ==
                            "System.Collections.Generic.List`1<HutongGames.PlayMaker.FsmStateAction>")),
                "native FinishAction does not invoke an FSM event");
            Check(Calls(Method(plugin, "InstallNpcInteractionHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallNpcResponseHooks"),
                "common NPC installer includes response hooks");
            Check(new[] { "Update", "ResetLocalSessionState", "OnDestroy" }.All(name =>
                plugin.Methods.Where(m => m.Name == name).Any(m => Calls(m, plugin.FullName, "TickNpcResponses"))),
                "response lifetime is checked during update and both teardown paths");
            Check(Calls(Method(plugin, "CloseNpcResponse", plugin.FullName + "/NpcResponse"),
                plugin.FullName, "CloseOwnedConversationBar")
                && !Calls(Method(plugin, "CloseNpcResponse", plugin.FullName + "/NpcResponse"),
                    "HutongGames.PlayMaker.Actions.EndConversation", "ForceEndConversation"),
                "response cleanup uses owned bar without force-ending native conversation");
            Check(Calls(Method(plugin, "NpcResponseCurrent", plugin.FullName + "/NpcResponse"),
                plugin.FullName, "CanUseLocalNpc"),
                "response continuation reaches actual NPC admission dependency");
            Check(Calls(Method(plugin, "NpcResponseCurrent", plugin.FullName + "/NpcResponse"),
                fsm.FullName, "get_Active")
                && Calls(Method(plugin, "NpcResponseCurrent", plugin.FullName + "/NpcResponse"),
                    actionBase.FullName, "get_Active")
                && Calls(Method(plugin, "NpcResponseCurrent", plugin.FullName + "/NpcResponse"),
                    actionBase.FullName, "get_Finished"),
                "response continuation rejects stopped FSM and inactive or completed action");
            Check(!Calls(Method(plugin, "FinishNpcResponse", actionBase.FullName), fsm.FullName, "Event")
                && Calls(Method(plugin, "SendNpcResponse", fsm.FullName, "HutongGames.PlayMaker.FsmEvent",
                    dialogue.FullName), actionBase.FullName, "Finish")
                && Calls(Method(plugin, "SendNpcResponse", fsm.FullName, "HutongGames.PlayMaker.FsmEvent",
                    dialogue.FullName), fsm.FullName, "Event"),
                "selected response completion and dispatch are paired in the admitted wrapper");
            Check(new[] { "NpcResponseUpdatePrefix", "NpcResponseTranspiler", "NpcResponseUpdateFinalizer",
                "NpcResponseEnterPrefix", "NpcResponseExitFinalizer" }.All(name =>
                    Literal(Method(plugin, "InstallNpcResponseHooks", "HarmonyLib.Harmony"), name)),
                "response installer names update enter exit and exception hooks");
            Check(CallCount(Method(plugin, "CloseOwnedConversationBar", "GameUIRoot", "System.Int64",
                "System.Collections.IEnumerator"), plugin.FullName, "CrestBarCleanup") >= 8,
                "shared bar cleanup rechecks generation around each native mutation");
            Check(Method(actionBase, "get_Fsm").ReturnType.FullName == fsm.FullName
                && Method(fsm, "get_ActiveState").ReturnType.FullName == "HutongGames.PlayMaker.FsmState"
                && Method(fsm, "get_Active").ReturnType.FullName == "System.Boolean",
                "actual PlayMaker action context accessors match product");
            Check(!munchAction.Methods.Any(m => m.Name == "OnExit")
                && !witchAction.Methods.Any(m => m.Name == "OnExit")
                && Method(actionBase, "OnExit").IsVirtual, "both caller actions inherit patched base OnExit");
            Check(Calls(Method(plugin, "InstallNpcGunPaymentHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallNpcGunActionHooks"), "payment installation includes native caller hooks");
            Check(Calls(Method(plugin, "NpcGunPaymentFinalizer", "System.Object", "System.Exception"),
                plugin.FullName, "ObserveNpcActionPayment"), "exact payment finalizer reports to caller scope");
            Check(Calls(Method(plugin, "ResetLocalSessionState"), plugin.FullName, "ResetNpcGunActions"),
                "session teardown invalidates caller continuations");
            MethodDefinition actionInstall = Method(plugin, "InstallNpcGunActionHooks", "HarmonyLib.Harmony");
            Check(new[] { "NpcGunActionEnterPrefix", "NpcGunActionDebitTranspiler",
                "NpcMuncherActionUpdatePrefix", "NpcGunActionExitPrefix" }.All(n => Literal(actionInstall, n)),
                "built installer names caller replacement and lifecycle hooks");
            Check(product.MainModule.AssemblyReferences.Any(a => a.Name == "PlayMaker"),
                "product references actual PlayMaker assembly");
            TypeDefinition muncher = native.MainModule.GetType("GunberMuncherController");
            MethodDefinition rewardMove = IteratorBody(Method(muncher, "DoReward", "PlayerController"));
            Check(rewardMove.DeclaringType.Methods.Count(m => (m.Name == "Dispose"
                || m.Name == "System.IDisposable.Dispose") && m.Parameters.Count == 0
                && m.ReturnType.FullName == "System.Void") == 1, "native reward iterator has one disposable cancellation target");
            Check(Field(muncher, "CanBeReused", "System.Boolean", false)
                && Field(muncher, "m_first", "Gun", false) && Field(muncher, "m_second", "Gun", false),
                "native reuse and reference-slot types match observer");
            Check(!Calls(rewardMove, muncher.FullName, "set_ShouldGiveReward")
                && Literal(rewardMove, "canBeUsed"), "native reward cleanup does not reset reward-ready property");
            Check(new[] { "m_first", "m_second" }.All(name => rewardMove.Body.Instructions.Any(i => {
                FieldReference field = i.Operand as FieldReference;
                return i.OpCode == OpCodes.Stfld && field != null && field.Name == name
                    && i.Previous != null && i.Previous.OpCode == OpCodes.Ldnull;
            })), "native reward cleanup assigns actual null to both slots");
            Check(Calls(Method(plugin, "InstallNpcGunPaymentHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallNpcMuncherCycleHooks"), "built payment installer installs cycle hooks");
            Check(Calls(Method(plugin, "NpcGunPaymentPrefix", "UnityEngine.Object", "PlayerController", "System.Object&"),
                plugin.FullName, "CanBeginNpcMuncherPayment")
                && Calls(Method(plugin, "NpcGunPaymentFinalizer", "System.Object", "System.Exception"),
                    plugin.FullName, "ObserveNpcMuncherPayment"), "built payment admits and observes exact Muncher cycle");
            MethodDefinition cycleInstall = Method(plugin, "InstallNpcMuncherCycleHooks", "HarmonyLib.Harmony");
            Check(new[] { "NpcMuncherCycleFactory", "NpcMuncherCycleMovePrefix", "NpcMuncherCycleMoveFinalizer",
                "NpcMuncherCycleDispose" }.All(name => Literal(cycleInstall, name)), "built cycle installer includes factory move and disposal");
            Check(Calls(Method(plugin, "ResetNpcRewardOrigins"), plugin.FullName, "ResetNpcMuncherCycles"),
                "world reward teardown invalidates cycle permits");
            Check(Calls(Method(plugin, "CanBeginNpcMuncherPayment", "GunberMuncherController", "System.Boolean&"),
                plugin.FullName, "NpcMuncherNativeReusable"), "reuse admission reads native FSM without enabling it");
            Check(plugin.Methods.Where(m => m.HasBody && m.Name.StartsWith("NpcMuncherCycle", StringComparison.Ordinal))
                .All(m => !Calls(m, muncher.FullName, "set_ShouldGiveReward")
                    && !Calls(m, "LootEngine", "SpawnItem")), "cycle observers neither rewrite native ready flag nor spawn rewards");
            TypeDefinition directions = native.MainModule.GetType("Dungeonator.DungeonData/Direction");
            string[] directionNames = { "NORTH", "NORTHEAST", "EAST", "SOUTHEAST", "SOUTH", "SOUTHWEST", "WEST", "NORTHWEST" };
            Check(directions != null && directionNames.Select((name, index) =>
                directions.Fields.Any(f => f.Name == name && f.HasConstant && Convert.ToInt32(f.Constant) == index)).All(v => v),
                "native table direction enum is eight-way, cardinals are 0/2/4/6");
            Check(Field(native.MainModule.GetType("CurrencyPickup"), "m_hasBeenPickedUp", "System.Boolean", false),
                "native coin collision latch exists for rejected-claim release");
            MethodDefinition conversation = Method(door, "HandleShrineConversation", "PlayerController");
            Check(Iterator(conversation) && conversation.Parameters[0].Name == "interactor",
                "Crest Harmony named argument and iterator return match native metadata");
            Check(Iterator(Method(door, "Open")), "Crest Open reflection returns an instance iterator");
            Check(Field(door, "m_isOpen", "System.Boolean", false), "Crest opened field type");
            Check(Field(door, "m_cryoBool", "HutongGames.PlayMaker.FsmBool", false), "Crest cryo branch field type");
            Check(Field(door, "m_transitionTime", "System.Single", false)
                && Field(door, "m_previousTransitionTime", "System.Single", false), "Crest trigger timer field types");
            MethodDefinition transition = Method(door, "HandleGoToCathedral",
                "SpeculativeRigidbody", "SpeculativeRigidbody", "CollisionData");
            Check(!transition.IsStatic && transition.ReturnType.FullName == "System.Void",
                "Crest precommit target matches the actual native trigger");
            Check(Calls(transition, "GameManager", "DelayedLoadCustomLevel")
                && Calls(transition, "GameManager", "DelayedLoadCharacterSelect")
                && Calls(transition, "GameManager", "DoMidgameSave")
                && Calls(transition, "HutongGames.PlayMaker.FsmBool", "get_Value"),
                "native trigger has distinct floor-change and save-and-exit branches");
            Check(Field(native.MainModule.GetType("TextBoxManager"), "extantTextBoxMap",
                "System.Collections.Generic.Dictionary`2<UnityEngine.Transform,UnityEngine.GameObject>", true),
                "textbox identity dictionary is static and non-generic IDictionary compatible");
            Check(Field(ui, "m_displayingPlayerConversationOptions", "System.Boolean", false),
                "conversation visible field type");
            Check(Field(ui, "hasSelectedOption", "System.Boolean", false), "selection flag field type");
            Check(Field(ui, "selectedResponse", "System.Int32", false), "response value field type");
            Check(Field(giver, "m_pickedUp", "System.Boolean", false), "giver picked field type");
            Check(Field(giver, "m_room", "Dungeonator.RoomHandler", false), "giver room field type");

            MethodDefinition display = Method(ui, "DisplayPlayerConversationOptions",
                "PlayerController", "System.String[]");
            MethodDefinition wrapper = Method(ui, "DisplayPlayerConversationOptions",
                "PlayerController", "TalkModule", "System.String", "System.String");
            Check(display.ReturnType.FullName == "System.Boolean" && !display.IsStatic,
                "native array display has bool admission result");
            Check(Calls(wrapper, "GameUIRoot", "DisplayPlayerConversationOptions"),
                "native public display wrapper calls display overload");
            MethodDefinition response = Method(ui, "HandlePlayerConversationResponse", "PlayerController", "System.String[]");
            Check(Iterator(response), "native response hook returns instance iterator");
            Check(Calls(display, "GameUIRoot", response.Name)
                && display.Body.Instructions.Any(i => {
                    MethodReference target = i.Operand as MethodReference;
                    return target != null && target.Name == "StartCoroutine"
                        && target.Parameters.Count == 1
                        && target.Parameters[0].ParameterType.FullName == "System.Collections.IEnumerator";
                }), "native display schedules the returned IEnumerator");
            Check(Method(ui, "GetPlayerConversationResponse", "System.Int32&").ReturnType.FullName
                == "System.Boolean", "native response result signature");

            string[] types = { "ShopItemController", "BasicInteractItemGiver", "CrestDoorController",
                "GunberMuncherController", "WitchCauldronController" };
            string[] methods = { "Interact", "Interact", "Interact", "TossPlayerEquippedGun", "TossPlayerEquippedGun" };
            for (int i = 0; i < types.Length; i++)
            {
                MethodDefinition entry = Method(native.MainModule.GetType(types[i]), methods[i], "PlayerController");
                string expectedReturn = types[i] == "WitchCauldronController" ? "System.Boolean" : "System.Void";
                Check(!entry.IsStatic && entry.ReturnType.FullName == expectedReturn,
                    "positional admission entry " + types[i] + "." + methods[i]);
            }
            MethodDefinition give = Method(native.MainModule.GetType("LootEngine"), "TryGivePrefabToPlayer",
                "UnityEngine.GameObject", "PlayerController", "System.Boolean");
            Check(Calls(give, "GunInventory", "AddGunToInventory")
                && !Calls(give, "Gun", "Pickup"), "native direct gun grant uses inventory, not Gun.Pickup");
            Check(Calls(give, "PickupObject", "Pickup"), "native non-gun grant invokes virtual Pickup");
            MethodDefinition addGun = Method(native.MainModule.GetType("GunInventory"), "AddGunToInventory",
                "Gun", "System.Boolean");
            Check(addGun.ReturnType.FullName == "Gun", "native inventory returns concrete granted gun");
            Check(CallCount(addGun, "System.Collections.Generic.List`1<Gun>", "Add") == 1
                && addGun.Body.Instructions.Any(i => i.OpCode == OpCodes.Ret),
                "native gun acquisition has one insertion and native return sites");
            MethodDefinition equipActive = Method(native.MainModule.GetType("PlayerController"),
                "GetEquippedWith", "PlayerItem", "System.Boolean");
            Check(CallCount(equipActive, "System.Collections.Generic.List`1<PlayerItem>", "Add") == 1
                && CallCount(equipActive, "UnityEngine.Object", "Destroy") == 1,
                "native active acquisition has one insertion and one duplicate-consumption call");
            Check(CallCount(Method(native.MainModule.GetType("PlayerController"), "ChangeToRandomGun"),
                "GunInventory", "AddGunToInventory") == 1,
                "native random gun branch has one exact selected-gun add");
            Check(CallCount(Method(native.MainModule.GetType("Gun"), "Pickup", "PlayerController"),
                "PlayerController", "ChangeToRandomGun") == 1,
                "native ground gun has one random-switch entry");
            MethodDefinition tossGun = Method(native.MainModule.GetType("GunberMuncherController"),
                "TossPlayerEquippedGun", "PlayerController");
            Check(tossGun.Body.Variables.Count(v => v.VariableType.FullName == "Gun") == 1,
                "native Muncher has one exact captured Gun local");
            Check(tossGun.Body.Instructions.Count(i => {
                MethodReference target = i.Operand as MethodReference;
                return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && target != null
                    && target.DeclaringType.FullName == "GunInventory" && target.Name == "DestroyCurrentGun";
            }) == 1, "native Muncher has one dynamic-current debit to replace");
            MethodDefinition removeGun = Method(native.MainModule.GetType("GunInventory"),
                "RemoveGunFromInventory", "Gun");
            Check(removeGun.Body.Instructions.Count(i => {
                MethodReference target = i.Operand as MethodReference;
                return (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && target != null
                    && target.DeclaringType.FullName == "GunInventory" && target.Name == "GetOwnedCopy";
            }) == 1, "native gun removal has one owned-copy lookup");
            MethodDefinition ownedGun = Method(native.MainModule.GetType("GunInventory"), "GetOwnedCopy", "Gun");
            Check(!ownedGun.IsStatic && ownedGun.ReturnType.FullName == "Gun",
                "native private owned-copy method supports typed open delegate");
            Check(Field(native.MainModule.GetType("GunberMuncherController"), "IsProcessing", "System.Boolean", false)
                && Method(native.MainModule.GetType("WitchCauldronController"), "get_IsGunInPot").ReturnType.FullName == "System.Boolean",
                "native payment in-flight guards exist");
            Check(Field(native.MainModule.GetType("GunberMuncherController"), "RequiredNumberOfGuns", "System.Int32", false)
                && Field(native.MainModule.GetType("GunberMuncherController"), "m_gunsTossed", "System.Int32", false),
                "native Muncher quota and donated count use actual field names and types");
            CheckRewardCallsite(native, "GunberMuncherController", "DoReward", "PlayerController");
            CheckRewardCallsite(native, "WitchCauldronController", "DelayedItemSpawn",
                "UnityEngine.GameObject", "System.Single");
            Check(Calls(Method(native.MainModule.GetType("LootEngine"), "SpawnInternal",
                "UnityEngine.GameObject", "UnityEngine.Vector3", "UnityEngine.Vector2", "System.Single",
                "System.Boolean", "System.Boolean", "System.Boolean", "System.Boolean"),
                "Gun", "DropGun"), "fresh native reward reaches the same Gun.DropGun hook as player drops");
            Check(!Calls(Method(native.MainModule.GetType("WitchCauldronController"), "OnAnimComplete",
                "tk2dSpriteAnimator", "tk2dSpriteAnimationClip"), "LootEngine", "SpawnItem"),
                "Witch animation completion is not the reward spawn owner");
            MethodDefinition spawnItem = Method(native.MainModule.GetType("LootEngine"), "SpawnItem",
                "UnityEngine.GameObject", "UnityEngine.Vector3", "UnityEngine.Vector2", "System.Single",
                "System.Boolean", "System.Boolean", "System.Boolean");
            Check(spawnItem.Body.Instructions.Count(i => {
                MethodReference target = i.Operand as MethodReference;
                return i.OpCode == OpCodes.Call && target != null && target.DeclaringType.FullName == "LootEngine"
                    && target.Name == "SpawnInternal" && target.Parameters.Count == 8;
            }) == 1, "native SpawnItem has exactly one eight-argument internal call for pre-drop clone attribution");

            MethodDefinition awake = Method(plugin, "Awake");
            Check(Calls(awake, plugin.FullName, "InstallCrestConversationHooks")
                && Calls(awake, plugin.FullName, "InstallNpcInteractionHooks"),
                "built plugin startup includes both hook installers");
            Check(Calls(awake, plugin.FullName, "InstallNpcRewardOriginHooks"),
                "built plugin startup installs precise NPC reward callsite hooks");
            Check(Calls(awake, plugin.FullName, "InstallNpcGunPaymentHooks"),
                "built plugin startup installs exact NPC contribution protection");
            Check(Calls(awake, plugin.FullName, "InstallNpcContributionHooks"),
                "built plugin startup installs contribution coroutine bindings");
            Check(Calls(Method(plugin, "NpcGunPaymentPrefix", "UnityEngine.Object", "PlayerController", "System.Object&"),
                plugin.FullName, "BeginNpcContribution")
                && Calls(Method(plugin, "NpcGunPaymentFinalizer", "System.Object", "System.Exception"),
                    plugin.FullName, "FinishNpcContribution"), "built payment scope surrounds native debit with journal evidence");
            Check(Calls(Method(plugin, "CaptureClientJournal"), plugin.FullName, "CaptureNpcContributions")
                && Calls(Method(plugin, "RestoreClientJournal", "EtgMultiplayer.EtgMultiplayerPlugin/ClientRecoveryJournal"),
                    plugin.FullName, "RestoreClientJournalTransaction")
                && Calls(Method(plugin, "PrepareClientJournalCommit", "EtgMultiplayer.EtgMultiplayerPlugin/ClientJournalRestore"),
                    plugin.FullName, "PrepareNpcContributionRecords")
                && Calls(Method(plugin, "RestoreClientJournalTransaction", "EtgMultiplayer.EtgMultiplayerPlugin/ClientRecoveryJournal"),
                    plugin.FullName, "PrepareClientJournalCommit")
                && Calls(Method(plugin, "RestoreClientJournalTransaction", "EtgMultiplayer.EtgMultiplayerPlugin/ClientRecoveryJournal"),
                    plugin.FullName, "InstallNpcContributionRecords"),
                "built client journal captures and restores contribution evidence");
            Check(Calls(Method(plugin, "EncodeClientJournal", "EtgMultiplayer.EtgMultiplayerPlugin/ClientRecoveryJournal"),
                plugin.FullName, "WriteNpcContributions")
                && Calls(Method(plugin, "DecodeClientJournal", "System.Byte[]"), plugin.FullName, "ReadNpcContributions"),
                "built client journal codec includes contribution section");
            Check(Calls(Method(plugin, "ResetLocalSessionState"), plugin.FullName, "ResetNpcContributions")
                && Calls(Method(plugin, "ResetClientRecoveryForEpoch", "System.UInt32"),
                    plugin.FullName, "ResetNpcContributions"), "built session and epoch resets clear runtime contribution bindings");
            Check(Convert.ToUInt16(plugin.Fields.Single(f => f.Name == "RecoveryFormat").Constant) == 10
                && Convert.ToUInt16(plugin.Fields.Single(f => f.Name == "ClientJournalFormat").Constant) == 12
                && Convert.ToByte(product.MainModule.GetType("EtgMultiplayer.WireProtocol")
                    .Fields.Single(f => f.Name == "Revision").Constant) == byte.Parse(args[3]),
                "host and client disk formats plus current negotiated wire revision match");
            Check(Calls(Method(plugin, "CaptureCheckpointPlayer", "System.Boolean"), plugin.FullName, "CaptureNpcContributions")
                && Calls(Method(plugin, "EncodeCheckpointPlayer", "EtgMultiplayer.EtgMultiplayerPlugin/CheckpointPlayer"),
                    plugin.FullName, "WriteNpcContributions")
                && Calls(Method(plugin, "DecodeCheckpointPlayer", "System.Byte[]"), plugin.FullName, "ReadNpcContributions"),
                "checkpoint player capture and both codecs preserve contribution evidence");
            Check(Calls(Method(plugin, "EncodeHostCheckpoint", "EtgMultiplayer.EtgMultiplayerPlugin/HostCheckpoint"),
                plugin.FullName, "ValidateNpcCheckpoint"), "host encoding validates contribution epoch and snapshot floor");
            Check(plugin.Methods.Any(m => Calls(m, plugin.FullName, "NpcCheckpointMatches")),
                "checkpoint upload invokes participant epoch and floor admission");
            Check(Calls(Method(plugin, "BeginHostContinuation"), plugin.FullName, "RebaseNpcCheckpoint")
                && Calls(Method(plugin, "RestoreCheckpointPlayer", "EtgMultiplayer.EtgMultiplayerPlugin/CheckpointPlayer"),
                    plugin.FullName, "RestoreNpcCheckpoint"), "continuation rebases and restores contribution evidence");
            Check(Calls(Method(plugin, "ClearPickupState"), plugin.FullName, "ResetNpcRewardOrigins"),
                "built pickup world teardown invalidates origin generations");
            Check(plugin.Methods.Where(m => m.Name == "NpcRewardSpawnItem").Any(m =>
                Calls(m, plugin.FullName, "ObserveNpcRewardReturn"))
                && plugin.Methods.Where(m => m.Name == "ObserveNpcRewardReturn").Any(m =>
                    Calls(m, plugin.FullName, "CompleteNpcContributionReward")),
                "built native wrapper forwards return and failure to receipt observer");
            Check(Calls(Method(plugin, "GroundedLocalDrop", "System.Int32",
                "EtgMultiplayer.EtgMultiplayerPlugin/LocalDrop"), plugin.FullName, "FlushNpcRewardReceipt"),
                "built ground path retries result receipt persistence");
            MethodDefinition grounded = Method(plugin, "GroundedLocalDrop", "System.Int32",
                "EtgMultiplayer.EtgMultiplayerPlugin/LocalDrop");
            string[] groundCalls = grounded.Body.Instructions.Select(i => i.Operand as MethodReference)
                .Where(m => m != null).Select(m => m.Name).ToArray();
            Check(Array.IndexOf(groundCalls, "HandleNpcRewardGrounded") >= 0
                && Array.IndexOf(groundCalls, "HandleNpcRewardGrounded") < Array.IndexOf(groundCalls, "CapturePickupState"),
                "built NPC landing intercept precedes generic classification and escrow");
            Check(Calls(Method(plugin, "FilterEquipmentPickup", "PickupObject", "PlayerController"),
                plugin.FullName, "NpcRewardPickupGate"), "built equipment pickup applies NPC delivery gate");
            Check(Calls(Method(plugin, "TickSharedPickups", "System.Single"), plugin.FullName, "TickNpcRewardDelivery")
                && Calls(Method(plugin, "ResetNpcRewardOrigins"), plugin.FullName, "ResetNpcRewardDelivery"),
                "built pickup tick and origin reset own pending delivery lifetime");
            Check(Calls(Method(plugin, "CompleteNpcContributionReward",
                "EtgMultiplayer.EtgMultiplayerPlugin/NpcRewardOrigin", "DebrisObject", "System.Exception"),
                plugin.FullName, "QueueNpcRewardDelivery"), "built native return retries an early grounded reward");
            Check(Calls(Method(plugin, "CommitHostPickup", "EtgMultiplayer.EtgMultiplayerPlugin/NetPickup", "System.Byte"),
                plugin.FullName, "CommitNpcRewardPickup"), "built successful host commit releases old reward provenance");
            MethodDefinition route = Method(plugin, "TryRouteNpcReward", "EtgMultiplayer.EtgMultiplayerPlugin/NpcRewardDelivery");
            MethodDefinition authorizedRoute = Method(plugin, "RouteAuthorizedNpcReward",
                "EtgMultiplayer.EtgMultiplayerPlugin/NpcRewardDelivery", "System.Boolean&");
            Check(Calls(route, plugin.FullName, "RouteAuthorizedNpcReward")
                && Calls(authorizedRoute, plugin.FullName, "ValidateAuthorizedNpcResult")
                && Calls(authorizedRoute, plugin.FullName, "PersistLocalNpcTrades")
                && new[] { route, authorizedRoute }.All(method =>
                    !Calls(method, plugin.FullName, "TrackPickup")
                    && !Calls(method, plugin.FullName, "PublishPickupDefinition")
                    && !Calls(method, plugin.FullName, "RegisterPersonalWorldLoot")
                    && !Calls(method, plugin.FullName, "RollPersonalRewardState")
                    && !Calls(method, "LootEngine", "SpawnItem")),
                "built delivery uses authorized validation and persistence without ordinary registration or respawn");
            Check(Calls(Method(plugin, "PersistNpcContributionState"), plugin.FullName, "PersistClientRecovery")
                && Calls(Method(plugin, "PersistNpcContributionState"), plugin.FullName, "PersistNpcHostJournal"),
                "built contribution persistence routes host and client to distinct writers");
            Check(Calls(Method(plugin, "TickClientRecovery", "System.Single"), plugin.FullName, "TickNpcHostJournal"),
                "built recovery tick includes host journal retry");
            Check(Calls(Method(plugin, "PersistNpcRewardReceipt"), plugin.FullName, "PersistNpcContributionState")
                && plugin.Methods.Count(m => m.HasBody && Calls(m, plugin.FullName, "PersistNpcContributionState")) >= 5,
                "built intent debit binding observation and receipt share persistence routing");
            Check(Convert.ToByte(plugin.Fields.Single(f => f.Name == "RecoveryKindNpcHost").Constant) == 4
                && Convert.ToUInt16(plugin.Fields.Single(f => f.Name == "NpcHostJournalFormat").Constant) == 2,
                "host midfloor evidence and transaction authority have independent kind four version two");
            Check(Calls(Method(plugin, "PersistNpcHostJournal"), plugin.FullName, "CaptureNpcContributions")
                && Calls(Method(plugin, "PersistNpcHostJournal"), plugin.FullName, "ValidateNpcHostSuccessor")
                && Calls(Method(plugin, "PersistNpcHostJournal"), plugin.FullName, "WriteRecoveryFile"),
                "built host writer captures contributions and validates predecessor before file write");
            Func<string, MethodDefinition> transaction = name => plugin.Methods.Single(m => m.Name == name);
            Check(plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "AdmitAuthorizedNpcAction"))
                && Calls(transaction("TickNpcTradeActions"), "HutongGames.PlayMaker.FsmStateAction", "OnEnter")
                && Calls(transaction("TickNpcTradeActions"), plugin.FullName, "PersistLocalNpcTrades"),
                "built native entry deferral has a persisted authority resume consumer");
            Check(plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "AuthorizeNpcActionDebit"))
                && plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "EnterNpcPaymentNativeScope"))
                && plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "CompleteNpcPaymentNativeScope")),
                "built exact native debit and finalizer carry the new authorization scope");
            Check(Calls(transaction("ProcessNpcTradeCommand"), plugin.FullName, "EnsureNpcHostTransactions")
                && Calls(transaction("EnsureNpcHostTransactions"), plugin.FullName, "ReadRecoveryFile")
                && Calls(transaction("EnsureNpcHostTransactions"), plugin.FullName, "DecodeNpcHostJournal"),
                "built host decision invokes the actual kind-four read consumer");
            Check(Calls(transaction("CommitNpcHostTransactions"), plugin.FullName, "PersistNpcContributionState")
                && Calls(transaction("CommitNpcHostTransactions"), "EtgMultiplayer.NpcTradeCodec", "ValidateSuccessor"),
                "built host result publication crosses persistent predecessor validation");
            Check(Calls(transaction("CaptureClientJournal"), plugin.FullName, "CaptureLocalNpcTrades")
                && Calls(transaction("RestoreClientJournal"), plugin.FullName, "RestoreClientJournalTransaction")
                && Calls(transaction("RestoreClientJournalTransaction"), plugin.FullName, "PrepareClientJournalCommit")
                && Calls(transaction("PrepareClientJournalCommit"), plugin.FullName, "PrepareLocalNpcTrades")
                && Calls(transaction("RestoreClientJournalTransaction"), plugin.FullName, "InstallLocalNpcTrades")
                && Calls(transaction("CaptureRecoveryInventory"), plugin.FullName, "AssertNpcTradeInventoryCapture"),
                "built inventory journal shares NPC application receipts and native-mutation capture guard");
            Check(plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "CaptureHostNpcTrades"))
                && Calls(transaction("BeginHostContinuation"), plugin.FullName, "RestoreHostNpcTrades")
                && Calls(transaction("EncodeHostCheckpoint"), plugin.FullName, "ValidateNpcTradeCheckpoint"),
                "built coherent checkpoint includes all-party NPC authority, validation and rebase consumer");
            Check(Calls(transaction("TryRouteNpcReward"), plugin.FullName, "RouteAuthorizedNpcReward")
                && Calls(transaction("RouteAuthorizedNpcReward"), plugin.FullName, "PersistLocalNpcTrades")
                && !Calls(transaction("RouteAuthorizedNpcReward"), plugin.FullName, "TrackPickup")
                && !Calls(transaction("RouteAuthorizedNpcReward"), plugin.FullName, "PublishPickupDefinition")
                && !Calls(transaction("RouteAuthorizedNpcReward"), "LootEngine", "SpawnItem"),
                "built client/host transaction route neither rerolls nor creates generic pickup authority");
            Check(Calls(transaction("CompleteNpcContributionReward"), plugin.FullName, "CaptureAuthorizedNpcResult")
                && Calls(transaction("CaptureAuthorizedNpcResult"), plugin.FullName, "EncodeNpcTradeEquipment"),
                "built Returned witness captures exact durable proposal before eventual landing");
            Check(Calls(transaction("EquipmentPickupPrefix"), plugin.FullName, "AuthorizeNpcNestedPickup")
                && Calls(transaction("FilterEquipmentPickup"), plugin.FullName, "FilterAuthorizedNpcPickup"),
                "built private result owns manual pickup and unrelated nested grant boundaries");
            Check(Calls(transaction("FinishNpcTradeClaim"), plugin.FullName, "TryAcquireSharedPickup")
                && Calls(transaction("FinishNpcTradeClaim"), plugin.FullName, "PickupAcquisitionOwned")
                && Calls(transaction("FinishNpcTradeClaim"), plugin.FullName, "PersistLocalNpcTrades")
                && Calls(transaction("FinishNpcTradeClaim"), plugin.FullName, "PrepareNpcMergedClaimSource"),
                "built committed claim uses exact native receipt, merged recovery and durable local application");
            Check(Calls(transaction("HandleClientWorldPacket"), plugin.FullName, "HandleNpcTradeRequest")
                && Calls(transaction("HandleWorldPacket"), plugin.FullName, "HandleNpcTradeReply")
                && Calls(transaction("IsCompletePacket"), "EtgMultiplayer.NpcTradeWire", "Complete")
                && Calls(transaction("TickNpcTradeNetwork"), plugin.FullName, "SendRunPacket"),
                "built transaction family has both receivers, shape gate and authenticated run-envelope sender");
            Check(Calls(transaction("RecordPickupGun"), plugin.FullName, "ObserveNpcAcquisitionObject")
                && Calls(transaction("PickupGunInserted"), plugin.FullName, "RecordPickupGun"),
                "built early native insertion witness binds private result before later callbacks can drop it");
            Check(Calls(transaction("MaterializeNpcTradeReward"), plugin.FullName, "RestoreNpcMergedResult")
                && Calls(transaction("PrepareNpcMergedClaimSource"), plugin.FullName, "RestoreNpcMergedResult")
                && Calls(transaction("PrepareNpcMergedClaimSource"), plugin.FullName, "CreateNpcTradeRecoveryItem")
                && Calls(transaction("DecodeNpcTradeEquipment"), plugin.FullName, "ValidateNpcTradeEquipment"),
                "built ground/claim restoration validates one merged descriptor without applying its modules twice");
            Check(Calls(transaction("TickNpcTradeActions"), plugin.FullName, "SubmitNpcTradeAction")
                && Calls(transaction("TickNpcTradeActions"), "EtgMultiplayer.NpcTradeCodec", "CanAwaitPaymentAuthority")
                && Calls(transaction("RetryNpcTrade"), plugin.FullName, "RetryNpcTradePayments"),
                "built delayed second action and fair payment retries are connected to their live tick consumers");
            Check(Calls(transaction("TickNpcTransactions"), plugin.FullName, "TickNpcTradeActions")
                && Calls(transaction("TickNpcTransactions"), plugin.FullName, "RetryNpcTrade")
                && plugin.Methods.Any(m => m.HasBody && Calls(m, plugin.FullName, "TickNpcTransactions")),
                "built game update drives actual authority, query, delivery and ACK retries");
            Check(Calls(Method(plugin, "GroundedLocalDrop", "System.Int32",
                "EtgMultiplayer.EtgMultiplayerPlugin/LocalDrop"), plugin.FullName, "TraceNpcRewardOrigin")
                && Calls(Method(plugin, "DestroyGroundPickup", "PickupObject", "System.String"),
                    plugin.FullName, "TraceNpcRewardOrigin"),
                "built ground and destruction paths retain origin diagnostics");
            Check(Calls(Method(plugin, "Update"), plugin.FullName, "TickCrestConversation"),
                "built plugin update includes conversation cancellation");
            foreach (string name in new[] { "ResetLocalSessionState", "OnDestroy" })
                Check(plugin.Methods.Where(m => m.Name == name).Any(m =>
                    Calls(m, plugin.FullName, "CloseCrestConversation")),
                    "built plugin owns teardown cleanup " + name);
            MethodDefinition install = Method(plugin, "InstallCrestConversationHooks", "HarmonyLib.Harmony");
            Check(Literal(install, "CrestConversationPrefix") && Literal(install, "CrestOptionsOpeningPrefix")
                && Literal(install, "CrestOptionsRoutinePostfix") && Literal(install, "CrestTransitionPrefix"),
                "built hook installer names conversation and precommit patches");
            MethodDefinition prefix = Method(plugin, "CrestTransitionPrefix", "CrestDoorController", "SpeculativeRigidbody");
            Check(prefix.IsStatic && prefix.ReturnType.FullName == "System.Boolean"
                && !Calls(prefix, "GameManager", "DoMidgameSave")
                && !Calls(prefix, "PlayerController", "set_CurrentInputState")
                && !Calls(prefix, "Pixelator", "FadeToBlack"), "precommit prefix has no native save/input/fade mutations");
            Check(Calls(Method(plugin, "EquipmentPickupPrefix", "PickupObject", "PlayerController"),
                plugin.FullName, "RecordNpcPickupDecision"), "built pickup admission reports outcome to receipt");
            Check(Calls(Method(plugin, "InstallPickupHooks", "HarmonyLib.Harmony"),
                plugin.FullName, "InstallPickupAcquisitionHooks")
                && Calls(Method(plugin, "ClearPickupState"), plugin.FullName, "ClearPickupAcquisitions"),
                "built pickup hooks and world teardown own acquisition receipts");
            Check(Calls(Method(plugin, "TryAcquireSharedPickup",
                "EtgMultiplayer.EtgMultiplayerPlugin/PickupState", "PickupObject", "PlayerController"),
                plugin.FullName, "TryAcquireSharedEquipment"), "built shared pickup routes equipment through exact receipts");
            MethodDefinition acquisitionInstall = Method(plugin, "InstallPickupAcquisitionHooks", "HarmonyLib.Harmony");
            Check(new[] { "PickupGunAcquisitionTranspiler", "PickupActiveAcquisitionTranspiler",
                "PickupRandomAcquisitionTranspiler", "PickupRandomEntryTranspiler" }
                .All(name => Literal(acquisitionInstall, name)), "built acquisition installer names all four native branch hooks");
            Check(CallCount(Method(plugin, "TryAcquireSharedEquipment",
                "EtgMultiplayer.EtgMultiplayerPlugin/PickupState", "PickupObject", "PlayerController"),
                plugin.FullName, "PickupAcquisitionOwned") == 2,
                "built receipt revalidates exact ownership before state application and completion");
            Check(Field(product.MainModule.GetType("EtgMultiplayer.WireProtocol"), "Revision", "System.Byte", true),
                "product protocol revision remains an explicit byte constant");

            string oldName = conversation.Parameters[0].Name;
            conversation.Parameters[0].Name = "differentInteractor";
            Check(conversation.Parameters[0].Name != "interactor", "counterexample detects named-argument drift");
            conversation.Parameters[0].Name = oldName;
            FieldDefinition selected = ui.Fields.Single(f => f.Name == "hasSelectedOption");
            TypeReference oldType = selected.FieldType;
            selected.FieldType = ui.Module.TypeSystem.Int32;
            Check(!Field(ui, "hasSelectedOption", "System.Boolean", false), "counterexample detects field-type drift");
            selected.FieldType = oldType;
        }
        Console.WriteLine("NPC-NATIVE-IL checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
