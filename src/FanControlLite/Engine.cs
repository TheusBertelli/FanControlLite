using System;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed class EnergyIo : IFanIo
{
    public uint State() => EnergyDriver.ReadState();
    public void Set(bool high) => EnergyDriver.SetHigh(high);
    public void Settle(int ms) => Thread.Sleep(ms);
}

internal sealed record Reading(double? Celsius, double? Percent, string Mode, string Detail);
internal static class Engine
{
    internal static void Loop(Preferences p, CancellationToken token, Action<Reading> publish)
    {
        Compatibility.Verify();
        Compatibility.CheckConflicts();
        var fan = new FanSession(new EnergyIo());
        var governor = new Governor();
        var clock = Stopwatch.StartNew();
        long checkProcessesAt = 0;
        bool? previousHigh = null;
        using var cpu = new Cpu();
        try
        {
            cpu.Open();
            fan.CheckIdle();
            while (!token.IsCancellationRequested)
            {
                long started = clock.ElapsedMilliseconds;
                if (started >= checkProcessesAt)
                {
                    Compatibility.CheckConflicts();
                    checkProcessesAt = started + 15000;
                }
                double temp = cpu.Read();
                long sampleTime = clock.ElapsedMilliseconds;
                if (sampleTime - started > 5000)
                    throw new InvalidOperationException("Leitura da CPU demorou mais de 5 segundos.");
                bool powerAllowed = p.OnBattery || SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
                if (!powerAllowed) governor = new Governor();
                bool high = powerAllowed && governor.Evaluate(p.Curve,temp,sampleTime);
                fan.Update(high,sampleTime,token);
                string mode = high ? "Alto · confirmado pelo driver" : "Automático Lenovo";
                string detail = powerAllowed ? "CPU Package · curva ativa" : "Pausada fora da tomada";
                publish(new Reading(temp,p.Curve.Target(temp),mode,detail));
                if (previousHigh != high) Journal.Add(mode);
                previousHigh = high;
                long next = Math.Min(sampleTime + p.Curve.SampleSeconds * 1000L, fan.RenewAt);
                int wait = (int)Math.Clamp(next - clock.ElapsedMilliseconds, 1, 4000);
                if (token.WaitHandle.WaitOne(wait)) break;
            }
        }
        finally { fan.Release(); }
    }

    internal static void Pulse(CancellationToken token, Action<Reading> publish)
    {
        Compatibility.Verify();
        Compatibility.CheckConflicts();
        var fan = new FanSession(new EnergyIo());
        fan.CheckIdle();
        var timer = Stopwatch.StartNew();
        try
        {
            fan.Update(true,0,token);
            publish(new Reading(null,100,"Alto · confirmado pelo driver","Teste de 8 segundos"));
            token.WaitHandle.WaitOne((int)Math.Max(0,8000 - timer.ElapsedMilliseconds));
        }
        finally { fan.Release(); }
    }

    internal static void Restore()
    {
        Compatibility.Verify();
        Compatibility.CheckConflicts();
        new FanSession(new EnergyIo()).Release(true);
    }
}
