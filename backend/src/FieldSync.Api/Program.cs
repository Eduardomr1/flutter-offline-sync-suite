using System.Text.Json.Serialization;
using FieldSync.Api.Middleware;
using FieldSync.Api.Observability;
using FieldSync.Application;
using FieldSync.Infrastructure;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddFieldSyncApplication();
builder.Services.AddFieldSyncInfrastructure(builder.Configuration);
builder.Services.AddSingleton<FieldSyncMetrics>();

builder.Services
    .AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddMeter(FieldSyncMetrics.MeterName)
            .AddPrometheusExporter();
    });

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("MobileClients", policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "FieldSync Offline-First Sync API",
        Version = "v1",
        Description = "ACID batch synchronization, optimistic concurrency conflict resolution, tombstone delta pull, and field work order management."
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "FieldSync API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseCors("MobileClients");
app.MapControllers();
app.MapHealthChecks("/health");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

public partial class Program;
