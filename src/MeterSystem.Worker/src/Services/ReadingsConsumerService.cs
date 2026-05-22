using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using MeterSystem.Shared.Models;
using System.Text.Json;

namespace MeterSystem.Worker.Services;

public class ReadingsConsumerService : BackgroundService
{
    private const string QueueName = "meter-readings";
    private const string ExchangeName = "meter-readings-exchange";
    private const string RoutingKey = "readings";
    
    private readonly IConnection _connection;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ReadingsConsumerService> _logger;
    private IChannel? _channel;

    public ReadingsConsumerService(IConnection connection, IServiceProvider serviceProvider, ILogger<ReadingsConsumerService> logger)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Starting readings consumer service");
        await base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping readings consumer service");
        if (_channel != null)
        {
            await _channel.CloseAsync(200, "Service stopping", CancellationToken.None);
            _channel.Dispose();
        }
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _channel = await _connection.CreateChannelAsync(new CreateChannelOptions(false, false, null, null), CancellationToken.None);

            // Declare exchange
            await _channel.ExchangeDeclareAsync(
                exchange: ExchangeName,
                type: ExchangeType.Direct,
                durable: true,
                autoDelete: false,
                arguments: null,
                cancellationToken: CancellationToken.None);

            // Declare queue
            await _channel.QueueDeclareAsync(
                queue: QueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: CancellationToken.None);

            // Bind queue to exchange
            await _channel.QueueBindAsync(
                queue: QueueName,
                exchange: ExchangeName,
                routingKey: RoutingKey,
                arguments: null,
                cancellationToken: CancellationToken.None);

            // Set QoS
            await _channel.BasicQosAsync(0, 10, false, CancellationToken.None);

            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.ReceivedAsync += async (model, ea) =>
            {
                try
                {
                    var body = ea.Body.ToArray();
                    var message = System.Text.Encoding.UTF8.GetString(body);
                    
                    var request = JsonSerializer.Deserialize<ReadingsRequest>(message);
                    if (request != null)
                    {
                        using var scope = _serviceProvider.CreateScope();
                        var processor = scope.ServiceProvider.GetRequiredService<IReadingsProcessor>();
                        await processor.ProcessAsync(request);
                        
                        // Acknowledge the message
                        await _channel.BasicAckAsync(ea.DeliveryTag, false, CancellationToken.None);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing message");
                    // Nack and requeue the message
                    await _channel.BasicNackAsync(ea.DeliveryTag, false, true, CancellationToken.None);
                }
            };

            await _channel.BasicConsumeAsync(
                queue: QueueName,
                autoAck: false,
                consumerTag: "readings-consumer",
                noLocal: false,
                exclusive: false,
                arguments: null,
                consumer: consumer,
                cancellationToken: stoppingToken);

            _logger.LogInformation("Consumer started listening on queue {QueueName}", QueueName);
            
            // Keep the service running
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fatal error in consumer service");
            throw;
        }
    }
}
