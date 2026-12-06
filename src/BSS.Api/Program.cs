using System.Text;
using System.Threading.RateLimiting;
using BSS.Api.Infrastructure;
using BSS.Api.Security;
using BSS.Api.Services;
using BSS.Business;
using BSS.DataAccess;
using BSS.Domain.Interfaces;
using BSS.Domain.Options;
using Hangfire;
using Hangfire.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext());

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<AdminAuthOptions>(builder.Configuration.GetSection(AdminAuthOptions.SectionName));
builder.Services.Configure<ScaleOptions>(builder.Configuration.GetSection(ScaleOptions.SectionName));
builder.Services.Configure<DeviceAgentOptions>(builder.Configuration.GetSection(DeviceAgentOptions.SectionName));

builder.Services.AddMemoryCache();
builder.Services.AddDataAccessLayer();
builder.Services.AddBusinessLayer();

builder.Services.AddSingleton<PunchIngestionChannel>();
builder.Services.AddHostedService<PunchIngestionChannelWorker>();
builder.Services.AddScoped<HangfireJobRunner>();
builder.Services.AddScoped<IJobSchedulerSync, HangfireJobSchedulerSync>();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddResponseCompression(opts => opts.EnableForHttps = true);

var scaleOpts = builder.Configuration.GetSection(ScaleOptions.SectionName).Get<ScaleOptions>() ?? new ScaleOptions();
builder.Services.AddRateLimiter(opts =>
{
    opts.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opts.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpCtx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpCtx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(60, scaleOpts.RateLimitPermitPerMinute),
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 20
            }));
    opts.AddFixedWindowLimiter("device-ingest", o =>
    {
        o.PermitLimit = Math.Max(200, scaleOpts.DeviceIngestionPermitPerMinute);
        o.Window = TimeSpan.FromMinutes(1);
        o.QueueLimit = 100;
    });
});

var jwtOpts = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
var signingKeyBytes = Encoding.UTF8.GetBytes(
    string.IsNullOrWhiteSpace(jwtOpts.SigningKey) ? Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + "BSS_EPHEMERAL_KEY" : jwtOpts.SigningKey);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = !string.IsNullOrWhiteSpace(jwtOpts.Issuer),
            ValidIssuer = jwtOpts.Issuer,
            ValidateAudience = !string.IsNullOrWhiteSpace(jwtOpts.Audience),
            ValidAudience = jwtOpts.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKeyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2)
        };
    })
    .AddScheme<AuthenticationSchemeOptions, AgentApiKeyAuthHandler>(AgentApiKeyAuthHandler.SchemeName, _ => { });

builder.Services.AddSingleton<IAuthorizationHandler, DashboardAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .AddRequirements(new DashboardAccessRequirement())
        .Build();

    options.AddPolicy(AgentApiKeyAuthHandler.PolicyName, policy =>
    {
        policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, AgentApiKeyAuthHandler.SchemeName);
        policy.RequireAuthenticatedUser();
    });
});
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(opts =>
{
    opts.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        else
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

var hangfireConn = builder.Configuration.GetConnectionString("Hangfire")
                   ?? builder.Configuration.GetConnectionString("BssMvc");
var hangfireSchema = builder.Configuration["Hangfire:SchemaName"];

if (!string.IsNullOrWhiteSpace(hangfireConn))
{
    builder.Services.AddHangfire(cfg => cfg
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UseSqlServerStorage(hangfireConn, new Hangfire.SqlServer.SqlServerStorageOptions
        {
            SchemaName = string.IsNullOrWhiteSpace(hangfireSchema) ? "auto_hf" : hangfireSchema
        }));

    builder.Services.AddHangfireServer(opts =>
    {
        opts.WorkerCount = Math.Max(4, Environment.ProcessorCount * 2);
    });
}

builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sql-mvc-test");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<IDbInitializer>();
    await initializer.EnsureAutomationSchemaAndSeedAsync();

    if (!string.IsNullOrWhiteSpace(hangfireConn))
    {
        var sync = scope.ServiceProvider.GetRequiredService<IJobSchedulerSync>();
        await sync.SyncAllRecurringJobsAsync();
    }
}

app.UseExceptionHandler();
app.UseResponseCompression();
app.UseCors();
app.UseRateLimiter();

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

if (!string.IsNullOrWhiteSpace(hangfireConn))
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new LocalOrAuthenticatedDashboardFilter(app.Services.GetRequiredService<IOptionsMonitor<AdminAuthOptions>>())]
    });
}

app.MapHealthChecks("/health");
app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program
{
    private sealed class LocalOrAuthenticatedDashboardFilter(IOptionsMonitor<AdminAuthOptions> adminOpts) : IDashboardAuthorizationFilter
    {
        public bool Authorize(DashboardContext context)
        {
            var httpCtx = context.GetHttpContext();
            return !adminOpts.CurrentValue.RequireLogin
                || httpCtx.Request.Host.Host is "localhost" or "127.0.0.1"
                || (httpCtx.User.Identity?.IsAuthenticated ?? false);
        }
    }
}
