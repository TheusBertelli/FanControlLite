using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed class Preview : Control
{
    internal Curve Model = new();
    internal double? Live;
    internal Preview() { DoubleBuffered = true; BackColor = Color.White; ResizeRedraw = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int left=48, right=Width-27, top=13, bottom=Height-24;
        if (right<=left || top>=bottom) return;
        int min = Math.Max(0, Math.Min(Model.Points[0].Celsius-10,40));
        int max = Math.Min(125, Math.Max(Model.Points[^1].Celsius+10,90));
        float X(double c) => left+(float)((c-min)/(max-min))*(right-left);
        float Y(double percent) => bottom-(float)percent/100*(bottom-top);
        using var faint = new Pen(Color.FromArgb(224,231,235));
        using var path = new Pen(Color.FromArgb(0,114,112),2.5f);
        using var point = new SolidBrush(path.Color);
        using var label = new SolidBrush(Color.FromArgb(57,72,80));
        using var font = new Font("Segoe UI",8);
        foreach (int value in new[]{0,50,100})
        {
            g.DrawLine(faint,left,Y(value),right,Y(value));
            g.DrawString(value+"%",font,label,1,Y(value)-6);
        }
        for (int c = (min+9)/10*10; c<=max; c+=10)
            g.DrawString(c+"°",font,label,X(c)-8,bottom+4);
        var prev = new PointF(left,Y(Model.Target(min)));
        foreach(var k in Model.Points)
        {
            var current = new PointF(X(k.Celsius),Y(k.Percent));
            if (!Model.Linear) { g.DrawLine(path,prev,new PointF(current.X,prev.Y)); prev.X=current.X; }
            g.DrawLine(path,prev,current);
            g.FillEllipse(point,current.X-3,current.Y-3,6,6);
            prev=current;
        }
        g.DrawLine(path,prev,new PointF(right,prev.Y));
        if (Live is double live && live>=min && live<=max)
        {
            using var marker = new Pen(Color.FromArgb(185,101,28)) { DashStyle=DashStyle.Dash };
            g.DrawLine(marker,X(live),top,X(live),bottom);
        }
    }
}
