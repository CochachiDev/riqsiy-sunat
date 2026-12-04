using Hangfire;
using Microsoft.Extensions.Hosting.WindowsServices;
using RiqsiySunat.Application;
using RiqsiySunat.Infrastructure;
using Serilog;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
});

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "RiqsiySunatWorker";
});

builder.Services.AddSerilog(lc => lc
    .MinimumLevel.Information()
    .WriteTo.Console());

builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration, enableHangfire: true);

builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = Math.Clamp(Environment.ProcessorCount, 2, 6);
    options.Queues = ["critical", "default", "sunat-default", "scheduled"];
});

var host = builder.Build();
host.Run();
