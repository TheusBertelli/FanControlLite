using System;
using System.Linq;

namespace FanControlLite;

internal sealed record Knot(int Celsius, int Percent);
internal sealed record Curve
{
    public Knot[] Points { get; init; } = [new(60, 50), new(70, 100)];
    public bool Linear { get; init; }
    public int Hysteresis { get; init; } = 3;
    public int DownDelay { get; init; } = 15;
    public int SampleSeconds { get; init; } = 2;
    public void Validate()
    {
        if (Points is null || Points.Length is < 2 or > 32)
            throw new ArgumentException("Use entre 2 e 32 pontos.");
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

    public double Target(double c)
    {
        if (!double.IsFinite(c)) throw new ArgumentException("Leitura inválida.");
        if (c <= Points[0].Celsius) return Points[0].Percent;
        for (int i = 1; i < Points.Length; i++)
        {
            var left = Points[i - 1];
            var right = Points[i];
            if (c < right.Celsius)
                return Linear ? left.Percent + (right.Percent - left.Percent) *
                    (c-left.Celsius) / (right.Celsius-left.Celsius) : left.Percent;
        }
        return Points[^1].Percent;
    }
}

internal sealed class Governor
{
    public const int HighThreshold = 80;
    public bool High { get; private set; }
    private long? coolSince;
    public bool Evaluate(Curve curve, double c, long nowMs)
    {
        if (!double.IsFinite(c) || c <= 0 || c > 125)
            throw new ArgumentException("Temperatura da CPU indisponível.");
        if (curve.Target(c) >= HighThreshold)
        {
            High = true;
            coolSince = null;
        }
        else if (High && curve.Target(c + curve.Hysteresis) < HighThreshold)
        {
            coolSince ??= nowMs;
            if (nowMs - coolSince.Value >= curve.DownDelay * 1000L) High = false;
        }
        else coolSince = null;
        return High;
    }
}
