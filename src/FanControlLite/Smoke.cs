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
            using var sensors=new Sensors(); // Load the shipped dependency without opening a driver.
            using var graph=new Preview { Model=curve, Live=62.5, Command=60, Width=640, Height=180 };
            using var bitmap=new Bitmap(graph.Width,graph.Height);
            graph.DrawToBitmap(bitmap,graph.ClientRectangle);
            return image.Width>0 && curve.Target(60)==65 && curve.Target(65)==82.5 && curve.Target(70)==100 ? 0 : 1;
        } catch { return 1; }
    }
}
