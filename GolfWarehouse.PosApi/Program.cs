using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.AddControllers();

// MA-2025/11/08 Added global PsDocHdrService
builder.Services.AddScoped<PsDocHdrService>();


var app = builder.Build();
app.UseMiddleware<GolfWarehouse.PosApi.Middleware.RequestLoggingMiddleware>(); // MA-2025/11/08 Added global request/response logging

// Serve default files (index.html) and static files from wwwroot
app.UseDefaultFiles();   // will serve wwwroot/index.html for "/"
app.UseStaticFiles();    // serve static assets

// Routing and controllers
app.UseRouting();

// Authorization if needed
app.UseAuthorization();

app.MapControllers(); // API endpoints like /api/test or /testController (depending on controller route)

// Log startup info
try
{
    var localIp = Dns.GetHostEntry(Dns.GetHostName())
                     .AddressList
                     .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?
                     .ToString() ?? "localhost";

    var urls = app.Urls.Any() ? string.Join(", ", app.Urls) : "(no explicit URLs - check launchSettings)";
    app.Logger.LogInformation("GolfWarehouse POS API starting. Environment: {env}", app.Environment.EnvironmentName);
    app.Logger.LogInformation("Server IP: {ip}", localIp);
    app.Logger.LogInformation("Listening on: {urls}", urls);
}
catch {}

app.Run();
