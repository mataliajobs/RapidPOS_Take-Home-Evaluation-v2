using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GolfWarehouse.PosApi.Middleware
{
    // MA-2025/11/08 Added middleware to log all API requests and responses.
    public class RequestLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<RequestLoggingMiddleware> _logger;
        private const string LogDir = "dev-log";

        public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var dateToday = DateTime.Now.ToString("yyyyMMdd");
            var logPath = Path.Combine(AppContext.BaseDirectory, LogDir);
            var logFile = Path.Combine(logPath, $"{dateToday}.log");

            // Ensure directory exists
            if (!Directory.Exists(logPath))
                Directory.CreateDirectory(logPath);

            var method = context.Request.Method;
            var path = context.Request.Path;
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var start = DateTime.Now;

            try
            {
                // Continue the pipeline
                await _next(context);

                var status = context.Response.StatusCode;
                var duration = DateTime.Now - start;
                var logMsg = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | SUCCESS | {status} | {method} {path} | IP: {ip} | Duration: {duration.TotalMilliseconds:F0} ms";

                await File.AppendAllTextAsync(logFile, logMsg + Environment.NewLine);
                _logger.LogInformation(logMsg);
            }
            catch (Exception ex)
            {
                var duration = DateTime.Now - start;
                var errMsg = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | ERROR | {method} {path} | {ex.Message} | Duration: {duration.TotalMilliseconds:F0} ms";

                await File.AppendAllTextAsync(logFile, errMsg + Environment.NewLine);
                _logger.LogError(ex, "Unhandled exception logged in RequestLoggingMiddleware");
                throw; // Re-throw so standard error handling still works
            }
        }
    }
}
