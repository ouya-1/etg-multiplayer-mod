using System;
using System.Collections;

namespace EtgMultiplayer
{
    // Unity-free scheduler contract used by the Gunon adapter. Advancing is legal only when
    // the scheduler reports that the previous instruction resumed; monitoring never consumes it.
    public sealed class BossNativePresentationScheduler
    {
        private readonly IEnumerator routine;
        private readonly Func<object, bool> resumed;
        private bool pending;

        public BossNativePresentationScheduler(IEnumerator routine, Func<object, bool> resumed)
        {
            if (routine == null) throw new ArgumentNullException("routine");
            if (resumed == null) throw new ArgumentNullException("resumed");
            this.routine = routine;
            this.resumed = resumed;
        }

        public object Current { get; private set; }
        public int AdvanceCalls { get; private set; }

        public bool Tick(bool allowAdvance, out bool running)
        {
            running = true;
            if (!allowAdvance) return true;
            if (pending && !resumed(Current)) return true;
            pending = false;
            AdvanceCalls++;
            running = routine.MoveNext();
            Current = running ? routine.Current : null;
            pending = running;
            return true;
        }
    }
}
