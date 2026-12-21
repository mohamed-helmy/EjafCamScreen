namespace EjafCamScreen.Core.Observability;

/// <summary>
/// Minimal push-based observable that remembers the latest value and replays it to new subscribers.
/// The engine pushes; subscribers (the UI) never poll. Observer exceptions are isolated so a faulty
/// subscriber cannot break the streaming engine.
/// </summary>
public sealed class SnapshotPublisher<T> : IObservable<T>
{
    private readonly Lock _gate = new();
    private IObserver<T>[] _observers = [];
    private T _latest;

    public SnapshotPublisher(T initial) => _latest = initial;

    public T Latest
    {
        get { lock (_gate) { return _latest; } }
    }

    public int SubscriberCount => Volatile.Read(ref _observers).Length;

    public void Publish(T value)
    {
        IObserver<T>[] observers;
        lock (_gate)
        {
            _latest = value;
            observers = _observers;
        }

        foreach (var observer in observers)
        {
            try
            {
                observer.OnNext(value);
            }
#pragma warning disable CA1031 // A subscriber must never take the engine down.
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }
    }

    public IDisposable Subscribe(IObserver<T> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        T latest;
        lock (_gate)
        {
            _observers = [.. _observers, observer];
            latest = _latest;
        }

        observer.OnNext(latest);
        return new Subscription(this, observer);
    }

    private void Unsubscribe(IObserver<T> observer)
    {
        lock (_gate)
        {
            _observers = Array.FindAll(_observers, o => !ReferenceEquals(o, observer));
        }
    }

    private sealed class Subscription(SnapshotPublisher<T> owner, IObserver<T> observer) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Unsubscribe(observer);
            }
        }
    }
}

/// <summary>Adapts a delegate to <see cref="IObserver{T}"/> without pulling in System.Reactive.</summary>
public sealed class ActionObserver<T>(Action<T> onNext) : IObserver<T>
{
    public void OnNext(T value) => onNext(value);

    public void OnError(Exception error)
    {
    }

    public void OnCompleted()
    {
    }
}
