using System;
using System.Collections.Generic;
using System.Threading;
using FanControlLite;

var curve = new Curve();
curve.Validate();
void Check(bool success,string name){if(!success)throw new Exception(name); Console.WriteLine("OK  "+name);}
void Reject(Action action,string name){try{action();}catch(ArgumentException){Console.WriteLine("OK  "+name);return;}throw new Exception(name);}
Check(curve.Target(60)==50 && curve.Target(69.99)==50 && curve.Target(70)==100,"60/50 e 70/100 em degraus");
Check(curve.Target(10)==50 && curve.Target(110)==100,"limites constantes");
var line=curve with{Linear=true};
Check(line.Target(65)==75 && line.Target(66)==80,"interpolação e limiar físico");
Reject(()=>(curve with{Points=[new(65,50),new(65,80)]}).Validate(),"temperatura duplicada");
Reject(()=>(curve with{Points=[new(60,65),new(75,50)]}).Validate(),"queda do alvo com aquecimento");
Reject(()=>(curve with{Points=[new(35,30),new(70,110)]}).Validate(),"limites percentuais");
var gov=new Governor();
Check(!gov.Evaluate(curve,60,0) && gov.Evaluate(curve,70,1000),"transição ascendente imediata");
Check(gov.Evaluate(curve,68,20000),"histerese");
Check(gov.Evaluate(curve,66,22000) && gov.Evaluate(curve,66,36000),"atraso descendente");
Check(gov.Evaluate(curve,69,36500) && gov.Evaluate(curve,66,37000),"rearme após reaquecimento");
Check(!gov.Evaluate(curve,66,52000),"retorno após tempo configurado");
Reject(()=>gov.Evaluate(curve,double.NaN,0),"sensor inválido");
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
sealed class FakeIo : IFanIo
{
    internal uint Raw=133;
    internal List<bool> Commands=new();
    internal bool IgnoreHigh,RefuseRestore;
    public uint State()=>Raw;
    public void Set(bool high){Commands.Add(high);if(high && !IgnoreHigh)Raw=3;else if(!high && !RefuseRestore)Raw=133;}
    public void Settle(int ms){}
}
