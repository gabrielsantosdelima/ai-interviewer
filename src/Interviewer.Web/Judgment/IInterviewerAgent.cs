namespace Interviewer.Web.Judgment;

/// <summary>
/// The interviewer model behind the web host. It only proposes (plan, question) as text replies; the host parses them and
/// records them through the Core. One conversation per session.
/// </summary>
public interface IInterviewerAgent
{
    /// <summary>
    /// Sends <paramref name="message"/> to the session's conversation and returns the model's reply text. When the
    /// conversation has to be started (first use, idle shutdown, crash, host restart), <paramref name="reconstruct"/> (if
    /// given) is sent first in the same message so the new conversation knows the recorded state.
    /// </summary>
    Task<string> SendAsync(string sessionId, string message, string? reconstruct, CancellationToken cancellationToken);

    /// <summary>Ends the session's conversation (interview over or session terminal). No-op when there is none.</summary>
    Task EndAsync(string sessionId);
}
