using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x=x; this.y=y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public object GetAbsoluteRoom() { return x < 10 ? GameManager.Instance.PrimaryPlayer.CurrentRoom : new object(); }
    }
    public struct Vector3 { public static Vector3 zero; }
}
namespace InControl
{
    public class OneAxisInputControl { public bool IsPressed; public bool WasPressed { get; set; } }
    public class PlayerAction : OneAxisInputControl { }
}
public enum PlayerInputState { AllInput, NoInput }
public enum ColliderType { HitBox }
public class SpeculativeRigidbody
{
    public Vector2 position;
    public Vector2 GetUnitCenter(ColliderType type) { return position; }
}
public class PlayerController
{
    public int PlayerIDX;
    public object CurrentRoom = new object();
    public PlayerInputState CurrentInputState;
    public bool IsInputOverridden, IsDodgeRolling;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsBossIntro;
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsPaused;
}
public class GungeonActions
{
    public InControl.PlayerAction InteractAction = new InControl.PlayerAction();
    public InControl.PlayerAction ShootAction = new InControl.PlayerAction();
}
public class BraveInput
{
    public static BraveInput instance;
    public GungeonActions ActiveActions = new GungeonActions();
    public static BraveInput GetInstanceForPlayer(int index) { return instance; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const float RescueRadius=2.5f;
        private const byte MsgRescuePulse=0x61;
        private sealed class CoopLife { public Guid identity; public int deaths=1; public bool downed=true; public Vector2 anchor; }
        private readonly Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
        private readonly Dictionary<int,Guid> identities = new Dictionary<int,Guid>();
        private readonly Dictionary<int,Vector2> positions = new Dictionary<int,Vector2>();
        private bool ready=true,localDowned,settlementPending,settlementFinalized,panelOpen,settlementVisible,IsClient;
        private bool sessionStarted=true,CheckpointLocalBlocked,clientBossIntro;
        private int mySlot,localRescueTarget=-1;
        private float rescueSendTimer;
        private uint localRescueSequence;
        private object manualPeer;
        private byte[] sent;
        private int sends;
        private bool LocalVitalsReady() { return ready; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private Guid ParticipantForSlot(int slot) { Guid value; return identities.TryGetValue(slot,out value) ? value : Guid.Empty; }
        private bool TryCoopAnchor(int slot,out Vector2 position)
        {
            position = new Vector2();
            CoopLife life;
            if (!positions.ContainsKey(slot) || !coopLives.TryGetValue(slot, out life)) return false;
            position = life.anchor;
            return true;
        }
        private CoopLife GetCoopLife(int slot) { return coopLives[slot]; }
        private byte[] BuildPacket(byte kind,int slot,Vector3 position) { return new byte[24]; }
        private void SendWorldPacket(byte[] packet,object peer) { sent=packet; sends++; }
        private void AcceptRescuePulse(int slot,byte[] packet) { sent=packet; sends++; }
        private static int checks;
        private static void Check(bool value,string label) { checks++; if(!value) throw new Exception(label); }
        private static EtgMultiplayerPlugin Reset(int slot)
        {
            GameManager.Instance=new GameManager();
            BraveInput.instance=new BraveInput();
            BraveInput.instance.ActiveActions.InteractAction.IsPressed=true;
            BraveInput.instance.ActiveActions.InteractAction.WasPressed=true;
            EtgMultiplayerPlugin p=Instance=new EtgMultiplayerPlugin {mySlot=slot,IsClient=slot>0};
            p.Add(1-slot,new Vector2(1,0));
            return p;
        }
        private void Add(int slot,Vector2 position)
        {
            Guid id=Guid.NewGuid();
            identities[slot]=id;
            coopLives[slot]=new CoopLife {identity=id,anchor=position};
            positions[slot]=position;
        }
        private static bool Press() { return CoopInteractionPressed(BraveInput.instance.ActiveActions.InteractAction,GameManager.Instance.PrimaryPlayer); }
        private static void TestInput(int slot)
        {
            EtgMultiplayerPlugin p=Reset(slot);
            Check(!Press(),"rescue press cannot also claim nearby pedestal");
            Check(!p.CanUsePickupSharing(),"rescue also takes priority over a conflicting share key");
            Check(BraveInput.instance.ActiveActions.InteractAction.IsPressed,"native held action remains available");
            p.TickLocalRescueInput(.1f);
            Check(p.sends==1 && p.sent[12]==1-slot && BitConverter.ToInt32(p.sent,16)==1,"same press sends matching rescue pulse");
            BraveInput.instance.ActiveActions.InteractAction.WasPressed=false;
            p.TickLocalRescueInput(.1f);
            Check(!Press() && p.sends==2,"holding keeps rescue without repeating native interaction");
            p.coopLives[1-slot].downed=false;
            Check(!Press(),"revival during hold does not invent a new press");
            BraveInput.instance.ActiveActions.InteractAction.IsPressed=false;
            p.TickLocalRescueInput(.1f);
            Check(p.sent[12]==255,"release withdraws channel");
            BraveInput.instance.ActiveActions.InteractAction.IsPressed=true;
            BraveInput.instance.ActiveActions.InteractAction.WasPressed=true;
            Check(Press(),"fresh press after revival restores normal pickup");
            Check(p.CanUsePickupSharing(),"normal sharing restored after revival");
            foreach (string field in new [] {"localDowned","settlementPending","settlementFinalized","panelOpen","settlementVisible"})
            {
                p=Reset(slot); typeof(EtgMultiplayerPlugin).GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(p,true);
                Check(Press() && p.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer)<0,"no rescue reservation: "+field);
            }
            p=Reset(slot); p.ready=false; Check(Press(),"unready session does not intercept native input");
            p=Reset(slot); GameManager.Instance.IsPaused=true; Check(Press(),"pause");
            p=Reset(slot); GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.NoInput; Check(Press(),"input locked");
            p=Reset(slot); GameManager.Instance.PrimaryPlayer.IsInputOverridden=true; Check(Press(),"override");
            p=Reset(slot); GameManager.Instance.PrimaryPlayer.IsDodgeRolling=true; Check(Press(),"roll");
            p=Reset(slot); BraveInput.instance.ActiveActions.InteractAction.IsPressed=false; Check(Press(),"not held");
            p=Reset(slot);
            Check(CoopInteractionPressed(BraveInput.instance.ActiveActions.InteractAction,
                new PlayerController { CurrentRoom=GameManager.Instance.PrimaryPlayer.CurrentRoom }),"other native player");
            p=Reset(slot); p.positions.Clear(); Check(Press(),"missing fresh connected position");
            p=Reset(slot); p.coopLives[1-slot].identity=Guid.Empty; Check(Press(),"empty identity");
            p=Reset(slot); p.identities[1-slot]=Guid.NewGuid(); Check(Press(),"reused slot identity");
            p=Reset(slot); p.positions[1-slot]=new Vector2(20f,0); Check(!Press(),"moving ghost does not move rescue anchor");
            p.coopLives[1-slot].anchor=new Vector2(2.5f,0); Check(!Press(),"inclusive range");
            p.coopLives[1-slot].anchor=new Vector2(2.501f,0); Check(Press(),"outside range");
            p.coopLives[1-slot].anchor=new Vector2(float.NaN,0); Check(Press(),"nonfinite position");
            p.coopLives[1-slot].anchor=new Vector2(11,0); GameManager.Instance.PrimaryPlayer.specRigidbody.position=new Vector2(10.5f,0);
            Check(Press(),"nearby body in different room");
            p=Reset(slot); p.coopLives.Clear(); p.Add(slot,new Vector2(1,0)); Check(Press(),"never rescue self");
            p=Reset(slot); p.Add(2,new Vector2(.5f,0)); p.Add(3,new Vector2(2,0));
            Check(p.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer)==2,"nearest valid target");
            p=Reset(slot);
            InControl.PlayerAction oldAction=BraveInput.instance.ActiveActions.InteractAction;
            oldAction.IsPressed=false; oldAction.WasPressed=false;
            BraveInput.instance.ActiveActions.InteractAction=new InControl.PlayerAction { IsPressed=true, WasPressed=true };
            Check(!Press(),"replacement bound interact action still prioritizes rescue");
            Check(!p.CanUsePickupSharing(),"replacement interaction binding still outranks sharing");
            p.TickLocalRescueInput(.1f);
            Check(p.sends==1 && p.sent[12]==1-slot,"replacement action drives the same rescue pulse");
            BraveInput.instance.ActiveActions.InteractAction.IsPressed=false;
            BraveInput.instance.ActiveActions.InteractAction.WasPressed=false;
            oldAction.IsPressed=true; oldAction.WasPressed=true;
            Check(!Press() && p.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer)<0,
                "obsolete binding does not start rescue or native interaction");
            Reset(slot); Instance=null; Check(Press(),"no mod preserves native press");
        }
        private static void TestIl()
        {
            FieldInfo interact=AccessTools.Field(typeof(GungeonActions),"InteractAction");
            FieldInfo shoot=AccessTools.Field(typeof(GungeonActions),"ShootAction");
            MethodInfo getter=AccessTools.DeclaredPropertyGetter(typeof(InControl.OneAxisInputControl),"WasPressed");
            MethodInfo inherited=AccessTools.PropertyGetter(typeof(InControl.PlayerAction),"WasPressed");
            Check(getter.DeclaringType==inherited.DeclaringType && !getter.Equals(inherited),
                "native declared getter differs from derived reflected getter");
            MethodInfo helper=AccessTools.Method(typeof(EtgMultiplayerPlugin),"CoopInteractionPressed");
            List<CodeInstruction> input=new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldfld,interact),new CodeInstruction(OpCodes.Callvirt,getter),
                new CodeInstruction(OpCodes.Ldfld,shoot),new CodeInstruction(OpCodes.Callvirt,getter),
                new CodeInstruction(OpCodes.Ldfld,interact),new CodeInstruction(OpCodes.Callvirt,getter) };
            DynamicMethod dm=new DynamicMethod("labels",typeof(void),Type.EmptyTypes);
            Label label=dm.GetILGenerator().DefineLabel();
            input[1].labels.Add(label);
            input[1].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            input[1].blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            List<CodeInstruction> output=new List<CodeInstruction>(CoopInteractionInputTranspiler(input));
            Check(output.Count==8 && output[1].opcode==OpCodes.Ldarg_0 && output[2].Calls(helper)
                && output[6].opcode==OpCodes.Ldarg_0 && output[7].Calls(helper),"only both native interact checks replaced");
            Check(output[4].Calls(getter),"shoot input unchanged");
            Check(output[1].labels.Count==1 && output[2].labels.Count==0
                && output[1].blocks[0].blockType==ExceptionBlockType.BeginExceptionBlock
                && output[2].blocks[0].blockType==ExceptionBlockType.EndExceptionBlock,"branch and exception boundaries preserved");
            Check(input[1].Calls(getter) && input[1].labels.Count==1 && input[1].blocks.Count==2,"original instructions untouched");
            bool threw=false;
            try { new List<CodeInstruction>(CoopInteractionInputTranspiler(new List<CodeInstruction>())); }
            catch(InvalidOperationException) { threw=true; }
            Check(threw,"native call site drift fails closed at installation");
            // Execute the transformed stack with an instance player in argument zero.
            DynamicMethod run=new DynamicMethod("press",typeof(bool),new [] {typeof(PlayerController),typeof(GungeonActions)});
            List<CodeInstruction> body=new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Ldfld,interact),new CodeInstruction(OpCodes.Callvirt,getter),
                new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Ldfld,interact),new CodeInstruction(OpCodes.Callvirt,getter),
                new CodeInstruction(OpCodes.Ret) };
            ILGenerator il=run.GetILGenerator();
            foreach(CodeInstruction op in CoopInteractionInputTranspiler(body))
            {
                if(op.operand is FieldInfo) il.Emit(op.opcode,(FieldInfo)op.operand);
                else if(op.operand is MethodInfo) il.Emit(op.opcode,(MethodInfo)op.operand);
                else il.Emit(op.opcode);
            }
            Func<PlayerController,GungeonActions,bool> invoke=(Func<PlayerController,GungeonActions,bool>)run.CreateDelegate(typeof(Func<PlayerController,GungeonActions,bool>));
            Reset(0); Check(!invoke(GameManager.Instance.PrimaryPlayer,BraveInput.instance.ActiveActions),"emitted native input suppresses rescue pickup");
            Instance=null; Check(invoke(GameManager.Instance.PrimaryPlayer,BraveInput.instance.ActiveActions),"emitted native input preserves ordinary pickup");
        }
        public static int Main()
        {
            try { TestInput(0); TestInput(1); TestIl(); Console.WriteLine("PASS "+checks+" checks"); return 0; }
            catch(Exception e) { Console.WriteLine("FAIL: "+e); return 1; }
        }
    }
}
