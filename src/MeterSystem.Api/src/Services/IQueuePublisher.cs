using MeterSystem.Shared.Models;
using RabbitMQ.Client;
using System.Text.Json;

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
        using var channel = _connection.CreateChannel();
        
        // Declare exchange
        channel.ExchangeDeclare(
            exchange: ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false);

        // Declare queue
        channel.QueueDeclare(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false);

        // Bind queue to exchange
        channel.QueueBind(
            queue: QueueName,
            exchange: ExchangeName,
            routingKey: RoutingKey);

        channel.Close();
    }

    public async Task PublishReadingsAsync(ReadingsRequest request)
    {
        using var channel = _connection.CreateChannel();
        
        var message = JsonSerializer.Serialize(request);
        var body = System.Text.Encoding.UTF8.GetBytes(message);

        var properties = channel.CreateBasicProperties();
        properties.Persistent = true;

        channel.BasicPublish(
            exchange: ExchangeName,
            routingKey: RoutingKey,
            basicProperties: properties,
            body: body);

        await Task.CompletedTask;
    }
}
