using System.Text;

namespace Relight.Cli.Tests;

/// <summary>
/// H-C36 (console), M5e A4: the output encoding is the console's, shared with the shell that started Relight. It is
/// set inside a guard (no console attached may throw before any handler exists) and put back when Relight ends.
/// </summary>
public class ConsoleEncodingTests
{
    [Fact]
    public void The_encoding_is_set_for_the_run_and_the_one_before_is_put_back()
    {
        Encoding now = Encoding.Latin1;

        using (ConsoleEncoding.UseUtf8(() => now, e => now = e))
        {
            Assert.Equal(Encoding.UTF8.CodePage, now.CodePage);
        }

        Assert.Equal(Encoding.Latin1.CodePage, now.CodePage);
    }

    [Fact]
    public void A_console_that_refuses_the_change_is_no_fault_and_nothing_is_put_back()
    {
        var sets = 0;
        var scope = ConsoleEncoding.UseUtf8(() => Encoding.Latin1, _ =>
        {
            sets++;
            throw new IOException("The handle is invalid.");
        });

        scope.Dispose();

        Assert.Equal(1, sets);
    }

    [Fact]
    public void An_encoding_that_cannot_be_read_is_left_alone()
    {
        var sets = 0;
        using (ConsoleEncoding.UseUtf8(() => throw new IOException("no console"), _ => sets++))
        {
        }

        Assert.Equal(0, sets);
    }
}
