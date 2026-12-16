using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Floor/session/authority checks belong to the existing world envelope. This
    // channel contains visual observations, never an instruction to run Exploder.
    public static class EnemyExplosionWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct EnemyExplosionWireBytes
        {
            [FieldOffset(0)] public uint U;
            [FieldOffset(0)] public int I;
            [FieldOffset(0)] public ushort H;
            [FieldOffset(0)] public float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }

            public void Write2(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
            }
        }

        public const byte Message = 0xB5;
        public const byte Pulse = 0, Blast = 1, ChainBlast = 2, Warning = 3, End = 4, MechDeath = 5;
        public const int Size = 100, Window = 2048;
        public const uint MaxAgeMs = 800;
        public sealed class Frame
        {
            public uint Sequence, Target, CreatedMs, SentMs;
            public Guid Enemy;
            public ushort Component;
            public byte Kind;
            public bool DefaultEffect;
            public int RoomX, RoomY;
            public float X, Y, Z, Angle, NormalX, NormalY, Fps, Height;
            public float PhaseSeconds;
            public float ScaleX = 1, ScaleY = 1, ScaleZ = 1;
        }
        private static bool Finite(float x, float bound)
        { return !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= bound; }
        public static bool ValidFrame(Frame f)
        {
            return f != null && ValidIdentity(f.Kind, f.Sequence, f.Target, f.Enemy != Guid.Empty, f.Component,
                    f.DefaultEffect, f.RoomX, f.RoomY, f.CreatedMs, f.SentMs)
                && ValidPose(f.Kind, f.X, f.Y, f.Z, f.Angle, f.NormalX, f.NormalY, f.Fps, f.Height,
                    f.ScaleX, f.ScaleY, f.ScaleZ, f.PhaseSeconds);
        }
        private static bool ValidIdentity(byte kind, uint sequence, uint target, bool hasEnemy, ushort component,
            bool defaultEffect, int roomX, int roomY, uint created, uint sent)
        {
            return kind <= MechDeath && (kind == Pulse ? sequence == 0 : sequence != 0)
                && (kind == Pulse || hasEnemy) && component < 256 && (kind == End ? target != 0 : target == 0)
                && (!defaultEffect || kind == Blast || kind == ChainBlast)
                && Math.Abs((long)roomX) <= 65536 && Math.Abs((long)roomY) <= 65536 && unchecked(sent - created) <= 10000;
        }
        private static bool ValidPose(byte kind, float x, float y, float z, float angle, float normalX, float normalY,
            float fps, float height, float scaleX, float scaleY, float scaleZ, float phase)
        {
            return Finite(x,65536) && Finite(y,65536) && Finite(z,65536)
                && Finite(angle,360) && Finite(normalX,65536) && Finite(normalY,65536)
                && Finite(fps,10000) && fps >= 0 && (kind != Warning || fps > 0)
                && Finite(height,128) && Finite(scaleX,128) && Finite(scaleY,128) && Finite(scaleZ,128)
                && Finite(phase,float.MaxValue) && phase >= 0;
        }
        private static bool ValidHeader(byte[] data, int offset, int length, byte revision)
        {
            return length == Size && BitConverter.ToUInt32(data, offset) == WireProtocol.Magic && data[offset + 4] == Message
                && data[offset + 5] == 0 && data[offset + 6] == 0 && data[offset + 7] == revision && data[offset + 35] <= 1;
        }
        public static byte[] Encode(Frame f, byte revision)
        {
            if (!ValidFrame(f)) return null;
            byte[] b=new byte[Size]; new EnemyExplosionWireBytes { U = WireProtocol.Magic }.Write4(b, 0);
            b[4]=Message; b[7]=revision;
            Put(b,8,f.Sequence); Put(b,12,f.Target); Array.Copy(f.Enemy.ToByteArray(),0,b,16,16);
            new EnemyExplosionWireBytes { H = f.Component }.Write2(b, 32); b[34]=f.Kind;b[35]=f.DefaultEffect?(byte)1:(byte)0;
            new EnemyExplosionWireBytes { I = f.RoomX }.Write4(b, 36);new EnemyExplosionWireBytes { I = f.RoomY }.Write4(b, 40);
            float[] v={f.X,f.Y,f.Z,f.Angle,f.NormalX,f.NormalY,f.Fps,f.Height,f.ScaleX,f.ScaleY,f.ScaleZ};
            for(int i=0;i<v.Length;i++)new EnemyExplosionWireBytes { F = v[i] }.Write4(b, 44+i*4);
            Put(b,88,f.CreatedMs);Put(b,92,f.SentMs);
            new EnemyExplosionWireBytes { F = f.PhaseSeconds }.Write4(b, 96);return b;
        }
        private static void Put(byte[] b,int at,uint v){new EnemyExplosionWireBytes { U = v }.Write4(b, at);}
        public static bool TryRead(byte[] b,byte revision,out Frame f)
        {
            f=null;
            if (b == null || !ValidHeader(b, 0, b.Length, revision)) return false;
            byte[] guid=new byte[16];Array.Copy(b,16,guid,0,16);
            var x=new Frame{Sequence=BitConverter.ToUInt32(b,8),Target=BitConverter.ToUInt32(b,12),Enemy=new Guid(guid),
                Component=BitConverter.ToUInt16(b,32),Kind=b[34],DefaultEffect=b[35]!=0,
                RoomX=BitConverter.ToInt32(b,36),RoomY=BitConverter.ToInt32(b,40),
                X=BitConverter.ToSingle(b,44),Y=BitConverter.ToSingle(b,48),Z=BitConverter.ToSingle(b,52),Angle=BitConverter.ToSingle(b,56),
                NormalX=BitConverter.ToSingle(b,60),NormalY=BitConverter.ToSingle(b,64),Fps=BitConverter.ToSingle(b,68),Height=BitConverter.ToSingle(b,72),
                ScaleX=BitConverter.ToSingle(b,76),ScaleY=BitConverter.ToSingle(b,80),ScaleZ=BitConverter.ToSingle(b,84),
                CreatedMs=BitConverter.ToUInt32(b,88),SentMs=BitConverter.ToUInt32(b,92),
                PhaseSeconds=BitConverter.ToSingle(b,96)};
            if(!ValidFrame(x))return false;f=x;return true;
        }
        public static bool Valid(byte[] data, byte revision)
        { return data != null && ValidRange(data, 0, data.Length, revision); }

        internal static bool ValidRange(byte[] data, int offset, int length, byte revision)
        {
            if (!ValidHeader(data, offset, length, revision)) return false;
            byte kind = data[offset + 34];
            return ValidIdentity(kind, BitConverter.ToUInt32(data, offset + 8), BitConverter.ToUInt32(data, offset + 12),
                    (BitConverter.ToUInt64(data, offset + 16) | BitConverter.ToUInt64(data, offset + 24)) != 0,
                    BitConverter.ToUInt16(data, offset + 32), data[offset + 35] != 0, BitConverter.ToInt32(data, offset + 36),
                    BitConverter.ToInt32(data, offset + 40), BitConverter.ToUInt32(data, offset + 88), BitConverter.ToUInt32(data, offset + 92))
                && ValidPose(kind, BitConverter.ToSingle(data, offset + 44), BitConverter.ToSingle(data, offset + 48),
                    BitConverter.ToSingle(data, offset + 52), BitConverter.ToSingle(data, offset + 56), BitConverter.ToSingle(data, offset + 60),
                    BitConverter.ToSingle(data, offset + 64), BitConverter.ToSingle(data, offset + 68), BitConverter.ToSingle(data, offset + 72),
                    BitConverter.ToSingle(data, offset + 76), BitConverter.ToSingle(data, offset + 80),
                    BitConverter.ToSingle(data, offset + 84), BitConverter.ToSingle(data, offset + 96));
        }
        public sealed class Replay
        {
            private readonly HashSet<uint> seen=new HashSet<uint>(),closed=new HashSet<uint>();
            private uint high; private bool hasHigh,hasClock; private long offset;
            // TickCount wraps: subtraction is modulo uint, then interpreted as signed.
            public uint Age(Frame f,uint localMs)
            {
                long sample=unchecked((int)(localMs-f.SentMs));
                if(!hasClock||sample<offset){offset=sample;hasClock=true;}
                long lag=Math.Max(0,sample-offset);
                return (uint)Math.Min(uint.MaxValue,(long)unchecked(f.SentMs-f.CreatedMs)+lag);
            }
            public bool Accept(Frame f,uint localMs,out uint age)
            {
                age=0;if(!ValidFrame(f))return false;
                age=Age(f,localMs);if(f.Kind==Pulse)return false;
                if(hasHigh&&unchecked((int)(f.Sequence-high))<=-Window)return false;
                if(!seen.Add(f.Sequence))return false;
                if(!hasHigh||unchecked((int)(f.Sequence-high))>0){high=f.Sequence;hasHigh=true;}
                uint top=high;seen.RemoveWhere(delegate(uint id){return unchecked((int)(id-top))<=-Window;});
                closed.RemoveWhere(delegate(uint id){return unchecked((int)(id-top))<=-Window;});
                if(f.Kind==End){closed.Add(f.Target);return true;}
                // Consume even when expired / ended, so duplicates cannot revive it.
                return age<=MaxAgeMs&&!closed.Contains(f.Sequence);
            }
            public void Clear(){seen.Clear();closed.Clear();hasHigh=hasClock=false;high=0;offset=0;}
        }
    }
}
