using Interviewer.Core.Json;

namespace Interviewer.Cli;

/// <summary>Colored stdout helpers; color only when the context allows it.</summary>
public sealed class Output(CliContext ctx)
{
    public void Line(string text = "") => ctx.Out.WriteLine(text);

    public void Ok(string text) => ctx.Out.WriteLine(Paint(text, "32"));

    public void Warn(string text) => ctx.Out.WriteLine(Paint(text, "33"));

    public void Bad(string text) => ctx.Out.WriteLine(Paint(text, "31"));

    public string Paint(string text, string ansiCode) =>
        ctx.ColorEnabled ? $"\u001b[{ansiCode}m{text}\u001b[0m" : text;

    public void Json<T>(T value) => ctx.Out.WriteLine(JsonDefaults.Serialize(value));
}
