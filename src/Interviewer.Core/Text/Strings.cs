namespace Interviewer.Core.Text;

/// <summary>Report and history titles in the supported languages (en, pt-BR).</summary>
public static class Strings
{
    private static readonly Dictionary<string, (string En, string PtBr)> Table = new(StringComparer.Ordinal)
    {
        ["attempt"] = ("Attempt", "Tentativa"),
        ["overall"] = ("Overall", "Geral"),
        ["pitch"] = ("Pitch", "Pitch"),
        ["interview"] = ("Technical interview", "Entrevista técnica"),
        ["interview_short"] = ("Interview", "Entrevista"),
        ["progress"] = ("Progress", "Evolução"),
        ["alerts"] = ("Alerts", "Alertas"),
        ["history"] = ("History", "Histórico"),
        ["criterion"] = ("Criterion", "Critério"),
        ["weight"] = ("Weight", "Peso"),
        ["score"] = ("Score", "Nota"),
        ["points"] = ("Points", "Pontos"),
        ["justification"] = ("Justification", "Justificativa"),
        ["evidence"] = ("Evidence", "Evidências"),
        ["inconsistencies"] = ("Possible inconsistencies", "Possíveis inconsistências"),
        ["strengths"] = ("Strengths", "Pontos fortes"),
        ["improvements"] = ("What to fix", "O que corrigir"),
        ["topic_plan"] = ("Topic plan", "Plano de tópicos"),
        ["per_question"] = ("Question by question", "Pergunta a pergunta"),
        ["skipped"] = ("(skipped)", "(pulada)"),
        ["first_attempt"] = ("First attempt", "Primeira tentativa"),
        ["date"] = ("Date", "Data"),
        ["id"] = ("Id", "Id"),
        ["label"] = ("Label", "Rótulo"),
        ["delta"] = ("Δ", "Δ"),
        ["questions"] = ("Questions", "Perguntas"),
        ["min"] = ("Min", "Mín."),
        ["weakest"] = ("Weakest criterion", "Critério mais fraco"),
        ["no_attempts"] = ("No attempts yet.", "Nenhuma tentativa ainda."),
        ["trend"] = ("Trend", "Tendência"),
        ["target"] = ("target", "meta"),
        ["active"] = ("active", "ativo"),
        ["over_target"] = ("over target", "acima da meta"),
        ["rubric"] = ("rubric", "rubrica"),
        ["question"] = ("Question", "Pergunta"),
        ["answer"] = ("Answer", "Resposta"),
        ["note"] = ("Note", "Comentário"),
        ["better_answer"] = ("Better answer", "Resposta melhor"),
        ["topic"] = ("Topic", "Tópico"),
        ["source"] = ("Source", "Fonte"),
        ["priority"] = ("Priority", "Prioridade"),
        ["kind"] = ("Type", "Tipo"),
        ["difficulty"] = ("Diff.", "Dif."),
        ["time"] = ("Time", "Tempo"),
        ["severity"] = ("severity", "severidade"),
        ["clarifying"] = ("Clarifying question", "Pergunta de esclarecimento"),
        ["compared_with"] = ("Compared with", "Comparado com"),
        ["alert_injection"] = ("Possible prompt injection in", "Possível injeção de prompt em"),
        ["alert_below_min"] = ("below minimum questions", "abaixo do mínimo de perguntas"),
        ["alert_stopped"] = ("stopped by the candidate", "encerrada pelo candidato"),
        ["alert_skipped"] = ("skipped questions", "perguntas puladas"),
        ["alert_abandoned"] = ("session abandoned", "sessão abandonada"),
        ["alert_voice_edited"] = (
            "Pitch answered by voice; the candidate edited the transcript before submitting.",
            "Pitch respondido por voz; o candidato editou a transcrição antes de enviar."),
    };

    public static string Get(string key, string language)
    {
        if (!Table.TryGetValue(key, out var pair))
        {
            return key;
        }

        return string.Equals(language, "pt-BR", StringComparison.Ordinal) ? pair.PtBr : pair.En;
    }
}
