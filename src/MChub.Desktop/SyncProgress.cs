namespace MChub.Desktop;

/// <summary>同步 IProgress 包装：直接在当前线程回调，保证进度事件按顺序发出（Progress&lt;T&gt; 会异步投递到 UI 线程导致乱序）。</summary>
internal sealed class SyncProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public SyncProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value) => _handler(value);
}
