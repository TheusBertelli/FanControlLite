using System;
using System.Threading;

namespace FanControlLite;

internal interface IThermalSource : IDisposable
{
    string Label { get; }
    double Read();
}

internal interface ILoopHost
{
    long Millis { get; }
    bool OnAc { get; }
    IThermalSource Open(SensorKey key);
    void CheckConflicts();
    bool Wait(int ms, CancellationToken token);
}

internal sealed record Reading(double? Celsius, double? Percent, string Mode, string Detail,
                               double? Command = null, string Sensor = "", Curve Model = null);

internal static class ControlLoop
{
    internal static void Run(Func<Preferences> settings, FanSession fan, ILoopHost host,
        CancellationToken token, Action<Reading> publish, bool manualHigh = false)
    {
        fan.CheckIdle();
        var governor = new Governor();
        long checkProcessesAt = 0, readAt = 0;
        double temperature = 0;
        IThermalSource sensors = null;
        SensorKey key = null;
        bool? previousHigh = null;
        bool previousAllowed = false;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var p = settings();
                var curve = p.Curve;
                long now = host.Millis;
                if (now >= checkProcessesAt)
                {
                    host.CheckConflicts();
                    if (checkProcessesAt > 0 && !fan.OwnsCommand) fan.CheckIdle();
                    checkProcessesAt = now + 15000;
                }
                if (key != curve.Sensor)
                {
                    fan.Release();
                    sensors?.Dispose();
                    sensors = null;
                    sensors = host.Open(curve.Sensor);
                    key = curve.Sensor;
                    governor = new Governor();
                    readAt = 0;
                }
                bool allowed = p.OnBattery || host.OnAc;
                if (now >= readAt || allowed != previousAllowed)
                {
                    long start = host.Millis;
                    temperature = sensors.Read();
                    if (!Thermal.IsValid(temperature)) throw new InvalidOperationException("Temperatura indisponível na fonte selecionada.");
                    now = host.Millis;
                    if (now - start > 5000) throw new InvalidOperationException("O sensor levou mais de 5 segundos para responder.");
                    readAt = now + curve.SampleSeconds * 1000L;
                }
                // Discard stale work if the user selected another sensor during a blocking read.
                var current = settings();
                if (!ReferenceEquals(p, current)) continue;
                token.ThrowIfCancellationRequested();
                if (allowed && !manualHigh) governor.Update(curve, temperature, now);
                else if (!allowed && previousAllowed) governor = new Governor();
                bool high = allowed && (manualHigh || governor.High);
                fan.Update(high, now, token);
                string mode = high ? "Alto · confirmado pelo driver" : "Automático Lenovo";
                publish(new(temperature, manualHigh ? null : curve.Requested(temperature), mode,
                            allowed ? (manualHigh ? "Controle manual" : p.ActiveName) : "Pausada fora da tomada",
                            allowed && !manualHigh ? governor.Command : null, sensors.Label, manualHigh ? null : curve));
                if (previousHigh != high) Journal.Add(mode);
                previousHigh = high;
                previousAllowed = allowed;
                long next = Math.Min(readAt, fan.RenewAt);
                if (allowed && (governor.Moving || governor.CoolingPending)) next = Math.Min(next, now + 250);
                int wait = (int)Math.Clamp(next - host.Millis, 1, 4000);
                if (host.Wait(wait,token)) break;
            }
        }
        finally
        {
            try { fan.Release(); }
            finally { sensors?.Dispose(); }
        }
    }

}
