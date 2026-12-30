using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed class Preview : Control
{
    internal Curve Model = new();
    internal double? Live, Command;
    internal Preview() { DoubleBuffered = true; BackColor = Color.White; ResizeRedraw = true; }
    private Point? pointer;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        pointer = e.Location;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        pointer = null;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int left=48, right=Width-27, top=13, bottom=Height-24;
        if (right<=left || top>=bottom) return;
        int min = Math.Max(0, Math.Min(Model.Points[0].Celsius-10,40));
        int max = Math.Min(125, Math.Max(Model.Points[^1].Celsius+10,90));
        if (Live is double observed)
        {
            min = Math.Min(min, (int)Math.Floor(observed));
            max = Math.Max(max, (int)Math.Ceiling(observed));
        }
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
        var prev = new PointF(left,Y(Model.Requested(min)));
        for (int i=0; i<Model.Points.Length; i++)
        {
            var k=Model.Points[i];
            var current=new PointF(X(k.Celsius),Y(Model.Requested(k.Celsius)));
            if (Model.Stepwise)
            {
                g.DrawLine(path,prev,new PointF(current.X,prev.Y));
                prev.X=current.X;
            }
            else if (i>0)
            {
                var before=Model.Points[i-1];
                foreach (int limit in new[]{Model.Minimum,Model.Maximum})
                {
                    int raw=limit-Model.Offset;
                    if (raw<=before.Percent || raw>=k.Percent) continue;
                    double ratio=(raw-before.Percent)/(double)(k.Percent-before.Percent);
                    var knee=new PointF(X(before.Celsius+ratio*(k.Celsius-before.Celsius)),Y(limit));
                    g.DrawLine(path,prev,knee);
                    prev=knee;
                }
            }
            g.DrawLine(path,prev,current);
            g.FillEllipse(point,current.X-3,current.Y-3,6,6);
            prev=current;
        }
        g.DrawLine(path,prev,new PointF(right,prev.Y));
        if (Live is double live && live>=min && live<=max)
        {
            using var marker = new Pen(Color.FromArgb(185,101,28)) { DashStyle=DashStyle.Dash };
            float x = X(live), y = Y(Model.Requested(live));
            g.DrawLine(marker,x,top,x,bottom);
            g.FillEllipse(Brushes.White,x-3.5f,y-3.5f,7,7);
            g.DrawEllipse(path,x-3.5f,y-3.5f,7,7);
            if (Command is double command)
            {
                float cy=Y(command);
                g.FillPolygon(Brushes.DarkOrange, new PointF[]{new(x+4,cy),new(x+11,cy-4),new(x+11,cy+4)});
            }
        }
        if (pointer is Point pos && pos.X >= left && pos.X <= right && pos.Y >= top && pos.Y <= bottom)
        {
            double c = min + (pos.X-left) * (double)(max-min)/(right-left);
            c = Math.Round(c, 1);
            double target = Model.Requested(c);
            float x = X(c), y = Y(target);
            g.FillEllipse(point,x-4,y-4,8,8);
            string tip = $"{c:0.#} °C   {target:0.#}%";
            SizeF size = g.MeasureString(tip,font);
            float w = size.Width + 12, h = size.Height + 6;
            float tx = Math.Max(0,Math.Min(right-w,x+9));
            float ty = y < top+h+6 ? y+6 : y-h-6;
            g.FillRectangle(Brushes.White,tx,ty,w,h);
            g.DrawRectangle(faint,tx,ty,w,h);
            g.DrawString(tip,font,label,tx+6,ty+3);
        }
    }
}
