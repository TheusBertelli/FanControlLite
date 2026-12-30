using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FanControlLite;

internal sealed partial class MainWindow : Form
{
    private volatile Preferences prefs;
    private CancellationTokenSource cancel;
    private Task operation = Task.CompletedTask;
    private bool working, runningCurve, restoring, booted, exiting, suspended, resumeCurve, armed, firstHidden, suspect;
    private volatile Reading latest = new(null,null,"Automático Lenovo","Aguardando ativação");
    private readonly NotifyIcon tray;
    private readonly Icon fanIcon;
    private readonly System.Windows.Forms.Timer refresh = new(){ Interval=800 };
    private readonly Label telemetry = new() { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true };
    private readonly Button start = Button("Ativar curva");
    private readonly Button stop = Button("Automático Lenovo");
    private readonly Button pulse = Button("Testar alto por 8 s");
    private readonly Button holdHigh = Button("Manter alto manualmente");
    private ToolStripMenuItem trayStart, trayStop;
    private readonly TabControl tabs = new(){Dock=DockStyle.Fill};

    internal MainWindow(Preferences initial,bool logon,bool show)
    {
        prefs=initial;
        firstHidden=!show && ((logon && prefs.LaunchHidden) || (!logon && prefs.ManualHidden));
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FanControlLite.ico");
        using var loaded = new Icon(stream);
        fanIcon=(Icon)loaded.Clone();
        Icon=fanIcon;
        Text="Fan Control Lite "+typeof(Program).Assembly.GetName().Version.ToString(3);
        Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(246,248,249);
        MinimumSize=new Size(720,565);
        ClientSize=new Size(820,650);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;
        tray=new NotifyIcon{Icon=fanIcon,Text=this.Text,Visible=true};
        tray.ContextMenuStrip=new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Abrir Fan Control Lite",null,(_,_)=>Reveal());
        trayStart=(ToolStripMenuItem)tray.ContextMenuStrip.Items.Add("Ativar curva salva",null,(_,_)=>Launch(true));
        trayStop=(ToolStripMenuItem)tray.ContextMenuStrip.Items.Add("Automático Lenovo",null,(_,_)=>ManualStop());
        tray.ContextMenuStrip.Items.Add("Sair",null,(_,_)=>ExitApp());
        tray.DoubleClick+=(_,_)=>Reveal();

        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),RowCount=3,ColumnCount=1};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,70));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
        layout.Controls.Add(telemetry,0,0);
        layout.Controls.Add(tabs,0,1);
        var commands=Flow();
        var hide=Button("Enviar para bandeja");
        var exit=Button("Sair");
        commands.Controls.AddRange([start,stop,hide,exit]);
        layout.Controls.Add(commands,0,2);
        Controls.Add(layout);
        MakeCurveTab();
        MakeOptionsTab();
        MakeSystemTab();
        start.Click+=(_,_)=>{ if (SaveCurve()) Launch(true); };
        stop.Click+=(_,_)=>ManualStop();
        holdHigh.Click+=(_,_)=>Launch(false,true);
        pulse.Click+=(_,_)=>Launch(false);
        hide.Click+=(_,_)=>Hide();
        exit.Click+=(_,_)=>ExitApp();
        refresh.Tick+=(_,_)=>Render();
        VisibleChanged+=(_,_)=>{ if(Visible) { Render(); refresh.Start(); } else refresh.Stop(); };
        Resize+=(_,_)=>{ if(WindowState==FormWindowState.Minimized && prefs.MinimizeToTray) Hide(); };
        SystemEvents.PowerModeChanged+=PowerChanged;
        FormClosing+=HandleClosing;
        FormClosed+=(_,_)=>{
            SystemEvents.PowerModeChanged-=PowerChanged;
            autoSave.Dispose();
            refresh.Dispose();
            tray.Visible=false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            fanIcon.Dispose();
        };
        Load+=(_,_)=>Boot();
    }

    private void Boot()
    {
        if(booted)return;
        booted=true;
        ReadStartup(); UpdatePower(); UpdateButtons(); Render();
        if(System.IO.File.Exists(EnergyIo.Marker))
        {
            suspect=true;
            Journal.Add("Sessão anterior interrompida. Verificando o estado de ventilação.");
            RequestRestore(prefs.RunCurveOnLaunch);
        }
        else if(prefs.RunCurveOnLaunch) Launch(true);
    }

    protected override void SetVisibleCore(bool value)
    {
        if(value && firstHidden)
        {
            firstHidden=false;
            if(!IsHandleCreated) CreateHandle();
            // Hidden forms skip the standard Load callback until first shown.
            BeginInvoke((Action)Boot);
            base.SetVisibleCore(false);
            return;
        }
        base.SetVisibleCore(value);
    }

    private static FlowLayoutPanel Flow() => new(){Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Padding=new Padding(0,4,0,0)};
    private static Button Button(string text) => new(){Text=text,AutoSize=true,Padding=new Padding(4,1,4,1),Margin=new Padding(3)};
    internal void OpenExisting()
    {
        if(!IsDisposed && IsHandleCreated)
        {
            try { BeginInvoke((Action)Reveal); } catch(InvalidOperationException){}
        }
    }

    private void Reveal() { firstHidden=false; Show(); WindowState=FormWindowState.Normal; Activate(); Render(); }
    private void Render()
    {
        var r=latest;
        string t=r.Celsius.HasValue ? r.Celsius.Value.ToString("0.0")+" °C" : "— °C";
        string percent=r.Percent.HasValue ? r.Percent.Value.ToString("0.#")+"%" : "—";
        string command=r.Command is double value ? value.ToString("0.#")+"%" : "—";
        string sensor=string.IsNullOrEmpty(r.Sensor) ? r.Detail : r.Sensor+"   ·   "+r.Detail;
        telemetry.Text=sensor+Environment.NewLine+t+"     •     Alvo "+percent+"     •     Após rampa "+command
            +Environment.NewLine+"Ventoinha: "+r.Mode;
        bool matching=r.Model!=null && preview.Model.Sensor==r.Model.Sensor;
        preview.Live=matching ? r.Celsius : null;
        preview.Command=matching && ReferenceEquals(preview.Model,r.Model) ? r.Command : null;
        preview.Invalidate();
        if(tabs.SelectedTab==systemTab && diagnostic.Text!=Journal.Text) diagnostic.Text=Journal.Text;
    }

    private void UpdateButtons()
    {
        start.Enabled=trayStart.Enabled=!working && !suspect && !suspended;
        stop.Enabled=trayStop.Enabled=!restoring && (working || suspect || !suspended);
        holdHigh.Enabled=pulse.Enabled=start.Enabled;
        detect.Enabled=start.Enabled;
        detect.Text=runningCurve ? "Pause para detectar" : "Detectar sensores";
    }

    private async void Launch(bool curveMode, bool manualHigh=false)
    {
        if(working || suspect || suspended || exiting) return;
        resumeCurve=false; working=true; runningCurve=curveMode; armed=curveMode; cancel=new();
        var token=cancel.Token;
        UpdateButtons();
        latest=new(null,null,"Conectando",curveMode ? "Abrindo sensor e driver" : manualHigh ? "Abrindo controle manual" : "Preparando teste");
        Journal.Add(curveMode ? "Curva iniciada." : manualHigh ? "Modo alto manual iniciado." : "Teste de 8 s iniciado.");
        operation=Task.Run(()=>{
            if (curveMode || manualHigh) Engine.Loop(()=>prefs,token,r=>latest=r,manualHigh);
            else Engine.Pulse(token,r=>latest=r);
        });
        try
        {
            await operation;
            latest=new(null,null,"Automático Lenovo","Operação encerrada");
        }
        catch(OperationCanceledException) { latest=new(null,null,"Automático Lenovo","Curva pausada"); }
        catch(Exception ex)
        {
            resumeCurve=false; suspect=ex is RestoreException;
            latest=new(null,null,suspect ? "Verificar restauração" : "Curva pausada",ex.Message);
            Journal.Add(ex.Message);
            if(!Visible) tray.ShowBalloonTip(5000,"Fan Control Lite",ex.Message,ToolTipIcon.Warning);
        }
        finally
        {
            working=false; runningCurve=false; armed=false;
            cancel.Dispose(); cancel=null;
            Journal.Add(latest.Detail);
            UpdateButtons(); if(Visible)Render();
            if(exiting) { if(suspect) { exiting=false; Reveal(); } else Close(); }
            else if(!suspended && resumeCurve && !suspect) { resumeCurve=false; Launch(true); }
        }
    }

    private void ManualStop()
    {
        resumeCurve=false; armed=false;
        if(working) { cancel?.Cancel(); return; }
        if(!suspended) RequestRestore();
    }
    private async void RequestRestore(bool startAfter=false)
    {
        if(working || exiting)return;
        working=true; restoring=true; UpdateButtons();
        bool restored=false;
        try { operation=Task.Run(Engine.Restore); await operation; suspect=false; restored=true;
              latest=new(null,null,"Automático Lenovo","Retorno ao estado 133 confirmado"); }
        catch(Exception ex) { suspect = suspect || ex is RestoreException; latest=new(null,null,"Verifique o driver",ex.Message); Journal.Add(ex.Message); }
        finally { working=false; restoring=false; UpdateButtons(); Render(); if(exiting)Close(); else if(restored && startAfter && !suspended)Launch(true); }
    }
    private void ExitApp() { exiting=true; resumeCurve=false; cancel?.Cancel(); if(!working)Close(); }
    private void HandleClosing(object sender,FormClosingEventArgs e)
    {
        if(booted && (dirty || grid.IsCurrentCellInEditMode)) SaveCurve();
        if(e.CloseReason==CloseReason.UserClosing && !exiting && prefs.CloseToTray && !suspect)
        { e.Cancel=true; Hide(); return; }
        exiting=true; resumeCurve=false; cancel?.Cancel();
        if(working && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; return; }
        if(working) { try { operation.Wait(1800); } catch(AggregateException){} }
        if(suspect && e.CloseReason==CloseReason.UserClosing &&
            MessageBox.Show("O driver ainda requer verificação. Encerrar mesmo assim?","Fan Control Lite",MessageBoxButtons.YesNo)!=DialogResult.Yes)
        { e.Cancel=true; exiting=false; }
    }
    private void PowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(!IsHandleCreated || IsDisposed)return;
        try { BeginInvoke((Action)(()=>{
            if(e.Mode==PowerModes.Suspend){ suspended=true; resumeCurve=armed && runningCurve; cancel?.Cancel(); }
            else if(e.Mode==PowerModes.Resume){ suspended=false;
                if(!working && resumeCurve && !suspect && !exiting){ resumeCurve=false; Launch(true); } }
            UpdateButtons();
        })); } catch(InvalidOperationException){}
    }
}
