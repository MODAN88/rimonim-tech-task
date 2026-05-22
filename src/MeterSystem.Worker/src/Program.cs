using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
    return factory.CreateConnectionAsync(CancellationToken.None).GetAwaiter().GetResult();
});

builder.Services.AddScoped<IReadingsProcessor, ReadingsProcessor>();
builder.Services.AddHostedService<ReadingsConsumerService>();

var host = builder.Build();
host.Run();
