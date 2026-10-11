using System;
using System.Collections;

namespace EtgMultiplayer
{
    // Wrap the iterator, not just its factory: Unity resumes native coroutines after
    // yield outside the original Harmony prefix. Every resume restores the previous
    // (possibly nested) scope, even when native code or the observer throws.
    internal sealed class ScopedNativeIterator<T> : IEnumerator, IDisposable where T : class
    {
        private readonly IEnumerator inner;
        private readonly T scope;
        private readonly Func<T> get;
        private readonly Action<T> set;
        private readonly Action<T> after;
        public ScopedNativeIterator(IEnumerator inner, T scope, Func<T> get, Action<T> set, Action<T> after)
        {
            if (inner == null || get == null || set == null) throw new ArgumentNullException();
            this.inner = inner; this.scope = scope; this.get = get; this.set = set; this.after = after;
        }
        public object Current { get { return inner.Current; } }
        public bool MoveNext()
        {
            T previous = get(); set(scope);
            try
            {
                bool next = inner.MoveNext();
                if (after != null) after(scope);
                return next;
            }
            finally { set(previous); }
        }
        public void Reset() { throw new NotSupportedException(); }
        public void Dispose()
        {
            IDisposable disposable = inner as IDisposable;
            if (disposable == null) return;
            T previous = get(); set(scope);
            try { disposable.Dispose(); }
            finally { set(previous); }
        }
    }
}
