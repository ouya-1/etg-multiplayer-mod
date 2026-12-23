// Socket and Unity are not started. Project both ingress methods verbatim; the shape reader
// below invokes the independently built product assembly, never a guessed 0x79 validator.
private const byte MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope;
private const int WorldEnvelopeSize=WireProtocol.EnvelopeSize;
private int rangeDeliveries,rangeRejected;
private struct WireEnvelope {internal int InnerOffset,InnerLength;internal Guid WireSessionId;internal uint SessionEpoch,OriginBindingId;internal ushort Floor;}
private enum WorldEnvelopeStatus {Invalid,Complete,NeedsOwnedInner}
private static class ProductIngress {
    internal static readonly Assembly Assembly;
    static ProductIngress(){
        var game=Environment.GetEnvironmentVariable("ETGM_ASSOC_GAMEROOT");
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
            var n=new AssemblyName(e.Name).Name+".dll";
            foreach(var folder in new string[]{"EtG_Data/Managed","BepInEx/core"}){
                var file=System.IO.Path.Combine(game,folder,n);
                if(System.IO.File.Exists(file))return System.Reflection.Assembly.LoadFrom(file);
            }
            return null;
        };
        Assembly=System.Reflection.Assembly.LoadFrom(Environment.GetEnvironmentVariable("ETGM_ASSOC_PRODUCT"));
    }
    internal static MethodInfo Method(string type,string name){return Assembly.GetType("EtgMultiplayer."+type,true).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static);}
}
private static class WorldEnvelopeReceiver {
    internal static WorldEnvelopeStatus Read(byte[] data,int off,int n,object slices,out WireEnvelope env,out int count,bool assoc=false){
        object[] a={data,off,n,null,null,0,assoc};
        var result=(WorldEnvelopeStatus)Convert.ToInt32(ProductIngress.Method("WorldEnvelopeReceiver","Read").Invoke(null,a));count=(int)a[5];env=new WireEnvelope();
        if(result==WorldEnvelopeStatus.Complete){var p=a[4];var t=p.GetType();env.InnerOffset=(int)t.GetField("InnerOffset").GetValue(p);env.InnerLength=(int)t.GetField("InnerLength").GetValue(p);env.Floor=(ushort)t.GetField("Floor").GetValue(p);env.SessionEpoch=(uint)t.GetField("SessionEpoch").GetValue(p);env.WireSessionId=(Guid)t.GetField("WireSessionId").GetValue(p);env.OriginBindingId=(uint)t.GetField("OriginBindingId").GetValue(p);}
        return result;
    }
}
private static class StateFrameCoalesceWire {public const byte Message=0x2c; internal struct CoalescedSubPacket {}}
private StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch;
private static class PacketInput {internal static byte[] CopyOwned(byte[] a,int o,int n){var b=new byte[n];Array.Copy(a,o,b,0,n);return b;}}
private static bool IsCompletePacket(byte[] b){throw new Exception("unexpected bare/owned packet");}
private struct DelayPort {internal void BeginPacket(out double n){n=0;}}
private DelayPort pendingDatagramDelay; private double currentDatagramQueueDelay;
private void ProfileInvalidPacket(byte t){rangeRejected++;}
private enum ChannelId : byte {}
private struct TransportOpcodePolicy {internal ChannelId Channel;}
private static class EtgMultiplayerTransportPolicy {
 internal static bool TryGet(byte t,out TransportOpcodePolicy p){p=new TransportOpcodePolicy();object[] args={t,null};bool ok=(bool)ProductIngress.Method("EtgMultiplayerTransportPolicy","TryGet").Invoke(null,args);if(ok)p.Channel=(ChannelId)Convert.ToByte(args[1].GetType().GetField("Channel").GetValue(args[1]));return ok;}
 internal static ChannelId LiveChannelFor(byte t){throw new Exception("unregistered mesh opcode");}
}
private void NotePeerDatagramDecoded(Peer p,byte t,byte c){} private bool localSessionLeftNatively;private int nativeLeaveIgnoredPackets;
private void DeliverRange(byte type,byte opcode,byte[] bytes,PeerHandle from,WireEnvelope e,int count){
    if(type!=MsgWorldEnvelope||opcode!=MsgPlayerMesh||count!=0||e.WireSessionId!=fixtureAssocOwner.session||e.SessionEpoch!=fixtureAssocOwner.epoch||e.Floor!=fixtureAssocOwner.floor||e.OriginBindingId!=fixtureAssocOwner.binding)throw new Exception("unexpected decoded envelope metadata");
    var inner=PacketInput.CopyOwned(bytes,e.InnerOffset,e.InnerLength);
    if(IsClient){PlayerShotOwnerLease owner;if(!HandleTransportPlayerMesh(inner,out owner)||owner!=fixtureAssocOwner)throw new Exception("client transport rejected admitted mesh");}
    else RelayPlayerMeshPacket(inner,from,false);
    rangeDeliveries++;
}
private void RouteClientSession(byte t,byte op,byte[] bare,PeerHandle from,byte[] bytes,WireEnvelope e,byte[] owned,int n){DeliverRange(t,op,bytes,from,e,n);}
private void RouteHostSession(byte t,byte op,byte[] bare,PeerHandle from,byte[] bytes,int off,WireEnvelope e,byte[] owned,int n){DeliverRange(t,op,bytes,from,e,n);}
