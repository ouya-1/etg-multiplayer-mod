using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class PaydayDrillRoomRuntimeGeometryNativeIlTests
{
    private const string DrillTypeName = "PaydayDrillItem";
    private const string FallbackFactory = "HandleTransitionToFallbackCombatRoom";
    private const string SeamlessFactory = "HandleSeamlessTransitionToCombatRoom";

    private static int checks;
    private static int failures;
    private static ModuleDefinition nativeModule;

    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected Assembly-CSharp.dll path");
        string path = Path.GetFullPath(args[0]);
        Check(string.Equals(Path.GetFileName(path), "Assembly-CSharp.dll", StringComparison.OrdinalIgnoreCase),
            "only the original Assembly-CSharp.dll is inspected");
        if (failures != 0) return 1;

        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
        {
            nativeModule = assembly.MainModule;
            TypeDefinition drill = Single(assembly.MainModule.Types, t => t.FullName == DrillTypeName,
                "PaydayDrillItem type");
            if (drill == null) return Finish();

            MethodDefinition fallback = Factory(drill, FallbackFactory);
            MethodDefinition seamless = Factory(drill, SeamlessFactory);
            Check(fallback != null, "fallback transition factory has the real RoomHandler/Chest signature");
            Check(seamless != null, "seamless transition factory has the real RoomHandler/Chest signature");
            if (fallback == null || seamless == null) return Finish();

            TypeDefinition fallbackState = FactoryState(fallback, fallback, "fallback");
            TypeDefinition seamlessState = FactoryState(seamless, seamless, "seamless");
            Check(fallbackState != null && seamlessState != null,
                "each transition factory constructs its own native iterator");
            if (fallbackState == null || seamlessState == null) return Finish();

            CheckCreation(fallbackState, "Dungeonator.Dungeon", "AddRuntimeRoom",
                "PrototypeDungeonRoom,System.Action`1<Dungeonator.RoomHandler>,Dungeonator.DungeonData/LightGenerationStyle",
                1, "fallback transition invokes one AddRuntimeRoom creation");
            CheckCreation(seamlessState, "Dungeonator.Dungeon", "RuntimeDuplicateChunk",
                "IntVector2,IntVector2,System.Int32,Dungeonator.RoomHandler,System.Boolean",
                1, "seamless transition invokes one RuntimeDuplicateChunk creation");
            CheckRewardObjectBindings(drill);
            CheckMoveObjectMethod(drill);
            CheckTransitionLifecycle(seamlessState, fallbackState);
            CheckParticipantAnchors(seamlessState, "seamless", true);
            CheckParticipantAnchors(fallbackState, "fallback", false);

            MethodDefinition addRoom = NativeMethod("Dungeonator.Dungeon", "AddRuntimeRoom",
                "PrototypeDungeonRoom,System.Action`1<Dungeonator.RoomHandler>,Dungeonator.DungeonData/LightGenerationStyle");
            MethodDefinition duplicate = NativeMethod("Dungeonator.Dungeon", "RuntimeDuplicateChunk",
                "IntVector2,IntVector2,System.Int32,Dungeonator.RoomHandler,System.Boolean");
            CheckConstruction(addRoom, "AddRuntimeRoom");
            CheckConstruction(duplicate, "RuntimeDuplicateChunk");
            CheckTranspilerAnchors(addRoom, 2, "AddRuntimeRoom");
            CheckTranspilerAnchors(duplicate, 1, "RuntimeDuplicateChunk");
            CheckCreationSideEffects(addRoom, "AddRuntimeRoom");
            CheckCreationSideEffects(duplicate, "RuntimeDuplicateChunk");

            MethodDefinition expand = VoidMethod(drill, "ExpandRoom", "Dungeonator.RoomHandler");
            MethodDefinition shrink = VoidMethod(drill, "ShrinkRoom", "Dungeonator.RoomHandler");
            Check(expand != null, "ExpandRoom has the real native body");
            Check(shrink != null, "ShrinkRoom has the real native body");
            if (expand != null) CheckResize(expand, true);
            if (shrink != null) CheckResize(shrink, false);
        }
        nativeModule = null;
        return Finish();
    }

    private static TypeDefinition Single(System.Collections.Generic.IEnumerable<TypeDefinition> values,
        Func<TypeDefinition, bool> predicate, string label)
    {
        TypeDefinition[] matches = values.Where(predicate).ToArray();
        Check(matches.Length == 1, label);
        return matches.Length == 1 ? matches[0] : null;
    }

    private static MethodDefinition Factory(TypeDefinition type, string name)
    {
        MethodDefinition[] matches = type.Methods.Where(m => m.Name == name && m.HasBody
            && m.ReturnType.FullName == "System.Collections.IEnumerator"
            && Parameters(m) == "Dungeonator.RoomHandler,Chest").ToArray();
        Check(matches.Length == 1, name + " is unique");
        return matches.Length == 1 ? matches[0] : null;
    }

    private static TypeDefinition FactoryState(MethodDefinition factory, MethodDefinition expected, string label)
    {
        Instruction[] constructions = factory.Body.Instructions.Where(i => i.OpCode == OpCodes.Newobj
            && i.Operand is MethodReference && ((MethodReference)i.Operand).Name == ".ctor").ToArray();
        Check(constructions.Length == 1, label + " transition has one constructor anchor");
        if (constructions.Length != 1) return null;

        MethodReference constructor = (MethodReference)constructions[0].Operand;
        TypeReference declaring = constructor.DeclaringType;
        Check(declaring.DeclaringType != null && declaring.DeclaringType.FullName == DrillTypeName
            && declaring.Name.StartsWith("<" + expected.Name + ">", StringComparison.Ordinal),
            label + " transition constructor is its native iterator");
        TypeDefinition state = declaring.Resolve();
        Check(state != null && state.Methods.Any(m => m.Name == "MoveNext" && m.HasBody),
            label + " transition iterator exposes MoveNext");
        return state;
    }

    private static void CheckCreation(TypeDefinition state, string declaringType, string name,
        string parameters, int expected, string label)
    {
        MethodDefinition moveNext = state.Methods.First(m => m.Name == "MoveNext" && m.HasBody);
        int calls = moveNext.Body.Instructions.Count(i => i.OpCode == OpCodes.Callvirt
            && i.Operand is MethodReference && Matches((MethodReference)i.Operand, declaringType, name, parameters));
        Check(calls == expected, label + " (actual=" + calls + ")");
    }

    private static void CheckRewardObjectBindings(TypeDefinition drill)
    {
        FieldDefinition reward = drill.Fields.FirstOrDefault(f => f.Name == "c_rewardRoomObjects");
        Check(reward != null && reward.FieldType.FullName == "System.String[]",
            "native reward-room binding is a string array");
        MethodDefinition constructor = drill.Methods.FirstOrDefault(m => m.IsConstructor
            && !m.IsStatic && m.HasBody);
        int dais = constructor == null ? 0 : constructor.Body.Instructions.Count(i =>
            i.OpCode == OpCodes.Ldstr && Equals(i.Operand, "Gungeon_Treasure_Dais(Clone)"));
        int godRay = constructor == null ? 0 : constructor.Body.Instructions.Count(i =>
            i.OpCode == OpCodes.Ldstr && Equals(i.Operand, "GodRay_Placeable(Clone)"));
        Check(constructor != null && dais == 1 && godRay == 1,
            "native reward-room field binds the original Dais and GodRay names");
    }

    private static void CheckMoveObjectMethod(TypeDefinition drill)
    {
        MethodDefinition[] matches = drill.Methods.Where(m => m.Name == "MoveObjectBetweenRooms"
            && m.HasBody).ToArray();
        Check(matches.Length == 1 && matches[0].IsPrivate
            && Parameters(matches[0]) == "UnityEngine.Transform,Dungeonator.RoomHandler,Dungeonator.RoomHandler",
            "native MoveObjectBetweenRooms is the one private Transform/room/room method");
    }

    private static void CheckTransitionLifecycle(TypeDefinition seamless, TypeDefinition fallback)
    {
        MethodDefinition seamlessMove = MoveNext(seamless);
        MethodDefinition fallbackMove = MoveNext(fallback);
        int seamlessMoves = CountNamedCalls(seamlessMove, DrillTypeName, "MoveObjectBetweenRooms");
        Check(seamlessMoves == 4,
            "seamless native MoveNext moves Dais/GodRay/chest out and back (actual=" + seamlessMoves + ")");

        int seamlessCreate = FindCall(seamlessMove, "Dungeonator.Dungeon", "RuntimeDuplicateChunk",
            "IntVector2,IntVector2,System.Int32,Dungeonator.RoomHandler,System.Boolean");
        int seamlessDeregister = FindNamedCall(seamlessMove, "Dungeonator.RoomHandler",
            "DeregisterInteractable");
        int seamlessForceUnlock = FindNamedCall(seamlessMove, "Chest", "ForceUnlock");
        int seamlessRegister = FindNamedCall(seamlessMove, "Dungeonator.RoomHandler",
            "RegisterInteractable");
        int seamlessLastMove = LastNamedCall(seamlessMove, DrillTypeName, "MoveObjectBetweenRooms");
        Check(seamlessCreate >= 0 && seamlessDeregister >= 0
            && seamlessDeregister < seamlessCreate,
            "seamless native source deregistration precedes room creation");
        Check(seamlessForceUnlock > seamlessCreate,
            "seamless native ForceUnlock follows room creation");
        Check(seamlessLastMove >= 0 && seamlessRegister > seamlessLastMove,
            "seamless native source registration follows the final return move");

        int fallbackCreate = FindCall(fallbackMove, "Dungeonator.Dungeon", "AddRuntimeRoom",
            "PrototypeDungeonRoom,System.Action`1<Dungeonator.RoomHandler>,Dungeonator.DungeonData/LightGenerationStyle");
        int fallbackDeregister = FindNamedCall(fallbackMove, "Dungeonator.RoomHandler",
            "DeregisterInteractable");
        int fallbackForceUnlock = FindNamedCall(fallbackMove, "Chest", "ForceUnlock");
        int fallbackRegister = FindNamedCall(fallbackMove, "Dungeonator.RoomHandler",
            "RegisterInteractable");
        Check(fallbackCreate >= 0 && fallbackDeregister >= 0
            && fallbackDeregister < fallbackCreate,
            "fallback native source deregistration precedes room creation");
        Check(fallbackForceUnlock > fallbackCreate,
            "fallback native ForceUnlock follows room creation");
        Check(fallbackRegister > fallbackCreate,
            "fallback native source registration is part of completion");
    }

    private static void CheckParticipantAnchors(TypeDefinition state, string label, bool seamless)
    {
        MethodDefinition move = MoveNext(state);
        if (move == null) return;
        Check(HasCall(move, "GameManager", "get_AllPlayers", ""),
            label + " native MoveNext reads GameManager.AllPlayers");
        Check(HasCall(move, "GameManager", "get_BestActivePlayer", ""),
            label + " native MoveNext reads GameManager.BestActivePlayer");
        Check(HasCall(move, "GameManager", "get_CurrentGameType", ""),
            label + " native MoveNext reads GameManager.CurrentGameType");
        Check(HasCall(move, "UnityEngine.Vector2", "Distance",
                "UnityEngine.Vector2,UnityEngine.Vector2"),
            label + " native MoveNext calls the real Vector2.Distance gate");
        Check(HasCall(move, "PlayerController", "WarpToPoint",
                "UnityEngine.Vector2,System.Boolean,System.Boolean"),
            label + " native MoveNext calls the real three-part WarpToPoint");
        Check(HasCall(move, "PlayerController", "WarpFollowersToPlayer", "System.Boolean"),
            label + " native followers call keeps its bool stack input");
        Check(HasCall(move, "PlayerController", "WarpCompanionsToPlayer", "System.Boolean"),
            label + " native companions call keeps its bool stack input");
        Check(HasCall(move, "Pixelator", "FadeToColor",
                "System.Single,UnityEngine.Color,System.Boolean,System.Single"),
            label + " native MoveNext fades through the original Pixelator");
        Check(HasCall(move, "AkSoundEngine", "PostEvent",
                "System.String,UnityEngine.GameObject"),
            label + " native MoveNext calls AkSoundEngine.PostEvent(string,GameObject)");

        bool hasCameraController = HasCall(move, "GameManager", "get_MainCameraController", "");
        bool hasInputSet = HasCall(move, "PlayerController", "SetInputOverride", "System.String");
        bool hasInputClear = HasCall(move, "PlayerController", "ClearInputOverride", "System.String");
        bool hasManualControl = HasCall(move, "CameraController", "SetManualControl",
            "System.Boolean,System.Boolean");
        bool hasCameraStore = move.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld
            && i.Operand is FieldReference
            && ((FieldReference)i.Operand).DeclaringType.FullName == "CameraController"
            && ((FieldReference)i.Operand).Name == "OverridePosition"
            && ((FieldReference)i.Operand).FieldType.FullName == "UnityEngine.Vector3");
        if (seamless)
        {
            Check(hasCameraController,
                label + " native MoveNext reads the main camera controller");
            Check(hasInputSet, label + " native MoveNext sets the authored input override");
            Check(hasInputClear, label + " native MoveNext clears the authored input override");
            Check(hasManualControl, label + " native MoveNext toggles native camera manual control");
            Check(hasCameraStore,
                label + " native MoveNext stores CameraController.OverridePosition as a Vector3 field");
        }
        else
        {
            Check(!hasCameraController && !hasInputSet && !hasInputClear
                && !hasManualControl && !hasCameraStore,
                label + " native MoveNext has no input/camera anchors (N/A by native body)");
        }

        MethodReference allPlayers = FirstCall(move, "GameManager", "get_AllPlayers");
        MethodReference best = FirstCall(move, "GameManager", "get_BestActivePlayer");
        MethodReference gameType = FirstCall(move, "GameManager", "get_CurrentGameType");
        MethodReference warp = FirstCall(move, "PlayerController", "WarpToPoint");
        Check(allPlayers != null && allPlayers.ReturnType.FullName == "PlayerController[]",
            label + " AllPlayers metadata returns PlayerController[]");
        Check(best != null && best.ReturnType.FullName == "PlayerController",
            label + " BestActivePlayer metadata returns PlayerController");
        Check(gameType != null && gameType.ReturnType.FullName == "GameManager/GameType",
            label + " CurrentGameType metadata returns GameManager/GameType");
        Check(warp != null && warp.Parameters.Count == 3
            && warp.Parameters[0].ParameterType.FullName == "UnityEngine.Vector2"
            && warp.Parameters[1].ParameterType.FullName == "System.Boolean"
            && warp.Parameters[2].ParameterType.FullName == "System.Boolean",
            label + " WarpToPoint metadata is Vector2,bool,bool (not an invented GameActor shape)");
    }

    private static MethodDefinition MoveNext(TypeDefinition state)
    {
        if (state == null) return null;
        MethodDefinition method = state.Methods.FirstOrDefault(m => m.Name == "MoveNext" && m.HasBody);
        Check(method != null, state.Name + " native MoveNext exists");
        return method;
    }

    private static int CountNamedCalls(MethodDefinition method, string declaringType, string name)
    {
        if (method == null) return 0;
        return method.Body.Instructions.Count(i => i.Operand is MethodReference
            && ((MethodReference)i.Operand).DeclaringType.FullName == declaringType
            && ((MethodReference)i.Operand).Name == name);
    }

    private static MethodReference FirstCall(MethodDefinition method, string declaringType, string name)
    {
        if (method == null) return null;
        foreach (Instruction instruction in method.Body.Instructions)
        {
            MethodReference call = instruction.Operand as MethodReference;
            if (call != null && call.DeclaringType.FullName == declaringType && call.Name == name)
                return call;
        }
        return null;
    }

    private static int FindNamedCall(MethodDefinition method, string declaringType, string name)
    {
        if (method == null) return -1;
        for (int i = 0; i < method.Body.Instructions.Count; i++)
        {
            Instruction instruction = method.Body.Instructions[i];
            if (instruction.Operand is MethodReference
                && ((MethodReference)instruction.Operand).DeclaringType.FullName == declaringType
                && ((MethodReference)instruction.Operand).Name == name) return i;
        }
        return -1;
    }

    private static int LastNamedCall(MethodDefinition method, string declaringType, string name)
    {
        if (method == null) return -1;
        int found = -1;
        for (int i = 0; i < method.Body.Instructions.Count; i++)
        {
            Instruction instruction = method.Body.Instructions[i];
            if (instruction.Operand is MethodReference
                && ((MethodReference)instruction.Operand).DeclaringType.FullName == declaringType
                && ((MethodReference)instruction.Operand).Name == name) found = i;
        }
        return found;
    }

    private static int FindCall(MethodDefinition method, string declaringType, string name, string parameters)
    {
        if (method == null) return -1;
        for (int i = 0; i < method.Body.Instructions.Count; i++)
        {
            Instruction instruction = method.Body.Instructions[i];
            if (instruction.Operand is MethodReference
                && Matches((MethodReference)instruction.Operand, declaringType, name, parameters))
                return i;
        }
        return -1;
    }

    private static MethodDefinition NativeMethod(string declaringType, string name, string parameters)
    {
        TypeDefinition type = ResolveType(declaringType);
        if (type == null)
        {
            Check(false, "native type exists: " + declaringType);
            return null;
        }
        MethodDefinition[] matches = type.Methods.Where(m => m.HasBody && m.Name == name
            && Parameters(m) == parameters).ToArray();
        Check(matches.Length == 1, "native creation signature is unique: " + name);
        return matches.Length == 1 ? matches[0] : null;
    }

    private static TypeDefinition ResolveType(string name)
    {
        return nativeModule == null ? null : nativeModule.Types.FirstOrDefault(t => t.FullName == name);
    }

    private static MethodDefinition VoidMethod(TypeDefinition type, string name, string parameters)
    {
        MethodDefinition[] matches = type.Methods.Where(m => m.HasBody && m.Name == name
            && m.ReturnType.FullName == "System.Void" && Parameters(m) == parameters).ToArray();
        Check(matches.Length == 1, name + " has one exact signature");
        return matches.Length == 1 ? matches[0] : null;
    }

    private static void CheckConstruction(MethodDefinition method, string label)
    {
        if (method == null) return;
        Check(CallCount(method, "Dungeonator.CellArea", ".ctor", "IntVector2,IntVector2,System.Int32") == 1,
            label + " uses the real CellArea constructor before creation");
        Check(CallCount(method, "Dungeonator.RoomHandler", ".ctor", "Dungeonator.CellArea") == 1,
            label + " uses the real RoomHandler constructor before creation");
    }

    private static void CheckTranspilerAnchors(MethodDefinition method, int originOrdinal, string label)
    {
        if (method == null) return;
        Instruction[] vectors = method.Body.Instructions.Where(IsIntVector2Constructor).ToArray();
        Check(vectors.Length >= originOrdinal,
            label + " exposes the audited IntVector2 constructor ordinal " + originOrdinal);
        if (vectors.Length >= originOrdinal)
        {
            Instruction area = method.Body.Instructions.First(i => i.OpCode == OpCodes.Newobj
                && i.Operand is MethodReference && Matches((MethodReference)i.Operand,
                    "Dungeonator.CellArea", ".ctor", "IntVector2,IntVector2,System.Int32"));
            Check(vectors[originOrdinal - 1].Offset < area.Offset,
                label + " origin constructor at " + vectors[originOrdinal - 1].Offset.ToString("X4")
                + " precedes CellArea at " + area.Offset.ToString("X4"));
            Check(vectors[originOrdinal - 1].OpCode == OpCodes.Call,
                label + " origin constructor uses the native value-type call opcode");
        }

        int resizes = method.Body.Instructions.Count(i => i.OpCode == OpCodes.Call
            && i.Operand is GenericInstanceMethod
            && ((MethodReference)i.Operand).DeclaringType.FullName == "BraveUtility"
            && ((MethodReference)i.Operand).Name == "MultidimensionalArrayResize"
            && ((GenericInstanceMethod)i.Operand).GenericArguments.Count == 1
            && ((GenericInstanceMethod)i.Operand).GenericArguments[0].FullName == "Dungeonator.CellData");
        Check(resizes == 1, label + " has one CellData-only resize call");
    }

    private static bool IsIntVector2Constructor(Instruction instruction)
    {
        return (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Newobj)
            && instruction.Operand is MethodReference
            && Matches((MethodReference)instruction.Operand, "IntVector2", ".ctor",
                "System.Int32,System.Int32");
    }

    private static void CheckCreationSideEffects(MethodDefinition method, string label)
    {
        if (method == null) return;
        if (label == "AddRuntimeRoom")
        {
            Check(HasCall(method, "Dungeonator.RoomHandler", "WriteRoomData", "Dungeonator.DungeonData"),
                "AddRuntimeRoom writes a runtime room into dungeon data");
            Check(HasCall(method, "Pathfinding.Pathfinder", "InitializeRegion",
                    "Dungeonator.DungeonData,IntVector2,IntVector2"),
                "AddRuntimeRoom rebuilds its Pathfinder region");
        }
        else
        {
            Check(HasCall(method, "Dungeonator.RoomHandler", "RuntimeStampCellComplex",
                    "System.Int32,System.Int32,Dungeonator.CellType,Dungeonator.DiagonalWallType"),
                "RuntimeDuplicateChunk stamps runtime cell geometry");
        }
        Check(method.Body.Instructions.Any(i => i.Operand is MethodReference
                && IsRoomListAdd((MethodReference)i.Operand)),
            label + " appends the runtime room to data.rooms");
        Check(HasCall(method, "Dungeonator.RoomHandler", "PostGenerationCleanup", ""),
            label + " finishes the native room lifecycle");
    }

    private static void CheckResize(MethodDefinition method, bool expand)
    {
        string label = expand ? "ExpandRoom" : "ShrinkRoom";
        string wall = expand ? "DestroyWallAtPosition" : "ConstructWallAtPosition";
        Check(HasCall(method, "Dungeonator.Dungeon", wall, "System.Int32,System.Int32,System.Boolean"),
            label + " changes the real tilemap wall");
        Check(HasCall(method, "Dungeonator.RoomHandler", "get_Cells", "")
            && HasCall(method, "Dungeonator.RoomHandler", "get_CellsWithoutExits", "")
            && HasCall(method, "Dungeonator.RoomHandler", "get_RawCells", ""),
            label + " targets room Cells, CellsWithoutExits and RawCells");
        Check(HasCall(method, "Dungeonator.Dungeon", "RebuildTilemap", "tk2dTileMap"),
            label + " rebuilds the native tilemap");
        Check(!method.Body.Instructions.Any(i => i.Operand is MethodReference
                && IsEnemyOrWaveCall((MethodReference)i.Operand)),
            label + " does not spawn enemies or run combat waves");
    }

    private static bool IsEnemyOrWaveCall(MethodReference method)
    {
        string name = method.Name;
        return method.DeclaringType.FullName == "AIActor"
            || name == "AddSpecificEnemyToRoomProcedurally"
            || name == "HandleCombatWaves";
    }

    private static bool IsRoomListAdd(MethodReference method)
    {
        return method.DeclaringType.FullName == "System.Collections.Generic.List`1<Dungeonator.RoomHandler>"
            && method.Name == "Add" && method.Parameters.Count == 1
            && (method.Parameters[0].ParameterType.FullName == "!0"
                || method.Parameters[0].ParameterType.FullName == "Dungeonator.RoomHandler");
    }

    private static int CallCount(MethodDefinition method, string declaringType, string name, string parameters)
    {
        return method.Body.Instructions.Count(i => i.Operand is MethodReference
            && Matches((MethodReference)i.Operand, declaringType, name, parameters));
    }

    private static bool HasCall(MethodDefinition method, string declaringType, string name, string parameters)
    {
        return CallCount(method, declaringType, name, parameters) > 0;
    }

    private static bool Matches(MethodReference method, string declaringType, string name, string parameters)
    {
        return method.DeclaringType.FullName == declaringType && method.Name == name
            && Parameters(method) == parameters;
    }

    private static string Parameters(MethodReference method)
    {
        return string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName).ToArray());
    }

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }

    private static int Finish()
    {
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false assemblyLoad=false");
        return failures == 0 ? 0 : 1;
    }
}
