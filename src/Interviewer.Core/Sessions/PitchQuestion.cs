namespace Interviewer.Core.Sessions;

/// <summary>
/// The fixed pitch question, by session language. The texts are the ones of workflows/pitch.md step 4 (a consistency
/// test keeps them equal), so every surface asks the same thing.
/// </summary>
public static class PitchQuestion
{
    public const string English = "Tell me about yourself, your experience and the projects you have worked on, briefly.";

    public const string Portuguese = "Fale sobre você, suas experiências e projetos que já atuou de forma resumida.";

    public static string For(string language) => language == "pt-BR" ? Portuguese : English;
}
