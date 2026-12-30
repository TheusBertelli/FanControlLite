using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed class EnergyIo : IFanIo
{
    internal bool Recorded { get; private set; }
    internal static string Marker => Path.Combine(Store.Folder, "fan-session.pending");
    public uint State() => EnergyDriver.ReadState();
    public void Set(bool high)
    {
        if (high && !Recorded)
        {
            Directory.CreateDirectory(Store.Folder);
            File.WriteAllText(Marker, "82VY JKCN54WW");
            Recorded = true;
        }
        EnergyDriver.SetHigh(high);
    }
    public void Settle(int ms) => Thread.Sleep(ms);
    internal static void Clear() { if (File.Exists(Marker)) File.Delete(Marker); }
}

internal sealed class WindowsLoopHost : ILoopHost
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    public long Millis => clock.ElapsedMilliseconds;
    public bool OnAc => SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
    public IThermalSource Open(SensorKey key)
    {
        var sensors = new Sensors();
        try { sensors.Open(key); return sensors; }
        catch { sensors.Dispose(); throw; }
    }
    public void CheckConflicts() => Compatibility.CheckConflicts();
    public bool Wait(int ms, CancellationToken token) => token.WaitHandle.WaitOne(ms);
}

internal static class Engine
{
    internal static void Loop(Func<Preferences> settings, CancellationToken token, Action<Reading> publish, bool manualHigh=false)
    {
        Compatibility.Verify();
        Compatibility.CheckConflicts();
        var io=new EnergyIo();
        var fan=new FanSession(io);
        try { ControlLoop.Run(settings, fan, new WindowsLoopHost(), token, publish, manualHigh); }
        finally { if(io.Recorded && !fan.OwnsCommand) EnergyIo.Clear(); }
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
            publish(new(null,null,"Alto · confirmado pelo driver","Teste manual de 8 segundos"));
            token.WaitHandle.WaitOne((int)Math.Max(0,8000 - timer.ElapsedMilliseconds));
        }
        finally { fan.Release(); EnergyIo.Clear(); }
    }

    internal static void Restore()
    {
        Compatibility.Verify();
        Compatibility.CheckConflicts();
        new FanSession(new EnergyIo()).RestoreKnown();
        EnergyIo.Clear();
    }
}
