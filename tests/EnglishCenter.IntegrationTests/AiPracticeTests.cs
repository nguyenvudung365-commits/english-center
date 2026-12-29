using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EnglishCenter.BuildingBlocks.Security;
using EnglishCenter.Modules.Academic.Application.Practice;
using EnglishCenter.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace EnglishCenter.IntegrationTests;

public sealed class AiPracticeTests
{
    private const string Root = "/api/ai-practice/";
    private const string Key = "synthetic-test-key";
    private const string Correction = """{"correctedText":"I am here.","model":"grammar-test"}""";

    [Theory]
    [InlineData("grammar")]
    [InlineData("transcribe")]
    [InlineData("pronunciation")]
    public async Task OnlyActiveStudentsCanUsePractice(string path)
    {
        await using var host = new PracticeHost();
        using var client = host.CreateClient();
        foreach (var role in new[] { null, Roles.Admin, Roles.Staff, Roles.Teacher, Roles.Student })
        {
            client.DefaultRequestHeaders.Remove("Test-Role");
            if (role != null) client.DefaultRequestHeaders.Add("Test-Role", role);
            host.Active = role != Roles.Student;
            using var response = path == "grammar"
                ? await client.PostAsJsonAsync(Root + path, new { text = "Hello" })
                : await client.PostAsync(Root + path, Audio(Wave()));
            Assert.Equal(role == null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, response.StatusCode);
        }
        Assert.Empty(host.Requests);
    }

    [Fact]
    public async Task GrammarForwardsOnlyTextAndServerKeyAndReturnsOnlyPublicFields()
    {
        var text = "Việt ' 🗣".PadRight(3000, 'x');
        await using var host = new PracticeHost { Reply = _ => Json("""{"correctedText":"I am here.","model":"grammar-test","extra":"internal"}""") };
        using var client = host.Student();
        client.DefaultRequestHeaders.Add("X-AI-Key", "not-the-server-key");
        client.DefaultRequestHeaders.Authorization = new("Bearer", "private-token");
        using var response = await client.PostAsJsonAsync(Root + "grammar", new { text, userId = 12 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Correction, await response.Content.ReadAsStringAsync());
        var request = Assert.Single(host.Requests);
        Assert.Equal("http://127.0.0.1:8011/grammar", request.Url);
        Assert.Equal("application/json", request.Type);
        using var body = JsonDocument.Parse(request.Bytes);
        Assert.Single(body.RootElement.EnumerateObject());
        Assert.Equal(text, body.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task InvalidGrammarDoesNotReachAi()
    {
        await using var host = new PracticeHost();
        using var client = host.Student();
        foreach (var data in new object[] { new { }, new { text = (string?)null }, new { text = 2 },
                     new { text = "" }, new { text = "  " }, new { text = new string('x', 3001) } })
        {
            using var response = await client.PostAsJsonAsync(Root + "grammar", data);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var large = await client.PostAsJsonAsync(Root + "grammar", new { text = "hi", extra = new string('x', 65536) });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        using var malformed = await client.PostAsync(Root + "grammar", new StringContent("{", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Empty(host.Requests);
    }

    [Fact]
    public async Task ConcurrentInputsStaySeparate()
    {
        await using var host = new PracticeHost();
        using var client = host.Student();
        var texts = new[] { "one", "two", "three" };
        await Task.WhenAll(texts.Select(async text =>
        {
            using var response = await client.PostAsJsonAsync(Root + "grammar", new { text });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }));
        Assert.Equal(texts.Order(), host.Requests.Select(r =>
            JsonSerializer.Deserialize<JsonElement>(r.Bytes).GetProperty("text").GetString()).Order());
    }

    [Fact]
    public async Task ExcessiveUpstreamResponsesAreRejected()
    {
        await using var host = new PracticeHost { Reply = _ => Json(Correction.PadRight(150000)) };
        using var client = host.Student();
        using var response = await client.PostAsJsonAsync(Root + "grammar", new { text = "Hello" });
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Theory]
    [InlineData("transcribe", """{"text":"Hello","model":"speech"}""")]
    [InlineData("pronunciation", """{"accuracy":10,"fluency":null,"prosodic":0,"model":"speech"}""")]
    [InlineData("pronunciation", """{"accuracy":0,"fluency":7.5,"prosodic":null,"model":"speech"}""")]
    public async Task AudioForwardsExactBytesAndReturnsTypedResults(string path, string json)
    {
        await using var host = new PracticeHost { BaseUrl = "https://private.test/ai", Reply = _ => Json(json) };
        using var client = host.Student();
        var audio = Wave(960000);
        using var response = await client.PostAsync(Root + path, Audio(audio));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(json, await response.Content.ReadAsStringAsync());
        var request = Assert.Single(host.Requests);
        Assert.Equal("https://private.test/ai/" + path, request.Url);
        Assert.Equal("audio/wav", request.Type);
        Assert.Equal(audio, request.Bytes);
    }

    [Fact]
    public async Task BadAudioIsRejectedLocallyIncludingUnknownLengthUploads()
    {
        await using var host = new PracticeHost();
        using var client = host.Student();
        using var wrong = await client.PostAsync(Root + "transcribe", new StringContent("not WAV"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrong.StatusCode);
        using var missing = await client.PostAsync(Root + "transcribe", new ByteArrayContent(Wave()));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, missing.StatusCode);
        foreach (var data in new byte[][] { [], [1, 2], Wave(960002) })
        {
            using var bad = await client.PostAsync(Root + "pronunciation", Audio(data));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        }
        foreach (var chunked in new[] { false, true })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Root + "transcribe")
            {
                Content = Audio(new byte[10 * 1024 * 1024 + 1])
            };
            request.Headers.TransferEncodingChunked = chunked;
            using var large = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        }
        Assert.Empty(host.Requests);
    }

    [Fact]
    public void WaveRequiresOneConsistentPcm16MonoStreamAt16kHz()
    {
        Assert.False(PracticeWave.IsValid(Wave(798)));
        Assert.True(PracticeWave.IsValid(Wave(800)));
        Assert.True(PracticeWave.IsValid(Wave(960000, metadata: true)));
        Assert.False(PracticeWave.IsValid(Wave(0)));
        Assert.False(PracticeWave.IsValid(Wave(3)));
        Assert.False(PracticeWave.IsValid(Wave(960002)));
        foreach (int offset in new[] { 0, 4, 8, 12, 16, 20, 22, 24, 28, 32, 34, 36, 40, 43 })
        {
            var bytes = Wave();
            bytes[offset] ^= 0xff;
            Assert.False(PracticeWave.IsValid(bytes), $"Corrupted WAV offset {offset} was accepted.");
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("bad\r\nkey", null)]
    [InlineData(Key, "file:///C:/")]
    [InlineData(Key, "http://private.test:8011/")]
    [InlineData(Key, "not a URL")]
    public async Task MisconfigurationFailsClosed(string? key, string? url)
    {
        await using var host = new PracticeHost { ApiKey = key, BaseUrl = url };
        using var client = host.Student();
        using var response = await client.PostAsJsonAsync(Root + "grammar", new { text = "Hi" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(host.Requests);
    }

    [Theory]
    [InlineData(400, 400)]
    [InlineData(413, 413)]
    [InlineData(415, 415)]
    [InlineData(422, 422)]
    [InlineData(429, 429)]
    [InlineData(503, 503)]
    [InlineData(504, 504)]
    [InlineData(401, 502)]
    [InlineData(307, 502)]
    [InlineData(500, 502)]
    [InlineData(-1, 503)]
    [InlineData(-2, 504)]
    public async Task UpstreamErrorsAreSanitized(int upstream, int expected)
    {
        await using var host = new PracticeHost
        {
            Reply = _ => upstream switch
            {
                -1 => throw new HttpRequestException(Key),
                -2 => throw new TaskCanceledException(Key),
                _ => new((HttpStatusCode)upstream) { Content = new StringContent(Key) }
            }
        };
        using var client = host.Student();
        using var response = await client.PostAsJsonAsync(Root + "grammar", new { text = "Hi" });
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(Key, await response.Content.ReadAsStringAsync());
        Assert.Single(host.Requests);
    }

    [Theory]
    [InlineData("grammar", "{}")]
    [InlineData("grammar", "not JSON")]
    [InlineData("grammar", """{"correctedText":"Hi","model":""}""")]
    [InlineData("transcribe", """{"text":null,"model":"test"}""")]
    [InlineData("pronunciation", """{"fluency":0,"prosodic":null,"model":"test"}""")]
    [InlineData("pronunciation", """{"accuracy":11,"fluency":0,"prosodic":null,"model":"test"}""")]
    [InlineData("pronunciation", """{"accuracy":9,"fluency":-1,"prosodic":null,"model":"test"}""")]
    [InlineData("pronunciation", """{"accuracy":9,"fluency":null,"prosodic":12,"model":"test"}""")]
    public async Task InvalidAiResultsAreNotForwarded(string path, string json)
    {
        await using var host = new PracticeHost { Reply = _ => Json(json) };
        using var client = host.Student();
        using var response = path == "grammar"
            ? await client.PostAsJsonAsync(Root + path, new { text = "Hi" })
            : await client.PostAsync(Root + path, Audio(Wave()));
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    private static ByteArrayContent Audio(byte[] bytes) => new(bytes) { Headers = { ContentType = new("audio/wav") } };
    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static byte[] Wave(int length = 32000, bool metadata = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + length + (metadata ? 10 : 0));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(16000);
        writer.Write(32000);
        writer.Write((short)2);
        writer.Write((short)16);
        if (metadata) writer.Write("JUNK\x01\0\0\0x\0"u8);
        writer.Write("data"u8);
        writer.Write(length);
        writer.Write(new byte[length]);
        return stream.ToArray();
    }

    private sealed class PracticeHost : WebApplicationFactory<Program>, IAccountAccess
    {
        public string? ApiKey { get; init; } = Key;
        public string? BaseUrl { get; init; }
        public bool Active { get; set; } = true;
        public ConcurrentBag<(string Url, string? Type, byte[] Bytes)> Requests { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage> Reply { get; init; } = _ => Json(Correction);

        public Task<bool> IsActiveInRoleAsync(Guid userId, string? expectedRole, CancellationToken ct) =>
            Task.FromResult(Active);

        public HttpClient Student()
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add("Test-Role", Roles.Student);
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiPractice:ApiKey"] = ApiKey, ["AiPractice:BaseUrl"] = BaseUrl,
                ["Academic:Coursework:WorkerEnabled"] = "false", ["Identity:InitializeDatabase"] = "false",
                ["Academic:InitializeDatabase"] = "false", ["Enrollment:InitializeDatabase"] = "false",
                ["Finance:InitializeDatabase"] = "false", ["MediaNotification:InitializeDatabase"] = "false"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IAccountAccess>(this);
                services.AddAuthentication(options => options.DefaultScheme = "Test")
                    .AddScheme<AuthenticationSchemeOptions, TestAuth>("Test", _ => { });
                services.AddHttpClient("AiPractice").ConfigurePrimaryHttpMessageHandler((handler, _) =>
                {
                    var transport = Assert.IsType<HttpClientHandler>(handler);
                    Assert.False(transport.AllowAutoRedirect);
                    Assert.False(transport.UseCookies);
                    Assert.False(transport.UseProxy);
                }).ConfigurePrimaryHttpMessageHandler(() => new FakeAi(this));
            });
        }
    }

    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("Test-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity([new Claim(AuthClaims.Role, role.ToString()),
                new Claim(AuthClaims.Subject, Guid.NewGuid().ToString())], Scheme.Name, AuthClaims.Subject, AuthClaims.Role);
            return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    private sealed class FakeAi(PracticeHost host) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(Key, Assert.Single(request.Headers.GetValues("X-AI-Key")));
            Assert.Null(request.Headers.Authorization);
            var body = request.Content!;
            host.Requests.Add((request.RequestUri!.AbsoluteUri, body.Headers.ContentType?.MediaType,
                await body.ReadAsByteArrayAsync(ct)));
            return host.Reply(request);
        }
    }
}
