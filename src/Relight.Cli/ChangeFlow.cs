using Relight.Cli.Output;
using Relight.Cli.Terminal;
using Relight.Core;
using Relight.Core.Changes;

namespace Relight.Cli;

/// <summary>How much to print.</summary>
internal enum Verbosity
{
    Quiet,
    Normal,
    Detailed,
}

/// <summary>The options every changing command shares.</summary>
internal sealed record ChangeSwitches(bool Json, bool NoColor, bool DryRun, bool Yes, bool NoInput, Verbosity Verbosity);

/// <summary>What a changing command reports: its plan, and what came of it.</summary>
internal sealed record ChangeReport(
    string Outcome,
    string Summary,
    IReadOnlyList<PlanStep> Plan,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Refusals,
    IReadOnlyList<string> Done,
    IReadOnlyList<string> Problems);

/// <summary>What a changing command wants done, worked out before anything is touched.</summary>
internal sealed record Proposal(
    string Title,
    string? GamePath,
    string? DataFolder,
    IReadOnlyList<PlanStep> Steps,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Refusals,
    string? NothingToDo,
    string Promise,
    string Success,
    string Fingerprint,
    IReadOnlyList<string> Details);

/// <summary>
/// The one path every changing command takes: plan, show, confirm, apply (docs/safety.md, rule 3).
/// Nothing is changed before the user has seen the plan and said yes, or passed --yes.
/// </summary>
internal static class ChangeFlow
{
    /// <param name="jsonReport">With --json: receives the report instead of it being printed (a command that wraps it in its own result, as run does).</param>
    /// <param name="afterUnlock">Work that can only be done once the lock is let go (the purge removes the data folder that holds the lock's file); it sees the result and may turn it into another, before anything is reported (H-C40).</param>
    public static int Run(AppHost host, string command, ChangeSwitches switches, Func<Proposal> propose, Func<ChangeResult> apply, string lockFolder, Action<ChangeReport>? jsonReport = null, Func<ChangeResult, ChangeResult>? afterUnlock = null)
    {
        var screen = Screen.For(host.Out, host, switches.NoColor);
        var proposal = propose();
        int Finish(ExitCode code, string outcome, string summary, ChangeResult? result = null)
        {
            var report = new ChangeReport(outcome, summary, proposal.Steps, proposal.Notes, proposal.Refusals, result?.Done ?? [], result?.Problems ?? []);
            if (switches.Json && jsonReport is not null)
            {
                jsonReport(report);
            }
            else if (switches.Json)
            {
                JsonOutput.Write(host.Out, host.Version, command, report);
            }
            else
            {
                ChangeView.Result(screen, report, switches.Verbosity, code);
            }

            return (int)code;
        }

        if (proposal.Refusals.Count > 0)
        {
            return Finish(ExitCode.Refused, "refused", "Nothing was changed.");
        }

        if (proposal.NothingToDo is not null)
        {
            return Finish(ExitCode.Ok, "nothing-to-do", proposal.NothingToDo);
        }

        // The plan is always shown before a question is asked: nobody says yes to something unseen.
        if (!switches.Json && (switches.Verbosity != Verbosity.Quiet || (!switches.Yes && !switches.DryRun)))
        {
            ChangeView.Plan(screen, proposal, switches.Verbosity == Verbosity.Detailed);
        }

        if (switches.DryRun)
        {
            return Finish(ExitCode.Ok, "dry-run", "Dry run: nothing was changed.");
        }

        if (!switches.Yes)
        {
            // Fail closed: without a person at a terminal there is nobody to ask.
            if (switches.Json || switches.NoInput || !host.InIsTerminal)
            {
                host.Error.WriteLine("Not confirmed. Run this in a terminal and answer the question, or add --yes.");
                return Finish(ExitCode.Refused, "refused", "Nothing was changed.");
            }

            host.Error.Write("Proceed? [y/N] ");
            var answer = host.In.ReadLine()?.Trim();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
            {
                return Finish(ExitCode.Cancelled, "cancelled", "Cancelled. Nothing was changed.");
            }
        }

        // Only here, after the yes, is a data folder named by RELIGHT_HOME created and marked (docs/safety.md, rule 2).
        host.Environment.ClaimDataFolder();
        ChangeResult result;
        using (var held = host.Lock.TryAcquire(lockFolder))
        {
            if (held is null)
            {
                host.Error.WriteLine("Another Relight is working on this game. Wait for it to finish.");
                return Finish(ExitCode.Refused, "refused", "Nothing was changed.");
            }

            // The question may have been on screen for a while: look again, and stop if anything moved.
            var again = propose();
            if (again.Refusals.Count > 0 || again.Fingerprint != proposal.Fingerprint)
            {
                proposal = again with { Refusals = again.Refusals.Count > 0 ? again.Refusals : ["The game folder changed while the question was on screen. Run the command again."] };
                return Finish(ExitCode.Refused, "refused", "Nothing was changed.");
            }

            result = apply();
        }

        if (afterUnlock is not null)
        {
            result = afterUnlock(result);
        }

        return result.Outcome switch
        {
            ChangeOutcome.Done => Finish(ExitCode.Ok, "done", proposal.Success, result),
            ChangeOutcome.Cancelled => Finish(ExitCode.Cancelled, "cancelled", "Cancelled while copying your saves. Nothing in the game folder was changed.", result),
            ChangeOutcome.RolledBack => Finish(ExitCode.Failure, "rolled-back", "It failed, and every change was undone. The game is as it was.", result),
            // An update that failed part-way put nothing back: it could not write something (the engine's own words
            // head its list). Everything else that ends here is a removal or an undo that could not finish.
            _ when result.Problems.Any(p => p.StartsWith(ChangeEngine.UpdateFailed, StringComparison.Ordinal)) => Finish(ExitCode.Incomplete, "incomplete", "Not everything could be written. See the list above; run the command again after fixing it.", result),
            _ => Finish(ExitCode.Incomplete, "incomplete", "Not everything could be put back. See the list above; run the command again after fixing it.", result),
        };
    }
}
