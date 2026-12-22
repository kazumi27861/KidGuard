using KidGuard.Service;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Services;

if (args.Any(a => string.Equals(a, "--watchdog-check", StringComparison.OrdinalIgnoreCase)))
{
    return WatchdogCheckRunner.Run(
        new WindowsServiceControllerFacade(),
        new MaintenanceUnlockState(),
        new BypassEventLogger());
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = KidGuardConstants.ServiceName;
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
return 0;
