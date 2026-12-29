# Dependências da distribuição

A distribuição usa a DLL de LibreHardwareMonitorLib 0.9.6 sem modificações. O código-fonte correspondente está na tag v0.9.6 do projeto, sob a Mozilla Public License 2.0. O texto acompanha a distribuição em `licenses/MPL-2.0.txt`. [Código-fonte e licença](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6)

A leitura de sensores Intel usa o driver PawnIO instalado pelo usuário. O instalador oficial e os termos do projeto estão em [pawnio.eu](https://pawnio.eu/).

A implementação dos comandos do Lenovo EnergyDrv segue o protocolo publicado por jiarandiana0307. [Lenovo-Fan-Control](https://github.com/jiarandiana0307/Lenovo-Fan-Control) · [FanControl.LenovoPlugin](https://github.com/jiarandiana0307/FanControl.LenovoPlugin)

O pacote portátil e o instalador incluem o runtime .NET e as dependências resolvidas pelo NuGet. As licenças do runtime e dos pacotes são as fornecidas pelos respectivos projetos. O projeto de instalação usa o compilador Inno Setup no runner. [Microsoft .NET](https://github.com/dotnet/runtime) · [Inno Setup](https://jrsoftware.org/isinfo.php)
