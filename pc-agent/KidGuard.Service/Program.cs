using KidGuard.Service;
using KidGuard.Shared.Constants;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = KidGuardConstants.ServiceName;
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
