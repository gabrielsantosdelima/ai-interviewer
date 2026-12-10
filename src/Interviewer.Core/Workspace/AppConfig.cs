namespace Interviewer.Core.Workspace;

/// <summary>me/config.json (spec 5.1). Missing fields fall back to these defaults.</summary>
public sealed record AppConfig
{
    public int SchemaVersion { get; set; } = 1;
    public string Language { get; set; } = "en";
    public BudgetConfig Budget { get; set; } = new();
    public ScoreWeights ScoreWeights { get; set; } = new();
    public VoiceConfig Voice { get; set; } = new();
}

public sealed record BudgetConfig
{
    public int TotalMinutes { get; set; } = 30;
    public int FeedbackReserveMinutes { get; set; } = 3;
    public int MinQuestions { get; set; } = 20;
    public int MaxQuestions { get; set; } = 30;
    public int DefaultSecondsPerQuestion { get; set; } = 50;
}

public sealed record ScoreWeights
{
    public int Pitch { get; set; } = 20;
    public int Interview { get; set; } = 80;
}

/// <summary>Optional `voice` section of me/config.json: browser speech preferences. Absent means these defaults.</summary>
public sealed record VoiceConfig
{
    public bool Enabled { get; set; } = true;
    public bool SpeakQuestions { get; set; } = true;
    public bool CloudSpeechConsent { get; set; }
}
