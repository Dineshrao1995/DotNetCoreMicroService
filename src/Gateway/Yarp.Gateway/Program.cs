using BuildingBlocks.Auth;
using BuildingBlocks.HealthChecks;
using BuildingBlocks.Logging;
using BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);

builder.AddSerilogWithDefaults(serviceName: "yarp-gateway");
builder.Services.AddDefaultProblemDetails(serviceName: "yarp-gateway");

builder.Services.AddJwtAuthentication(builder.Configuration);

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

builder.Services.AddDefaultHealthChecks(rabbitMqConnectionString: builder.Configuration.GetValue<string>("RabbitMq:ConnectionString"));

var app = builder.Build();

app.UseDefaultExceptionHandling(app.Environment);

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapReverseProxy();
app.MapDefaultHealthChecks();

app.Run();
