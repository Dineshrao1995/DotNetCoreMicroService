using BuildingBlocks.Auth;
using BuildingBlocks.HealthChecks;
using BuildingBlocks.Logging;
using BuildingBlocks.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Product.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddSerilogWithDefaults(serviceName: "product-api");
builder.Services.AddDefaultProblemDetails(serviceName: "product-api");

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Product API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
});

builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddProductInfrastructure(builder.Configuration);

builder.Services.AddDefaultHealthChecks(
    sqlServerConnectionString: builder.Configuration.GetConnectionString("ProductDb"),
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

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ProductDbContext>();
    await db.Database.MigrateAsync();
}

app.Run();
