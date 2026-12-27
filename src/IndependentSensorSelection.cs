using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    // Provider-neutral selection; callers must supply current acquisition times,
    // not the timestamp at which a cached value was last displayed.
    internal static class IndependentSensorSelection
    {
        internal sealed class Batch
        {
            internal DateTime AcquiredUtc { get; set; }
            internal bool Succeeded { get; set; }
            internal IList<SensorReading> Readings { get; set; }
        }

        internal static List<SensorReading> Fresh(Batch batch, DateTime now, TimeSpan maxAge)
        {
            if (
                batch == null
                || !batch.Succeeded
                || batch.Readings == null
                || maxAge <= TimeSpan.Zero
                || batch.AcquiredUtc.Kind != DateTimeKind.Utc
                || now.Kind != DateTimeKind.Utc
                || batch.AcquiredUtc > now
                || now - batch.AcquiredUtc > maxAge
            )
                return new List<SensorReading>();
            return batch
                .Readings.Where(r =>
                    r != null
                    && r.HasValidValue
                    && !String.IsNullOrWhiteSpace(r.Provider)
                    && !String.IsNullOrWhiteSpace(r.Key)
                    && !String.IsNullOrWhiteSpace(r.Sensor)
                )
                .ToList();
        }

        internal static HashSet<SensorMetric> Missing(
            IList<SensorReading> preferred,
            IEnumerable<SensorMetric> requested
        )
        {
            var missing = new HashSet<SensorMetric>(requested);
            if (preferred != null)
                foreach (var row in preferred)
                    if (row != null && row.HasValidValue)
                        missing.Remove(row.Metric);
            return missing;
        }
    }
}
