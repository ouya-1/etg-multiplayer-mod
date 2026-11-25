using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using EtgMultiplayer;
using UnityEngine;
using EmitCodes = System.Reflection.Emit.OpCodes;
using CecilCodes = Mono.Cecil.Cil.OpCodes;

public static class CompanionPettingEntry
{
    private static int checks, failures;
    private static void Check(bool condition, string label) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }
    private static void Reset() { EtgMultiplayerPlugin.Network.Clear(); EtgMultiplayerPlugin.Endpoints.Clear(); StaticReferenceManager.AllEnemies.Clear(); Time.unscaledTime = 0; }
    private static void Route(byte petterSlot, byte ownerSlot)
    {
        Reset(); var host = EtgMultiplayerPlugin.Create(0); var first = EtgMultiplayerPlugin.Create(1); var second = EtgMultiplayerPlugin.Create(2);
        var petter = EtgMultiplayerPlugin.Endpoints[petterSlot]; var owner = EtgMultiplayerPlugin.Endpoints[ownerSlot];
        CompanionController wrong = owner.Dog(99, true, .5f, .2f); CompanionController dog = owner.Dog(42, true, .5f, .2f);
        petter.Proxy(ownerSlot, 42, true, .5f, .2f); petter.Input();
        Check(!petter.Started && EtgMultiplayerPlugin.Network.Count == 1, "request waits for owner confirmation");
        EtgMultiplayerPlugin.Delivery request = EtgMultiplayerPlugin.Network.Peek();
        EtgMultiplayerPlugin.Pump();
        Check(petter.Started && dog.aiAnimator.IsPlaying("pet") && !wrong.aiAnimator.IsPlaying("pet"), "exact companion key enters pet across role routing");
        Check(petter.Player.spriteAnimator.IsPlaying("pet") && petter.Player.HiddenGuns.Contains("petting") && petter.Player.HiddenHands.Contains("petting"), "petter animation guns and hands enter together");
        Check(owner.Follow(dog) && Vector2.Distance(owner.FollowCenter(dog), new Vector2(0, 0)) == 0 && dog.m_pettingDoer == null, "native follow consumes remote body center without fake player");
        Check(dog.aiAnimator.FacingDirection == 180 && dog.m_petOffset.x == .3125f, "native facing and pet offset preserved");
        EtgMultiplayerPlugin.Network.Enqueue(request); EtgMultiplayerPlugin.Pump(); Check(petter.Started, "duplicate request preserves current pet");
        petter.Player.HiddenGuns.Add("other"); petter.DropKind = CompanionPetWire.Stop; petter.Stop();
        Check(petter.PendingStop && !petter.Started && !petter.Player.HiddenGuns.Contains("petting") && petter.Player.HiddenGuns.Contains("other"), "refused Stop restores own presentation without clearing unrelated hide");
        Time.unscaledTime = 2; petter.Tick(); EtgMultiplayerPlugin.Pump();
        Check(!petter.HasLocal && !dog.aiAnimator.IsPlaying("pet"), "pending Stop is retried");
        EtgMultiplayerPlugin.Network.Enqueue(request); EtgMultiplayerPlugin.Pump(); Check(!petter.Started && !dog.aiAnimator.IsPlaying("pet"), "old duplicate request cannot restart ended sequence");
        petter.Clear(); owner.Clear(); EtgMultiplayerPlugin.Pump();
    }
    private static void Delayed(string condition)
    {
        Reset(); var owner = EtgMultiplayerPlugin.Create(0); var petter = EtgMultiplayerPlugin.Create(1);
        CompanionController dog = owner.Dog(42, true, .5f, .2f); petter.Proxy(0, 42, true, .5f, .2f); petter.Input(); EtgMultiplayerPlugin.PumpOne();
        if (condition == "queued") petter.Player.m_handlingQueuedAnimation = true;
        if (condition == "ghost") petter.Player.IsGhost = true;
        if (condition == "input") petter.Player.CurrentInputState = PlayerInputState.NoInput;
        if (condition == "combat") petter.Player.IsInCombat = true;
        if (condition == "roll") petter.Player.IsDodgeRolling = true;
        if (condition == "stopping") petter.Stop();
        EtgMultiplayerPlugin.Pump();
        Check(!petter.Started && !dog.aiAnimator.IsPlaying("pet") && !petter.Player.HiddenGuns.Contains("petting"), "delayed start rejected after " + condition);
    }
    private static void Eligibility()
    {
        Reset(); var owner = EtgMultiplayerPlugin.Create(0); var petter = EtgMultiplayerPlugin.Create(1);
        CompanionController dog = owner.Dog(42, true, 2.49f, 3.1f); petter.Proxy(0, 42, true, 2.49f, 3.1f);
        StaticReferenceManager.AllEnemies.Add(dog.GetComponent<AIActor>()); petter.Input(); Check(!petter.HasLocal, "native own pet takes priority"); StaticReferenceManager.AllEnemies.Clear();
        petter.Input(); EtgMultiplayerPlugin.Pump(); Check(petter.Started, "hitbox distance admits independently from body center"); petter.Tick(); EtgMultiplayerPlugin.Pump(); Check(!petter.Started, "body distance stops at native three units");
        petter.Proxy(0, 42, false, .2f, .2f); petter.Input(); Check(!petter.HasLocal, "nonpettable proxy rejected");
        petter.Proxy(0, 42, true, 2.51f, .2f); petter.Input(); Check(!petter.HasLocal, "proxy hitbox beyond native range rejected");
        petter.Proxy(0, 42, true, .2f, .2f); dog.CanBePet = false; petter.Input(); EtgMultiplayerPlugin.Pump(); Check(!petter.HasLocal, "owner confirms real CanBePet");
        dog.CanBePet = true; dog.specRigidbody.UnitCenter = new Vector2(.2f, 0); petter.Input(); EtgMultiplayerPlugin.Pump(); petter.ClearSlot(0); owner.ClearSlot(1); EtgMultiplayerPlugin.Pump(); Check(!petter.HasLocal && !dog.aiAnimator.IsPlaying("pet"), "disconnect retires both pet phases");
        petter.Input(); EtgMultiplayerPlugin.Pump(); petter.Bind(0, 777); petter.Tick(); Check(!petter.HasLocal && !petter.Player.HiddenGuns.Contains("petting"), "owner binding replacement cancels local phase"); owner.Clear(); EtgMultiplayerPlugin.Pump();
    }
    private static void Transpilers()
    {
        var load = new CodeInstruction(EmitCodes.Ldsfld, AccessTools.Field(typeof(StaticReferenceManager), "AllEnemies"));
        var code = EtgMultiplayerPlugin.CompanionPetInputTranspiler(new[] { load }).ToList();
        Check(code.Count == 2 && code[0].opcode == EmitCodes.Ldarg_0 && Equals(code[1].operand, AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetNativeCandidates")), "actual input transpiler replaces AllEnemies read");
        var call = new CodeInstruction(EmitCodes.Call, AccessTools.PropertyGetter(typeof(PlayerController), "IsPetting"));
        code = EtgMultiplayerPlugin.CompanionPetPlayerUpdateTranspiler(new[] { call }).ToList();
        Check(Equals(code[0].operand, AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetNativePlayerState")), "player cleanup retains native target semantics");
        code = EtgMultiplayerPlugin.CompanionPetFollowTranspiler(new[] { new CodeInstruction(EmitCodes.Ldfld, AccessTools.Field(typeof(CompanionController), "m_pettingDoer")), new CodeInstruction(EmitCodes.Callvirt), new CodeInstruction(EmitCodes.Callvirt), new CodeInstruction(EmitCodes.Nop) }).ToList();
        Check(code.Count == 2 && code[1].opcode == EmitCodes.Nop && Equals(code[0].operand, AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetFollowCenter")), "follow transforms center access without consuming following instruction");
    }
    private static int Behavior()
    {
        Transpilers(); Route(1, 0); Route(0, 1); Route(1, 2); foreach (string condition in new[] { "queued", "ghost", "input", "combat", "roll", "stopping" }) Delayed(condition); Eligibility();
        Console.WriteLine("COMPANION_PETTING_COMPLETE checks=" + checks + " failures=" + failures + " native=false"); return failures == 0 ? 0 : 1;
    }
    private static int NativeIl(string path)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
        {
            TypeDefinition player = assembly.MainModule.GetType("PlayerController"); MethodDefinition input = player.Methods.Single(method => method.Name == "HandlePlayerInput");
            var loads = input.Body.Instructions.Where(instruction => instruction.OpCode == CecilCodes.Ldsfld && instruction.Operand.ToString().Contains("StaticReferenceManager::AllEnemies")).ToArray();
            Check(loads.Length == 1 && input.Body.Instructions.Skip(input.Body.Instructions.IndexOf(loads[0])).Take(110).Any(instruction => instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == "DoPet"), "native input field and pet call match");
            Check(player.Methods.Single(method => method.Name == "Update").Body.Instructions.Count(instruction => instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == "get_IsPetting") == 1, "native player cleanup has one pet getter");
            var code = assembly.MainModule.GetType("CompanionFollowPlayerBehavior").Methods.Single(method => method.Name == "Update").Body.Instructions;
            int index = code.ToList().FindIndex(instruction => instruction.OpCode == CecilCodes.Ldfld && instruction.Operand.ToString().Contains("CompanionController::m_pettingDoer"));
            Check(index >= 0 && code[index + 1].Operand.ToString().Contains("get_specRigidbody") && code[index + 2].Operand.ToString().Contains("get_UnitCenter"), "native follow center matches two skipped calls");
        }
        Console.WriteLine("NATIVE_IL_COMPLETE checks=" + checks + " failures=" + failures + " native=false"); return failures == 0 ? 0 : 1;
    }
    public static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs requested) { string path = System.IO.Path.Combine(arguments[0], new AssemblyName(requested.Name).Name + ".dll"); return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null; };
        try { return arguments[1] == "il" ? NativeIl(arguments[2]) : Behavior(); } catch (Exception error) { Console.WriteLine("FIXTURE_ERROR " + error); return 2; }
    }
}
