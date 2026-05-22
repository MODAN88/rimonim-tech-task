using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MeterSystem.Shared.Models;
using RabbitMQ.Client;

namespace MeterSystem.Api.Services;

public interface IQueuePublisher
{
    Task PublishReadingsAsync(ReadingsRequest request);
}

public class RabbitMqPublisher : IQueuePublisher
{
    private const string QueueName = "meter-readings";
    private const string ExchangeName = "meter-readings-exchange";
    private const string RoutingKey = "readings";
    private readonly IConnection _connection;

    public RabbitMqPublisher(IConnection connection)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        InitializeQueue();
    }

    private void InitializeQueue()
    {
        using var channel = _connection.CreateChannelAsync(new CreateChannelOptions(false, false, null, null), CancellationToken.None).GetAwaiter().GetResult();
        
        // Declare exchange
        channel.ExchangeDeclareAsync(
            exchange: ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: CancellationToken.None).GetAwaiter().GetResult();

        // Declare queue
        channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: CancellationToken.None).GetAwaiter().GetResult();

        // Bind queue to exchange
        channel.QueueBindAsync(
            queue: QueueName,
            exchange: ExchangeName,
            routingKey: RoutingKey,
            arguments: null,
            cancellationToken: CancellationToken.None).GetAwaiter().GetResult();
    }

    public async Task PublishReadingsAsync(ReadingsRequest request)
    {
        await using var channel = await _connection.CreateChannelAsync(new CreateChannelOptions(false, false, null, null), CancellationToken.None);
        
        var message = JsonSerializer.Serialize(request);
        var body = System.Text.Encoding.UTF8.GetBytes(message);

        await channel.BasicPublishAsync(
            exchange: ExchangeName,
            routingKey: RoutingKey,
            body: body,
            cancellationToken: CancellationToken.None);
    }
}
