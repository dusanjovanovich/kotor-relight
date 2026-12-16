using System.Globalization;
using System.Reflection;
using Relight.Core.About;
using Relight.Core.Doctor;
using Relight.Core.Games;
using Spectre.Console;

namespace Relight.Cli.Terminal;

/// <summary>
/// The start screen: an emblem, what this is, and how to begin. The full list of commands is in
/// --help; here are only the first three things to type.
/// </summary>
internal static class HomeView
{
    private const string Tagline = "Knights of the Old Republic, reforged for modern Windows";

    /// <summary>The emblem and the tagline must both fit without wrapping.</summary>
    private static int WideEnough => Emblem.Indent + Math.Max(Emblem.Width, Tagline.Length + 1);

    public static void Render(Screen screen, string version, bool windows)
    {
        // In PowerShell a program in the current folder is started with ".\" in front.
        var relight = windows ? ".\\relight" : "relight";
        if (screen.Rich && screen.Console.Profile.Width >= WideEnough)
        {
            Full(screen, version, relight);
            return;
        }

        screen.Line("RELIGHT");
        screen.Line();
        screen.Line($"{screen.Strong("Relight")} {screen.Muted(version)}  {screen.Muted(Tagline)}");
        screen.Line();
        screen.Heading("Get started");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
        foreach (var (command, what) in new[]
        {
            ("doctor", "Check the game and this PC; changes nothing"),
            ("install", "Show the plan, ask, then install"),
            ("--help", "Every command and option"),
        })
        {
            grid.AddRow(screen.Muted("$") + " " + screen.Strong($"{relight} {command}"), Markup.Escape(what));
        }

        screen.Console.Write(grid);
        screen.Line();
        screen.Line(screen.Muted("Only install, uninstall, restore and run --resolution change anything, and only after a yes."));
    }

    /// <summary>
    /// The full screen keeps to one blue: the letter-spaced name, then plain text, a bold heading with a
    /// thin rule, plain commands behind a dim prompt sign and dim notes. No italics: the old Windows console has none.
    /// </summary>
    private static void Full(Screen screen, string version, string relight)
    {
        var indent = new string(' ', Emblem.Indent);
        Emblem.Render(screen);
        screen.Line(indent + Theme.Bold(Theme.Accent, string.Join(' ', "RELIGHT".ToCharArray())));
        screen.Line(indent + Markup.Escape(Tagline + "."));
        screen.Line(indent + screen.Muted($"v{version}  {screen.Glyphs.Separator}  every change can be undone"));
        screen.Line();
        const string heading = "GET STARTED ";
        var rule = string.Concat(Enumerable.Repeat(screen.Glyphs.Rule, Math.Max(3, Emblem.Width - heading.Length)));
        screen.Line(indent + Theme.Bold(heading) + Theme.Paint(Theme.Dim, rule));
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(Emblem.Indent + 2).PadRight(4)).AddColumn();
        foreach (var (command, what) in new[]
        {
            ("doctor", "check the game and this PC"),
            ("install", "show the plan, ask, then install"),
            ("--help", "every command and option"),
        })
        {
            grid.AddRow(Theme.Paint(Theme.Dim, "$") + " " + Markup.Escape($"{relight} {command}"), screen.Muted(what));
        }

        screen.Console.Write(grid);
        screen.Line();
        screen.Line(indent + screen.Muted("Only install, uninstall, restore and run --resolution"));
        screen.Line(indent + screen.Muted("change anything. Each one shows its plan and asks first."));
    }
}

/// <summary>
/// The emblem, drawn in characters, darker ones for dim light and denser ones for bright, coloured
/// along one blue ramp (eng/make-icon.py draws it; the icon comes from the Star Forge). Our own artwork.
/// </summary>
internal static class Emblem
{
    public const string Ramp = "-=+*#%@";
    public const int Indent = 2;

    private static readonly Lazy<string[]> Lines = new(RowsOf);

    /// <summary>The emblem's rows (the Star Forge, emblem-forge.txt), without trailing blanks.</summary>
    public static IReadOnlyList<string> Rows => Lines.Value;

    public static int Width => Lines.Value.Max(l => l.Length);

    /// <summary>The emblem's rows as embedded, without trailing blanks or empty lines.</summary>
    public static string[] RowsOf()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("emblem-forge.txt")!;
        using var reader = new StreamReader(stream);
        return [.. reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r', ' ')).Where(l => l.Length > 0)];
    }

    public static void Render(Screen screen)
    {
        screen.Line();
        foreach (var line in Lines.Value)
        {
            // One colour for each run of the same character.
            var markup = new System.Text.StringBuilder(new string(' ', Indent));
            for (var i = 0; i < line.Length;)
            {
                var end = i;
                while (end < line.Length && line[end] == line[i])
                {
                    end++;
                }

                var shade = Ramp.IndexOf(line[i], StringComparison.Ordinal);
                var run = line[i..end];
                markup.Append(shade < 0 ? run : shade == Ramp.Length - 1 ? Theme.Bold(Theme.Emblem[shade], run) : Theme.Paint(Theme.Emblem[shade], run));
                i = end;
            }

            screen.Line(markup.ToString());
        }

        screen.Line();
    }
}

/// <summary>What `relight status` shows.</summary>
internal static class StatusView
{
    public static void Render(Screen screen, GameState state)
    {
        screen.Heading("Game");
        var game = Grid();
        game.AddRow(screen.Muted("Game"), Markup.Escape(state.GameName));
        if (!state.Location.Found)
        {
            game.AddRow(screen.Muted("Folder"), Mark(screen, CheckStatus.Fail) + " " + Markup.Escape(state.Location.Detail));
            screen.Console.Write(game);
            screen.Line();
            screen.Line(screen.Muted("Install the game from Steam, or point at it with --game-dir <folder>."));
            return;
        }

        game.AddRow(screen.Muted("Folder"), Markup.Escape(state.Location.Path!));
        game.AddRow(string.Empty, screen.Muted(state.Location.Detail));
        var exeStatus = state.Exe switch
        {
            { Kind: ExeKind.Known, Supported: true } => CheckStatus.Pass,
            { Kind: ExeKind.Known } => CheckStatus.Warn,
            _ => CheckStatus.Fail,
        };
        game.AddRow(screen.Muted("Exe"), Mark(screen, exeStatus) + " " + Markup.Escape(state.Exe.Label));
        if (state.Exe.Sha256 is { } hash)
        {
            game.AddRow(screen.Muted("Fingerprint"), Markup.Escape($"{hash[..8]}...{hash[^8..]}  ({state.Exe.Size.ToString("N0", CultureInfo.InvariantCulture)} bytes)"));
        }

        var bink = state.Bink.Kind switch
        {
            BinkKind.Original => "the game's own",
            BinkKind.RelightProxy => "Relight's loader",
            BinkKind.ForeignProxy => Mark(screen, CheckStatus.Fail) + " another mod's loader",
            BinkKind.Missing => Mark(screen, CheckStatus.Fail) + " missing",
            BinkKind.Other => Mark(screen, state.Exe.Supported ? CheckStatus.Fail : CheckStatus.Warn) + " not the game's own (another export table)",
            _ => Mark(screen, CheckStatus.Fail) + " not a 32-bit library",
        };
        game.AddRow(screen.Muted("Video library"), bink + (state.Bink.Sha256 is { } binkHash ? Markup.Escape($"  ({binkHash[..8]}...{binkHash[^8..]})") : string.Empty));
        game.AddRow(screen.Muted("Running"), state.GameRunning ? Mark(screen, CheckStatus.Warn) + " yes" : "no");
        screen.Console.Write(game);

        screen.Line();
        screen.Heading("Relight");
        var relight = Grid();
        var info = state.Relight;
        var mark = info.Status switch
        {
            RelightStatus.Installed => Mark(screen, CheckStatus.Pass) + " ",
            RelightStatus.NotInstalled => string.Empty,
            RelightStatus.Damaged => Mark(screen, CheckStatus.Fail) + " ",
            _ => Mark(screen, CheckStatus.Warn) + " ",
        };
        relight.AddRow(screen.Muted("State"), mark + Markup.Escape(info.Summary));
        if (info.Status != RelightStatus.NotInstalled)
        {
            relight.AddRow(screen.Muted("Widescreen"), Markup.Escape(info.Wide ?? "off"));
            relight.AddRow(screen.Muted("Save fix"), info.SaveFix switch
            {
                1 => StatusView.Mark(screen, CheckStatus.Warn) + " ON (experimental; it can damage saves if it is wrong for this game)",
                2 => "observing (changes nothing)",
                _ => "off",
            });
            relight.AddRow(screen.Muted("HUD"), info.Wide is null ? "the game's own layout (no widescreen)" : !info.Hud ? "the game's own layout (top-left at widescreen)"
                : info.LastRun.HudOffByGuard(state.GameRunning) ? "pinned to the screen edges in relight.cfg, but switched off by the crash guard until 'relight install' is run"
                : info.InterfaceScale >= 2 ? $"enlarged x{info.InterfaceScale} with the interface, and pinned to the screen edges"
                : "pinned to the screen edges");
            if (info.InterfaceScale != 0)
            {
                relight.AddRow(screen.Muted("Interface"), info.LastRun.HudOffByGuard(state.GameRunning) ? $"{(info.InterfaceScale == 1 ? "observing" : $"enlarged x{info.InterfaceScale}")} in relight.cfg, but switched off by the crash guard until 'relight install --ui-scale {(info.InterfaceScale == 1 ? "observe" : "on")}' is run"
                    : info.InterfaceScale == 1 ? "original size, observed (the log lists each panel the game builds)"
                    : StatusView.Mark(screen, CheckStatus.Warn) + $" enlarged x{info.InterfaceScale} (experimental; does not work yet: clicks missed the buttons in its first real run; 'relight install --ui-scale off' puts it right)");
            }
        }

        // Set apart from the row above and named: directly under "HUD" they read as if they were about the HUD.
        if (info.Problems.Count > 0)
        {
            relight.AddEmptyRow();
        }

        for (var i = 0; i < info.Problems.Count; i++)
        {
            relight.AddRow(i == 0 ? screen.Muted("Problems") : string.Empty, Markup.Escape(info.Problems[i]));
        }

        if (info.Notes.Count > 0)
        {
            relight.AddEmptyRow();
        }

        for (var i = 0; i < info.Notes.Count; i++)
        {
            relight.AddRow(i == 0 ? screen.Muted("Notes") : string.Empty, screen.Muted(info.Notes[i]));
        }

        if (info.Problems.Count + info.Notes.Count > 0 && info.Status != RelightStatus.NotInstalled)
        {
            relight.AddEmptyRow();
        }

        if (info.Status != RelightStatus.NotInstalled)
        {
            var run = Relight.Core.Changes.LastRun.Check(state);
            relight.AddRow(screen.Muted("Last game start"), Mark(screen, run.Status) + " " + Markup.Escape(run.Detail));
            if (info.DataFolder is not null)
            {
                relight.AddRow(screen.Muted("Record and backups"), Markup.Escape(info.DataFolder));
            }
        }

        screen.Console.Write(relight);

        screen.Line();
        screen.Heading("Other mods");
        var mods = new Grid().AddColumn(new GridColumn().PadLeft(2));
        if (state.Components.Count == 0)
        {
            mods.AddRow("none found");
        }

        foreach (var component in state.Components)
        {
            var status = component.Kind switch
            {
                SignatureKind.Conflict => CheckStatus.Fail,
                SignatureKind.Loader => CheckStatus.Warn,
                _ => CheckStatus.Skip,
            };
            mods.AddRow(Mark(screen, status) + " " + Markup.Escape(component.Name));
            mods.AddRow("    " + screen.Muted(component.Note));
        }

        screen.Console.Write(mods);

        screen.Line();
        screen.Heading("Settings");
        var settings = Grid();
        if (!state.IniExists)
        {
            settings.AddRow(screen.Muted("swkotor.ini"), "not written yet (start the game once)");
        }
        else
        {
            foreach (var setting in state.Settings)
            {
                settings.AddRow(screen.Muted(setting.Key), Markup.Escape(setting.Value ?? "(not set)"));
            }
        }

        settings.AddRow(screen.Muted("Compatibility flags"), Markup.Escape(state.CompatibilityFlagsOfOtherKind ? "(another kind of registry value: not read, left alone)" : state.CompatibilityFlags ?? "(none)"));
        if (state.Display.Current is { } now)
        {
            settings.AddRow(screen.Muted("Screen now"), Markup.Escape($"{now.Width}x{now.Height} at {now.RefreshRate} Hz"));
        }

        screen.Console.Write(settings);

        if (state.Simulated)
        {
            screen.Line();
            screen.Line(screen.Muted("Not on Windows: registry and running-game checks are simulated."));
        }
    }

    internal static string Mark(Screen screen, CheckStatus status)
    {
        var (glyph, color) = status switch
        {
            CheckStatus.Pass => (screen.Glyphs.Pass, Theme.Ok),
            CheckStatus.Warn => (screen.Glyphs.Warn, Theme.Warn),
            CheckStatus.Fail => (screen.Glyphs.Fail, Theme.Fail),
            _ => (screen.Glyphs.Skip, Theme.Muted),
        };
        return screen.Rich ? Theme.Bold(color, glyph) : Markup.Escape(glyph);
    }

    private static Grid Grid() => new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
}

/// <summary>What `relight doctor` shows.</summary>
internal static class DoctorView
{
    public static void Render(
        Screen screen,
        DoctorReport report,
        string heading = "Health checks",
        string good = "Everything looks good.",
        string warned = "No blocking problems. {0} thing(s) worth a look.",
        string failed = "{0} problem(s) to fix before Relight could change this game.")
    {
        screen.Heading(heading);
        var grid = new Grid()
            .AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(1))
            .AddColumn(new GridColumn().NoWrap().PadRight(3))
            .AddColumn();
        foreach (var check in report.Checks)
        {
            grid.AddRow(StatusView.Mark(screen, check.Status), Markup.Escape(check.Title), Markup.Escape(check.Detail));
            if (check.Advice is not null && check.Status is CheckStatus.Warn or CheckStatus.Fail)
            {
                grid.AddRow(string.Empty, string.Empty, screen.Muted(check.Advice));
            }
        }

        screen.Console.Write(grid);
        screen.Line();

        var fails = report.Checks.Count(c => c.Status == CheckStatus.Fail);
        var warns = report.Checks.Count(c => c.Status == CheckStatus.Warn);
        var summary = fails > 0
            ? string.Format(CultureInfo.InvariantCulture, failed, fails)
            : warns > 0 ? string.Format(CultureInfo.InvariantCulture, warned, warns) : good;
        var color = fails > 0 ? Theme.Fail : warns > 0 ? Theme.Warn : Theme.Ok;
        screen.Line(screen.Rich ? Theme.Bold(color, summary) : Markup.Escape(summary));
    }
}

/// <summary>What `relight about` shows.</summary>
internal static class AboutView
{
    public static void Render(Screen screen, Output.AboutInfo info)
    {
        screen.Line($"{screen.Strong("Relight")} {screen.Muted(info.Version)}{(info.Commit.Length == 0 ? string.Empty : screen.Muted("  commit " + info.Commit))}");
        screen.Line("Fixes for the Steam version of Star Wars: Knights of the Old Republic on modern Windows PCs:");
        screen.Line("a graphics fix for current drivers, crash guards, widescreen. Every change can be undone.");
        screen.Line("Free software under the GNU General Public License, version 3. There is no warranty.");
        screen.Line();
        screen.Heading("Inside this copy");
        var inside = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
        if (info.DeveloperBuild)
        {
            inside.AddRow(StatusView.Mark(screen, CheckStatus.Fail) + " " + screen.Strong("Developer build"), Markup.Escape("Made without the loader. It can inspect a game but cannot install anything."));
        }

        foreach (var item in info.Bundled)
        {
            inside.AddRow(screen.Strong(Markup.Escape(item.Name)), Markup.Escape($"{(item.Id == "loader" ? "format " : string.Empty)}{item.Version}, {item.Licence}, {item.Size.ToString("N0", CultureInfo.InvariantCulture)} bytes"));
            inside.AddRow(string.Empty, screen.Muted("sha256 " + item.Sha256));
        }

        screen.Console.Write(inside);
        screen.Line();
        screen.Heading("Built on the work of");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
        foreach (var credit in info.Credits)
        {
            grid.AddRow(screen.Strong(credit.Who), Markup.Escape($"{credit.Work} ({credit.Licence})"));
            grid.AddRow(string.Empty, screen.Muted(credit.Use));
        }

        screen.Console.Write(grid);
        screen.Line();
        screen.Heading("Good to know");
        screen.Line("  Relight contains no game files and needs your own copy of the game from Steam.");
        screen.Line("  It never uses the network, never asks for administrator rights, and never edits the game's exe.");
        screen.Line("  'relight about --licenses' prints the licence texts of what it installs.");
        screen.Line("  Not affiliated with or endorsed by Lucasfilm, Disney, BioWare, Aspyr or Valve.");
        screen.Line(screen.Muted("  Star Wars and Knights of the Old Republic are trademarks of their owners."));
    }
}

/// <summary>What install, uninstall and restore show: the plan before, the outcome after.</summary>
internal static class ChangeView
{
    public static void Plan(Screen screen, Proposal proposal, bool detailed = false)
    {
        screen.Heading(proposal.Title);
        var head = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(3)).AddColumn();
        head.AddRow(screen.Muted("Game folder"), Markup.Escape(proposal.GamePath ?? "(not found)"));
        if (proposal.DataFolder is not null)
        {
            head.AddRow(screen.Muted("Data folder"), Markup.Escape(proposal.DataFolder));
        }

        screen.Console.Write(head);
        screen.Line();
        screen.Heading("Plan");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(1)).AddColumn();
        for (var i = 0; i < proposal.Steps.Count; i++)
        {
            var step = proposal.Steps[i];
            var number = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(2);
            grid.AddRow(screen.Rich ? Theme.Bold(Theme.Accent, number) : number, step.AlreadyDone ? screen.Muted(step.Text + "  (already so)") : Markup.Escape(step.Text));
        }

        screen.Console.Write(grid);
        if (detailed && proposal.Details.Count > 0)
        {
            screen.Line();
            screen.Heading("Exactly");
            foreach (var line in proposal.Details)
            {
                // Plain lines, never wrapped by the table layout: these are meant to be compared and copied.
                screen.Console.Profile.Out.Writer.WriteLine("  " + line);
            }
        }

        Notes(screen, proposal.Notes);
        screen.Line();
        screen.Line(screen.Muted(proposal.Promise));
    }

    public static void Result(Screen screen, ChangeReport report, Verbosity verbosity, Relight.Core.ExitCode code)
    {
        var printed = report.Plan.Count > 0 && report.Refusals.Count == 0 && report.Outcome != "nothing-to-do" && verbosity != Verbosity.Quiet;
        if (report.Refusals.Count > 0)
        {
            screen.Heading("Refused");
            Marked(screen, report.Refusals, CheckStatus.Fail);
            printed = true;
        }

        if (verbosity != Verbosity.Quiet && report.Done.Count > 0)
        {
            screen.Line();
            screen.Heading("Done");
            Marked(screen, report.Done, CheckStatus.Pass);
            printed = true;
        }

        if (report.Problems.Count > 0)
        {
            if (printed)
            {
                screen.Line();
            }

            screen.Heading("Problems");
            Marked(screen, report.Problems, CheckStatus.Fail);
            printed = true;
        }

        var color = code switch
        {
            Relight.Core.ExitCode.Ok => Theme.Ok,
            Relight.Core.ExitCode.Cancelled => Theme.Warn,
            _ => Theme.Fail,
        };
        if (printed)
        {
            screen.Line();
        }

        screen.Line(screen.Rich ? Theme.Bold(color, report.Summary) : Markup.Escape(report.Summary));
    }

    private static void Marked(Screen screen, IReadOnlyList<string> lines, CheckStatus status)
    {
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(1)).AddColumn();
        foreach (var line in lines)
        {
            grid.AddRow(StatusView.Mark(screen, status), Markup.Escape(line));
        }

        screen.Console.Write(grid);
    }

    private static void Notes(Screen screen, IReadOnlyList<string> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        screen.Line();
        screen.Heading("Good to know");
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadLeft(2).PadRight(1)).AddColumn();
        foreach (var note in notes)
        {
            grid.AddRow(Markup.Escape(screen.Glyphs.Bullet), Markup.Escape(note));
        }

        screen.Console.Write(grid);
    }
}
