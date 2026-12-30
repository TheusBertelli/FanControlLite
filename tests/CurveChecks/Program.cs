using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.Json;
using FanControlLite;

int passed=0;
void Check(bool success,string name){if(!success)throw new Exception(name); passed++; Console.WriteLine("OK  "+name);}
void Near(double got,double expected,string name)=>Check(Math.Abs(got-expected)<1e-8,name);
void Reject(Action action,string name){try{action();}catch(ArgumentException){Check(true,name);return;}throw new Exception(name);}
var curve=new Curve();
curve.Validate();
foreach(var (t,v) in new (double,double)[]{(40,30),(45,30),(50,30),(55,47.5),(60,65),(65,82.5),(70,100),(75,100),(80,100),(55.1,47.85)})
    Near(curve.Requested(t),v,$"curva padrão em {t} °C");
var multi=curve with {Points=[new(35,25),new(50,25),new(58,65),new(83,95)]};
multi.Validate();
Check(multi.Target(42)==25 && multi.Target(54)==45 && multi.Target(58)==65 && multi.Target(70.5)==80,"trechos múltiplos");
var legacy=curve with {Points=[new(60,50),new(70,100)]};
Near(legacy.Target(65),75,"exemplo anterior em 65 °C");
var steps=legacy with {Stepwise=true};
Check(steps.Target(69.99)==50 && steps.Target(70)==100,"degraus opcionais");
var bounded=curve with {Minimum=45,Maximum=90,Offset=10};
Check(bounded.Requested(50)==45 && bounded.Requested(60)==75 && bounded.Requested(70)==90,"limites e offset");
foreach(bool wasLinear in new[]{false,true})
{
    var json=JsonSerializer.Serialize(new {Schema=1,LaunchHidden=false,RunCurveOnLaunch=true,Curve=new {
        Linear=wasLinear,Points=new[]{new Knot(55,40),new Knot(75,90)},Hysteresis=5,DownDelay=20,SampleSeconds=3}});
    var old=JsonSerializer.Deserialize<Preferences>(json); old.Validate();
    Check(!old.Curve.Stepwise && old.Curve.Target(65)==65 && old.Curve.Hysteresis==5 && old.Curve.DownDelay==20 &&
          old.Curve.SampleSeconds==3 && !old.LaunchHidden && old.RunCurveOnLaunch && old.Curve.Sensor==SensorKey.Package,"perfil v0.4.0");
}
var otherSensor=new SensorKey("Storage","/disk/temperature/0","SSD · Composite");
var profile=new Preferences { Curve=steps, OtherCurves=new(){["SSD"]=bounded with{Sensor=otherSensor}} };
var reloaded=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(profile)); reloaded.Validate();
Check(reloaded.Curve.Stepwise && reloaded.OtherCurves["SSD"].Sensor==otherSensor && reloaded.OtherCurves["SSD"].Maximum==90,"perfis e sensores persistentes");
Reject(()=>(curve with{Points=[new(60,10)]}).Validate(),"mínimo de dois pontos");
Reject(()=>(curve with{Points=[new(65,50),new(65,80)]}).Validate(),"temperatura duplicada");
Reject(()=>(curve with{Points=[new(60,65),new(75,50)]}).Validate(),"alvo decrescente inválido");
Reject(()=>(curve with{Points=[new(35,30),new(70,110)]}).Validate(),"percentual inválido");
Reject(()=>(curve with{Minimum=90,Maximum=80}).Validate(),"limites invertidos");
Reject(()=>(curve with{Acceleration=0}).Validate(),"rampa inválida");
Reject(()=>(curve with{Sensor=new("Gpu","","GPU")}).Validate(),"sensor sem identificação");
Reject(()=>(profile with{ActiveName="ssd"}).Validate(),"perfil duplicado");
Check(Thermal.IsAbsolute("Core Max") && Thermal.IsAbsolute("CPU Package") && !Thermal.IsAbsolute("Core #1 Distance to TjMax") &&
    !Thermal.IsAbsolute("Thermal Margin"),"temperaturas absolutas e distâncias térmicas");
foreach(double invalid in new[]{double.NaN,double.PositiveInfinity,0,-5,126})
    Reject(()=>new Governor().Update(curve,invalid,0),"sensor inválido "+invalid);

var gov=new Governor();
gov.Update(curve,50,0); gov.Update(curve,70,1000);
Near(gov.Command,30,"sem crédito de rampa anterior à subida");
gov.Update(curve,70,1250); Near(gov.Command,35,"250 ms de subida");
gov.Update(curve,70,2300); Near(gov.Command,56,"intervalo irregular");
gov.Update(curve,70,3500); Check(gov.Command==80 && gov.High,"limiar físico usa o comando após rampa");
gov.Update(curve,70,4500); Near(gov.Command,100,"30 a 100 em 3,5 s");
gov.Update(curve,50,5000); gov.Update(curve,50,7000); Near(gov.Command,100,"espera para reduzir");
gov.Update(curve,50,8100); Near(gov.Command,94.5,"1,1 s de descida");
gov.Update(curve,50,21000); Near(gov.Command,30,"100 a 30 em 14 s após confirmação");
var fast=new Governor(); fast.Update(curve,65,0);
fast.Update(curve,63.5,250); fast.Update(curve,63.1,5000);
Near(fast.Command,82.5,"variação inferior à histerese");
fast.Update(curve,60,5500); fast.Update(curve,64,6800); fast.Update(curve,60,7000); fast.Update(curve,60,8999);
Near(fast.Command,82.5,"reaquecimento cancela espera");
fast.Update(curve,60,9000); fast.Update(curve,60,9500); Near(fast.Command,80,"redução confirmada após segunda queda");
fast.Update(curve,75,9750); fast.Update(curve,75,10000); Near(fast.Command,83.75,"subida tem prioridade");
Reject(()=>fast.Update(curve,70,500),"relógio fora de ordem");

var config=new Preferences {Curve=curve};
var host=new FakeHost(); var hardware=new FakeIo();
var samples=new List<Reading>();
host.Temperature=()=>host.Millis<1000 ? 50 : 70;
host.StopAt=5000;
ControlLoop.Run(()=>config,new FanSession(hardware),host,CancellationToken.None,samples.Add);
Check(samples.Any(s=>s.Command==80) && samples.Last().Command==100 && samples.Last().Percent==100,"fluxo completo com temperatura simulada");
Check(hardware.Commands.SequenceEqual(new[]{true,false}) && hardware.Raw==133,"limiar e restauração ao encerrar");
Check(host.Opens==1 && host.Reads==5 && samples.Count>host.Reads,"rampa independente da leitura de hardware");
foreach(bool manual in new[]{false,true})
{
    host=new FakeHost(); hardware=new FakeIo();
    host.Temperature=()=>host.Reads<=1 ? 70 : double.NaN;
    bool failed=false;
    try { ControlLoop.Run(()=>config,new FanSession(hardware),host,CancellationToken.None,_=>{},manual); }
    catch(InvalidOperationException){failed=true;}
    Check(failed && hardware.Commands.SequenceEqual(new[]{true,false}) && host.Disposals==1,"perda do sensor restaura o firmware · manual="+manual);
}
host=new FakeHost(); hardware=new FakeIo();
host.Temperature=()=>70;
host.AfterWait=()=>{config=config with{Curve=curve with{Sensor=otherSensor}};host.Missing=true;};
bool vanished=false;
try { ControlLoop.Run(()=>config,new FanSession(hardware),host,CancellationToken.None,_=>{}); }
catch(InvalidOperationException){vanished=true;}
Check(vanished && hardware.Raw==133 && host.Disposals==1 && host.Opens==2,"troca para sensor ausente devolve o controle");
host=new FakeHost(); hardware=new FakeIo(); config=new Preferences {OnBattery=false};
host.Temperature=()=>70;host.StopAt=3000;
host.AfterWait=()=>{host.OnAc=false;};
samples.Clear(); ControlLoop.Run(()=>config,new FanSession(hardware),host,CancellationToken.None,samples.Add);
Check(samples.Last().Command==null && hardware.Raw==133 && hardware.Commands.SequenceEqual(new[]{true,false}),"bateria pausa e libera o hardware");
host=new FakeHost(); hardware=new FakeIo(); config=new Preferences();
host.Temperature=()=>70;host.StopAt=5000;
host.AfterWait=()=>{if(host.Millis==1000)config=config with{Curve=curve with{Maximum=55}};};
samples.Clear(); ControlLoop.Run(()=>config,new FanSession(hardware),host,CancellationToken.None,samples.Add);
Check(host.Opens==1 && samples.Last().Percent==55 && samples.Last().Command==55 && hardware.Commands.Count==2,"edição ao vivo mantém sessão e aplica limite");
string directory=Path.Combine(Path.GetTempPath(),"FanControlLite-check-"+Guid.NewGuid().ToString("N"));
string path=Path.Combine(directory,"preferences-v4.json");
try
{
    Store.SaveTo(path,profile);
    var persisted=Store.LoadFrom(path,out var warning);
    Check(warning=="" && persisted.OtherCurves["SSD"].Sensor==otherSensor && persisted.Curve.Stepwise,"salvar e reabrir arquivo de preferências");
    Reject(()=>Store.SaveTo(path,profile with {Curve=curve with{Minimum=110}}),"edição inválida rejeitada antes da gravação");
    Check(Store.LoadFrom(path,out warning).Curve.Stepwise && warning=="","último arquivo válido preservado");
    File.WriteAllText(path,"{broken");
    Check(Store.LoadFrom(path,out warning).Curve.Sensor==SensorKey.Package && warning.Length>0,"arquivo ilegível usa padrão com aviso");
}
finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }

var recoveryIo=new FakeIo{Raw=3};
var recovery=new FanSession(recoveryIo);
recovery.RestoreKnown(); recovery.RestoreKnown();
Check(recoveryIo.Raw==133 && recoveryIo.Commands.SequenceEqual(new[]{false}),"recuperação de sessão interrompida é idempotente");
recoveryIo.Raw=42;
bool unknown=false;
try{recovery.RestoreKnown();}catch(InvalidOperationException){unknown=true;}
Check(unknown && recoveryIo.Commands.Count==1,"estado de firmware desconhecido bloqueia escrita");

var io=new FakeIo();
var fan=new FanSession(io);
fan.CheckIdle();
fan.Update(false,0,CancellationToken.None);
fan.Update(true,10,CancellationToken.None);
fan.Update(true,8009,CancellationToken.None);
Check(io.Commands.Count==1 && io.Commands[0],"uma solicitação alta por janela");
fan.Update(true,8010,CancellationToken.None);
Check(string.Join(",",io.Commands)=="True,False,True","renovação confirmada");
fan.Update(false,8500,CancellationToken.None);
Check(io.Raw==133 && !fan.OwnsCommand,"restauração");
io.IgnoreHigh=true;
bool bad=false;
try{fan.Update(true,9000,CancellationToken.None);}catch(InvalidOperationException){bad=true;}finally{fan.Release();}
Check(bad && !fan.OwnsCommand && io.Raw==133,"recuperação de comando recusado");
io.IgnoreHigh=false;
fan.Update(true,10000,CancellationToken.None);
io.RefuseRestore=true;
bool blocked=false;
try{fan.Release();}catch(RestoreException){blocked=true;}
Check(blocked && fan.OwnsCommand,"falha de retorno explícita");
io.RefuseRestore=false;fan.Release();
using var stop=new CancellationTokenSource();
stop.Cancel();
int count=io.Commands.Count;
try{fan.Update(true,11000,stop.Token);}catch(OperationCanceledException){}
Check(io.Commands.Count==count,"cancelamento antes de escrita");
Console.WriteLine($"{passed} verificações concluídas.");
sealed class FakeIo : IFanIo
{
    internal uint Raw=133;
    internal List<bool> Commands=new();
    internal bool IgnoreHigh,RefuseRestore;
    public uint State()=>Raw;
    public void Set(bool high){Commands.Add(high);if(high && !IgnoreHigh)Raw=3;else if(!high && !RefuseRestore)Raw=133;}
    public void Settle(int ms){}
}
sealed class FakeHost : ILoopHost
{
    public long Millis {get;private set;}
    public bool OnAc {get;set;}=true;
    internal int Opens,Reads,Disposals;
    internal bool Missing;
    internal long StopAt=20000;
    internal Func<double> Temperature=()=>60;
    internal Action AfterWait=()=>{};
    public IThermalSource Open(SensorKey key)
    {
        Opens++;
        if(Missing)throw new InvalidOperationException("Sensor desconectado.");
        return new Source(this,key.Label);
    }
    public void CheckConflicts(){}
    public bool Wait(int ms,CancellationToken token)
    {
        Millis+=ms; AfterWait(); return Millis>=StopAt || token.IsCancellationRequested;
    }
    private sealed class Source(FakeHost host,string label) : IThermalSource
    {
        public string Label=>label;
        public double Read(){host.Reads++;return host.Temperature();}
        public void Dispose()=>host.Disposals++;
    }
}
