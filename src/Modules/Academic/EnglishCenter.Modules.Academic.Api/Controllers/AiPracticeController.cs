using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EnglishCenter.BuildingBlocks.Security;
using EnglishCenter.Modules.Academic.Application.Assignments;
using EnglishCenter.Modules.Academic.Application.Practice;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace EnglishCenter.Modules.Academic.Api.Controllers;

[ApiController, Route("api/ai-practice"), Authorize(Roles = Roles.Student), AcademicErrors]
public sealed class AiPracticeController(CourseworkAccess access, IHttpClientFactory clients,
    IConfiguration configuration) : ControllerBase
{
    private const int MaxJsonBytes = 32 * 1024;
    private static readonly SemaphoreSlim Uploads = new(4, 4);
    private const string Wav = "audio/wav";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true
    };

    private sealed class GrammarRequest
    {
        public required string Text { get; init; }
    }

    private sealed class Correction
    {
        public required string CorrectedText { get; init; }
        public required string Model { get; init; }
    }

    private sealed class Transcript
    {
        public required string Text { get; init; }
        public required string Model { get; init; }
    }

    private sealed class Scores
    {
        public required double Accuracy { get; init; }
        public required double? Fluency { get; init; }
        public required double? Prosodic { get; init; }
        public required string Model { get; init; }
    }

    [HttpPost("grammar"), Consumes("application/json"), RequestSizeLimit(MaxJsonBytes)]
    public Task<IActionResult> Grammar(CancellationToken ct) =>
        PracticeAsync<Correction>("grammar", MaxJsonBytes,
            r => !string.IsNullOrWhiteSpace(r.CorrectedText) && !string.IsNullOrWhiteSpace(r.Model), ct);

    [HttpPost("transcribe"), Consumes(Wav), RequestSizeLimit(PracticeWave.MaxBytes)]
    public Task<IActionResult> Transcribe(CancellationToken ct) =>
        PracticeAsync<Transcript>("transcribe", PracticeWave.MaxBytes,
            r => !string.IsNullOrWhiteSpace(r.Text) && !string.IsNullOrWhiteSpace(r.Model), ct);

    [HttpPost("pronunciation"), Consumes(Wav), RequestSizeLimit(PracticeWave.MaxBytes)]
    public Task<IActionResult> Pronunciation(CancellationToken ct) =>
        PracticeAsync<Scores>("pronunciation", PracticeWave.MaxBytes,
            r => r.Accuracy is >= 0 and <= 10 && r.Fluency is null or >= 0 and <= 10 &&
                 r.Prosodic is null or >= 0 and <= 10 && !string.IsNullOrWhiteSpace(r.Model), ct);

    private async Task<IActionResult> PracticeAsync<T>(string path, int limit, Func<T, bool> valid, CancellationToken ct)
    {
        await access.EnsureActiveAsync(ct);
        var key = configuration["AiPractice:ApiKey"];
        var url = configuration["AiPractice:BaseUrl"] ?? "http://127.0.0.1:8011/";
        if (string.IsNullOrWhiteSpace(key) || key.Any(c => c is < '!' or > '~') ||
            !Uri.TryCreate(url.TrimEnd('/') + "/", UriKind.Absolute, out var root) ||
            !(root.Scheme == "https" || (root.Scheme == "http" && root.IsLoopback)) ||
            root.UserInfo != "" || root.Query != "" || root.Fragment != "")
            return StatusCode(503);

        if (string.IsNullOrWhiteSpace(Request.ContentType)) return StatusCode(415);
        if (!await Uploads.WaitAsync(0, ct)) return StatusCode(503);
        try
        {
            return await ForwardAsync(new Uri(root, path), path == "grammar", key, limit, valid, ct);
        }
        finally { Uploads.Release(); }
    }

    private async Task<IActionResult> ForwardAsync<T>(Uri uri, bool grammar, string key, int limit,
        Func<T, bool> valid, CancellationToken ct)
    {
        if (await ReadBodyAsync(limit, ct) is not { } bytes) return StatusCode(413);
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Add("X-AI-Key", key);
        if (grammar)
        {
            GrammarRequest? input;
            try { input = JsonSerializer.Deserialize<GrammarRequest>(bytes.Span, JsonOptions); }
            catch (JsonException) { return BadRequest(); }
            if (string.IsNullOrWhiteSpace(input?.Text) || input.Text.Length > 3000) return BadRequest();
            request.Content = JsonContent.Create(input);
        }
        else
        {
            if (!PracticeWave.IsValid(bytes.Span)) return UnprocessableEntity();
            request.Content = new ReadOnlyMemoryContent(bytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(Wav);
        }

        return await SendAsync(request, valid, ct);
    }

    private async Task<ReadOnlyMemory<byte>?> ReadBodyAsync(int limit, CancellationToken ct)
    {
        if (Request.ContentLength > limit) return null;
        using var body = new MemoryStream((int)(Request.ContentLength ?? 0));
        try
        {
            // Enforce the cap even for chunked requests and hosts without a request size feature.
            var buffer = new byte[32 * 1024];
            int count;
            while ((count = await Request.Body.ReadAsync(buffer, ct)) != 0)
            {
                if (body.Length + count > limit) return null;
                body.Write(buffer, 0, count);
            }
        }
        catch (BadHttpRequestException e) when (e.StatusCode == 413) { return null; }
        return body.GetBuffer().AsMemory(0, (int)body.Length);
    }

    private async Task<IActionResult> SendAsync<T>(HttpRequestMessage request, Func<T, bool> valid, CancellationToken ct)
    {
        using var client = clients.CreateClient("AiPractice");
        try
        {
            using var response = await client.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (status != 200)
                return StatusCode(status is 400 or 413 or 415 or 422 or 429 or 503 or 504 ? status : 502);
            var result = JsonSerializer.Deserialize<T>(await response.Content.ReadAsByteArrayAsync(ct), JsonOptions);
            return result is not null && valid(result) ? Ok(result) : StatusCode(502);
        }
        catch (JsonException) { return StatusCode(502); }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            return StatusCode(502);
        }
        catch (HttpRequestException) { return StatusCode(503); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return StatusCode(504); }
    }
}
