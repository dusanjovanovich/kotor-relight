namespace Relight.Cli;

/// <summary>
/// Ctrl+C asks the running command to stop at the next safe place; it never cuts a change in half. The one copy of
/// that wiring: Program.cs uses it, and so does the end-to-end host, whose Ctrl+C test (LifecycleTests) therefore
/// exercises the program's own handler (M5c/T6).
/// </summary>
public static class Interrupt
{
    /// <summary>A source that is cancelled, instead of the process being ended, when Ctrl+C (or SIGINT) arrives.</summary>
    public static CancellationTokenSource OnCtrlC()
    {
        var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        return cancel;
    }
}
