using Berwick.Core;

internal static class ReadLifetimeTests
{
    private sealed class Resource : IDisposable
    {
        public int Count;
        public void Dispose() => Interlocked.Increment(ref Count);
    }

    public static void Run(Action<string, Action> test)
    {
        void Require(bool condition)
        {
            if (!condition) throw new Exception("Read lifetime assertion failed.");
        }

        test("Retiring an idle disc resource disposes it exactly once", () =>
        {
            var source = new object();
            var resource = new Resource();
            ReadLifetime<object>.Attach(source, resource);
            ReadLifetime<object>.Retire(source);
            ReadLifetime<object>.Retire(source);
            Require(resource.Count == 1);
            bool rejected = false;
            try { ReadLifetime<object>.RunAsync(source, () => 1); }
            catch (IOException) { rejected = true; }
            Require(rejected);
        });

        test("Retiring a disc waits for all pending reads without blocking", () =>
        {
            var source = new object();
            var resource = new Resource();
            using var release = new ManualResetEventSlim();
            ReadLifetime<object>.Attach(source, resource);
            Task<int> Read() => ReadLifetime<object>.RunAsync(source, () =>
            {
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                Require(resource.Count == 0);
                return 7;
            });
            var first = Read();
            var second = Read();
            try
            {
                ReadLifetime<object>.Retire(source);
                Require(resource.Count == 0);
                bool rejected = false;
                try { ReadLifetime<object>.RunAsync(source, () => 1); }
                catch (IOException) { rejected = true; }
                Require(rejected);
            }
            finally { release.Set(); Task.WhenAll(first, second).GetAwaiter().GetResult(); }
            Require(first.Result == 7 && second.Result == 7 && resource.Count == 1);
        });

        test("A failed pending read releases its retired resource", () =>
        {
            var source = new object();
            var resource = new Resource();
            using var release = new ManualResetEventSlim();
            ReadLifetime<object>.Attach(source, resource);
            var read = ReadLifetime<object>.RunAsync<int>(source, () =>
            {
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                throw new InvalidDataException("Read failed.");
            });
            try { ReadLifetime<object>.Retire(source); Require(resource.Count == 0); }
            finally { release.Set(); }
            bool failed = false;
            try { read.GetAwaiter().GetResult(); }
            catch (InvalidDataException) { failed = true; }
            Require(failed && resource.Count == 1);
        });

        test("Retired and replacement disc resources remain independent", () =>
        {
            var oldSource = new object();
            var newSource = new object();
            var oldResource = new Resource();
            var newResource = new Resource();
            ReadLifetime<object>.Attach(oldSource, oldResource);
            ReadLifetime<object>.Attach(newSource, newResource);
            ReadLifetime<object>.Retire(oldSource);
            try
            {
                Require(ReadLifetime<object>.RunAsync(newSource, () => newResource.Count).GetAwaiter().GetResult() == 0);
                Require(oldResource.Count == 1 && newResource.Count == 0);
            }
            finally { ReadLifetime<object>.Retire(newSource); }
            Require(newResource.Count == 1);
        });
    }
}
