using BuildingBlocks.Auth;
using BuildingBlocks.HealthChecks;
using BuildingBlocks.Logging;
using BuildingBlocks.Web;
using Identity.Infrastructure;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.AddSerilogWithDefaults(serviceName: "identity-api");

builder.Services.AddDefaultProblemDetails(serviceName: "identity-api");

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Identity API", Version = "v1" });

    var jwtSecurityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT Authorization header using the Bearer scheme."
    };

    options.AddSecurityDefinition("Bearer", jwtSecurityScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);

builder.Services.AddDefaultHealthChecks(
    sqlServerConnectionString: builder.Configuration.GetConnectionString("IdentityDb"),
    rabbitMqConnectionString: builder.Configuration.GetValue<string>("RabbitMq:ConnectionString"));

var app = builder.Build();

app.UseDefaultExceptionHandling(app.Environment);

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapDefaultHealthChecks();

await IdentitySeeder.SeedAsync(app.Services);

app.Run();
