using RabbitMQ.Client;
using MeterSystem.Api.Services;
using MeterSystem.Shared.Models;
using MeterSystem.Shared.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// Get connection strings from environment or appsettings
var postgresConnection = builder.Configuration["ConnectionStrings:Postgres"] ?? "Host=postgres;Port=5432;Database=meters;Username=postgres;Password=postgres";
var rabbitmqHost = builder.Configuration["RabbitMQ:Host"] ?? "rabbitmq";

// Register services
builder.Services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresConnection));
builder.Services.AddSingleton<IConnection>(sp =>
{
    var factory = new ConnectionFactory() { HostName = rabbitmqHost };
    return factory.CreateConnection();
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

app.UseHttpsRedirection();

// Map health check endpoint
app.MapHealthChecks("/health");

// Map readings endpoint
app.MapPost("/api/readings", async (ReadingsRequest request, IQueuePublisher publisher) =>
{
    // Validate input
    if (request.MeterNumber <= 0)
        return Results.BadRequest("Invalid meter number");

    if (request.Readings == null || request.Readings.Count == 0)
        return Results.BadRequest("No readings provided");

    // Publish to queue for processing
    await publisher.PublishReadingsAsync(request);

    // Return 202 Accepted
    return Results.Accepted();
})
.WithName("PostReadings")
.WithOpenApi();

app.Run();
