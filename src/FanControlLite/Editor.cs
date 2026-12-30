using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed partial class MainWindow
{
    private readonly DataGridView grid = new() { Dock=DockStyle.Fill, AllowUserToAddRows=false,
        RowHeadersVisible=false, SelectionMode=DataGridViewSelectionMode.CellSelect, AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor=Color.White, BorderStyle=BorderStyle.FixedSingle };
    private readonly Preview preview = new() { Dock=DockStyle.Fill };
    private readonly CheckBox useSteps = new() { Text="Usar degraus", AutoSize=true };
    private readonly NumericUpDown hyst=Number(0,15), delay=Number(0,120), interval=Number(1,4);
    private readonly NumericUpDown acceleration=Number(1,100), deceleration=Number(1,100),
        minimum=Number(0,100), maximum=Number(0,100), offset=Number(-100,100);
    private readonly ComboBox sensorsList = new() { DropDownStyle=ComboBoxStyle.DropDownList, Dock=DockStyle.Fill };
    private readonly ComboBox profiles = new() { DropDownStyle=ComboBoxStyle.DropDownList, Width=155 };
    private readonly TextBox newName = new() { Width=130, MaxLength=40, PlaceholderText="Nome da cópia" };
    private readonly Button detect = Button("Detectar sensores");
    private readonly Label editStatus = new() { AutoSize=true, ForeColor=Color.DarkSlateGray };
    private readonly System.Windows.Forms.Timer autoSave = new() { Interval=450 };
    private List<SensorChoice> catalog = new();
    private bool loadingEditor, dirty;

    private static NumericUpDown Number(int min,int max) => new(){Minimum=min,Maximum=max,Width=57};
    private static Label Caption(string text) => new(){Text=text,AutoSize=true,Margin=new Padding(4,7,4,2)};
    private static TableLayoutPanel Rows(params RowStyle[] rows)
    {
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(10),ColumnCount=1,RowCount=rows.Length};
        foreach(var row in rows) layout.RowStyles.Add(row);
        return layout;
    }
    private static RowStyle Fill(float weight) => new(SizeType.Percent,weight);
    private static RowStyle Auto() => new(SizeType.AutoSize);

    private void MakeCurveTab()
    {
        var tab = new TabPage("Curva");
        tabs.TabPages.Add(tab);
        var layout=Rows(Auto(),Auto(),Fill(52),Fill(48),Auto(),Auto());
        tab.Controls.Add(layout);
        var profilesBar=Flow();
        var copy=Button("Criar cópia"); var removeProfile=Button("Excluir curva");
        profilesBar.Controls.AddRange([Caption("Curva"),profiles,newName,copy,removeProfile]);
        layout.Controls.Add(profilesBar,0,0);
        var sensorBar=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=3, RowCount=1 };
        sensorBar.ColumnStyles.Add(new(SizeType.AutoSize)); sensorBar.ColumnStyles.Add(new(SizeType.Percent,100));
        sensorBar.ColumnStyles.Add(new(SizeType.AutoSize));
        sensorBar.Controls.Add(Caption("Sensor"),0,0); sensorBar.Controls.Add(sensorsList,1,0); sensorBar.Controls.Add(detect,2,0);
        layout.Controls.Add(sensorBar,0,1);
        layout.Controls.Add(preview,0,2);
        grid.Columns.Add("degrees","Temperatura (°C)"); grid.Columns.Add("percent","Alvo da curva (%)");
        foreach(DataGridViewColumn column in grid.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
        layout.Controls.Add(grid,0,3);
        var edit=Flow(); var add=Button("Adicionar ponto"); var remove=Button("Remover ponto"); var reset=Button("Exemplo 50° / 70°");
        edit.Controls.AddRange([add,remove,useSteps,reset]); layout.Controls.Add(edit,0,4);
        layout.Controls.Add(editStatus,0,5);

        var tabTuning = new TabPage("Resposta da ventoinha");
        tabs.TabPages.Add(tabTuning);
        var tuning=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false, AutoScroll=true, Padding=new(12) };
        tabTuning.Controls.Add(tuning);
        void Setting(string title, NumericUpDown field)
        {
            var row=new FlowLayoutPanel { AutoSize=true, WrapContents=false };
            row.Controls.Add(field); row.Controls.Add(Caption(title)); tuning.Controls.Add(row);
            field.ValueChanged+=(_,_)=>DraftPreview();
        }
        Setting("Aceleração (pontos percentuais/s)",acceleration); Setting("Desaceleração (pontos percentuais/s)",deceleration);
        Setting("Histerese para reduzir (°C)",hyst); Setting("Espera para reduzir (s)",delay); Setting("Intervalo do sensor (s)",interval);
        Setting("Comando mínimo (%)",minimum); Setting("Comando máximo (%)",maximum); Setting("Offset (pontos percentuais)",offset);
        tuning.Controls.Add(Caption("82VY · Comando abaixo de 80%: automático Lenovo. A partir de 80%: alto."));
        tuning.Controls.Add(Caption("O driver não informa RPM nem permite ajustar partida e parada."));
        var tuningStatus=Caption("");
        tuning.Controls.Add(tuningStatus);
        editStatus.TextChanged+=(_,_)=>tuningStatus.Text=editStatus.Text;

        autoSave.Tick+=(_,_)=>SaveCurve();
        grid.CellEndEdit+=(_,_)=>DraftPreview(); grid.RowsRemoved+=(_,_)=>DraftPreview();
        useSteps.CheckedChanged+=(_,_)=>DraftPreview();
        sensorsList.SelectedIndexChanged+=(_,_)=>DraftPreview();
        add.Click+=(_,_)=>{
            if(grid.Rows.Count>=32)return;
            var used=grid.Rows.Cast<DataGridViewRow>().Select(r=>int.TryParse(r.Cells[0].Value?.ToString(),out int value)?value:-1).ToHashSet();
            int t=Math.Min(110,Math.Max(0,used.DefaultIfEmpty(45).Max()+5));
            while(used.Contains(t)) t--;
            grid.Rows.Add(t,(int)Math.Round(preview.Model.Target(t))); DraftPreview();
        };
        remove.Click+=(_,_)=>{if(grid.CurrentCell!=null) grid.Rows.RemoveAt(grid.CurrentCell.RowIndex);};
        reset.Click+=(_,_)=>{ LoadCurve(new Curve { Sensor=prefs.Curve.Sensor }); DraftPreview(); };
        detect.Click+=(_,_)=>DiscoverSensors();
        profiles.SelectionChangeCommitted+=(_,_)=>SwitchProfile(profiles.SelectedItem as string);
        copy.Click+=(_,_)=>CopyProfile();
        removeProfile.Click+=(_,_)=>DeleteProfile();
        LoadCurve(prefs.Curve);
    }

    private void FillSources(SensorKey key)
    {
        sensorsList.Items.Clear();
        sensorsList.Items.Add(new SensorChoice(SensorKey.Package,null));
        foreach(var choice in catalog) sensorsList.Items.Add(choice);
        var selected=sensorsList.Items.Cast<SensorChoice>().FirstOrDefault(s=>s.Key.Group==key.Group && s.Key.Id==key.Id);
        if(selected==null) { selected=new(key,null); sensorsList.Items.Add(selected); }
        sensorsList.SelectedItem=selected;
    }

    private void LoadCurve(Curve curve)
    {
        loadingEditor=true;
        try
        {
            autoSave.Stop(); dirty=false;
            profiles.Items.Clear(); profiles.Items.Add(prefs.ActiveName);
            foreach(string name in prefs.OtherCurves.Keys.OrderBy(n=>n)) profiles.Items.Add(name);
            profiles.SelectedItem=prefs.ActiveName;
            grid.Rows.Clear();
            foreach(var p in curve.Points) grid.Rows.Add(p.Celsius,p.Percent);
            hyst.Value=curve.Hysteresis; delay.Value=curve.DownDelay; interval.Value=curve.SampleSeconds;
            acceleration.Value=curve.Acceleration; deceleration.Value=curve.Deceleration;
            minimum.Value=curve.Minimum; maximum.Value=curve.Maximum; offset.Value=curve.Offset;
            useSteps.Checked=curve.Stepwise;
            FillSources(curve.Sensor);
            preview.Model=curve; preview.Invalidate();
        }
        finally { loadingEditor=false; }
    }

    private Curve ParseGrid()
    {
        var points=new List<Knot>();
        foreach(DataGridViewRow row in grid.Rows)
        {
            if(!int.TryParse(row.Cells[0].Value?.ToString(),out int c) || !int.TryParse(row.Cells[1].Value?.ToString(),out int p))
                throw new ArgumentException("Preencha temperatura e alvo com números inteiros.");
            points.Add(new(c,p));
        }
        var source=(SensorChoice)sensorsList.SelectedItem;
        var curve=new Curve { Points=points.OrderBy(k=>k.Celsius).ToArray(), Sensor=source?.Key, Stepwise=useSteps.Checked,
            Hysteresis=(int)hyst.Value, DownDelay=(int)delay.Value, SampleSeconds=(int)interval.Value, Offset=(int)offset.Value,
            Acceleration=(int)acceleration.Value, Deceleration=(int)deceleration.Value, Minimum=(int)minimum.Value, Maximum=(int)maximum.Value };
        curve.Validate(); return curve;
    }

    private void DraftPreview()
    {
        if(loadingEditor) return;
        dirty=true; autoSave.Stop();
        try { preview.Model=ParseGrid(); preview.Invalidate(); editStatus.Text="Salvando…"; autoSave.Start(); }
        catch(ArgumentException ex) { editStatus.Text=ex.Message; }
    }

    private bool SaveCurve()
    {
        if(!grid.EndEdit()) return false;
        autoSave.Stop();
        if(!dirty) return true;
        try
        {
            var curve=ParseGrid();
            var updated=prefs with {Curve=curve};
            Store.Save(updated); prefs=updated; preview.Model=curve; dirty=false;
            editStatus.Text="Alterações salvas"; return true;
        }
        catch(Exception ex) { editStatus.Text=ex.Message; return false; }
    }

    private void ChangeProfile(Preferences next)
    {
        try { Store.Save(next); prefs=next; LoadCurve(next.Curve); editStatus.Text="Curva selecionada · "+next.ActiveName; }
        catch(Exception ex) { profiles.SelectedItem=prefs.ActiveName; editStatus.Text=ex.Message; }
    }

    private void SwitchProfile(string name)
    {
        if(name==null || name==prefs.ActiveName) return;
        if(!SaveCurve()) { profiles.SelectedItem=prefs.ActiveName; return; }
        var others=new Dictionary<string,Curve>(prefs.OtherCurves);
        var next=others[name]; others.Remove(name); others.Add(prefs.ActiveName,prefs.Curve);
        ChangeProfile(prefs with { ActiveName=name, Curve=next, OtherCurves=others });
    }

    private void CopyProfile()
    {
        if(!SaveCurve())return;
        string name=newName.Text.Trim();
        if(name.Length==0 || profiles.Items.Cast<string>().Contains(name,StringComparer.OrdinalIgnoreCase) || profiles.Items.Count>=8)
        { editStatus.Text="Use um nome novo. É possível salvar até oito curvas."; return; }
        var others=new Dictionary<string,Curve>(prefs.OtherCurves) { [prefs.ActiveName]=prefs.Curve };
        ChangeProfile(prefs with { ActiveName=name, OtherCurves=others });
        newName.Clear();
    }

    private void DeleteProfile()
    {
        if(prefs.OtherCurves.Count==0) { editStatus.Text="Mantenha pelo menos uma curva."; return; }
        if(MessageBox.Show(this,$"Excluir a curva {prefs.ActiveName}?","Fan Control Lite",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        var others=new Dictionary<string,Curve>(prefs.OtherCurves);
        var next=others.First(); others.Remove(next.Key);
        ChangeProfile(prefs with { ActiveName=next.Key, Curve=next.Value, OtherCurves=others });
    }

    private async void DiscoverSensors()
    {
        if(working || suspended || exiting || !SaveCurve())return;
        working=true; UpdateButtons(); editStatus.Text="Lendo sensores disponíveis…";
        try
        {
            var found=await Task.Run(Sensors.Discover);
            catalog=found;
            // The user may have edited the curve during the scan.
            var key=(sensorsList.SelectedItem as SensorChoice)?.Key ?? prefs.Curve.Sensor;
            loadingEditor=true;
            try { FillSources(key); } finally { loadingEditor=false; }
            editStatus.Text=found.Count==0 ? "Nenhum sensor absoluto com leitura. Verifique os drivers." : $"{found.Count} sensores com leitura. Escolha a fonte da curva.";
        }
        catch(Exception ex) { editStatus.Text=ex.Message; Journal.Add(ex.Message); }
        finally { working=false; UpdateButtons(); if(exiting)Close(); }
    }
}
