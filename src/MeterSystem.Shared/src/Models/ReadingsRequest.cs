namespace MeterSystem.Shared.Models;

public record ReadingsRequest(
    long MeterNumber,
    Dictionary<DateTime, double> Readings
);

public record RawReadingsRequest(
    long MeterNumber,
    string Data
);
