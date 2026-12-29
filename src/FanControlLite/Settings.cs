using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace FanControlLite;

internal sealed record Preferences
{
    public int Schema { get; init; } = 1;
    public Curve Curve { get; init; } = new();
    public bool LaunchHidden { get; init; } = true;
    public bool ManualHidden { get; init; }
    public bool MinimizeToTray { get; init; } = true;
    public bool CloseToTray { get; init; } = true;
    public bool RunCurveOnLaunch { get; init; }
    public bool OnBattery { get; init; } = true;
}

internal static class Store
{
    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "FanControlLite");
    private static string FileName => Path.Combine(Folder, "preferences-v4.json");
    internal static Preferences Load(out string warning)
    {
        warning = "";
        try
        {
            if (!File.Exists(FileName)) return new();
            if (new FileInfo(FileName).Length > 65536) throw new IOException();
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName));
            if (p?.Schema != 1 || p.Curve == null) throw new InvalidDataException();
            p.Curve.Validate();
            return p;
        }
        catch(Exception)
        {
            warning = "Preferências ilegíveis. Usando os valores iniciais até você salvar.";
            return new();
        }
    }
    internal static void Save(Preferences p)
    {
        p.Curve.Validate();
        Directory.CreateDirectory(Folder);
        string tmp = FileName + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(p, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FileName, true);
    }
}

internal static class Journal
{
    private static readonly object Gate = new();
    private static readonly Queue<string> Lines = new();
    internal static void Add(string message)
    {
        lock (Gate)
        {
            while (Lines.Count >= 160) Lines.Dequeue();
            Lines.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "  " + message);
        }
    }
    internal static string Text { get { lock (Gate) return string.Join(Environment.NewLine, Lines); } }
}
