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
