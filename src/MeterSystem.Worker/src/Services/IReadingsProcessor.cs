using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Logging;
using MeterSystem.Shared.Models;
using MeterSystem.Shared.Services;

namespace MeterSystem.Worker.Services;

public interface IReadingsProcessor
{
    Task ProcessAsync(ReadingsRequest request);
}

public class ReadingsProcessor : IReadingsProcessor
{
    private readonly IDbConnectionFactory _dbConnectionFactory;
    private readonly ILogger<ReadingsProcessor> _logger;

    public ReadingsProcessor(IDbConnectionFactory dbConnectionFactory, ILogger<ReadingsProcessor> logger)
    {
        _dbConnectionFactory = dbConnectionFactory ?? throw new ArgumentNullException(nameof(dbConnectionFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task ProcessAsync(ReadingsRequest request)
    {
        using var connection = _dbConnectionFactory.CreateConnection();
        await connection.OpenAsync();

        using var transaction = connection.BeginTransaction();

        try
        {
            // Get or create meter
            var meterId = await GetOrCreateMeterAsync(connection, request.MeterNumber);

            // Insert readings (idempotent - duplicates will be ignored)
            await InsertReadingsAsync(connection, meterId, request.Readings);

            await transaction.CommitAsync();
            _logger.LogInformation("Processed {ReadingCount} readings for meter {MeterNumber}", 
                request.Readings.Count, request.MeterNumber);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Failed to process readings for meter {MeterNumber}", request.MeterNumber);
            throw;
        }
    }

    private async Task<long> GetOrCreateMeterAsync(IDbConnection connection, long meterNumber)
    {
        // Try to get existing meter
        var meterId = await connection.QuerySingleOrDefaultAsync<long?>(
            "SELECT meter_id FROM meters WHERE meter_number = @MeterNumber",
            new { MeterNumber = meterNumber });

        if (meterId.HasValue)
        {
            return meterId.Value;
        }

        // Create new meter
        meterId = await connection.QuerySingleAsync<long>(
            "INSERT INTO meters (meter_number) VALUES (@MeterNumber) RETURNING meter_id",
            new { MeterNumber = meterNumber });

        return meterId.Value;
    }

    private async Task InsertReadingsAsync(IDbConnection connection, long meterId, Dictionary<DateTime, double> readings)
    {
        foreach (var (timestamp, value) in readings)
        {
            try
            {
                // Use ON CONFLICT to implement idempotency
                // If a duplicate (meter_id, value_at) exists, do nothing
                await connection.ExecuteAsync(
                    @"INSERT INTO meter_readings (meter_id, value_at, value, received_at_utc)
                      VALUES (@MeterId, @ValueAt, @Value, @ReceivedAtUtc)
                      ON CONFLICT (meter_id, value_at) DO NOTHING",
                    new
                    {
                        MeterId = meterId,
                        ValueAt = timestamp,
                        Value = value,
                        ReceivedAtUtc = DateTime.UtcNow
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to insert reading for meter {MeterId} at {Timestamp}", meterId, timestamp);
                // Continue processing other readings
            }
        }
    }
}
