using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace JobRadar.Api.Features.Resumes;

internal static class ResumePdf
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<IResult> Export(string latex, CancellationToken ct)
    {
        if (!await Gate.WaitAsync(0, ct)) return Results.Json(new { code = "busy" }, statusCode: 429);
        DirectoryInfo? work = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            work = Directory.CreateTempSubdirectory("jobradar-resume-");
            await File.WriteAllTextAsync(Path.Combine(work.FullName, "resume.tex"), latex, timeout.Token);
            var compiled = await Run("pdflatex", work.FullName,
                ["-no-shell-escape", "-interaction=batchmode", "-halt-on-error", "resume.tex"], timeout.Token);
            var pdf = new FileInfo(Path.Combine(work.FullName, "resume.pdf"));
            if (compiled.ExitCode != 0 || !pdf.Exists || pdf.Length is <= 0 or > 10000000)
                return Unavailable("compile", 422);
            var inspected = await Run("pdfinfo", work.FullName, ["resume.pdf"], timeout.Token);
            var pages = Regex.Match(inspected.Output, @"(?m)^Pages:[ \t]+([0-9]+)[ \t]*\r?$");
            if (inspected.ExitCode != 0 || !int.TryParse(pages.Groups[1].Value, out var count))
                return Unavailable("inspect", 422);
            if (count != 1) return Results.Json(new { code = "pages", pages = count }, statusCode: 422);
            return Results.File(await File.ReadAllBytesAsync(pdf.FullName, timeout.Token), "application/pdf", "curriculo.pdf");
        }
        catch (Win32Exception) { return Unavailable("tools", 503); }
        catch (IOException) { return Unavailable("io", 503); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Unavailable("timeout", 422); }
        finally
        {
            try { work?.Delete(true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { Gate.Release(); }
        }
    }

    private static IResult Unavailable(string code, int status) => Results.Json(new { code }, statusCode: status);

    private static async Task<(int ExitCode, string Output)> Run(string tool, string directory,
        string[] arguments, CancellationToken ct)
    {
        var start = new ProcessStartInfo(tool)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["LC_ALL"] = "C";
        start.Environment["openin_any"] = "p";
        start.Environment["openout_any"] = "p";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        try
        {
            await process.WaitForExitAsync(ct);
            await error;
            return (process.ExitCode, await output);
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
