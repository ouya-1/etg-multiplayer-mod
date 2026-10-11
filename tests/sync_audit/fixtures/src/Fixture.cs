using System;

namespace AuditFixture
{
    public interface ITrigger { void Fire(); }
    public class Base : ITrigger
    {
        public event Action Changed;
        public int Value;
        public virtual void Fire()
        {
            Value++;
            if (Changed != null) Changed();
        }
    }
    public class Child : Base
    {
        public delegate void LocalHandler(int value);
        public const byte MsgState = 0x10;
        public int Count { get { return Value; } set { Value = value; } }
        public void Lambdas()
        {
            Action first = () => Fire();
            Action second = () => Fire();
            first();
            second();
        }
        public void Start() { Changed += Handle; }
        public void OnDestroy() { Changed -= Handle; }
        public void Handle() { Value = 7; }
        public void Route(byte type)
        {
            switch (type) { case MsgState: Fire(); break; }
        }
    }
    public class FloatConstants
    {
        public const float Infinite = float.PositiveInfinity;
        public const double NotANumber = double.NaN;
    }
}
