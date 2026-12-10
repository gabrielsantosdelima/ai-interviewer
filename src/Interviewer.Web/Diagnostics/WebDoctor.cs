using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;

namespace Interviewer.Web.Diagnostics;

/// <summary>
/// The checks of `interviewer doctor` (shared through <see cref="DoctorChecks"/>) as the web API's items. Checks of the
/// judgment engine (claude, the local tool, workspace inside the repo) are added by the judgment-host phase. Nothing here
/// checks speech: voice depends only on the browser.
/// </summary>
public static class WebDoctor
{
    public static IReadOnlyList<DoctorItem> Run(WorkspacePaths paths) =>
        [.. DoctorChecks.All(paths).Select(c => new DoctorItem(c.Name, c.Ok, c.Message, c.Fix))];
}
