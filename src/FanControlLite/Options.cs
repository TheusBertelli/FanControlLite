using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed partial class MainWindow
{
    private readonly CheckBox auto=new(){Text="Iniciar com o Windows ao entrar na conta",AutoSize=true};
    private readonly CheckBox hidden=new(){Text="No logon, abrir diretamente na bandeja",AutoSize=true};
    private readonly CheckBox manualHidden=new(){Text="Também abrir na bandeja ao iniciar manualmente",AutoSize=true};
    private readonly CheckBox mini=new(){Text="Minimizar para a bandeja",AutoSize=true};
    private readonly CheckBox close=new(){Text="Ao fechar a janela, manter a curva na bandeja",AutoSize=true};
    private readonly CheckBox autoCurve=new(){Text="Ativar a curva salva quando o programa abrir",AutoSize=true};
    private readonly CheckBox battery=new(){Text="Permitir a curva durante o uso na bateria",AutoSize=true};
    private readonly Label optionStatus=Caption("");
    private readonly TabPage systemTab=new("Sistema");
    private readonly TextBox diagnostic=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly ComboBox modes=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=175};
    private readonly Label powerLabel=Caption("Modo na tomada");
    private readonly Button applyMode=Button("Aplicar"),undoMode=Button("Restaurar anterior");
    private Guid? originalMode;

    private void MakeOptionsTab()
    {
        var tab=new TabPage("Inicialização e bandeja");
        tabs.TabPages.Add(tab);
        var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(14)};
        tab.Controls.Add(flow);
        hidden.Checked=prefs.LaunchHidden; manualHidden.Checked=prefs.ManualHidden; mini.Checked=prefs.MinimizeToTray;
        close.Checked=prefs.CloseToTray; autoCurve.Checked=prefs.RunCurveOnLaunch; battery.Checked=prefs.OnBattery;
        foreach(var c in new[]{auto,hidden,manualHidden,mini,close,autoCurve,battery}) { c.Margin=new Padding(4,7,4,6); flow.Controls.Add(c); }
        var save=Button("Salvar opções"); flow.Controls.Add(save); flow.Controls.Add(optionStatus);
        save.Click+=(_,_)=>{
            try
            {
                var next=prefs with{LaunchHidden=hidden.Checked,ManualHidden=manualHidden.Checked,MinimizeToTray=mini.Checked,
                    CloseToTray=close.Checked,RunCurveOnLaunch=autoCurve.Checked,OnBattery=battery.Checked};
                bool was=auto.Enabled && Startup.Registered();
                bool changed=auto.Enabled && was!=auto.Checked;
                if(changed){ if(auto.Checked)Startup.Register(); else Startup.Remove(); }
                try { Store.Save(next); }
                catch { if(changed){if(was)Startup.Register();else Startup.Remove();}throw; }
                bool restart=working && runningCurve && next.OnBattery!=prefs.OnBattery;
                prefs=next;
                if(restart){resumeCurve=true;cancel?.Cancel();}
                optionStatus.Text="Opções salvas";
            }
            catch(Exception ex){optionStatus.Text=ex.Message;ReadStartup();}
        };
    }
    private void ReadStartup()
    {
        try { auto.Checked=Startup.Registered();auto.Enabled=true; }
        catch(Exception ex){auto.Enabled=false;Journal.Add("Consulta de logon: "+ex.Message);}
    }

    private void MakeSystemTab()
    {
        tabs.TabPages.Add(systemTab);
        var l=Rows(Auto(),Auto(),Auto(),Fill(100),Auto()); systemTab.Controls.Add(l);
        l.Controls.Add(powerLabel,0,0);
        var power=Flow(); modes.Items.AddRange(WindowsPowerMode.Names);
        power.Controls.AddRange([modes,applyMode,undoMode]); l.Controls.Add(power,0,1);
        var buttons=Flow(); var probe=Button("Verificar driver"); var getSensor=Button("Ler CPU Package");
        buttons.Controls.AddRange([probe,getSensor,pulse]);l.Controls.Add(buttons,0,2);
        l.Controls.Add(diagnostic,0,3);
        var tools=Flow(); var export=Button("Salvar relatório"); var win=Button("Energia do Windows"); var driver=Button("Página do PawnIO");
        tools.Controls.AddRange([export,win,driver]);l.Controls.Add(tools,0,4);
        win.Click+=(_,_)=>Open("ms-settings:powersleep");driver.Click+=(_,_)=>Open("https://pawnio.eu/");
        applyMode.Click+=(_,_)=>ChangePower(false); undoMode.Click+=(_,_)=>ChangePower(true);
        probe.Click+=async(_,_)=>{
            probe.Enabled=false;
            try { string txt=await Task.Run(()=>{
                string hw=Compatibility.Verify();
                var lines=new System.Collections.Generic.List<string>{hw,"EnergyDrv · estado "+EnergyDriver.ReadState()};
                using var q=new ManagementObjectSearcher(@"root\cimv2","SELECT Name,Status,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Name LIKE '%Thermal IPF%' OR Name LIKE '%Notebook ITS%' OR Name LIKE '%Dynamic Tuning%'");
                using var rows=q.Get();
                foreach(ManagementBaseObject row in rows)using(row)lines.Add(row["Name"]+" | "+row["Status"]+" | código "+row["ConfigManagerErrorCode"]);
                return string.Join(Environment.NewLine,lines);
            });Journal.Add(txt);}
            catch(Exception ex){Journal.Add(ex.Message);}
            finally{if(!IsDisposed){probe.Enabled=true;UpdatePower();Render();}}
        };
        getSensor.Click+=(_,_)=>InspectCpu(getSensor);
        export.Click+=(_,_)=>{
            using var dialog=new SaveFileDialog{Filter="Relatório (*.txt)|*.txt",FileName="FanControlLite-relatorio.txt"};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try { File.WriteAllText(dialog.FileName,Text+" 0.4.0"+Environment.NewLine+telemetry.Text+Environment.NewLine+Journal.Text); }
            catch(Exception ex){MessageBox.Show(ex.Message);}
        };
    }

    private async void InspectCpu(Button button)
    {
        if(working || suspect){Journal.Add(latest.Detail);Render();return;}
        working=true;button.Enabled=false;UpdateButtons();
        try{
            double c=await Task.Run(()=>{using var cpu=new Cpu();cpu.Open();return cpu.Read();});
            latest=new(c,null,"Automático Lenovo","Leitura avulsa do CPU Package");
            Journal.Add("CPU Package: "+c.ToString("0.0")+" °C");
        }
        catch(Exception ex){Journal.Add(ex.Message);latest=new(null,null,"Sensor indisponível",ex.Message);}
        finally{working=false;button.Enabled=true;UpdateButtons();Render();if(exiting)Close();}
    }

    private static void Open(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(ex.Message);}}
    private void UpdatePower()
    {
        try{
            Guid current=WindowsPowerMode.Get();
            modes.SelectedIndex=Array.IndexOf(WindowsPowerMode.Modes,current);
            powerLabel.Text="Windows na tomada · "+WindowsPowerMode.Describe(current);
            applyMode.Enabled=modes.Enabled=modes.SelectedIndex>=0;undoMode.Enabled=originalMode.HasValue;
            Journal.Add(powerLabel.Text);
        }
        catch(Exception ex){applyMode.Enabled=undoMode.Enabled=modes.Enabled=false;powerLabel.Text="Modo de energia indisponível"; Journal.Add(ex.Message);}
    }
    private void ChangePower(bool undo)
    {
        try{
            Guid current=WindowsPowerMode.Get(), desired=undo ? originalMode.Value : WindowsPowerMode.Modes[modes.SelectedIndex];
            if(current!=desired && !undo)originalMode??=current;
            WindowsPowerMode.Apply(desired);if(undo)originalMode=null;
        }
        catch(Exception ex){MessageBox.Show(ex.Message);}
        UpdatePower();
    }
}
