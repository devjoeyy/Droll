namespace Lantern.Tui.Platform;

internal sealed class ControlCAsKey : IDisposable
{
    private readonly bool _previous = Console.TreatControlCAsInput;
    private readonly ConsoleCancelEventHandler _onStop;

    public ControlCAsKey(Action onStop)
    {
        _onStop = (_, e) =>
        {
            e.Cancel = true;
            onStop();
        };
        Console.TreatControlCAsInput = true;
        Console.CancelKeyPress += _onStop;
    }

    public void Dispose()
    {
        Console.CancelKeyPress -= _onStop;
        Console.TreatControlCAsInput = _previous;
    }
}
