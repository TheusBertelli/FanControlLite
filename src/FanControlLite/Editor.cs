using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FanControlLite;

internal sealed partial class MainWindow
{
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=true,
        RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.CellSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor=Color.White,BorderStyle=BorderStyle.FixedSingle};
    private readonly Preview preview=new(){Dock=DockStyle.Fill};
    private readonly CheckBox linear=new(){Text="Interpolação linear entre pontos",AutoSize=true};
    private readonly NumericUpDown hyst=Number(0,15), delay=Number(0,120), interval=Number(1,4);
    private readonly Label editStatus=new(){AutoSize=true,ForeColor=Color.DarkSlateGray};

    private static NumericUpDown Number(int min,int max) => new(){Minimum=min,Maximum=max,Width=54};
    private static Label Caption(string text) => new(){Text=text,AutoSize=true,Margin=new Padding(4,7,4,2)};
    private static TableLayoutPanel Rows(params RowStyle[] rows)
    {
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(10),ColumnCount=1,RowCount=rows.Length};
        foreach(var row in rows)layout.RowStyles.Add(row);
        return layout;
    }
    private static RowStyle Fill(float weight) => new(SizeType.Percent,weight);
    private static RowStyle Auto() => new(SizeType.AutoSize);
    private void MakeCurveTab()
    {
        var tab=new TabPage("Curva");
        tabs.TabPages.Add(tab);
        var l=Rows(Fill(40),Fill(60),Auto(),Auto(),Auto(),Auto());
        tab.Controls.Add(l);
        l.Controls.Add(preview,0,0);
        grid.Columns.Add("degrees","Temperatura (°C)");
        grid.Columns.Add("percent","Alvo (%)");
        grid.Columns.Add("action","Comando no 82VY");
        grid.Columns[2].ReadOnly=true;
        foreach(DataGridViewColumn c in grid.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
        l.Controls.Add(grid,0,1);
        var edit=Flow();
        var add=Button("Adicionar ponto"); var remove=Button("Remover ponto");
        edit.Controls.AddRange([add,remove,linear]);
        l.Controls.Add(edit,0,2);
        var timing=Flow();
        timing.Controls.AddRange([Caption("Histerese (°C)"),hyst,Caption("Atraso para reduzir (s)"),delay,Caption("Leitura (s)"),interval]);
        l.Controls.Add(timing,0,3);
        var apply=Flow(); var save=Button("Salvar curva"); var reset=Button("Carregar exemplo 60° / 70°");
        apply.Controls.AddRange([save,reset,editStatus]);
        l.Controls.Add(apply,0,4);
        l.Controls.Add(Caption("Alvos abaixo de 80% usam o automático Lenovo. A partir de 80%, o driver solicita rotação alta."),0,5);
        grid.CellEndEdit+=(_,_)=>DraftPreview();
        grid.RowsRemoved+=(_,_)=>DraftPreview();
        linear.CheckedChanged+=(_,_)=>DraftPreview();
        add.Click+=(_,_)=>{
            if(grid.Rows.Count>=32)return;
            int temp=grid.Rows.Cast<DataGridViewRow>().Select(r=>int.TryParse(r.Cells[0].Value?.ToString(),out int v)?v:0).DefaultIfEmpty(50).Max();
            grid.Rows.Add(Math.Min(110,temp+5),100,"Alto");
            DraftPreview();
        };
        remove.Click+=(_,_)=>{ if(grid.CurrentCell is not null)grid.Rows.RemoveAt(grid.CurrentCell.RowIndex); };
        reset.Click+=(_,_)=>{ LoadCurve(new()); editStatus.Text="Exemplo carregado. Salve para aplicar."; };
        save.Click+=(_,_)=>SaveCurve();
        LoadCurve(prefs.Curve);
    }
    private void LoadCurve(Curve curve)
    {
        grid.Rows.Clear();
        foreach(var p in curve.Points)grid.Rows.Add(p.Celsius,p.Percent,p.Percent>=80 ? "Alto" : "Automático Lenovo");
        hyst.Value=curve.Hysteresis; delay.Value=curve.DownDelay; interval.Value=curve.SampleSeconds;
        linear.Checked=curve.Linear;
        preview.Model=curve; preview.Invalidate();
    }
    private Curve ParseGrid()
    {
        var points=new List<Knot>();
        foreach(DataGridViewRow row in grid.Rows)
        {
            if(!int.TryParse(row.Cells[0].Value?.ToString(),out int c) ||
                !int.TryParse(row.Cells[1].Value?.ToString(),out int p))
                throw new ArgumentException("Preencha as duas colunas de cada ponto com números inteiros.");
            row.Cells[2].Value = p>=80 ? "Alto" : "Automático Lenovo";
            points.Add(new Knot(c,p));
        }
        var curve=new Curve{Points=points.OrderBy(k=>k.Celsius).ToArray(),Linear=linear.Checked,
            Hysteresis=(int)hyst.Value,DownDelay=(int)delay.Value,SampleSeconds=(int)interval.Value};
        curve.Validate(); return curve;
    }
    private void DraftPreview()
    {
        try { preview.Model=ParseGrid(); preview.Invalidate(); editStatus.Text="Prévia"; }
        catch(ArgumentException ex) { editStatus.Text=ex.Message; }
    }
    private bool SaveCurve()
    {
        try
        {
            grid.EndEdit();
            var curve=ParseGrid();
            var updated=prefs with{Curve=curve}; Store.Save(updated); prefs=updated;
            LoadCurve(curve); editStatus.Text="Curva salva";
            if(working && runningCurve && !exiting){resumeCurve=true; cancel?.Cancel();}
            return true;
        }
        catch(Exception ex){editStatus.Text=ex.Message; return false;}
    }
}
