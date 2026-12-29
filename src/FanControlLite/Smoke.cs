using System;
using System.Drawing;
using System.Linq;
using System.Reflection;

namespace FanControlLite;
internal static class Smoke
{
    // CI runs this on the published release without access to notebook hardware.
    internal static int Run()
    {
        try
        {
            var curve=new Curve();
            curve.Validate();
            using var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("FanControlLite.ico");
            using var image=new Icon(icon);
            using var cpu=new Cpu(); // Load the shipped dependency without opening a driver.
            return image.Width>0 && curve.Target(60)==50 && curve.Target(70)==100 ? 0 : 1;
        } catch { return 1; }
    }
}
