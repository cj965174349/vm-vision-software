using System;
using System.Collections.Generic;
using VM.Start.Common.Helper;
using Xunit;

namespace VM.Start.Tests
{
    public class SolutionResourceCleanerTests
    {
        [Fact]
        public void DisposeItems_DisposesUniqueValuesOnce()
        {
            var shared = new DisposableSpy();
            var unique = new DisposableSpy();
            object[] values =
            {
                shared,
                shared,
                unique,
                "plain-text",
                null,
            };

            SolutionResourceCleaner.DisposeItems(values);

            Assert.Equal(1, shared.DisposeCount);
            Assert.Equal(1, unique.DisposeCount);
        }

        [Fact]
        public void DisposeAndClear_DisposesDictionaryValuesOnce_AndClearsDictionary()
        {
            var shared = new DisposableSpy();
            var unique = new DisposableSpy();
            var views = new Dictionary<int, DisposableSpy>
            {
                [1] = shared,
                [2] = shared,
                [3] = unique,
            };

            SolutionResourceCleaner.DisposeAndClear(views);

            Assert.Equal(1, shared.DisposeCount);
            Assert.Equal(1, unique.DisposeCount);
            Assert.Empty(views);
        }

        private sealed class DisposableSpy : IDisposable
        {
            public int DisposeCount { get; private set; }

            public void Dispose()
            {
                DisposeCount++;
            }
        }
    }
}
