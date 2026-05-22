using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using MeterSystem.Api.Services;
using MeterSystem.Shared.Models;
using MeterSystem.Shared.Services;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// Configure JSON serialization for DateTime keys in dictionaries
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});

// Get connection strings from environment or appsettings
var postgresConnection = builder.Configuration["ConnectionStrings:Postgres"] ?? "Host=postgres;Port=5432;Database=meters;Username=postgres;Password=postgres";
var rabbitmqHost = builder.Configuration["RabbitMQ:Host"] ?? "rabbitmq";

// Register services
builder.Services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresConnection));
builder.Services.AddSingleton<IConnection>(sp =>
{
    var factory = new ConnectionFactory() { HostName = rabbitmqHost };
    return factory.CreateConnectionAsync(CancellationToken.None).GetAwaiter().GetResult();
});

builder.Services.AddScoped<IReadingsService, ReadingsService>();
builder.Services.AddScoped<IQueuePublisher, RabbitMqPublisher>(sp =>
{
    var connection = sp.GetRequiredService<IConnection>();
    return new RabbitMqPublisher(connection);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Map health check endpoint
app.MapHealthChecks("/health");

// Map readings endpoint
app.MapPost("/api/readings", async (HttpContext context, IQueuePublisher publisher) =>
{
    try
    {
        using var doc = await JsonDocument.ParseAsync(context.Request.Body);
        var root = doc.RootElement;

        if (!root.TryGetProperty("meterNumber", out var mnElement) &&
            !root.TryGetProperty("meter_number", out mnElement))
        {
            return Results.BadRequest("Missing meterNumber");
        }

        long meterNumber = 0;
        if (mnElement.ValueKind == JsonValueKind.Number)
        {
            meterNumber = mnElement.GetInt64();
        }
        else if (mnElement.ValueKind == JsonValueKind.String)
        {
            long.TryParse(mnElement.GetString(), out meterNumber);
        }

        if (meterNumber <= 0)
            return Results.BadRequest("Invalid meterNumber");

        if (!root.TryGetProperty("readings", out var readingsElement))
            return Results.BadRequest("Missing readings");

        var readings = new Dictionary<DateTime, double>();
        foreach (var reading in readingsElement.EnumerateObject())
        {
            if (DateTime.TryParse(reading.Name, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
            {
                readings[dt] = reading.Value.GetDouble();
            }
        }

        if (readings.Count == 0)
            return Results.BadRequest("No valid readings found");

        var request = new ReadingsRequest(meterNumber, readings);
        await publisher.PublishReadingsAsync(request);
        return Results.Accepted();
    }
    catch (JsonException ex)
    {
        return Results.BadRequest($"Invalid JSON: {ex.Message}");
    }
    catch (Exception ex)
    {
        return Results.BadRequest($"Error processing request: {ex.Message}");
    }
})
.WithName("PostReadings")
.Produces(202)
.Produces(400)
.WithOpenApi();

app.Run();
