using System;
using EmberRGB;

class FanCurveTests
{
    static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void Main()
    {
        var curve = new FanCurve(
            new[] { new FanCurve.Point(30, 25), new FanCurve.Point(50, 50), new FanCurve.Point(80, 100) }
        );
        Check(
            curve.Evaluate(20) == 25 && curve.Evaluate(40) == 37.5 && curve.Evaluate(100) == 100,
            "Curve boundaries or interpolation"
        );
        bool rejected = false;
        try
        {
            new FanCurve(new[] { new FanCurve.Point(30, 60), new FanCurve.Point(60, 40) });
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Check(rejected, "Unsafe descending curve accepted");
        rejected = false;
        try
        {
            curve.Evaluate(Double.NaN);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejected = true;
        }
        Check(rejected, "Missing sensor reading accepted");
        Console.WriteLine(
            "PASS: fan curve interpolation, validation and invalid sensor rejection; no hardware accessed."
        );
    }
}
