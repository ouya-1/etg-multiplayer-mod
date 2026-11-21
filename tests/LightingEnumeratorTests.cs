using System;
using System.Collections;
using EtgMultiplayer;

public static class LightingEnumeratorTests
{
    private sealed class Native : IEnumerator, IDisposable
    {
        public int moves, disposes;
        public bool fail, failDispose;
        public readonly object yielded = new object();
        public object Current { get { return yielded; } }
        public bool MoveNext()
        {
            moves++;
            if (fail) throw new InvalidOperationException("native failure");
            return moves < 3;
        }
        public void Reset() { throw new NotSupportedException(); }
        public void Dispose() { disposes++; if (failDispose) throw new Exception("dispose failure"); }
    }
    private static int checks;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) throw new Exception("FAIL " + name);
    }
    public static int Main()
    {
        var native = new Native();
        int samples = 0, terminals = 0;
        var wrapper = new LightingEnumerator(native, delegate(bool terminal)
        {
            samples++;
            Check(native.moves == samples, "sample follows exactly one native step");
            if (terminal) terminals++;
        }, null);
        Check(native.moves == 0 && samples == 0, "construction does not advance");
        Check(wrapper.MoveNext() && object.ReferenceEquals(wrapper.Current, native.yielded),
            "yield object preserved");
        Check(wrapper.MoveNext(), "second native yield");
        Check(!wrapper.MoveNext() && terminals == 1 && samples == 3 && native.disposes == 1,
            "terminal sample and disposal");
        wrapper.Dispose();
        Check(!wrapper.MoveNext() && native.moves == 3 && native.disposes == 1, "terminal idempotence");
        native = new Native();
        wrapper = new LightingEnumerator(native, delegate { samples++; }, null);
        wrapper.Dispose();
        Check(!wrapper.MoveNext() && native.moves == 0 && native.disposes == 1, "cancel before first step");
        native = new Native { fail = true };
        int observed = 0;
        wrapper = new LightingEnumerator(native, delegate { observed++; }, null);
        bool original = false;
        try { wrapper.MoveNext(); } catch (InvalidOperationException e) { original = e.Message == "native failure"; }
        Check(original && observed == 0 && native.disposes == 1, "native exception preserved");
        Check(!wrapper.MoveNext() && native.moves == 1, "failed native not resumed");
        native = new Native { fail = true, failDispose = true };
        int nativeErrors = 0;
        wrapper = new LightingEnumerator(native, delegate { }, delegate { nativeErrors++; });
        original = false;
        try { wrapper.MoveNext(); } catch (InvalidOperationException e) { original = e.Message == "native failure"; }
        Check(original && nativeErrors == 1 && native.disposes == 1,
            "dispose failure cannot replace native failure and observer is notified");
        native = new Native();
        int failures = 0, attempts = 0;
        wrapper = new LightingEnumerator(native, delegate { attempts++; throw new Exception("observer"); },
            delegate { failures++; throw new Exception("logger"); });
        Check(wrapper.MoveNext() && wrapper.MoveNext() && !wrapper.MoveNext(),
            "observer and logger cannot break native");
        Check(attempts == 1 && failures == 1 && native.moves == 3 && native.disposes == 1,
            "observer failure disables only observer");
        native = new Native();
        int cancellations = 0;
        wrapper = new LightingEnumerator(native, delegate { }, null, delegate { cancellations++; });
        Check(wrapper.MoveNext(), "started before cancellation");
        wrapper.Dispose();
        Check(!wrapper.MoveNext() && native.moves == 1 && native.disposes == 1 && cancellations == 1,
            "mid-sequence cancellation");
        foreach (bool nativeFailure in new[] { false,true })
        {
            native=new Native { fail=nativeFailure };
            int starts=0,ends=0;
            wrapper=new LightingEnumerator(native,delegate { throw new Exception("sample failure"); },null,null,
                delegate { starts++; },delegate { ends++; });
            try { wrapper.MoveNext(); } catch (InvalidOperationException) { }
            Check(starts==1 && ends==1,"step scope restores after native or sample failure");
        }
        Console.WriteLine("PASS lighting enumerator checks=" + checks + " nativeUnityExecution=False");
        return 0;
    }
}
