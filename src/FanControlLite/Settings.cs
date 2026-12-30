using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace FanControlLite;

internal sealed record Preferences
{
    public int Schema { get; init; } = 1;
    public Curve Curve { get; init; } = new();
    public string ActiveName { get; init; } = "Principal";
    public Dictionary<string, Curve> OtherCurves { get; init; } = new();
    internal void Validate()
    {
        static bool NameOk(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 40 && name == name.Trim();
        if (Schema != 1 || !NameOk(ActiveName) || Curve == null || OtherCurves == null || OtherCurves.Count > 7)
            throw new ArgumentException("Perfil de ventilação inválido.");
        Curve.Validate();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ActiveName };
        foreach (var (name, curve) in OtherCurves)
        {
            if (!NameOk(name) || !names.Add(name) || curve == null) throw new ArgumentException("Nome de curva inválido ou repetido.");
            curve.Validate();
        }
    }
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
    internal static Preferences Load(out string warning) => LoadFrom(FileName, out warning);
    internal static Preferences LoadFrom(string path, out string warning)
    {
        warning = "";
        try
        {
            if (!File.Exists(path)) return new();
            if (new FileInfo(path).Length > 262144) throw new IOException();
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
            if (p?.Schema != 1 || p.Curve == null) throw new InvalidDataException();
            p.Validate();
            return p;
        }
        catch(Exception)
        {
            warning = "Preferências ilegíveis. Usando os valores iniciais até você salvar.";
            return new();
        }
    }
    internal static void Save(Preferences preferences) => SaveTo(FileName, preferences);
    internal static void SaveTo(string path, Preferences preferences)
    {
        preferences.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true }));
            if (new FileInfo(tmp).Length > 262144) throw new IOException("Perfil muito grande.");
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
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
