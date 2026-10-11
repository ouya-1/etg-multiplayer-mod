using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PedestalNativeIlTests
{
    private static int checks;
    private static void Check(bool value,string label) { checks++;if(!value)throw new Exception("FAIL: "+label); }
    private static MethodDefinition Method(TypeDefinition type,string name) { return type.Methods.Single(m=>m.Name==name); }
    private static bool Calls(MethodDefinition m,string name)
    {
        return m.Body.Instructions.Any(i=>(i.OpCode.Code==Code.Call || i.OpCode.Code==Code.Callvirt)
            && i.Operand is MethodReference && ((MethodReference)i.Operand).Name==name);
    }
    private static bool Stores(MethodDefinition m,string name)
    { return m.Body.Instructions.Any(i=>i.OpCode.Code==Code.Stfld && i.Operand is FieldReference && ((FieldReference)i.Operand).Name==name); }
    private static bool Presentation(MethodDefinition m)
    { return Calls(m,"ConfigureOnPlacement") && Calls(m,"ForceConfiguration") && !Calls(m,"HandleSpawnBehavior") && !Calls(m,"Spawn"); }
    private static void Dump(StreamWriter output,MethodDefinition m)
    { output.WriteLine(m.FullName);if(m.HasBody)foreach(var i in m.Body.Instructions)output.WriteLine(i); }
    public static int Main(string[] args)
    {
        try
        {
            using(var native=AssemblyDefinition.ReadAssembly(args[0]))
            using(var product=AssemblyDefinition.ReadAssembly(args[1]))
            using(var dump=new StreamWriter(args[2]))
            {
                var pedestal=native.MainModule.Types.Single(t=>t.Name=="RewardPedestal");
                var plugin=product.MainModule.Types.Single(t=>t.Name=="EtgMultiplayerPlugin");
                var start=Method(pedestal,"Start");var config=Method(pedestal,"ConfigureOnPlacement");
                var force=Method(pedestal,"ForceConfiguration");var contents=Method(pedestal,"DetermineContents");
                var interact=Method(pedestal,"Interact");
                foreach(var m in pedestal.Methods.Where(m=>m.HasBody))Dump(dump,m);
                Check(start.Body.Instructions.Any(i=>i.Operand is FieldReference && ((FieldReference)i.Operand).Name=="UsesSpecificItem")
                    && Calls(start,"HandleSpawnBehavior"),"native Start has guarded reward spawn path");
                Check(Stores(config,"m_room") && Calls(config,"RegisterChestOnMinimap"),"placement binds native room and minimap");
                Check(Calls(force,"DetermineContents") && !Calls(force,"HandleSpawnBehavior"),"force configuration bypasses spawn coroutine");
                Check(contents.Body.Instructions.Any(i=>i.Operand is FieldReference && ((FieldReference)i.Operand).Name=="contents")
                    && Stores(contents,"m_itemDisplaySprite"),"native contents creates display from contents field");
                Check(Calls(interact,"DoPickup") && Calls(interact,"DeregisterInteractable"),"native interaction must be intercepted before deregistration");
                Check(pedestal.Fields.Any(f=>f.Name=="minimapIconInstance") && pedestal.Fields.Any(f=>f.Name=="m_registeredIconRoom"),
                    "native icon cleanup fields exist");
                var reach=Method(pedestal,"GetDistanceToPoint");
                Check(Calls(reach,"GetBounds") && Calls(reach,"SetMinMax") && Calls(reach,"Sqrt"),"native interaction uses translated sprite bounds");
                var view=Method(plugin,"EnsurePedestalView");Dump(dump,view);
                Check(Presentation(view),"product uses native presentation configuration only");
                Check(Stores(view,"contents") && Stores(view,"UsesSpecificItem") && Stores(view,"UsesDelayedConfiguration"),
                    "product fixes contents and suppresses Start spawn before configuration");
                int assign=view.Body.Instructions.ToList().FindIndex(i=>i.OpCode.Code==Code.Stfld && i.Operand is FieldReference && ((FieldReference)i.Operand).Name=="contents");
                int configure=view.Body.Instructions.ToList().FindIndex(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="ForceConfiguration");
                Check(assign>=0 && configure>assign,"authoritative contents precede native configuration");
                Check(Calls(view,"SetSprite") && Calls(view,"Stop") && Calls(view,"UpdateZDepth"),"replica uses landed authored frame and native depth");
                Check(Calls(view,"RegisterOverlappingGhostCollisionExceptions") && !Calls(view,"DoRadialPush") && !Calls(view,"Shatter"),
                    "placement overlap handling does not replay boss death or radial push");
                var boss=Method(plugin,"BossPedestalContentsPostfix");Dump(dump,boss);
                Check(Calls(boss,"MaterializePersonalLoot") && !Calls(boss,"CreateOwnedSharedPickup") && !Calls(boss,"Destroy"),
                    "host preserves native base and distributes logical rewards");
                var materialize=Method(plugin,"MaterializePersonalLoot");Dump(dump,materialize);
                Check(Calls(materialize,"CreatePedestalPickup") && Calls(materialize,"DecodePickupState"),
                    "late-join path keeps separate pedestal state identities");
                Check(Calls(Method(plugin,"InstallWorldLootHooks"),"InstallPedestalHooks"),"pedestal hooks installed in actual product");
                Check(Calls(Method(plugin,"UnregisterPickup"),"RetirePedestalView")
                    && Calls(Method(plugin,"ClearPickupState"),"ClearPedestalViews"),"outcomes and world reset retire native views");
                Check(Calls(Method(plugin,"ClaimIsInReach"),"PedestalClaimInReach"),"host claim dispatch uses pedestal reach guard");
                Check(Calls(Method(plugin,"NetworkPedestalInteract"),"SendPickupClaim")
                    && Calls(Method(plugin,"NetworkPedestalInteract"),"TryAcquireSharedPickup")
                    && !Calls(Method(plugin,"NetworkPedestalInteract"),"DoPickup"),"interaction reuses network acquisition not native grant");
                Check(view.Body.ExceptionHandlers.Any(e=>e.HandlerType==ExceptionHandlerType.Finally),"presentation scope has finally");
                var call=view.Body.Instructions.First(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="ForceConfiguration");
                call.OpCode=OpCodes.Nop;call.Operand=null;
                Check(!Presentation(view),"removed native display configuration mutation rejected");
                var tick=Method(plugin,"TickSharedPickups");Dump(dump,tick);
                Check(Calls(tick,"TickPedestalViews"),"runtime tick services deferred pedestal presentation");
                var hook=Method(plugin,"InstallWorldLootHooks").Body.Instructions.First(i=>i.Operand is MethodReference && ((MethodReference)i.Operand).Name=="InstallPedestalHooks");
                hook.OpCode=OpCodes.Nop;hook.Operand=null;
                Check(!Calls(Method(plugin,"InstallWorldLootHooks"),"InstallPedestalHooks"),"missing hook mutation rejected");
            }
            Console.WriteLine("PASS checks="+checks+" nativeUnityExecution=false");return 0;
        }
        catch(Exception e){Console.WriteLine(e.Message);return 1;}
    }
}
