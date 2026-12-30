using System;

namespace FanControlLite;

internal sealed record Knot(int Celsius, int Percent);
internal sealed record Curve
{
    public Knot[] Points { get; init; } = [new(50, 30), new(70, 100)];
    // The v0.4.0 JSON property "Linear" is intentionally ignored on load.
    // Existing points now interpolate unless the user explicitly chooses steps here.
    public bool Stepwise { get; init; }
    public int Hysteresis { get; init; } = 2;
    public int DownDelay { get; init; } = 2;
    public int SampleSeconds { get; init; } = 1;
    public SensorKey Sensor { get; init; } = SensorKey.Package;
    public int Acceleration { get; init; } = 20;
    public int Deceleration { get; init; } = 5;
    public int Minimum { get; init; } = 0;
    public int Maximum { get; init; } = 100;
    public int Offset { get; init; }

    public void Validate()
    {
        if (Points is null || Points.Length is < 2 or > 32)
            throw new ArgumentException("Use entre 2 e 32 pontos.");
        if (Sensor is null || !Sensor.IsValid())
            throw new ArgumentException("Escolha uma referência térmica válida.");
        if (Acceleration is < 1 or > 100 || Deceleration is < 1 or > 100)
            throw new ArgumentException("Use rampas de 1 a 100 pontos percentuais por segundo.");
        if (Minimum < 0 || Maximum > 100 || Minimum > Maximum || Offset is < -100 or > 100)
            throw new ArgumentException("Confira o mínimo, o máximo e o ajuste percentual.");
        int previousTemp = -1, previousValue = -1;
        foreach (var p in Points)
        {
            if (p == null || p.Celsius is < 0 or > 110 || p.Percent is < 0 or > 100)
                throw new ArgumentException("Use temperaturas de 0 a 110 °C e alvos de 0 a 100%.");
            if (p.Celsius <= previousTemp || p.Percent < previousValue)
                throw new ArgumentException("Use uma linha por temperatura e mantenha os alvos em ordem crescente ou igual.");
            previousTemp = p.Celsius;
            previousValue = p.Percent;
        }
        if (Hysteresis is < 0 or > 15 || DownDelay is < 0 or > 120 || SampleSeconds is < 1 or > 4)
            throw new ArgumentException("Ajustes de estabilidade fora do intervalo.");
    }

    public double Requested(double c) => Math.Clamp(Target(c) + Offset, Minimum, Maximum);

    public double Target(double c)
    {
        if (!double.IsFinite(c)) throw new ArgumentException("Leitura inválida.");
        if (c <= Points[0].Celsius) return Points[0].Percent;
        for (int i = 1; i < Points.Length; i++)
        {
            var left = Points[i - 1];
            var right = Points[i];
            if (c < right.Celsius)
            {
                if (Stepwise) return left.Percent;
                double position = (c - left.Celsius) / (right.Celsius - left.Celsius);
                return left.Percent + position * (right.Percent - left.Percent);
            }
        }
        return Points[^1].Percent;
    }
}

internal sealed record SensorKey(string Group, string Id, string Label)
{
    internal static readonly SensorKey Package = new("Cpu", "", "CPU Package");
    internal bool IsValid() => Group is ("Cpu" or "Gpu" or "Board" or "Storage" or "Other")
        && Id is { Length: <= 512 } && (Id.Length > 0 || Group == "Cpu")
        && !string.IsNullOrWhiteSpace(Label) && Label.Length <= 512;
}

internal static class Thermal
{
    internal static bool IsAbsolute(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        foreach (var word in new[] { "distance", "tjmax", "tj max", "tjunction", "delta", "offset", "margin", "headroom", "critical", "limit", "threshold" })
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    internal static bool IsValid(double temperature) => double.IsFinite(temperature) && temperature > 0 && temperature <= 125;
}

internal sealed class Governor
{
    internal const int HighThreshold = 80;
    private long lastMs;
    private long? coolingSince;
    private double anchor, accepted;
    private bool initialized;
    internal double Command { get; private set; }
    internal double Desired { get; private set; }
    internal bool Moving => Command != accepted;
    internal bool CoolingPending => coolingSince.HasValue;
    internal bool High => Command >= HighThreshold;

    internal void Update(Curve curve, double temperature, long nowMs)
    {
        if (!Thermal.IsValid(temperature)) throw new ArgumentException("Leitura térmica inválida.");
        if (nowMs < lastMs) throw new ArgumentException("Relógio fora de ordem.");
        Desired = curve.Requested(temperature);
        if (!initialized)
        {
            Command = Desired;
            anchor = temperature;
            initialized = true;
        }
        else
        {
            // Integrate only the target already observed over this interval.
            double elapsed = (nowMs - lastMs) / 1000.0;
            Command = Command < accepted
                ? Math.Min(accepted, Command + curve.Acceleration * elapsed)
                : Math.Max(accepted, Command - curve.Deceleration * elapsed);
            Command = Math.Clamp(Command, curve.Minimum, curve.Maximum);
        }
        lastMs = nowMs;
        if (temperature >= anchor)
        {
            anchor = temperature;
            coolingSince = null;
        }
        else if (anchor - temperature >= curve.Hysteresis)
        {
            coolingSince ??= nowMs;
            if (nowMs - coolingSince.Value >= curve.DownDelay * 1000L)
            {
                anchor = temperature;
                coolingSince = null;
            }
        }
        else coolingSince = null;
        accepted = curve.Requested(anchor);
    }
}
