namespace Deskify.Core.Nimbus;

public sealed class Spring
{
    private double _k, _d;

    public double Value { get; private set; }
    public double Target { get; private set; }
    public double Velocity { get; private set; }
    public bool Moving => Value != Target || Velocity != 0;

    public Spring(double value = 0, string physics = "smooth", double speed = 1)
    {
        Value = Target = value;
        Configure(physics, speed);
    }

    private static (double K, double D) Preset(string physics) => physics switch
    {
        "spring" => (230, 17),
        "snappy" => (420, 40),
        "bouncy" => (300, 12),
        _ => (120, 22.5),
    };

    public void Configure(string physics, double speed = 1)
    {
        var (k, d) = Preset(physics);
        speed = Math.Max(0.2, speed);
        _k = k * speed * speed;
        _d = d * speed;
    }

    public void Set(double target, bool instant = false)
    {
        Target = target;
        if (instant) { Value = target; Velocity = 0; }
    }

    public bool Step(double dt)
    {
        if (!Moving) return false;
        var left = Math.Min(dt, 0.1);
        while (left > 0)
        {
            var h = Math.Min(left, 1 / 240.0);
            var acc = -_k * (Value - Target) - _d * Velocity;
            Velocity += acc * h;
            Value += Velocity * h;
            left -= h;
        }
        var scale = Math.Max(1, Math.Abs(Target)) ;
        if (Math.Abs(Value - Target) < 0.002 * scale && Math.Abs(Velocity) < 0.01 * scale)
        {
            Value = Target;
            Velocity = 0;
            return false;
        }
        return true;
    }
}
