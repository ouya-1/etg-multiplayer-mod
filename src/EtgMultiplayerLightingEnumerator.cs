using System;
using System.Collections;

namespace EtgMultiplayer
{
    // Observe after each native step, including its terminal step; never drive extra steps.
    public sealed class LightingEnumerator : IEnumerator, IDisposable
    {
        private readonly IEnumerator native;
        private readonly Action<bool> sample;
        private readonly Action<Exception> report;
        private readonly Action interrupted;
        private bool ended, disposed, observationFailed;

        public LightingEnumerator(IEnumerator native, Action<bool> sample, Action<Exception> report,
            Action interrupted = null)
        {
            if (native == null) throw new ArgumentNullException("native");
            if (sample == null) throw new ArgumentNullException("sample");
            this.native = native; this.sample = sample; this.report = report;
            this.interrupted = interrupted;
        }

        public object Current { get { return native.Current; } }
        public bool MoveNext()
        {
            if (ended || disposed) return false;
            bool more;
            try { more = native.MoveNext(); }
            catch (Exception error)
            {
                ended = true;
                Report(error);
                try { Dispose(); } catch { }
                throw;
            }
            ended = !more;
            if (!observationFailed)
            {
                try { sample(!more); }
                catch (Exception error)
                {
                    observationFailed = true;
                    // Diagnostics must not break the native visual coroutine.
                    Report(error);
                }
            }
            if (!more) Dispose();
            return more;
        }

        public void Reset() { throw new NotSupportedException(); }
        private void Report(Exception error)
        {
            try { if (report != null) report(error); } catch { }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!ended && interrupted != null)
            {
                try { interrupted(); } catch (Exception error) { Report(error); }
            }
            IDisposable resource = native as IDisposable;
            if (resource != null) resource.Dispose();
        }
    }
}
