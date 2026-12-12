using EnglishCenter.Api.Security;
using EnglishCenter.BuildingBlocks.EventBus;
using EnglishCenter.BuildingBlocks.Security;
using EnglishCenter.Modules.Academic.Api;
using EnglishCenter.Modules.Enrollment.Api;
using EnglishCenter.Modules.Finance.Api;
using EnglishCenter.Modules.Identity.Api;
using EnglishCenter.Modules.MediaNotification.Api;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

builder.Services.AddInMemoryEventBus();
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddIdentityModule(configuration);
builder.Services.AddAcademicModule(configuration);
builder.Services.AddEnrollmentModule(configuration);
builder.Services.AddFinanceModule(configuration);
builder.Services.AddMediaNotificationModule(configuration);

builder.Services
    .AddControllers()
    .AddApplicationPart(EnglishCenter.Modules.Identity.Api.AssemblyReference.Assembly)
    .AddApplicationPart(EnglishCenter.Modules.Academic.Api.AssemblyReference.Assembly)
    .AddApplicationPart(EnglishCenter.Modules.Enrollment.Api.AssemblyReference.Assembly)
    .AddApplicationPart(EnglishCenter.Modules.Finance.Api.AssemblyReference.Assembly)
    .AddApplicationPart(EnglishCenter.Modules.MediaNotification.Api.AssemblyReference.Assembly);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("identity-auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
    });
    o.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Reference = new Microsoft.OpenApi.Models.OpenApiReference
            { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "Bearer" }
        }] = Array.Empty<string>()
    });
});

var app = builder.Build();

var trustedProxies = app.Configuration.GetSection("ForwardedHeaders:TrustedProxies").GetChildren()
    .Select(entry => entry.Value).Where(value => !string.IsNullOrWhiteSpace(value))
    .Select(value => IPAddress.TryParse(value, out var address) ? address
        : throw new InvalidOperationException("ForwardedHeaders:TrustedProxies requires exact proxy IP addresses."))
    .ToArray();
if (trustedProxies.Length != 0)
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = 1 };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    foreach (var proxy in trustedProxies) forwarded.KnownProxies.Add(proxy);
    app.UseForwardedHeaders(forwarded);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.Run();

public partial class Program;
