using System.Runtime.CompilerServices;

namespace YhLibrary.Native;

public abstract class NativeDllBinding : IDisposable
{
    private readonly NativeDll _dll;
    private readonly Dictionary<string, Delegate> _cache = new(StringComparer.Ordinal);

    protected NativeDllBinding(string libraryName)
    {
        _dll = new NativeDll(libraryName);
    }

    public string LibraryName => _dll.Name;

    protected TDelegate GetCached<TDelegate>([CallerMemberName] string functionName = "")
        where TDelegate : Delegate
    {
        if (_cache.TryGetValue(functionName, out var cached))
        {
            return (TDelegate)cached;
        }

        var del = _dll.GetFunction<TDelegate>(functionName);
        _cache[functionName] = del;
        return del;
    }

    public void Dispose()
    {
        _cache.Clear();
        _dll.Dispose();
        GC.SuppressFinalize(this);
    }
}
