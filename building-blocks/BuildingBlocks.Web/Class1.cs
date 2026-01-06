using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BuildingBlocks.Web;

public static class WebDefaults
{
    public static IServiceCollection AddDefaultProblemDetails(this IServiceCollection services, string serviceName)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Extensions["service"] = serviceName;
                context.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;
            };
        });

        return services;
    }

    public static IApplicationBuilder UseDefaultExceptionHandling(this IApplicationBuilder app, IHostEnvironment env)
    {
        app.UseExceptionHandler(handlerApp =>
        {
            handlerApp.Run(async context =>
            {
                var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
                var exception = exceptionFeature?.Error;

                var statusCode = exception switch
                {
                    ArgumentException => (int)HttpStatusCode.BadRequest,
                    InvalidOperationException => (int)HttpStatusCode.Conflict,
                    _ => (int)HttpStatusCode.InternalServerError
                };

                var problem = new ProblemDetails
                {
                    Status = statusCode,
                    Title = statusCode == 500 ? "An unexpected error occurred." : exception?.Message,
                    Detail = env.IsDevelopment() ? exception?.ToString() : null,
                    Instance = context.Request.Path
                };

                problem.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

                context.Response.StatusCode = statusCode;
                await context.Response.WriteAsJsonAsync(problem);
            });
        });

        return app;
    }
}
