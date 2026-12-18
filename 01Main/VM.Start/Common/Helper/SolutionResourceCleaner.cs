using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace VM.Start.Common.Helper
{
    public static class SolutionResourceCleaner
    {
        public static void DisposeItems(IEnumerable<object> items)
        {
            if (items == null)
            {
                return;
            }

            var disposed = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var item in items)
            {
                TryDispose(item, disposed);
            }
        }

        public static void DisposeAndClear<TKey, TValue>(IDictionary<TKey, TValue> dictionary)
        {
            if (dictionary == null)
            {
                return;
            }

            var disposed = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var value in dictionary.Values)
            {
                TryDispose(value, disposed);
            }

            dictionary.Clear();
        }

        public static bool TryDispose(object item)
        {
            return TryDispose(item, null);
        }

        public static bool TryDispose(object item, ISet<object> disposed)
        {
            if (!(item is IDisposable disposable))
            {
                return false;
            }

            if (disposed != null && !disposed.Add(item))
            {
                return false;
            }

            try
            {
                disposable.Dispose();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();

            public new bool Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return obj == null ? 0 : RuntimeHelpers.GetHashCode(obj);
            }
        }
    }
}
