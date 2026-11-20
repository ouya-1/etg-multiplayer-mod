using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Floor/session/authority checks belong to the existing world envelope. This
    // channel contains visual observations, never an instruction to run Exploder.
    public static class EnemyExplosionWire
    {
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
            return f != null && f.Kind <= MechDeath && (f.Kind == Pulse ? f.Sequence == 0 : f.Sequence != 0)
                && (f.Kind == Pulse || f.Enemy != Guid.Empty) && f.Component < 256
                && (f.Kind == End ? f.Target != 0 : f.Target == 0)
                && (!f.DefaultEffect || f.Kind == Blast || f.Kind == ChainBlast)
                && Math.Abs((long)f.RoomX) <= 65536 && Math.Abs((long)f.RoomY) <= 65536
                && Finite(f.X,65536) && Finite(f.Y,65536) && Finite(f.Z,65536)
                && Finite(f.Angle,360) && Finite(f.NormalX,65536) && Finite(f.NormalY,65536)
                && Finite(f.Fps,10000) && f.Fps >= 0 && (f.Kind != Warning || f.Fps > 0)
                && Finite(f.Height,128) && Finite(f.ScaleX,128) && Finite(f.ScaleY,128) && Finite(f.ScaleZ,128)
                && Finite(f.PhaseSeconds,float.MaxValue) && f.PhaseSeconds >= 0
                && unchecked(f.SentMs - f.CreatedMs) <= 10000;
        }
        public static byte[] Encode(Frame f, byte revision)
        {
            if (!ValidFrame(f)) return null;
            byte[] b=new byte[Size]; Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),b,4);
            b[4]=Message; b[7]=revision;
            Put(b,8,f.Sequence); Put(b,12,f.Target); Array.Copy(f.Enemy.ToByteArray(),0,b,16,16);
            Array.Copy(BitConverter.GetBytes(f.Component),0,b,32,2); b[34]=f.Kind;b[35]=f.DefaultEffect?(byte)1:(byte)0;
            Array.Copy(BitConverter.GetBytes(f.RoomX),0,b,36,4);Array.Copy(BitConverter.GetBytes(f.RoomY),0,b,40,4);
            float[] v={f.X,f.Y,f.Z,f.Angle,f.NormalX,f.NormalY,f.Fps,f.Height,f.ScaleX,f.ScaleY,f.ScaleZ};
            for(int i=0;i<v.Length;i++)Array.Copy(BitConverter.GetBytes(v[i]),0,b,44+i*4,4);
            Put(b,88,f.CreatedMs);Put(b,92,f.SentMs);
            Array.Copy(BitConverter.GetBytes(f.PhaseSeconds),0,b,96,4);return b;
        }
        private static void Put(byte[] b,int at,uint v){Array.Copy(BitConverter.GetBytes(v),0,b,at,4);}
        public static bool TryRead(byte[] b,byte revision,out Frame f)
        {
            f=null;
            if(b==null||b.Length!=Size||BitConverter.ToUInt32(b,0)!=WireProtocol.Magic||b[4]!=Message
                ||b[5]!=0||b[6]!=0||b[7]!=revision||b[35]>1)return false;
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
        public static bool Valid(byte[] b,byte revision){Frame f;return TryRead(b,revision,out f);}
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
