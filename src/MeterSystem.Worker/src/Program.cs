using RabbitMQ.Client;
using MeterSystem.Worker.Services;
using MeterSystem.Shared.Services;

var builder = Host.CreateApplicationBuilder(args);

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

builder.Services.AddScoped<IReadingsProcessor, ReadingsProcessor>();
builder.Services.AddHostedService<ReadingsConsumerService>();

var host = builder.Build();
host.Run();
