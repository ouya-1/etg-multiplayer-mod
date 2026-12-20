#requires -Version 7.0
# Compile the real two hook stubs, the namespace core and both private adapters in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$shop = Get-Content -Raw -LiteralPath (Join-Path $src 'World/EtgMultiplayerShopStealable.cs')
$shopTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shop).GetRoot()
$shopCore = @($shopTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ShopStealableCore' })
$shopHooks = @($shopTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin 'HostShopStealableSyncPostfix','TryReplayShopStealableTrapPrefix' })
if ($shopCore.Count -ne 1 -or $shopHooks.Count -ne 2) { throw 'Expected the shop core and both production hooks' }
$shop = ($shopTree.Usings -join [char]10) + [char]10 + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($shopHooks -join [char]10) + '}' + $shopCore[0].ToString() + '}'
$environment = Get-Content -Raw -LiteralPath (Join-Path $src 'World/EtgMultiplayerEnvironment.cs')
$hooks = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs')
$trapHooks = Get-Content -Raw -LiteralPath (Join-Path $src 'World/EtgMultiplayerMasteryTrapAndReplayHooks.cs')

# Follow each real HarmonyMethod to its Patch role and the lookup supplying its original.
# Compare syntax without trivia; the original's local variable name is not a contract.
$hookRegistrations = foreach ($source in $hooks, $trapHooks) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ObjectCreationExpressionSyntax] -and $_.Type.ToString() -ceq 'HarmonyMethod' }
}
function Assert-ShopRegistration($name, $role, $expectedOriginal) {
    $sites = @($hookRegistrations | Where-Object {
        $_.ArgumentList.Arguments.Count -eq 2 -and $_.ArgumentList.Arguments[1].Expression.Token.ValueText -ceq $name
    })
    if ($sites.Count -ne 1) { throw "Harmony registration count for ${name}: $($sites.Count) (expected 1)" }
    $site = $sites[0]
    $roleArg = $site.Parent
    $call = $roleArg.Parent.Parent
    $install = $site.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } | Select-Object -First 1
    $ownerArg = @($install.ParameterList.Parameters | Where-Object { $_.Type.ToString() -ceq 'Type' })
    $harmonyArg = @($install.ParameterList.Parameters | Where-Object { $_.Type.ToString() -ceq 'Harmony' })
    if ($roleArg.NameColon.Name.Identifier.ValueText -cne $role -or $call.Expression.Name.Identifier.ValueText -cne 'Patch' -or
        $harmonyArg.Count -ne 1 -or $call.Expression.Expression.Identifier.ValueText -cne $harmonyArg[0].Identifier.ValueText -or
        $ownerArg.Count -ne 1 -or $site.ArgumentList.Arguments[0].Expression.Identifier.ValueText -cne $ownerArg[0].Identifier.ValueText) {
        throw "Incorrect Harmony role or receiver for $name"
    }
    $target = $call.ArgumentList.Arguments[0].Expression.Identifier.ValueText
    $decl = @($install.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq $target })
    $expected = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseExpression($expectedOriginal.Replace('HOOK_TYPE', $ownerArg[0].Identifier.ValueText))
    if ($decl.Count -ne 1 -or ![Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($decl[0].Initializer.Value, $expected)) {
        throw "Incorrect Harmony original for $name"
    }
}
Assert-ShopRegistration 'HostShopStealableSyncPostfix' 'postfix' 'AccessTools.Method(typeof(BaseShopController), "Update", Type.EmptyTypes)'
Assert-ShopRegistration 'TryReplayShopStealableTrapPrefix' 'prefix' 'AccessTools.Method(HOOK_TYPE, "TryReplayEnvironmentState", new Type[] { typeof(byte[]), typeof(Component), typeof(bool) })'
foreach ($hook in $shopHooks) {
    if ($hook.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $hook.Parent.Parent.Name.ToString() -cne 'EtgMultiplayer') {
        throw "Incorrect declaring type for $($hook.Identifier.ValueText)"
    }
}
$adapterParts = foreach ($pattern in @(
    '(?m)^        private const byte ShopStealableOnTrapAction = [^;]+;',
    '(?m)^        private const byte ShopStealableOffTrapAction = [^;]+;',
    '(?m)^        private readonly ShopStealableCore shopStealable = [^;]+;',
    '(?ms)^        private static int ShopStealableTrapId\(.*?^        \}',
    '(?ms)^        private static void PublishShopStealableUpdate\(.*?^        \}',
    '(?ms)^        private static bool ReplayShopStealableTrap\(.*?^        \}'
)) {
    $matchesForPart = [regex]::Matches($hooks, $pattern)
    if ($matchesForPart.Count -ne 1) { throw "Expected exactly one production member matching $pattern" }
    $matchesForPart[0].Value
}
$adapters = $adapterParts -join [Environment]::NewLine
$constants = [regex]::Matches($environment, '(?m)^        private const (?:byte|int) (?:EnvironmentTrap|EnvironmentTriggered|EnvironmentPacketSize|EnvironmentFlipDirectionOffset) = [^;]+;')
if ($constants.Count -ne 4) { throw 'Missing production environment constants' }
$fields = ($constants | ForEach-Object Value) -join [Environment]::NewLine
$code = @"
$shop
$([IO.File]::ReadAllText((Join-Path $src 'Networking/EnvironmentWire.cs')))
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    }
}
namespace EtgMultiplayer {
        public class Scene {
            public bool valid=true;
            public bool IsValid(){return valid;}
        }
        public class Obj {public Scene scene=new Scene();}
        public class Transform {public Vector2 position;}
        public class BaseShopController {
            public Obj gameObject=new Obj();
            public Transform transform=new Transform();
            public int id,calls;
            public string source;
            public bool IsCapableOfBeingStolenFrom;
            public void SetCapableOfBeingStolenFrom(bool value,string reason){
                IsCapableOfBeingStolenFrom=value;source=reason;calls++;
            }
        }
        static class StaticReferenceManager {
            public static List<BaseShopController> AllShops;
        }
    public partial class EtgMultiplayerPlugin {
$fields
$adapters
        sealed class EnvironmentState {
            public int id;
            public byte kind,switchDirection;
            public Vector2 position;
            public uint revision;
        }
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting=true, sessionStarted=true;
        int hostFloorCounter=1, publishes;
        byte lastStatus,lastAction;
        sealed class EnvironmentStore {
            internal readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        }
        readonly EnvironmentStore environmentState = new EnvironmentStore();
        static int EnvironmentId(byte type,BaseShopController shop){return shop.id;}
        static bool IsFinite(float v){return !float.IsInfinity(v)&&!float.IsNaN(v);}
        void PublishEnvironmentState(EnvironmentState state,byte status,byte action){publishes++;lastStatus=status;lastAction=action;}
        static BaseShopController Add(int id,float x,float y){
            BaseShopController shop=new BaseShopController{id=id};
            shop.transform.position=new Vector2(x,y);
            StaticReferenceManager.AllShops.Add(shop);
            return shop;
        }
        static byte[] Packet(int id,float x,float y,byte action){
            byte[] p=new byte[EnvironmentPacketSize];
            BitConverter.GetBytes(id).CopyTo(p,8);
            BitConverter.GetBytes(x).CopyTo(p,16);
            BitConverter.GetBytes(y).CopyTo(p,20);
            p[25]=EnvironmentTrap;
            p[EnvironmentFlipDirectionOffset]=action;
            return p;
        }
        static int checks;
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        public static void RunShopStealableTests(){
            // Harmony uses method identity and parameter names; inspect those, not the implementation's fields.
            var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.DeclaredOnly;
            var post=typeof(EtgMultiplayerPlugin).GetMethod("HostShopStealableSyncPostfix",flags);
            var pre=typeof(EtgMultiplayerPlugin).GetMethod("TryReplayShopStealableTrapPrefix",flags);
            Check(post!=null&&post.ReturnType==typeof(void)&&post.GetParameters().Length==1
                &&post.GetParameters()[0].ParameterType==typeof(BaseShopController)&&post.GetParameters()[0].Name=="__instance","host Harmony ABI");
            Check(pre!=null&&pre.ReturnType==typeof(bool)&&pre.GetParameters().Length==3,"replay Harmony ABI");
            var args=pre.GetParameters();
            Check(args[0].ParameterType==typeof(EtgMultiplayerPlugin)&&args[0].Name=="__instance"
                &&args[1].ParameterType==typeof(byte[])&&args[1].Name=="packet"
                &&args[2].ParameterType==typeof(bool).MakeByRefType()&&!args[2].IsOut&&!args[2].IsIn&&args[2].Name=="__result","replay Harmony parameters");
            var host=Instance=new EtgMultiplayerPlugin();
            StaticReferenceManager.AllShops=new List<BaseShopController>();
            var shop=Add(7,3,4);
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==0,"initial false is silent");
            shop.IsCapableOfBeingStolenFrom=true;
            HostShopStealableSyncPostfix(shop);
            var state=host.environmentState.environmentStates[7];
            Check(host.publishes==1&&state.id==7&&state.kind==EnvironmentTrap&&state.position.x==3&&state.position.y==4
                &&state.switchDirection==0xB5&&state.revision==1&&host.lastStatus==EnvironmentTriggered&&host.lastAction==0xB5,
                "on published with exact payload");
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==1&&state.revision==1,"repeat suppressed");
            shop.IsCapableOfBeingStolenFrom=false;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==2&&state.switchDirection==0xB4&&state.revision==2&&host.lastAction==0xB4,"off transition");
            shop.IsCapableOfBeingStolenFrom=true;HostShopStealableSyncPostfix(shop);
            host.hostFloorCounter++;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==4&&state.revision==4&&state.switchDirection==0xB5&&host.lastAction==0xB5,"first on in a new floor republishes");
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==4&&state.revision==4,"same state on the new floor is published only once");
            state.revision=uint.MaxValue;shop.IsCapableOfBeingStolenFrom=false;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==5&&state.revision==1,"revision skips zero");
            var zero=Add(0,5,5);zero.IsCapableOfBeingStolenFrom=true;
            HostShopStealableSyncPostfix(zero);
            Check(host.publishes==5,"nonpositive environment ID is ignored");

            shop.IsCapableOfBeingStolenFrom=true;HostShopStealableSyncPostfix(shop);
            var second=Instance=new EtgMultiplayerPlugin{hostFloorCounter=2};
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==6&&second.publishes==1,"same floor and ID are independent across plugin instances");
            Instance=host;host.hostFloorCounter=3;HostShopStealableSyncPostfix(zero);
            host.hostFloorCounter=2;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==7&&second.publishes==1,"floor is reset even before an invalid ID");
            host.hosting=false;host.hostFloorCounter=3;HostShopStealableSyncPostfix(shop);
            host.hosting=true;host.hostFloorCounter=2;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==7,"inactive host cannot reset the floor cache");

            var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
            StaticReferenceManager.AllShops.Clear();
            var far=Add(10,50,50);var near=Add(11,0,0);
            bool ok=false;
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(10,0,0,0xB5),ref ok)&&ok&&far.calls==1&&near.calls==0
                &&far.IsCapableOfBeingStolenFrom&&far.source=="HostShopStealSync","exact ID beats position");
            Check(client.shopStealable.FindShopByTrapIdOrPosition(StaticReferenceManager.AllShops,10,new Vector2(float.NaN,0))==far,"nonfinite coordinate does not block exact ID");
            StaticReferenceManager.AllShops.Clear();
            var first=Add(20,2,0);var last=Add(21,-2,0);
            var invalid=Add(22,0,0);invalid.gameObject.scene.valid=false;
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(99,0,0,0xB4),ref ok)&&ok
                &&first.calls==0&&last.calls==1&&invalid.calls==0&&!last.IsCapableOfBeingStolenFrom,"inclusive distance, last tie and invalid scene");
            byte[] missing=Packet(30,100,100,0xB5);
            Check(!TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&!ok,"unavailable target defers");
            var spawned=Add(30,100,100);
            Check(!TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&ok&&spawned.calls==1,"the same packet replays after target appears");
            ok=false;
            Check(TryReplayShopStealableTrapPrefix(client,Packet(30,100,100,0xBA),ref ok)&&!ok&&spawned.calls==1,"unrelated action falls through");
            Check(TryReplayShopStealableTrapPrefix(host,missing,ref ok)&&!ok&&spawned.calls==1,"wrong role falls through");
            ok=true;
            Check(TryReplayShopStealableTrapPrefix(null,missing,ref ok)&&ok,"null owner preserves result");
            Check(TryReplayShopStealableTrapPrefix(client,null,ref ok)&&ok,"null packet preserves result");
            Check(TryReplayShopStealableTrapPrefix(client,new byte[EnvironmentPacketSize-1],ref ok)&&ok,"short packet falls through");
            var wrongKind=Packet(30,100,100,0xB5);wrongKind[25]=(byte)(EnvironmentTrap+1);
            Check(TryReplayShopStealableTrapPrefix(client,wrongKind,ref ok)&&ok&&spawned.calls==1,"wrong kind falls through");
            client.sessionStarted=false;
            Check(TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&ok&&spawned.calls==1,"inactive session falls through");
            client.sessionStarted=true;StaticReferenceManager.AllShops=null;
            Check(!TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&!ok,"null shop list defers");
            StaticReferenceManager.AllShops=new List<BaseShopController>{null};
            var outside=Add(41,2.01f,0);
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(42,0,0,0xB5),ref ok)&&!ok&&outside.calls==0,"outside two-unit radius");
            var close=Add(42,0,0);var exact=Add(43,90,90);
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(43,0,0,0xB5),ref ok)&&ok&&close.calls==0&&exact.calls==1,"late exact ID beats earlier fallback");
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(99,float.PositiveInfinity,0,0xB5),ref ok)&&!ok&&close.calls==0,"infinite position never falls back");
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(43,0,float.NaN,0xB5),ref ok)&&ok&&exact.calls==2,"repeat playback still reaches setter on exact ID");
            Console.WriteLine("PASS Stage 4.3: {0} checks",checks);
        }
    }
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object FullName -eq 'EtgMultiplayer.EtgMultiplayerPlugin'
$type::RunShopStealableTests()
