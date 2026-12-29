using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace FanControlLite;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return Smoke.Run();
        if (args.Contains("--remove-startup"))
        {
            try { Startup.Remove(); return 0; } catch { return 1; }
        }
        using var instance = new Mutex(true, @"Local\FanControlLite04",out bool first);
        using var wake = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\FanControlLite04_Open");
        if (!first) { if(!args.Contains("--logon")) wake.Set(); return 0; }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var preferences = Store.Load(out string warning);
        if (warning.Length != 0) Journal.Add(warning);
        using var form = new MainWindow(preferences,args.Contains("--logon"),args.Contains("--show"));
        var listener=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>form.OpenExisting(),null,Timeout.Infinite,false);
        try { Application.Run(form); } finally { listener.Unregister(null); }
        return 0;
    }
}
