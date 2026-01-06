using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.HealthChecks;

public static class HealthChecksDefaults
{
    public static IHealthChecksBuilder AddDefaultHealthChecks(
        this IServiceCollection services,
        string? sqlServerConnectionString = null,
        string? rabbitMqConnectionString = null)
    {
        var builder = services.AddHealthChecks();

        if (!string.IsNullOrWhiteSpace(sqlServerConnectionString))
        {
            builder.AddSqlServer(sqlServerConnectionString, name: "sqlserver", tags: new[] { "ready" });
        }

        if (!string.IsNullOrWhiteSpace(rabbitMqConnectionString))
        {
            builder.AddRabbitMQ(rabbitMqConnectionString, name: "rabbitmq", tags: new[] { "ready" });
        }

        builder.AddCheck("self", () => HealthCheckResult.Healthy(), tags: new[] { "live" });

        return builder;
    }

    public static IEndpointRouteBuilder MapDefaultHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live"),
            ResponseWriter = WriteResponse
        });

        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("ready"),
            ResponseWriter = WriteResponse
        });

        return endpoints;
    }

    private static Task WriteResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";

        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = (int)report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.ToDictionary(
                x => x.Key,
                x => new
                {
                    status = x.Value.Status.ToString(),
                    durationMs = (int)x.Value.Duration.TotalMilliseconds,
                    description = x.Value.Description,
                    error = x.Value.Exception?.Message
                })
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
