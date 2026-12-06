using BSS.DeviceAgent.x86.Services;
using BSS.DeviceAgent.x86.ZKTeco;
using BSS.Domain.Options;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "BSS.DeviceAgent.x86";
});

builder.Services.AddSerilog((sp, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext());

builder.Services.Configure<DeviceAgentOptions>(builder.Configuration.GetSection(DeviceAgentOptions.SectionName));
builder.Services.AddHttpClient("BssApi");

builder.Services.AddSingleton(sp =>
{
    var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<DeviceAgentOptions>>().Value;
    var path = string.IsNullOrWhiteSpace(opts.LocalBufferDbPath)
        ? Path.Combine(AppContext.BaseDirectory, "buffer", "punches.db")
        : opts.LocalBufferDbPath;
    return new SqlitePunchBuffer(path);
});

builder.Services.AddSingleton<IZKTecoSessionFactory, ComZKTecoSessionFactory>();
builder.Services.AddHostedService<DeviceAgentWorker>();

var host = builder.Build();
await host.RunAsync();
