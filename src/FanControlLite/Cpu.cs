using System;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace FanControlLite;

internal sealed class Cpu : IDisposable
{
    private readonly Computer computer = new() { IsCpuEnabled = true };
    private IHardware hardware;
    internal void Open()
    {
        computer.Open();
        hardware = computer.Hardware.FirstOrDefault(x => x.HardwareType == HardwareType.Cpu)
            ?? throw new InvalidOperationException("CPU indisponível no LibreHardwareMonitor.");
    }
    internal double Read()
    {
        hardware.Update();
        var sensor = hardware.Sensors.FirstOrDefault(x => x.SensorType == SensorType.Temperature &&
            x.Name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase));
        if (sensor?.Value is not float c || !float.IsFinite(c) || c <= 0 || c > 125)
            throw new InvalidOperationException("CPU Package sem leitura válida. Confira o PawnIO e abra o aplicativo como administrador.");
        return c;
    }
    public void Dispose() => computer.Close();
}
