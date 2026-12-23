using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal static class AuthoredAudioDeliveryWire
    {
        internal const int SackSize = 40;
        private const byte OpenSack = 1; // Open byte 9, bit 0; all other reserved bits stay zero.
        internal const byte Message = 0xBF, AckMessage = 0xC0;
        internal const byte Open = 0, Event = 1, Ack = 2, Position = 3, End = 4, Switch = 5;
        internal const int ProjectileTailSize = 14;
        internal const byte ProjectileSite = 7, StartPlay = 1, StopLoop = 2, DestroyPlay = 3;
        internal const int HeaderSize = 32, EventHeaderSize = 80, StringLimit = 256;
        private static readonly Encoding Text = new UnicodeEncoding(false, false, true);

        internal struct Frame
        {
            internal byte Kind, Site, OwnerSlot;
            internal bool SackOffered, Cumulative;
            internal ulong Sack;
            internal ulong Stream, Sequence, CaptureSequence, OwnerLease, EmitterLease;
            internal ushort OwnerId;
            internal uint ShotWireId, BorrowGen, SourcePostSeq;
            internal byte EventKind;
            internal uint CreatedMs;
            internal float X, Y, Z;
            internal string Guid, Name;
        }

        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        internal static bool IsDelivery(byte kind) { return kind == Event || kind == Position || kind == End || kind == Switch; }
        private static bool ValidText(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > StringLimit || value.IndexOf('\0') >= 0) return false;
            try { return Text.GetByteCount(value) == value.Length * 2; }
            catch (EncoderFallbackException) { return false; }
        }
        // Site 5/6 frames are owned by a gun tenure. Their Guid is the identity string
        // "s<slot>:g<gunId>:t<tenureToken>" and the same slot/gunId must be repeated in the
        // header bytes; a legacy enemy frame with only Site rewritten therefore stays invalid.
        private static char CodeUnit(string text, byte[] packet, int start, int index)
        {
            if (text != null) return text[index];
            int at = start + index * 2;
            return (char)(packet[at] | (packet[at + 1] << 8));
        }
        private static bool ReadDigits(string text, byte[] packet, int start, int length, ref int index,
            int limit, out ulong value)
        {
            value = 0;
            int first = index;
            for (; index < length; index++)
            {
                int digit = CodeUnit(text, packet, start, index) - '0';
                if (digit < 0 || digit > 9) break;
                if (index - first == limit) return false;
                value = value * 10 + (uint)digit;
            }
            return index != first;
        }
        private static bool ValidGunIdentity(Frame f, string text, byte[] packet, int start, int length)
        {
            if (length < 8 || CodeUnit(text, packet, start, 0) != 's') return false;
            int index = 1;
            ulong number;
            if (!ReadDigits(text, packet, start, length, ref index, 2, out number) || number != f.OwnerSlot
                || index + 2 > length || CodeUnit(text, packet, start, index) != ':'
                || CodeUnit(text, packet, start, index + 1) != 'g') return false;
            index += 2;
            if (!ReadDigits(text, packet, start, length, ref index, 5, out number) || number != f.OwnerId
                || index + 2 > length || CodeUnit(text, packet, start, index) != ':'
                || CodeUnit(text, packet, start, index + 1) != 't') return false;
            index += 2;
            return ReadDigits(text, packet, start, length, ref index, 19, out number) && index == length;
        }
        private static bool ValidWireText(byte[] packet, int start, int length)
        {
            for (int index = 0; index < length; index++)
            {
                char value = CodeUnit(null, packet, start, index);
                if (value == '\0' || char.IsLowSurrogate(value)) return false;
                if (char.IsHighSurrogate(value)
                    && (++index == length || !char.IsLowSurrogate(CodeUnit(null, packet, start, index)))) return false;
            }
            return true;
        }
        private static bool ProjectileText(string text, byte[] packet, int start, int length, string expected, bool prefix)
        {
            if (prefix ? length <= expected.Length : length != expected.Length) return false;
            for (int i=0;i<expected.Length;i++) if (CodeUnit(text,packet,start,i)!=expected[i]) return false;
            return true;
        }
        private static bool ProjectileSemantics(Frame f, string name, string guid, byte[] packet, int ns, int nl, int gs, int gl)
        {
            bool plain=ProjectileText(guid,packet,gs,gl,"projectile",false);
            if (f.Kind==End) return plain && f.EventKind==StopLoop && ProjectileText(name,packet,ns,nl,"End",false);
            if (f.EventKind==StopLoop) return plain && ProjectileText(name,packet,ns,nl,"Stop_",true);
            return (plain || (f.EventKind==StartPlay && ProjectileText(guid,packet,gs,gl,"Stop_",true)))
                && ProjectileText(name,packet,ns,nl,"Play_",true) && ProjectileName(name,packet,ns,nl);
        }
        internal static bool MatchesProjectileOrigin(Frame f, int slot, uint binding)
        {
            return f.Site==ProjectileSite && binding!=0 && f.OwnerSlot==slot && f.OwnerLease==binding;
        }
        private static bool ProjectileName(string text, byte[] packet, int start, int length)
        {
            // 0xC9 exclusively owns the existing player-impact name family.
            const string prefix = "Play_WPN_", suffix = "_impact_01";
            if (length < prefix.Length + suffix.Length) return true;
            for (int i = 0; i < prefix.Length; i++)
                if (CodeUnit(text, packet, start, i) != prefix[i]) return true;
            for (int i = 0; i < suffix.Length; i++)
                if (CodeUnit(text, packet, start, length - suffix.Length + i) != suffix[i]) return true;
            int count = length - prefix.Length - suffix.Length;
            if (count < 1 || count > 48) return true;
            for (int j = prefix.Length; j < prefix.Length + count; j++) {
                char c = CodeUnit(text, packet, start, j);
                if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')) return true;
            }
            return false;
        }
        internal static bool IsProjectileEnd(byte[] packet, byte revision)
        {
            Frame f;
            return packet != null && packet.Length >= EventHeaderSize + ProjectileTailSize
                && packet[4] == AckMessage && TryInspect(packet, revision, out f)
                && f.Site == ProjectileSite && f.Kind == End && f.EventKind == StopLoop;
        }
        internal static bool IsStorageAck(byte[] packet, byte revision)
        {
            Frame f;
            return packet != null && (packet.Length == HeaderSize || packet.Length == SackSize)
                && packet[4] == AckMessage && TryRead(packet,0,packet.Length,revision,false,true,out f)
                && f.Kind == Ack;
        }
        private static bool ValidEventFields(Frame f)
        {
            if (f.Site == ProjectileSite)
                return (f.Kind == Event || f.Kind == End) && f.OwnerSlot <= 3 && f.OwnerLease != 0 && f.OwnerLease <= uint.MaxValue && f.ShotWireId != 0
                    && (f.Kind != End || f.EventKind == StopLoop)
                    && f.BorrowGen != 0 && f.SourcePostSeq != 0 && f.EventKind >= StartPlay && f.EventKind <= DestroyPlay
                    && Finite(f.X) && Finite(f.Y) && Finite(f.Z);
            return f.CaptureSequence != 0 && f.OwnerLease != 0 && f.EmitterLease != 0
                && f.Site >= 1 && f.Site <= 6 && (f.Site <= 4 ? f.OwnerSlot == 0 : f.OwnerSlot <= 3)
                && Finite(f.X) && Finite(f.Y) && Finite(f.Z);
        }
        internal static bool ValidEvent(Frame f)
        {
            return ValidEventFields(f) && ValidText(f.Guid) && ValidText(f.Name)
                && (f.Site == ProjectileSite ? ProjectileSemantics(f, f.Name, f.Guid, null, 0, f.Name.Length, 0, f.Guid.Length)
                    : (f.Site <= 4 || ValidGunIdentity(f, f.Guid, null, 0, f.Guid.Length)));
        }
        // Only stream/sequence belong to the destination. Projectile identity, name,
        // emitter and source sequence are forwarded unchanged, never re-namespaced.
        internal static byte[] RelayProjectile(Frame f, int authenticatedSlot, int destinationSlot,
            ulong stream, ulong deliverySequence, byte revision)
        {
            if (f.Site != ProjectileSite || authenticatedSlot < 1 || authenticatedSlot > 3
                || f.OwnerSlot != authenticatedSlot || destinationSlot < 1 || destinationSlot > 3
                || destinationSlot == authenticatedSlot) return null;
            f.Stream = stream; f.Sequence = deliverySequence;
            return Encode(f, revision);
        }
        internal static byte[] Encode(Frame f, byte revision)
        {
            if (f.Stream == 0 || f.Kind > Switch || f.Sequence == ulong.MaxValue
                || (f.Kind == Open && f.Sequence != 0) || (f.SackOffered && f.Kind != Open)
                || (IsDelivery(f.Kind) && (f.Sequence == 0 || !ValidEvent(f)))) return null;
            if (f.Cumulative && (f.Kind != Ack || !ValidMask(f.Sequence, f.Sack))) return null;
            byte[] packet = new byte[IsDelivery(f.Kind) ? EventHeaderSize + (f.Guid.Length + f.Name.Length) * 2
                + (f.Site == ProjectileSite ? ProjectileTailSize : 0)
                : f.Cumulative ? SackSize : HeaderSize];
            WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = f.Kind == Ack || (f.Site == ProjectileSite && f.Kind == End) ? AckMessage : Message;
            packet[7] = revision;
            packet[8] = f.Kind;
            if (f.SackOffered) packet[9] = OpenSack;
            WriteUInt64(packet, 16, f.Stream);
            WriteUInt64(packet, 24, f.Sequence);
            if (f.Cumulative) WriteUInt64(packet, HeaderSize, f.Sack);
            if (!IsDelivery(f.Kind)) return packet;
            WriteUInt64(packet, 32, f.CaptureSequence);
            WriteUInt64(packet, 40, f.OwnerLease);
            WriteUInt64(packet, 48, f.EmitterLease);
            packet[56] = (byte)f.OwnerId;
            packet[57] = (byte)(f.OwnerId >> 8);
            packet[58] = f.Site;
            // Site 5/6 carry the source machine's local slot here; Site 1..4 must leave it zero.
            packet[59] = f.OwnerSlot;
            WriteUInt32(packet, 60, f.CreatedMs);
            WriteUInt32(packet, 64, (uint)(f.Guid.Length | (f.Name.Length << 16)));
            WriteSingle(packet, 68, f.X);
            WriteSingle(packet, 72, f.Y);
            WriteSingle(packet, 76, f.Z);
            Text.GetBytes(f.Guid, 0, f.Guid.Length, packet, EventHeaderSize);
            Text.GetBytes(f.Name, 0, f.Name.Length, packet, EventHeaderSize + f.Guid.Length * 2);
            if (f.Site == ProjectileSite)
            {
                int t = packet.Length - ProjectileTailSize;
                packet[t] = f.OwnerSlot;
                WriteUInt32(packet, t + 1, f.ShotWireId);
                WriteUInt32(packet, t + 5, f.BorrowGen);
                WriteUInt32(packet, t + 9, f.SourcePostSeq);
                packet[t + 13] = f.EventKind;
            }
            return packet;
        }
        private static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }
        private static void WriteUInt64(byte[] packet, int offset, ulong value)
        {
            WriteUInt32(packet, offset, (uint)value);
            WriteUInt32(packet, offset + 4, (uint)(value >> 32));
        }
        // Match BitConverter's native byte order. Encode owns the entire 80-byte event header.
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBytes
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void WriteSingle(byte[] packet, int offset, float value)
        {
            FloatBytes bytes = new FloatBytes { Value = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        internal static bool TryRead(byte[] packet, byte revision, out Frame f)
        {
            return TryRead(packet, revision, false, out f);
        }
        internal static bool TryRead(byte[] packet, byte revision, bool cumulative, out Frame f)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, revision, true, cumulative, out f);
        }
        internal static bool TryInspect(byte[] packet, byte revision, out Frame f)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, revision, false, false, out f);
        }

        private static bool ValidMask(ulong watermark, ulong mask)
        {
            ulong remaining = ulong.MaxValue - 1 - watermark;
            return remaining >= 64 || (mask >> (int)remaining) == 0;
        }
        private static bool TryRead(byte[] packet, int offset, int length, byte revision, bool materialize, bool cumulative, out Frame f)
        {
            f = default(Frame);
            if (packet == null || offset < 0 || length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || offset > packet.Length - length
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 7] != revision
                || packet[offset + 5] != 0 || packet[offset + 6] != 0) return false;
            f.Kind = packet[offset + 8];
            f.SackOffered = f.Kind == Open && packet[offset + 9] == OpenSack;
            if (!f.SackOffered && packet[offset + 9] != 0) return false;
            for (int index = 10; index < 16; index++) if (packet[offset + index] != 0) return false;
            f.Stream = BitConverter.ToUInt64(packet, offset + 16);
            f.Sequence = BitConverter.ToUInt64(packet, offset + 24);
            bool projectileEnd = length >= EventHeaderSize + ProjectileTailSize
                && f.Kind == End && packet[offset + 58] == ProjectileSite;
            if (f.Stream == 0 || f.Sequence == ulong.MaxValue || f.Kind > Switch
                || packet[offset + 4] != (f.Kind == Ack || projectileEnd ? AckMessage : Message)) return false;
            if (f.Kind == Ack && cumulative && length == SackSize)
            {
                f.Cumulative = true;
                f.Sack = BitConverter.ToUInt64(packet, offset + HeaderSize);
                return ValidMask(f.Sequence, f.Sack);
            }
            if (!IsDelivery(f.Kind))
                return length == HeaderSize && (f.Kind != Open || f.Sequence == 0);
            if (f.Sequence == 0 || length < EventHeaderSize) return false;
            int guidLength = BitConverter.ToUInt16(packet, offset + 64), nameLength = BitConverter.ToUInt16(packet, offset + 66);
            if (guidLength < 1 || nameLength < 1 || guidLength > StringLimit || nameLength > StringLimit
                || length != EventHeaderSize + (guidLength + nameLength) * 2
                    + (packet[offset + 58] == ProjectileSite ? ProjectileTailSize : 0)) return false;
            f.CaptureSequence = BitConverter.ToUInt64(packet, offset + 32);
            f.OwnerLease = BitConverter.ToUInt64(packet, offset + 40);
            f.EmitterLease = BitConverter.ToUInt64(packet, offset + 48);
            f.OwnerId = BitConverter.ToUInt16(packet, offset + 56);
            f.Site = packet[offset + 58];
            f.OwnerSlot = packet[offset + 59];
            if (f.Site == ProjectileSite)
            {
                int t = offset + length - ProjectileTailSize;
                if (f.OwnerSlot != packet[t]) return false;
                f.ShotWireId = BitConverter.ToUInt32(packet, t + 1);
                f.BorrowGen = BitConverter.ToUInt32(packet, t + 5);
                f.SourcePostSeq = BitConverter.ToUInt32(packet, t + 9);
                f.EventKind = packet[t + 13];
            }
            f.CreatedMs = BitConverter.ToUInt32(packet, offset + 60);
            f.X = BitConverter.ToSingle(packet, offset + 68);
            f.Y = BitConverter.ToSingle(packet, offset + 72);
            f.Z = BitConverter.ToSingle(packet, offset + 76);
            int guidStart = offset + EventHeaderSize, nameStart = guidStart + guidLength * 2;
            if (!ValidEventFields(f) || !ValidWireText(packet, nameStart, nameLength)
                || (f.Site == ProjectileSite && !ProjectileSemantics(f,null,null,packet,nameStart,nameLength,guidStart,guidLength))
                || !(f.Site <= 4 || f.Site == ProjectileSite ? ValidWireText(packet, guidStart, guidLength)
                    : ValidGunIdentity(f, null, packet, guidStart, guidLength))) return false;
            if (materialize)
            {
                f.Guid = Text.GetString(packet, guidStart, guidLength * 2);
                f.Name = Text.GetString(packet, nameStart, nameLength * 2);
            }
            return true;
        }
        internal static bool Validate(byte[] packet, byte revision)
        { return Validate(packet, 0, packet == null ? 0 : packet.Length, revision); }
        internal static bool Validate(byte[] packet, int offset, int length, byte revision)
        {
            // Envelope validation is structural. Only the stream sender can authorize a 40 B ACK.
            Frame ignored;
            return TryRead(packet, offset, length, revision, false, true, out ignored);
        }
        internal static bool Equal(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    internal sealed class Site7AudioTrace
    {
        internal enum Stage {Captured,Dequeued,Sent,Acked,Accepted,Played,Invalid,Origin,NoAudience,TargetChanged,Expired,Full,Storage,Playback,Last}
        // Allocated only while a diagnostic consumer owns a case. Never a delivery queue.
        private string[] rows;
        private Func<string> context;
        private int used, dropped;
        internal bool Detailed {get{return rows!=null;}}
        internal void BeginDetails(Func<string> getContext) {context=getContext;rows=new string[2048];used=dropped=0;}
        internal string[] EndDetails() {
            if(rows==null)return new string[0];
            string[] result=new string[used+1];Array.Copy(rows,result,used);result[used]="overflow="+dropped;
            rows=null;context=null;return result;
        }
        internal static string EventLabel(AuthoredAudioDeliveryWire.Frame f) {
            if(f.Kind==AuthoredAudioDeliveryWire.End)return "End";
            return f.EventKind==AuthoredAudioDeliveryWire.StartPlay?"StartPlay":
                f.EventKind==AuthoredAudioDeliveryWire.DestroyPlay?"DestroyPlay":f.EventKind==AuthoredAudioDeliveryWire.StopLoop?"StopLoop":"Unclassified";
        }
        internal void Detail(bool down,AuthoredAudioDeliveryWire.Frame f,string stage,uint playing=0,ulong start=0,string why=null) {
            if(rows==null)return;
            if(used==rows.Length){if(dropped<int.MaxValue)dropped++;return;}
            try {string row=(context==null?"":context())+" dir="+(down?(f.OwnerSlot==0?"H2C":"relay"):"C2H")+
                " slot="+f.OwnerSlot+" binding="+f.OwnerLease+" shot="+f.ShotWireId+" borrow="+f.BorrowGen+" postSeq="+f.SourcePostSeq+
                " stream:seq="+f.Stream+":"+f.Sequence+" kind="+EventLabel(f)+" eventKind="+f.EventKind+" stage="+stage+
                " playingId="+playing+" startSeq="+start+" reason="+why+" name="+f.Name;rows[used++]=row;}
            catch(Exception){dropped++;}
        }
        private struct Sample {internal long count; internal byte slot; internal uint shot,gen,seq; internal ulong binding,stream,delivery;}
        private readonly Sample[,] samples=new Sample[4,(int)Stage.Last];
        internal void Record(bool down,AuthoredAudioDeliveryWire.Frame f,Stage stage)
        {
            if(Detailed)Detail(down,f,stage.ToString());
            int d=down?(f.OwnerSlot==0?0:f.OwnerSlot==255?3:2):1,k=(int)stage;
            samples[d,k].count++;samples[d,k].slot=f.OwnerSlot;samples[d,k].shot=f.ShotWireId;
            samples[d,k].gen=f.BorrowGen;samples[d,k].seq=f.SourcePostSeq;samples[d,k].binding=f.OwnerLease;
            samples[d,k].stream=f.Stream;samples[d,k].delivery=f.Sequence;
        }
        internal void RecordPacket(bool down,byte[] packet,byte revision,Stage stage) {
            AuthoredAudioDeliveryWire.Frame f;
            if(!(Detailed?AuthoredAudioDeliveryWire.TryRead(packet,revision,out f):AuthoredAudioDeliveryWire.TryInspect(packet,revision,out f))) {f=default(AuthoredAudioDeliveryWire.Frame);f.OwnerSlot=255;}
            Record(down,f,stage);
        }
        internal long Count(int direction,Stage stage) {return samples[direction,(int)stage].count;}
        internal long Rejected(int direction)
        {
            long n=0;for(int k=(int)Stage.Invalid;k<(int)Stage.Last;k++) n+=samples[direction,k].count;
            return n;
        }
        internal string Summary()
        {
            var s=new StringBuilder();
            for(int d=0;d<4;d++) {long n=Rejected(d);if(n!=0)s.Append(' ').Append(d==0?"H2C":d==1?"C2H":d==2?"relay":"downUnknown").Append(".Rejected=").Append(n);}
            for(int d=0;d<4;d++) for(int k=0;k<(int)Stage.Last;k++) {
                Sample r=samples[d,k];if(r.count==0) continue;
                s.Append(' ').Append(d==0?"H2C":d==1?"C2H":d==2?"relay":"downUnknown").Append('.').Append((Stage)k).Append('=').Append(r.count)
                    .Append('@').Append(r.slot).Append(':').Append(r.binding).Append(':').Append(r.shot).Append(':').Append(r.gen)
                    .Append(':').Append(r.seq).Append('/').Append(r.stream).Append(':').Append(r.delivery);
            }
            return s.ToString();
        }
    }

    // ACKs certify bounded receiver storage, never Wwise execution.
    internal sealed class AuthoredAudioDeliverySender
    {
        internal const int Capacity = 64;
        internal const float RetrySeconds = 0.25f;
        private sealed class Pending
        {
            internal byte[] Packet;
            internal bool Attempted, Sent, AckDuringSend, Projectile, Site7;
            internal byte Attempts;
            internal float LastAttempt;
        }
        private readonly SortedDictionary<ulong, Pending> pending = new SortedDictionary<ulong, Pending>();
        private readonly Pending open;
        internal Site7AudioTrace Site7;
        private readonly bool sackEnabled, guardProjectiles;
        private Pending sending;
        private ulong nextSequence = 1;
        private bool opened;
        internal readonly ulong Stream;
        internal readonly byte Revision;
        public int Count { get { return pending.Count; } }
        internal bool CanEnqueue
        {
            get
            {
                if (pending.Count >= Capacity || nextSequence == ulong.MaxValue) return false;
                // Live emitters poll every tick. Avoid the tree enumerator's stack on an empty outbox.
                if (pending.Count == 0) return true;
                // Keep every possible retry inside the receiver's retired identity window.
                foreach (ulong first in pending.Keys) return nextSequence - first < (ulong)Capacity;
                return true;
            }
        }
        internal ulong NextSequence { get { return nextSequence; } }

        internal AuthoredAudioDeliverySender(ulong stream, byte revision, bool sackEnabled = false, bool guardProjectiles = false)
        {
            this.guardProjectiles = guardProjectiles;
            if (stream == 0) throw new ArgumentOutOfRangeException("stream");
            Stream = stream; Revision = revision;
            this.sackEnabled = sackEnabled;
            open = new Pending { Packet = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Open, Stream = stream, SackOffered = sackEnabled }, revision) };
        }
        internal bool Enqueue(byte[] packet)
        {
            return EnqueueOwned(packet == null ? null : (byte[])packet.Clone());
        }
        internal bool EnqueueOwned(byte[] packet)
        {
            AuthoredAudioDeliveryWire.Frame f;
            if (!CanEnqueue || !AuthoredAudioDeliveryWire.TryInspect(packet, Revision, out f)
                || !AuthoredAudioDeliveryWire.IsDelivery(f.Kind) || f.Stream != Stream || f.Sequence != nextSequence) return false;
            bool site7=f.Site==AuthoredAudioDeliveryWire.ProjectileSite;
            pending.Add(nextSequence++, new Pending { Packet = packet, Projectile = guardProjectiles && site7, Site7=site7 });
            if(site7 && Site7!=null) {if(Site7.Detailed) Site7.RecordPacket(guardProjectiles,packet,Revision,Site7AudioTrace.Stage.Dequeued); else Site7.Record(guardProjectiles,f,Site7AudioTrace.Stage.Dequeued);}
            return true;
        }
        internal bool TrySend(float now, out ulong sequence, out byte[] packet)
        {
            if (!TryBorrowSend(now, out sequence, out packet)) return false;
            packet = (byte[])packet.Clone();
            return true;
        }
        internal bool TryBorrowSend(float now, out ulong sequence, out byte[] packet)
        {
            sequence = 0; packet = null;
            if (sending != null || !AuthoredAudioDeliveryWire.Finite(now)) return false;
            if (!opened)
            {
                if (!Due(open, now)) return false;
                packet = open.Packet;
                return true;
            }
            if (pending.Count == 0) return false;
            bool first = true;
            foreach (KeyValuePair<ulong, Pending> pair in pending)
            {
                // A Site7 downlink is an ordered fence: later frames stay unsent until its storage ACK.
                if (pair.Value.Projectile && !first) break;
                if (Due(pair.Value, now))
                {
                    sequence = pair.Key; packet = pair.Value.Packet; return true;
                }
                if (pair.Value.Projectile) break;
                first = false;
            }
            return false;
        }
        internal bool TryBeginSend(float now, out ulong sequence, out byte[] packet)
        {
            if (!TryBorrowSend(now, out sequence, out packet)) return false;
            sending = sequence == 0 ? open : pending[sequence];
            return true;
        }
        private static bool Due(Pending p, float now)
        { return !p.Attempted || now < p.LastAttempt || now - p.LastAttempt >= RetrySeconds; }
        internal void Sent(ulong sequence, float now, bool acceptedByTransport)
        {
            Pending p;
            if (sequence == 0) { if (opened) return; p = open; }
            else if (!pending.TryGetValue(sequence, out p)) return;
            if (object.ReferenceEquals(sending, p)) sending = null;
            if (p.Attempts != byte.MaxValue) p.Attempts++;
            p.Attempted = true; p.LastAttempt = now;
            p.Sent |= acceptedByTransport;
            if(p.Site7 && Site7!=null && acceptedByTransport) Site7.RecordPacket(guardProjectiles,p.Packet,Revision,Site7AudioTrace.Stage.Sent);
            if (p.AckDuringSend)
            {
                p.AckDuringSend = false;
                if (p.Sent) Acknowledge(Stream, sequence);
            }
        }
        internal bool StalledProjectile(out AuthoredAudioDeliveryWire.Frame frame)
        {
            frame = new AuthoredAudioDeliveryWire.Frame();
            if (!guardProjectiles || sending != null || pending.Count == 0) return false;
            foreach (Pending p in pending.Values)
                return p.Projectile && p.Attempts >= 3 && AuthoredAudioDeliveryWire.TryInspect(p.Packet, Revision, out frame);
            return false;
        }
        internal AuthoredAudioDeliverySender ReopenAfterDeparture(ulong stream)
        {
            AuthoredAudioDeliveryWire.Frame stale;
            if (stream <= Stream || !StalledProjectile(out stale)) return null;
            var fresh = new AuthoredAudioDeliverySender(stream, Revision, sackEnabled, true);
            foreach (var pair in pending) {
                if (pair.Key == stale.Sequence) continue;
                AuthoredAudioDeliveryWire.Frame f;
                if (pair.Value.Attempted || !AuthoredAudioDeliveryWire.TryRead(pair.Value.Packet, Revision, out f)) return null;
                f.Stream = stream; f.Sequence = fresh.NextSequence;
                if (!fresh.EnqueueOwned(AuthoredAudioDeliveryWire.Encode(f, Revision))) return null;
            }
            // This tail already counted its first destination handoff on the old stream.
            fresh.Site7=Site7;
            return fresh;
        }
        // Snapshot keys before retirement; preserve the existing in-flight send guard.
        private readonly ulong[] acknowledged = new ulong[Capacity];
        internal bool ReceiveAck(byte[] packet)
        {
            AuthoredAudioDeliveryWire.Frame f;
            if (!AuthoredAudioDeliveryWire.TryRead(packet, Revision, sackEnabled, out f)
                || f.Kind != AuthoredAudioDeliveryWire.Ack || f.Stream != Stream) return false;
            if (!f.Cumulative) return Acknowledge(f.Stream, f.Sequence);
            if (!opened) return f.Sequence == 0 && f.Sack == 0 && Acknowledge(Stream, 0);
            if (f.Sequence >= nextSequence) return false;
            ulong available = nextSequence - 1 - f.Sequence;
            if (available < 64 && (f.Sack >> (int)available) != 0) return false;
            int count = 0;
            foreach (KeyValuePair<ulong, Pending> pair in pending)
            {
                if (pair.Key > f.Sequence)
                {
                    ulong bit = pair.Key - f.Sequence - 1;
                    if (bit >= 64 || (f.Sack & (1UL << (int)bit)) == 0) continue;
                }
                if (!pair.Value.Sent && !object.ReferenceEquals(pair.Value, sending)) return false;
                acknowledged[count++] = pair.Key;
            }
            for (int i = 0; i < count; i++) Acknowledge(Stream, acknowledged[i]);
            return true;
        }
        internal bool Acknowledge(ulong stream, ulong sequence)
        {
            if (stream != Stream) return false;
            Pending p;
            if (sequence == 0) p = open;
            else if (!opened || !pending.TryGetValue(sequence, out p)) return false;
            if (object.ReferenceEquals(sending, p)) { p.AckDuringSend = true; return true; }
            if (!p.Sent) return false;
            if (sequence == 0) opened = true;
            else {
                pending.Remove(sequence);
                if(p.Site7 && Site7!=null) Site7.RecordPacket(guardProjectiles,p.Packet,Revision,Site7AudioTrace.Stage.Acked);
            }
            return true;
        }
    }

    internal sealed class AuthoredAudioDeliveryInbox
    {
        internal const int Capacity = 1024;
        internal Site7AudioTrace Site7;
        private readonly SortedDictionary<ulong, byte[]> packets = new SortedDictionary<ulong, byte[]>();
        private readonly SortedDictionary<ulong, byte[]> retired = new SortedDictionary<ulong, byte[]>();
        private readonly Dictionary<ulong, bool> ackedThisFrame = new Dictionary<ulong, bool>();
        // Already admitted downlink frames; keep their original identities through sequence repair.
        private readonly Queue<byte[]> playbackPrefix = new Queue<byte[]>();
        private int ackFrame;
        private ulong stream, nextSequence = 1;
        private ulong sack;
        private bool peerSackOffered, cumulative, ackPending, hasAttempt;
        private int lastAttemptFrame;

        internal bool TryTakeAck(int frame, byte revision, out byte[] ack)
        {
            ack = null;
            if (!cumulative || !ackPending || (hasAttempt && lastAttemptFrame == frame)) return false;
            ack = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Ack, Stream = stream, Sequence = nextSequence - 1,
                Cumulative = true, Sack = sack }, revision);
            if (ack == null) return false;
            hasAttempt = true; lastAttemptFrame = frame; ackPending = false;
            return true;
        }
        internal void RetryAck(ulong expectedStream)
        {
            if (stream == expectedStream && cumulative) ackPending = true;
        }
        public int Count { get { return packets.Count + playbackPrefix.Count; } }
        public int RetiredCount { get { return retired.Count; } }
        internal ulong Stream { get { return stream; } }
        public bool NeedsBaseline { get; private set; }
        internal bool Receive(byte[] packet, byte revision, out byte[] ack)
        {
            ack = null;
            ulong sequence;
            if (!ReceiveSequence(packet, revision, out sequence)) return false;
            ack = BuildAck(sequence, revision);
            return true;
        }
        internal bool TryTakeSingleAck(int frame, ulong sequence, byte revision, out byte[] ack)
        {
            ack = null;
            if (cumulative || stream == 0 || !TryMarkAck(frame, sequence)) return false;
            ack = BuildAck(sequence, revision);
            return ack != null;
        }
        internal byte[] BuildAck(ulong sequence, byte revision)
        {
            if (cumulative) return null;
            return AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Ack, Stream = stream, Sequence = sequence }, revision);
        }
        internal bool TryMarkAck(int frame, ulong sequence)
        {
            if (ackFrame != frame) { ackedThisFrame.Clear(); ackFrame = frame; }
            if (ackedThisFrame.ContainsKey(sequence)) return false;
            ackedThisFrame.Add(sequence, true);
            return true;
        }
        internal void UnmarkAck(ulong expectedStream, int frame, ulong sequence)
        {
            if (expectedStream == stream && ackFrame == frame) ackedThisFrame.Remove(sequence);
        }
        internal bool ReceiveSequence(byte[] packet, byte revision, out ulong sequence)
        {
            return ReceiveCore(packet, revision, false, false, out sequence);
        }
        // Exclusive arrays only: a new packet stays immutable through the retired duplicate window.
        internal bool ReceiveOwnedSequence(byte[] packet, byte revision, out ulong sequence)
        {
            return ReceiveCore(packet, revision, true, false, out sequence);
        }
        internal bool ReceiveNegotiated(byte[] packet, byte revision, bool enabled, out ulong sequence, bool preservePlayback = false)
        {
            return ReceiveCore(packet, revision, true, enabled, out sequence, preservePlayback);
        }
        private bool ReceiveCore(byte[] packet, byte revision, bool owned, bool enabled, out ulong sequence, bool preservePlayback = false)
        {
            sequence = 0;
            AuthoredAudioDeliveryWire.Frame f;
            if (!AuthoredAudioDeliveryWire.TryInspect(packet, revision, out f) || f.Kind == AuthoredAudioDeliveryWire.Ack) return false;
            if (f.Kind == AuthoredAudioDeliveryWire.Open)
            {
                // Retransmissions must repeat the original offer and cannot renegotiate in place.
                if (f.Stream < stream || (f.Stream == stream && f.SackOffered != peerSackOffered)) return false;
                if (f.Stream != stream)
                {
                    if (preservePlayback) foreach (byte[] accepted in packets.Values) playbackPrefix.Enqueue(accepted);
                    else playbackPrefix.Clear();
                    packets.Clear(); retired.Clear(); ackedThisFrame.Clear(); stream = f.Stream; nextSequence = 1;
                    peerSackOffered = f.SackOffered;
                    cumulative = enabled && peerSackOffered;
                    sack = 0; ackPending = false;
                    NeedsBaseline = true;
                }
            }
            else
            {
                if (f.Stream != stream) return false;
                byte[] existing;
                if (packets.TryGetValue(f.Sequence, out existing) || retired.TryGetValue(f.Sequence, out existing))
                {
                    if (!AuthoredAudioDeliveryWire.Equal(existing, packet)) { NeedsBaseline = true; return false; }
                }
                else
                {
                    // Share storage with the playback queue, reserving one slot for
                    // the missing head so a full reorder window cannot deadlock.
                    if (f.Sequence < nextSequence || Count >= Capacity) return false;
                    ulong distance = f.Sequence - nextSequence;
                    if (distance != 0 && (!cumulative || distance >= 64 || Count >= Capacity - 1)) return false;
                    packets.Add(f.Sequence, owned ? packet : (byte[])packet.Clone());
                    if(Site7!=null && f.Site==AuthoredAudioDeliveryWire.ProjectileSite) {if(Site7.Detailed) Site7.RecordPacket(preservePlayback,packet,revision,Site7AudioTrace.Stage.Accepted); else Site7.Record(preservePlayback,f,Site7AudioTrace.Stage.Accepted);}
                    sack |= 1UL << (int)distance;
                    while ((sack & 1UL) != 0) { sack >>= 1; nextSequence++; }
                }
            }
            sequence = f.Sequence;
            if (cumulative) ackPending = true;
            return true;
        }
        internal bool TryPeek(out byte[] packet)
        {
            if (!TryBorrowHead(out packet)) return false;
            packet = (byte[])packet.Clone();
            return true;
        }
        internal bool TryBorrowHead(out byte[] packet)
        {
            packet = null;
            if (playbackPrefix.Count != 0) { packet = playbackPrefix.Peek(); return true; }
            if (packets.Count == 0) return false;
            foreach (KeyValuePair<ulong, byte[]> pair in packets)
            {
                if (pair.Key >= nextSequence) return false;
                packet = pair.Value; return true;
            }
            return false;
        }
        internal bool RetirePlayback(AuthoredAudioDeliveryWire.Frame frame)
        {
            if (playbackPrefix.Count == 0) return Retire(frame.Stream, frame.Sequence);
            byte[] head = playbackPrefix.Peek();
            if (BitConverter.ToUInt64(head,16) != frame.Stream || BitConverter.ToUInt64(head,24) != frame.Sequence) return false;
            playbackPrefix.Dequeue(); return true;
        }
        internal bool Retire(ulong expectedStream, ulong sequence)
        {
            if (expectedStream != stream) return false;
            ulong first = 0;
            foreach (ulong key in packets.Keys) { first = key; break; }
            if (first == 0 || first != sequence || first >= nextSequence) return false;
            retired.Add(first, packets[first]);
            packets.Remove(first);
            if (retired.Count > AuthoredAudioDeliverySender.Capacity)
            {
                ulong oldest = 0;
                foreach (ulong key in retired.Keys) { oldest = key; break; }
                retired.Remove(oldest);
            }
            return true;
        }
        internal void Clear()
        {
            playbackPrefix.Clear(); packets.Clear(); retired.Clear(); ackedThisFrame.Clear(); stream = 0; nextSequence = 1; NeedsBaseline = true;
            sack = 0; peerSackOffered = cumulative = ackPending = hasAttempt = false;
        }
    }
}
