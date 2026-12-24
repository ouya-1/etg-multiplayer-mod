private int envelopeDispatchDepth;
private struct ProtocolIngressPort
{
    internal ProtocolIngressPort(object owner) { }
}
private sealed class UnrelatedDelivery
{
    internal bool TryDeliverClientSlice(ProtocolIngressPort port, byte[] packet, int offset, int length,
        byte opcode, PeerHandle source, bool profileChild)
    {
        if (opcode == 0x79 || opcode == 0x48 || opcode == 0xB0)
            throw new System.InvalidOperationException("Use the real delivery probe for mesh, goop and laser packets");
        return false;
    }
}
private readonly UnrelatedDelivery ingressRoutes = new UnrelatedDelivery();
