using System.Text;

namespace Relight.Cli;

/// <summary>
/// The console's output encoding for one run of Relight (H-C36). On Windows it is the console's code page, shared
/// with the shell that started Relight, and it stays changed after Relight ends unless it is put back. Setting it
/// may throw where no console is attached, before any handler exists: that is no fault, the run goes on as it is.
/// </summary>
internal static class ConsoleEncoding
{
    /// <summary>Switches to UTF-8 and returns what puts the encoding before back when disposed.</summary>
    public static IDisposable UseUtf8(Func<Encoding> get, Action<Encoding> set)
    {
        Encoding before;
        try
        {
            before = get();
            set(Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return new Scope(null, set);
        }

        return new Scope(before, set);
    }

    private sealed class Scope(Encoding? before, Action<Encoding> set) : IDisposable
    {
        public void Dispose()
        {
            if (before is null || before.CodePage == Encoding.UTF8.CodePage)
            {
                return;
            }

            try
            {
                set(before);
            }
            catch (Exception e) when (e is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                // The console went away: nothing to put back.
            }
        }
    }
}
