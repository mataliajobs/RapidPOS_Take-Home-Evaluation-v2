using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using GolfWarehouse.PosApi.Models;

namespace GolfWarehouse.PosApi.Controllers
{
    [ApiController]
    [Route("api")]
    public class TestConnectionController : ControllerBase
    {
        private readonly ILogger<TestConnectionController> _logger;
        private readonly IConfiguration _configuration;

        public TestConnectionController(ILogger<TestConnectionController> logger, IConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
        }


        //MA-2027/11/07 GET /api/test_connection
        //MA-2027/11/07 Simple health endpoint that verifies DB connectivity and measures ping.
        [HttpGet("test_connection")]
        public async Task<IActionResult> GetTestConnection(CancellationToken cancellationToken)
        {
            var envName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";
            var host = Environment.MachineName ?? "unknown";

            var rawConnString = _configuration.GetConnectionString("GolfWarehouse")
                                ?? _configuration["ConnectionStrings:GolfWarehouse"];

            var result = new TestConnectionResult
            {
                Message = "GolfWarehouse POS API is running!",
                ServerTime = DateTime.UtcNow.ToString("o"),
                Environment = envName,
                Host = host,
                ConnectionStringDetected = !string.IsNullOrWhiteSpace(rawConnString),
                ConnectionStringMasked = MaskConnectionString(rawConnString),
                DbPing = "Not checked"
            };

            if (string.IsNullOrWhiteSpace(rawConnString))
            {
                _logger.LogWarning("Connection string for GolfWarehouse not found.");
                result.DbPing = "✖ No connection string configured";
                return Ok(result);
            }

            try
            {
                var sw = Stopwatch.StartNew();
                await using var conn = new SqlConnection(rawConnString);
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT 1";
                    var scalar = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    sw.Stop();

                    var scalarStr = scalar?.ToString() ?? string.Empty;
                    result.DbPing = scalarStr == "1"
                        ? $"{sw.ElapsedMilliseconds} ms"
                        : $"{sw.ElapsedMilliseconds} ms - Unexpected result: {scalarStr}";

                    if (scalarStr != "1")
                    {
                        _logger.LogWarning("DB query returned unexpected scalar: {Scalar}", scalarStr);
                    }
                }

                return Ok(result);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("TestConnection request was cancelled.");
                result.DbPing = "✖ Cancelled";
                return StatusCode(499, result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DB ping failed");
                result.DbPing = $"✖ Failed: {ex.Message}";
                return Ok(result);
            }
        }

        private static string MaskConnectionString(string? conn)
        {
            if (string.IsNullOrWhiteSpace(conn)) return string.Empty;

            try
            {
                var builder = new SqlConnectionStringBuilder(conn);
                if (builder.ContainsKey("Password")) builder.Password = "*****";
                if (builder.ContainsKey("Pwd")) builder["Pwd"] = "*****";

                var masked = builder.ToString();
                const int maxLen = 120;
                return masked.Length > maxLen ? masked.Substring(0, maxLen) + "..." : masked;
            }
            catch
            {
                var lowered = System.Text.RegularExpressions.Regex.Replace(conn, "(?i)password=([^;]+)", "password=*****");
                lowered = System.Text.RegularExpressions.Regex.Replace(lowered, "(?i)pwd=([^;]+)", "pwd=*****");

                const int maxLen = 120;
                return lowered.Length > maxLen ? lowered.Substring(0, maxLen) + "..." : lowered;
            }
        }
    }
}
