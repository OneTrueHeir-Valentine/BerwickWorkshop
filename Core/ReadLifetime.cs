using System.Runtime.CompilerServices;

namespace Berwick.Core;

/// <summary>Keeps an owned resource open until all queued reads have finished.</summary>
public static class ReadLifetime<T> where T : class
{
    private static readonly ConditionalWeakTable<T, Owner> Owners = new();

    public static void Attach(T source, IDisposable resource) => Owners.Add(source, new Owner(resource));

    public static Task<TResult> RunAsync<TResult>(T source, Func<TResult> read)
    {
        if (!Owners.TryGetValue(source, out var owner))
            throw new IOException("The source is no longer open.");
        owner.Acquire();
        try
        {
            return Task.Run(() =>
            {
                try { return read(); }
                finally { owner.Release(); }
            });
        }
        catch
        {
            owner.Release();
            throw;
        }
    }

    public static void Retire(T source)
    {
        if (Owners.TryGetValue(source, out var owner)) owner.Retire();
    }

    private sealed class Owner(IDisposable resource)
    {
        private readonly object gate = new();
        private IDisposable? owned = resource;
        private int readers;
        private bool retired;

        internal void Acquire()
        {
            lock (gate)
            {
                if (retired) throw new IOException("The source is no longer open.");
                readers++;
            }
        }

        internal void Release()
        {
            IDisposable? dispose;
            lock (gate)
            {
                readers--;
                dispose = TakeIfFinished();
            }
            dispose?.Dispose();
        }

        internal void Retire()
        {
            IDisposable? dispose;
            lock (gate)
            {
                retired = true;
                dispose = TakeIfFinished();
            }
            dispose?.Dispose();
        }

        private IDisposable? TakeIfFinished()
        {
            if (!retired || readers != 0) return null;
            var result = owned;
            owned = null;
            return result;
        }
    }
}
