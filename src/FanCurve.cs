using System;
using System.Collections.Generic;
using System.Linq;

namespace EmberRGB
{
    // Pure curve evaluation only. This class never opens or changes hardware.
    internal sealed class FanCurve
    {
        internal struct Point
        {
            internal double Temperature,
                Percent;

            internal Point(double temperature, double percent)
            {
                Temperature = temperature;
                Percent = percent;
            }
        }

        readonly Point[] points;

        internal FanCurve(IEnumerable<Point> values)
        {
            if (values == null)
                throw new ArgumentNullException("values");
            points = values.ToArray();
            if (points.Length < 2)
                throw new ArgumentException("A curve needs at least two points.");
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                if (
                    Double.IsNaN(p.Temperature)
                    || Double.IsInfinity(p.Temperature)
                    || Double.IsNaN(p.Percent)
                    || Double.IsInfinity(p.Percent)
                    || p.Temperature < 0
                    || p.Temperature > 150
                    || p.Percent < 0
                    || p.Percent > 100
                    || (
                        i > 0
                        && (p.Temperature <= points[i - 1].Temperature || p.Percent < points[i - 1].Percent)
                    )
                )
                    throw new ArgumentException(
                        "Curve points must have increasing temperatures and nondecreasing speeds."
                    );
            }
        }

        internal double Evaluate(double temperature)
        {
            if (
                Double.IsNaN(temperature)
                || Double.IsInfinity(temperature)
                || temperature < 0
                || temperature > 150
            )
                throw new ArgumentOutOfRangeException("temperature");
            if (temperature <= points[0].Temperature)
                return points[0].Percent;
            for (int i = 1; i < points.Length; i++)
                if (temperature <= points[i].Temperature)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    return a.Percent
                        + (b.Percent - a.Percent)
                            * (temperature - a.Temperature)
                            / (b.Temperature - a.Temperature);
                }
            return points[points.Length - 1].Percent;
        }
    }
}
