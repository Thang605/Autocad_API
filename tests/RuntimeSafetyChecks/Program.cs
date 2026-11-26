using MyFirstProject.Shared.Geometry;

int checks = 0;
void Check(bool condition, string name) { checks++; if (!condition) throw new Exception(name); }
void Throws(Action action, string name) { checks++; try { action(); } catch (ArgumentException) { return; } catch (InvalidOperationException) { return; } throw new Exception(name); }
foreach (var (start, end, step) in new[] { (0d, 0d, 1d), (0d, 1d, 1d), (0d, 1.01, 1d), (0d, 100000d, 1d), (100000d, 0d, 1d), (-300d, 300d, .37) })
{
    double[] values = BoundedSampling.InteriorOffsets(start, end, step).ToArray();
    Check(values.Length == Math.Max(0, (int)Math.Ceiling(Math.Abs(end - start) / step) - 1), "count");
    double previous = start;
    foreach (double value in values)
    {
        Check(value > Math.Min(start, end) && value < Math.Max(start, end), "interior");
        Check(Math.Abs(value - previous) <= step + 1e-8, "spacing");
        Check(Math.Sign(value - previous) == Math.Sign(end - start), "monotonic");
        previous = value;
    }
    Check(Math.Abs(end - previous) <= step + 1e-8, "last gap");
}
foreach (double step in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
    Throws(() => BoundedSampling.InteriorOffsets(0, 10, step).ToArray(), "invalid spacing");
Throws(() => BoundedSampling.InteriorOffsets(0, 1e12, .01).ToArray(), "huge count");
foreach (double root in new[] { 0d, 1d, .0001, .12345678, .9999 })
{
    int calls = 0;
    double result = BoundedSampling.FindZero(0, 1, x => { calls++; return 1e6 * (x - root); }, .0001);
    Check(Math.Abs(result - root) <= 1e-10, "root");
    Check(calls <= 82, "bounded iterations");
}
Throws(() => BoundedSampling.FindZero(0, 1, _ => 1, .1), "no bracket");
Throws(() => BoundedSampling.FindZero(0, 1, x => x < .5 ? -1 : 1, .1), "discontinuity");
Throws(() => BoundedSampling.FindZero(0, 1, _ => double.NaN, .1), "invalid elevation");
Console.WriteLine($"PASS: {checks} assertions; finite sampling and bounded bisection. No CAD runtime exercised.");
