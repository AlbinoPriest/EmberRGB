using System;
using System.Collections.Generic;
using EmberRGB;

class IndependentSensorSelectionTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void Main()
    {
        var now = DateTime.UtcNow;
        var zero = new SensorReading
        {
            Key = "fixture:fan",
            Sensor = "Fixture board",
            Provider = "Fixture",
            Metric = SensorMetric.CpuHeaderFan,
            Unit = "RPM",
            Value = 0,
        };
        var bad = new SensorReading
        {
            Key = "fixture:cpu",
            Sensor = "Fixture CPU",
            Provider = "Fixture",
            Metric = SensorMetric.CpuTemperature,
            Unit = "°C",
            Value = Double.NaN,
        };
        var batch = new IndependentSensorSelection.Batch
        {
            Succeeded = true,
            AcquiredUtc = now,
            Readings = new List<SensorReading> { zero, bad },
        };
        var rows = IndependentSensorSelection.Fresh(batch, now, TimeSpan.FromSeconds(5));
        Check(rows.Count == 1 && rows[0].Value == 0, "Valid stopped fan or invalid value handling");
        Check(
            IndependentSensorSelection.Fresh(batch, now.AddSeconds(6), TimeSpan.FromSeconds(5)).Count == 0,
            "Stale data survived"
        );
        Check(
            IndependentSensorSelection.Fresh(batch, now.AddSeconds(-1), TimeSpan.FromSeconds(5)).Count == 0,
            "Future timestamp accepted"
        );
        batch.Succeeded = false;
        Check(
            IndependentSensorSelection.Fresh(batch, now, TimeSpan.FromSeconds(5)).Count == 0,
            "Failed query returned cached data"
        );
        var missing = IndependentSensorSelection.Missing(
            rows,
            new[] { SensorMetric.CpuHeaderFan, SensorMetric.CpuTemperature }
        );
        Check(
            !missing.Contains(SensorMetric.CpuHeaderFan) && missing.Contains(SensorMetric.CpuTemperature),
            "Demand selection ignored measured zero or missing value"
        );
        Console.WriteLine(
            "PASS: provider freshness, acquisition failure, zero and per-metric demand; no hardware accessed."
        );
    }
}
