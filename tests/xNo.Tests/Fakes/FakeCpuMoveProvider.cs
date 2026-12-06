namespace xNo.Tests.Fakes;

/// <summary>
/// Test double for <see cref="ICpuMoveProvider"/>.
/// <para>
/// Manual mode (default): each request stays pending until the test calls
/// <see cref="CompleteMove(int)"/> / <see cref="CompleteWithFirstFreeTile"/>,
/// so the "CPU is thinking" state can be asserted.
/// </para>
/// <para>
/// Auto mode: set <see cref="AutoMove"/> and requests complete immediately.
/// </para>
/// </summary>
public sealed class FakeCpuMoveProvider : ICpuMoveProvider
{
    private readonly object _lock = new();
    private TaskCompletionSource<Guid>? _pending;
    private IReadOnlyList<Tile>? _tiles;

    /// <summary>When set, requests complete immediately with this strategy's tile id.</summary>
    public Func<IReadOnlyList<Tile>, Guid>? AutoMove { get; set; }

    public int CallCount { get; private set; }

    /// <summary>True while a manual-mode request is awaiting completion.</summary>
    public bool IsThinking
    {
        get { lock (_lock) return _pending is { Task.IsCompleted: false }; }
    }

    public Task<Guid> RequestComputerMove(IReadOnlyList<Tile> tiles, CancellationToken ct)
    {
        lock (_lock)
        {
            CallCount++;
            _tiles = tiles;

            if (AutoMove is not null)
                return Task.FromResult(AutoMove(tiles));

            var tcs = new TaskCompletionSource<Guid>();
            ct.Register(() => tcs.TrySetCanceled(ct));
            _pending = tcs;
            return tcs.Task;
        }
    }

    /// <summary>Completes the pending CPU request by choosing the tile at <paramref name="tileIndex"/> (0-8).</summary>
    public void CompleteMove(int tileIndex)
    {
        var (tcs, tiles) = TakePending();
        tcs.SetResult(tiles[tileIndex].Id);
    }

    /// <summary>Completes the pending CPU request with the first unowned tile.</summary>
    public void CompleteWithFirstFreeTile()
    {
        var (tcs, tiles) = TakePending();
        tcs.SetResult(FirstFreeTile(tiles));
    }

    /// <summary>Strategy usable with <see cref="AutoMove"/>: picks the lowest-index unowned tile.</summary>
    public static Guid FirstFreeTile(IReadOnlyList<Tile> tiles) =>
        tiles.First(t => t.OwnedBy is null).Id;

    private (TaskCompletionSource<Guid> Tcs, IReadOnlyList<Tile> Tiles) TakePending()
    {
        lock (_lock)
        {
            if (_pending is not { Task.IsCompleted: false } tcs || _tiles is null)
                throw new InvalidOperationException("No CPU move is currently pending.");

            _pending = null;
            return (tcs, _tiles);
        }
    }
}
