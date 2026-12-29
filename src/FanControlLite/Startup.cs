using System;
using System.IO;
using System.Security.Principal;
using System.Runtime.InteropServices;

namespace FanControlLite;

internal static class Startup
{
    private static string Sid => WindowsIdentity.GetCurrent().User.Value;
    private static string Name => "FanControlLite-" + Sid;
    internal static string InstallPath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.ProgramFiles), "FanControlLite", "FanControlLite.exe");

    private static dynamic Folder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service.GetFolder(@"\");
    }
    internal static bool Registered()
    {
        try { return (bool)Folder().GetTask(Name).Enabled; }
        catch(COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { return false; }
        catch(FileNotFoundException) { return false; }
    }

    internal static void Remove()
    {
        try { Folder().DeleteTask(Name,0); }
        catch(COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { }
        catch(FileNotFoundException) { }
    }
    internal static void Register()
    {
        string path = Path.GetFullPath(Environment.ProcessPath);
        if (!string.Equals(path, InstallPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use a versão instalada em Arquivos de Programas para ativar o início com o Windows.");
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        dynamic def = service.NewTask(0);
        def.RegistrationInfo.Description = "Abre o Fan Control Lite na sessão deste usuário.";
        def.Principal.UserId = Sid;
        def.Principal.LogonType = 3; // interactive token
        def.Principal.RunLevel = 1;
        dynamic trigger = def.Triggers.Create(9); // logon
        trigger.UserId = Sid;
        trigger.Delay = "PT8S";
        dynamic action = def.Actions.Create(0);
        action.Path = path;
        action.WorkingDirectory = Path.GetDirectoryName(path);
        action.Arguments = "--logon";
        def.Settings.ExecutionTimeLimit = "PT0S";
        def.Settings.DisallowStartIfOnBatteries = false;
        def.Settings.StopIfGoingOnBatteries = false;
        def.Settings.MultipleInstances = 2;
        service.GetFolder(@"\").RegisterTaskDefinition(Name,def,6,Sid,null,3);
        if (!Registered()) throw new InvalidOperationException("O Agendador não confirmou a tarefa de logon.");
    }
}
