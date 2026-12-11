using Interviewer.Core;
using Interviewer.Core.Budget;
using Interviewer.Core.Sessions;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Jobs;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Judgment;

/// <summary>
/// The host side of the web interview: asks the interviewer for a plan or the next question, and records what it proposes
/// through the Core (the host is the only writer). A reply the parser or the Core rejects goes back as a correction with
/// the issue lines verbatim, at most <see cref="MaxCorrections"/> times; then the job fails with those issues.
/// </summary>
public sealed class InterviewConductor(SessionService sessions, IInterviewerAgent agent, SessionLocks locks)
{
    public const int MaxCorrections = 2;

    /// <summary>Checks done before a plan job is created (409 instead of a failed job).</summary>
    public void CheckPlan(string id)
    {
        var session = sessions.Get(id);
        if (session.Phase != SessionPhase.Interview)
        {
            throw new BlockedException(
                $"the plan needs phase interview (session is in phase {WireNames.Of(session.Phase)}): save the job description first");
        }

        if (sessions.Store.LoadTranscript(id).Any(t => t.Phase == TurnPhase.Interview))
        {
            throw new BlockedException("the interview already started: the plan cannot be replaced");
        }
    }

    /// <summary>Checks done before a next-question job is created: open turn, stop verdict, no plan, pause.</summary>
    public void CheckNext(string id)
    {
        var session = sessions.Get(id);
        if (session.Phase != SessionPhase.Interview)
        {
            throw new BlockedException($"questions are asked in phase interview (session is in phase {WireNames.Of(session.Phase)})");
        }

        if (session.IsPaused)
        {
            throw new BlockedException($"session paused; resume it first");
        }

        if (sessions.Store.LoadPlan(id) is null)
        {
            throw new BlockedException("no interview plan yet: create it first (POST interview/plan)");
        }

        if (sessions.Store.LoadTranscript(id).FirstOrDefault(t => t.IsOpen) is { } open)
        {
            throw new BlockedException($"answer or skip {open.Id} first");
        }

        if (sessions.Budget(id).Verdict == BudgetVerdict.Stop)
        {
            throw new BlockedException("interview complete: the budget says stop; go to the evaluation");
        }
    }

    public async Task PlanAsync(Job job, string id, CancellationToken cancellationToken)
    {
        job.Status("planning", "Preparing the interview plan");
        var session = sessions.Get(id);
        var message = InterviewerMessages.PlanRequest(session, Docs(id, session));
        await ConverseAsync(job, id, message, reconstruct: null, "plan", async reply =>
        {
            using var lease = await locks.AcquireAsync(id, cancellationToken);
            var plan = sessions.SetPlan(id, reply.PlanJson!);
            job.Emit("plan", new PlanEvent(plan.Topics.Count));
        }, cancellationToken);
    }

    public async Task NextAsync(Job job, string id, CancellationToken cancellationToken)
    {
        job.Status("thinking", "Choosing the next question");
        var session = sessions.Get(id);
        var turns = sessions.Store.LoadTranscript(id);
        var budget = sessions.Budget(id);
        var last = turns.LastOrDefault(t => t.Phase == TurnPhase.Interview);
        var reconstruct = InterviewerMessages.Reconstruct(session, Docs(id, session), sessions.Store.LoadPlan(id), turns, budget);
        await ConverseAsync(job, id, InterviewerMessages.NextQuestion(last, budget), reconstruct, "question", async reply =>
        {
            var q = reply.Question!;
            AskResult asked;
            using (await locks.AcquireAsync(id, cancellationToken))
            {
                asked = sessions.Ask(id, new AskRequest(TurnPhase.Interview, q.Text, q.Kind, q.Topic, q.Difficulty, q.FollowUpOf));
            }

            // Ask returned: the turn is in transcript.json, so the question may be shown now.
            job.Emit("question", new QuestionEvent(asked.Turn, asked.Number, asked.Max));
        }, cancellationToken);
    }

    /// <summary>Skips the open interview turn, if any, and ends the interviewer conversation.</summary>
    public async Task<BudgetStatus> StopAsync(string id, CancellationToken cancellationToken)
    {
        using (await locks.AcquireAsync(id, cancellationToken))
        {
            if (sessions.Store.LoadTranscript(id).FirstOrDefault(t => t.IsOpen && t.Phase == TurnPhase.Interview) is { } open)
            {
                sessions.Answer(id, open.Id, text: null, skip: true);
            }
        }

        await agent.EndAsync(id);
        return sessions.Budget(id);
    }

    private async Task ConverseAsync(
        Job job,
        string id,
        string message,
        string? reconstruct,
        string expectedType,
        Func<AgentReply, Task> record,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> issues = [];
        for (var round = 0; round <= MaxCorrections; round++)
        {
            if (round > 0)
            {
                job.Status("correcting", $"Correcting the proposal ({round} of {MaxCorrections})");
                message = InterviewerMessages.Correction(issues);
            }

            var text = await agent.SendAsync(id, message, reconstruct, cancellationToken);
            var reply = AgentReplyParser.Parse(text, expectedType);
            if (!reply.Ok)
            {
                issues = reply.Issues;
                continue;
            }

            try
            {
                await record(reply);
                return;
            }
            catch (BlockedException ex)
            {
                issues = ex.Details.Count > 0 ? ex.Details : [ex.Message];
            }
        }

        throw ApiException.JudgmentFailed(
            $"the interviewer's {expectedType} was still rejected after {MaxCorrections} corrections; nothing was recorded",
            ProblemMapper.ToIssues(issues));
    }

    private SessionDocs Docs(string id, Session session) =>
        new(
            sessions.Store.ReadDoc(id, SessionStore.CvFileName) ?? string.Empty,
            session.Jd is null ? null : sessions.Store.ReadDoc(id, SessionStore.JdFileName),
            session.Extras is null ? null : sessions.Store.ReadDoc(id, SessionStore.ExtrasFileName));
}
