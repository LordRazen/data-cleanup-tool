using System;
using System.Collections.Generic;
using System.Threading;

namespace PhotoSorter.Core
{
    /// <summary>
    /// How far the work of MainWindow.Run is, from 0 to 1. The work reports from its own thread, the window reads.
    /// Each part has a range of the whole, so that loops inside loops and several steps add up. Without a running work all calls do nothing.
    /// </summary>
    public sealed class WorkProgress
    {
        [ThreadStatic] static WorkProgress current;
        double from, to = 1, reached;
        int files, filesDone;
        Func<double> inner;

        /// <summary>Never goes back, even if the work turns out to be longer than expected.</summary>
        public double Value
        {
            get
            {
                Func<double> f = Volatile.Read(ref inner);
                return Math.Max(Volatile.Read(ref reached), f == null ? 0 : f());
            }
        }

        /// <summary>For the user. 100 would mean that it is finished.</summary>
        public int Percent { get { return Math.Max(0, Math.Min(99, (int)(Value * 100 + 1e-9))); } }

        /// <summary>Everything the work reports on this thread counts for this object.</summary>
        public T Run<T>(Func<T> work)
        {
            WorkProgress before = current;
            current = this;
            try { return work(); }
            finally { current = before; }
        }

        void Reach(double share)
        {
            double v = from + (to - from) * Math.Max(0, Math.Min(1, share));
            if (v > reached) Volatile.Write(ref reached, v);
        }

        /// <summary>The loop body is a part of its own for each item.</summary>
        public static IEnumerable<T> Each<T>(ICollection<T> items)
        {
            WorkProgress p = current;
            double a = p == null ? 0 : p.from, b = p == null ? 0 : p.to;
            int i = 0, n = items.Count;
            try
            {
                foreach (T item in items)
                {
                    if (p != null)
                    {
                        p.from = a + (b - a) * i / n;
                        p.to = a + (b - a) * (i + 1) / n;
                        p.Reach(0);
                    }
                    i++;
                    yield return item;
                }
                if (p != null) p.Reach(1);
            }
            finally { if (p != null) { p.from = a; p.to = b; } }
        }

        /// <summary>Does work that takes this share of the present part, e.g. 0 to 0.3.</summary>
        public static T Part<T>(double start, double end, Func<T> work)
        {
            WorkProgress p = current;
            if (p == null) return work();
            double a = p.from, b = p.to;
            p.from = a + (b - a) * start;
            p.to = a + (b - a) * end;
            try
            {
                p.Reach(0);
                T result = work();
                p.Reach(1);
                return result;
            }
            finally { p.from = a; p.to = b; }
        }

        /// <summary>Item i of n in the present part begins.</summary>
        public static void At(int i, int n) { if (current != null && n > 0) current.Reach((double)i / n); }

        /// <summary>For folder trees: the number of files in the present part. Each one reports with FileDone.</summary>
        public static void Files(int count)
        {
            if (current == null) return;
            current.files = count;
            current.filesDone = 0;
        }

        public static void FileDone() { if (current != null) At(++current.filesDone, current.files); }

        /// <summary>For work on several threads that counts by itself. share is asked by the window.</summary>
        public static void Follow(Func<double> share, Action work)
        {
            WorkProgress p = current;
            if (p == null) { work(); return; }
            double a = p.from, b = p.to;
            Volatile.Write(ref p.inner, () => a + (b - a) * Math.Max(0, Math.Min(1, share())));
            try { work(); p.Reach(1); }
            finally { Volatile.Write(ref p.inner, null); }
        }
    }
}
