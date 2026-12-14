using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Relight.Core.Changes;
using Relight.Core.Games;

namespace Relight.Cli;

/// <summary>
/// What every command builder shares: the host and services, and the options more than one command offers
/// (the same option objects, so --game-dir and --no-color stay recursive on the root). Options are offered only
/// by the commands they mean something to; anywhere else they are an error.
/// </summary>
internal sealed class CommandKit
{
    public CommandKit(AppHost host, IServiceProvider services)
    {
        Host = host;
        Services = services;
        OneOf((Option)Verbosity, ["quiet", "normal", "detailed", "q", "n", "d", "m", "minimal", "diag", "diagnostic"]);
        Log = services.GetRequiredService<ILogger>();
        Inspector = services.GetRequiredService<GameInspector>();
        Journals = services.GetRequiredService<JournalStore>();
        Engine = services.GetRequiredService<ChangeEngine>();
    }

    public AppHost Host { get; }

    public IServiceProvider Services { get; }

    public ILogger Log { get; }

    public GameInspector Inspector { get; }

    public JournalStore Journals { get; }

    public ChangeEngine Engine { get; }

    public Option<string?> GameDir { get; } = new Option<string?>("--game-dir") { Description = "Use this game folder instead of looking in Steam.", Recursive = true, HelpName = "folder" };

    public Option<bool> NoColor { get; } = new Option<bool>("--no-color") { Description = "Plain text, no colour.", Recursive = true };

    public Option<bool> Json { get; } = new Option<bool>("--json") { Description = "Print the result as JSON (for scripts; see docs/json.md)." };

    public Option<bool> DryRun { get; } = new Option<bool>("--dry-run") { Description = "Show what would be done, then stop without changing anything." };

    public Option<bool> Yes { get; } = new Option<bool>("--yes", "-y") { Description = "Do it without asking (needed when there is no terminal)." };

    public Option<bool> NoInput { get; } = new Option<bool>("--no-input") { Description = "Never ask a question; refuse instead." };

    public Option<string> Verbosity { get; } = new Option<string>("--verbosity") { Description = "How much to print: quiet, normal or detailed (every change with its fingerprints). The short forms q, n, d, m and diag, and the names minimal and diagnostic used by other tools, are understood too.", HelpName = "quiet|normal|detailed", DefaultValueFactory = _ => "normal" };

    public Option<bool> Quiet { get; } = new Option<bool>("--quiet", "-q") { Description = "The same as --verbosity quiet." };

    public Option<bool> Verbose { get; } = new Option<bool>("--verbose", "-v") { Description = "The same as --verbosity detailed." };

    public Option<string?> Resolution { get; } = new Option<string?>("--resolution") { Description = "Widescreen: one of 1600x900, 1680x1050, 1920x1080, 1920x1200, 2560x1440, 2560x1600, 3840x2160; 'native' (the screen's size now, if it is one of those); or 'off'. Not given: keep what is set up.", HelpName = "size" };

    /// <summary>
    /// Lets an option take only these words, in any case (M5e A5: every option's choices are read alike). A word that
    /// is not one of them is a parse error: exit code 2 and the reason on stderr. Read the value with <see cref="Choice"/>.
    /// </summary>
    public static void OneOf(Option<string?> option, params string[] choices) => OneOf((Option)option, choices);

    /// <summary>The value of an option made with <see cref="OneOf(Option{string?}, string[])"/>, in lower case; null when not given.</summary>
    public static string? Choice(ParseResult parsed, Option<string?> option) => parsed.GetValue(option)?.ToLowerInvariant();

    private static void OneOf(Option option, string[] choices)
    {
        option.CompletionSources.Add(choices);
        option.Validators.Add(result =>
        {
            var value = result.Tokens.Count == 0 ? null : result.Tokens[^1].Value;
            if (value is not null && !choices.Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                var listed = choices.Length <= 3 ? string.Join(" or ", choices.Select(c => $"'{c}'")) : string.Join(", ", choices.Select(c => $"'{c}'"));
                result.AddError($"{option.Name}: '{value}' is not {listed}.");
            }
        });
    }

    /// <summary>How much to print, from --verbosity, --quiet and --verbose.</summary>
    public Verbosity Loudness(ParseResult parsed) => parsed.GetValue(Quiet) ? Cli.Verbosity.Quiet
        : parsed.GetValue(Verbose) ? Cli.Verbosity.Detailed
        : parsed.GetValue(Verbosity)?.ToLowerInvariant() switch
        {
            "quiet" or "q" or "m" or "minimal" => Cli.Verbosity.Quiet,
            "detailed" or "d" or "diag" or "diagnostic" => Cli.Verbosity.Detailed,
            _ => Cli.Verbosity.Normal,
        };

    /// <summary>The options every changing command shares, as given.</summary>
    public ChangeSwitches Switches(ParseResult parsed) => new(parsed.GetValue(Json), parsed.GetValue(NoColor), parsed.GetValue(DryRun), parsed.GetValue(Yes), parsed.GetValue(NoInput), Loudness(parsed));

    /// <summary>Adds the options of a changing command (--json, --dry-run, --yes, --no-input, --verbosity, -q, -v).</summary>
    public Command Changing(Command command)
    {
        foreach (var option in new Option[] { Json, DryRun, Yes, NoInput, Verbosity, Quiet, Verbose })
        {
            command.Options.Add(option);
        }

        return command;
    }
}
