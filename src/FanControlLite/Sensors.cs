using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;

namespace FanControlLite;

internal sealed record SensorChoice(SensorKey Key, double? Sample)
{
    public override string ToString() => Sample is double t ? $"{Key.Label}  ·  {t:0.#} °C" : Key.Label;
}

internal sealed class Sensors : IThermalSource
{
    private readonly Computer computer = new();
    private IHardware[] route;
    private ISensor selected;
    public string Label { get; private set; }

    private void OpenGroup(string group)
    {
        bool all = group == "All";
        computer.IsCpuEnabled = all || group == "Cpu";
        computer.IsGpuEnabled = all || group == "Gpu";
        computer.IsMotherboardEnabled = all || group == "Board";
        computer.IsStorageEnabled = all || group == "Storage";
        bool other = all || group == "Other";
        computer.IsMemoryEnabled = computer.IsControllerEnabled = computer.IsNetworkEnabled = other;
        computer.IsBatteryEnabled = computer.IsPsuEnabled = computer.IsPowerMonitorEnabled = other;
        computer.Open();
    }

    private static string Group(IHardware root) => root.HardwareType switch
    {
        HardwareType.Cpu => "Cpu",
        HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia => "Gpu",
        HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController => "Board",
        HardwareType.Storage => "Storage",
        _ => "Other"
    };

    private static IEnumerable<(IHardware[] Path, ISensor Sensor)> Walk(IHardware[] path)
    {
        var owner = path[^1];
        owner.Update();
        foreach (var sensor in owner.Sensors)
            if (sensor.SensorType == SensorType.Temperature && Thermal.IsAbsolute(sensor.Name))
                yield return (path, sensor);
        foreach (var child in owner.SubHardware)
            foreach (var item in Walk([..path, child])) yield return item;
    }

    private static string Describe(IHardware owner, ISensor sensor) => $"{owner.Name} · {sensor.Name}";

    internal static List<SensorChoice> Discover()
    {
        using var session = new Sensors();
        session.OpenGroup("All");
        var choices = new List<SensorChoice>();
        foreach (var root in session.computer.Hardware)
        {
            try
            {
                foreach (var (path, sensor) in Walk([root]))
                    if (sensor.Value is float v && Thermal.IsValid(v))
                        choices.Add(new(new(Group(root), sensor.Identifier.ToString(), Describe(path[^1], sensor)), v));
            }
            catch (Exception ex) { Journal.Add(root.Name + " · " + ex.Message); }
        }
        return choices.OrderByDescending(s => s.Key.Group == "Cpu" && s.Key.Label.EndsWith(" · CPU Package", StringComparison.OrdinalIgnoreCase))
                      .ThenBy(s => s.Key.Label).ToList();
    }

    internal void Open(SensorKey key)
    {
        OpenGroup(key.Group);
        foreach (var root in computer.Hardware.Where(h => Group(h) == key.Group))
            foreach (var (path, sensor) in Walk([root]))
                if (key.Id.Length == 0 ? sensor.Name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase)
                                       : sensor.Identifier.ToString() == key.Id)
                {
                    route = path;
                    selected = sensor;
                    Label = Describe(path[^1], sensor);
                    return;
                }
        throw new InvalidOperationException($"Sensor ausente: {key.Label}. Use Detectar sensores para escolher uma fonte disponível.");
    }

    public double Read()
    {
        if (route == null || !computer.Hardware.Contains(route[0])) throw Missing();
        for (int i = 0; i < route.Length; i++)
        {
            if (i > 0 && !route[i-1].SubHardware.Contains(route[i])) throw Missing();
            route[i].Update();
        }
        if (!route[^1].Sensors.Contains(selected) || selected.Value is not float t || !Thermal.IsValid(t)) throw Missing();
        return t;
    }

    private InvalidOperationException Missing() => new($"Leitura indisponível em {Label}. Para a CPU, confira o PawnIO.");
    public void Dispose() => computer.Close();
}
