using Interviewer.Core.Sessions;
using Xunit;

namespace Interviewer.Tests;

public partial class RepoConsistencyTests
{
    [Fact]
    public void PitchQuestion_equals_the_texts_of_the_pitch_workflow()
    {
        var workflow = File.ReadAllText(Path.Combine(Root, "workflows", "pitch.md"));

        Assert.Contains($"- `en`: `{PitchQuestion.English}`", workflow, StringComparison.Ordinal);
        Assert.Contains($"- `pt-BR`: `{PitchQuestion.Portuguese}`", workflow, StringComparison.Ordinal);
    }
}
