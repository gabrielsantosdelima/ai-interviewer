using System.Text.RegularExpressions;
using Interviewer.Core;
using Interviewer.Core.Cv;
using Interviewer.Core.Json;
using Interviewer.Core.Workspace;
using Interviewer.Web.Dtos;
using Interviewer.Web.Errors;
using Interviewer.Web.Http;
using Interviewer.Web.Sessions;

namespace Interviewer.Web.Endpoints;

public static partial class CvEndpoints
{
    private const string PastedFileName = "cv-pasted.md";

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/cv", (WorkspacePaths paths) =>
        {
            if (!File.Exists(paths.CvText) || !File.Exists(paths.CvMeta))
            {
                throw ApiException.NotFound("no CV imported yet");
            }

            var meta = JsonDefaults.Deserialize<CvMeta>(File.ReadAllText(paths.CvMeta))
                ?? throw new InterviewerException($"{paths.CvMeta}: file is empty or null; import the CV again");
            return Api.Ok(new CvResponse(meta, File.ReadAllText(paths.CvText)));
        });

        api.MapPost("/cv", async (HttpContext context, WorkspacePaths paths, SessionLocks locks, TimeProvider clock) =>
        {
            RequestBody.LimitBody(context, RequestBody.UploadLimit);
            if (!context.Request.HasFormContentType)
            {
                throw ApiException.UnsupportedMediaType("send the CV as multipart/form-data with the field 'file'");
            }

            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            var file = form.Files.GetFile("file") ?? throw ApiException.BadRequest("the multipart field 'file' is required");
            if (file.Length > CvImporter.DefaultMaxFileBytes)
            {
                throw ApiException.TooLarge($"the CV file is larger than {CvImporter.DefaultMaxFileBytes / (1024 * 1024)} MB");
            }

            using var lease = await locks.AcquireAsync(SessionLocks.Workspace, context.RequestAborted);
            RequireWorkspace(paths);
            Directory.CreateDirectory(paths.TmpDir);

            // The client's file name is never used as a path: the temp file is a GUID plus a sanitized extension.
            var tmp = Path.Combine(paths.TmpDir, $"upload-{Guid.NewGuid():N}{SafeExtension(file.FileName)}");
            try
            {
                await using (var target = File.Create(tmp))
                {
                    await file.CopyToAsync(target, context.RequestAborted);
                }

                var result = CvImporter.Import(paths, tmp, clock);
                return Respond(paths, result, DisplayName(file.FileName));
            }
            finally
            {
                TryDelete(tmp);
            }
        });

        api.MapPost("/cv/text", async (HttpContext context, WorkspacePaths paths, SessionLocks locks, TimeProvider clock) =>
        {
            var body = await RequestBody.ReadJsonAsync<TextRequest>(context);
            using var lease = await locks.AcquireAsync(SessionLocks.Workspace, context.RequestAborted);
            RequireWorkspace(paths);
            Directory.CreateDirectory(paths.TmpDir);
            var tmp = Path.Combine(paths.TmpDir, PastedFileName);
            try
            {
                await File.WriteAllTextAsync(tmp, body.Text ?? string.Empty, context.RequestAborted);
                var result = CvImporter.Import(paths, tmp, clock);
                return Respond(paths, result, "pasted text");
            }
            finally
            {
                TryDelete(tmp);
            }
        });
    }

    private static void RequireWorkspace(WorkspacePaths paths)
    {
        if (!File.Exists(paths.ConfigFile))
        {
            throw new BlockedException($"workspace not initialized: {paths.ConfigFile} is missing; initialize the workspace first");
        }
    }

    /// <summary>A too-short CV is a 422 (the Core wrote nothing). Otherwise the stored meta gets the name the user knows the file by.</summary>
    private static IResult Respond(WorkspacePaths paths, CvImportResult result, string displayName)
    {
        if (result.TooShort)
        {
            throw new BlockedException(
                $"CV text too short: {result.Meta.Words} words extracted, fewer than {CvImporter.MinNonBlankChars} non-blank characters",
                ["file: use a text-based PDF or DOCX, or paste the CV text instead"]);
        }

        var meta = result.Meta with { SourceName = displayName };
        AtomicFile.WriteAllText(paths.CvMeta, JsonDefaults.Serialize(meta));
        return Api.Ok(result with { Meta = meta });
    }

    /// <summary>Only the base name of the client's file, without control characters, for display.</summary>
    private static string DisplayName(string? clientName)
    {
        var name = Path.GetFileName((clientName ?? string.Empty).Replace('\\', '/'));
        name = string.Concat(name.Where(ch => !char.IsControl(ch)));
        name = name.Length > 120 ? name[..120] : name;
        return name.Length == 0 ? "upload" : name;
    }

    private static string SafeExtension(string? clientName)
    {
        var ext = Path.GetExtension(DisplayName(clientName)).ToLowerInvariant();
        return SimpleExtension().IsMatch(ext) ? ext : ".bin";
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a leftover in me/tmp is harmless.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort, as above.
        }
    }

    [GeneratedRegex(@"^\.[a-z0-9]{1,8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SimpleExtension();
}
