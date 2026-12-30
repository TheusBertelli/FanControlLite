# Fan Control Lite 1.0.0

Aplicativo Windows x64 para o Lenovo IdeaPad 1 15IAU7, tipo 82VY, BIOS JKCN54WW. Cada curva acompanha o sensor térmico escolhido e envia os modos de ventilação disponíveis pelo EnergyDrv. O sensor inicial é **CPU Package**. A janela, o executável, o instalador e a bandeja utilizam o mesmo ícone.

## Compatibilidade com notebooks Lenovo

Na versão 1.0.0, o controle da ventoinha exige o **IdeaPad 1 15IAU7**, tipo **82VY**, com BIOS **JKCN54WW**. O aplicativo verifica fabricante, modelo e BIOS antes de enviar comandos. Em outros modelos e revisões de BIOS, ainda é possível usar **Detectar sensores** para consultar as temperaturas disponíveis pelo LibreHardwareMonitor.

O autor do plugin original relata suporte a vários notebooks com o driver **Lenovo ACPI-Compliant Virtual Power Controller**, com exceções em alguns ThinkBook. Isso torna outros modelos candidatos a testes com o mesmo protocolo. Para incluir um novo perfil no Lite, é preciso validar no equipamento a leitura de estado, o modo alto e o retorno ao automático. [Documentação do FanControl.LenovoPlugin](https://github.com/jiarandiana0307/FanControl.LenovoPlugin#supported-devices)

## Gerar o instalador no GitHub

1. Extraia o projeto na raiz do seu repositório. Confira se o GitHub mostra `.github/workflows/windows.yml` nessa raiz. Pelo Git, use `git add .` para incluir a pasta oculta.
2. Envie o commit. Em **Actions → Windows build**, acompanhe a compilação. O mesmo workflow aceita execução manual na branch padrão por **Run workflow**.
3. Abra a execução concluída e baixe **FanControlLite-windows-x64** na seção **Artifacts**. Extraia o artefato e execute **FanControlLite-Setup-win-x64.exe**.
4. Para publicar o instalador e a edição portátil na página **Releases**, envie uma tag, por exemplo `git tag v1.0.0` e `git push origin v1.0.0`. A organização precisa permitir a escrita de Releases pelo job da tag.

O workflow roda testes da curva, das transições simuladas do driver e uma checagem do aplicativo publicado. Gera instalador, ZIP portátil e SHA-256. A edição x64 inclui o runtime .NET. Os binários gerados por este projeto são distribuídos sem assinatura Authenticode.

## Primeiro uso

1. Extraia o pacote portátil inteiro e abra **FanControlLite.exe**, ou use o instalador gerado no Actions. Feche outros controladores de ventoinha antes de ativar a curva. O Windows solicitará elevação.
2. Com o controle em **Automático Lenovo**, abra **Curva → Detectar sensores**. A lista mostra componente, sensor e temperatura no momento da detecção. **CPU Package** resolve o pacote da CPU na ativação. No i3-1215U, confira essa leitura em **Sistema → Ler CPU Package**. A leitura direta da CPU requer o driver PawnIO. O botão **Página do PawnIO** abre a fonte oficial.
3. Edite os pontos e pressione **Enter** ou saia da célula. Edições válidas ficam salvas automaticamente. **Ativar curva** inicia a leitura contínua. Na primeira instalação, a curva fica desativada até você iniciá-la. Para experimentar outros ajustes, escolha um nome e clique em **Criar cópia**. Cada uma das oito curvas possíveis guarda sensor, pontos e parâmetros próprios. Uma curva por vez controla a ventoinha do 82VY.
4. Em **Resposta da ventoinha**, ajuste as rampas, a espera, a histerese, o intervalo de leitura, os limites e o offset. Mudanças feitas durante o controle passam ao motor na próxima atualização. Para ampliar a lista de sensores durante o uso, clique em **Automático Lenovo** antes de detectar novamente. Também é possível trocar entre sensores já detectados com a curva ativa.
5. **Automático Lenovo** devolve o controle ao firmware. Em **Sistema**, você pode testar o alto por oito segundos ou usar **Manter alto manualmente** até devolver o controle. O modo manual contínuo também verifica a fonte térmica e respeita a opção de uso na bateria.

## Curva e resposta do 82VY

A curva inicial usa interpolação linear entre **50 °C → 30%** e **70 °C → 100%**. Os pontos das extremidades definem o alvo fora do intervalo. Com mais de dois pontos, a interpolação usa o par vizinho da temperatura lida. Leituras fracionárias são mantidas. Os pontos do editor admitem valores inteiros.

| Temperatura do sensor | Alvo da curva padrão |
|---:|---:|
| Até 50 °C | 30% |
| 55 °C | 47,5% |
| 60 °C | 65% |
| 65 °C | 82,5% |
| A partir de 70 °C | 100% |

O cabeçalho mostra o **alvo** após offset e limites, o **comando após rampa** e o **modo da ventoinha**. No gráfico, o círculo acompanha o alvo e o triângulo laranja acompanha a rampa. Passe o mouse para consultar um ponto. Para o exemplo **60 °C → 50%, 70 °C → 100%**, o alvo em **65 °C** é **75%**. O modo **Usar degraus** é opcional. As curvas da série 0.4 mantêm seus pontos, a opção de degraus quando presente e os tempos salvos. O botão **Exemplo 50° / 70°** reaplica os novos parâmetros padrão à curva selecionada.

**Subida e descida.** Na primeira leitura o motor parte do alvo da temperatura observada. A partir daí, o padrão é subir 20 e descer 5 pontos percentuais por segundo, usando relógio monotônico. Uma mudança de alvo de 30% para 100% leva 3,5 s a partir da leitura da mudança. A queda inversa leva 14 s após a confirmação do resfriamento. O aquecimento atualiza imediatamente a referência. Para baixá-la, a temperatura deve cair ao menos 2 °C em relação à referência aceita e permanecer nessa faixa por 2 s. Um retorno à faixa anterior cancela a espera. O motor lê o sensor a cada 1 s por padrão e acompanha a rampa em intervalos de até 250 ms entre leituras.

**Ventoinha física.** O driver do 82VY oferece dois estados confirmados neste projeto. Comando abaixo de 80% deixa o firmware controlar a ventoinha (estado 133). A partir de 80%, o programa solicita alto (estado 3). O percentual representa uma solicitação do software. O protocolo utilizado não fornece controle PWM proporcional, ajuste de partida/parada ou leitura de RPM associada a essa ventoinha. O alto usa a função de limpeza do EnergyDrv e é renovado aproximadamente a cada 8 s enquanto solicitado. No automático, a rotação física pode variar sob controle da Lenovo.

**Sensores e falhas.** A detecção consulta sensores absolutos que o LibreHardwareMonitor consegue ler, incluindo CPU, GPU, placa-mãe e armazenamento conforme o equipamento. Leituras relativas como Distance to TjMax são excluídas. Durante a curva, o motor atualiza apenas o ramo do sensor selecionado. A perda da fonte ou a rejeição de um comando encerra a sessão e tenta restaurar o firmware quando o aplicativo assumiu o controle. Ao trocar a fonte, o programa libera o modo alto antes de abrir o novo sensor.

**Encerramento e recuperação.** Ao sair ou suspender, a sessão libera o modo alto e verifica o retorno ao automático. Uma sessão que chegou a assumir a ventoinha deixa um marcador local até ser encerrada. Após interrupção inesperada, a próxima abertura verifica modelo, BIOS, conflitos e estado antes de restaurar um alto pendente. O programa só pode fazer essa verificação quando volta a executar. Se o retorno falhar, use **Automático Lenovo** para tentar novamente após verificar o driver. Uma curva ativa pode ser retomada após a suspensão.

## Inicialização e bandeja

Em **Inicialização e bandeja**, marque **Iniciar com o Windows ao entrar na conta**, **No logon, abrir diretamente na bandeja** e **Ativar a curva salva quando o programa abrir** para iniciar o controle automaticamente. Clique em **Salvar opções**. A primeira opção é independente das outras duas. Desmarque-a e salve para remover a tarefa de logon.

É possível configurar a abertura manual minimizada, minimizar para a bandeja, fechar para a bandeja e permitir a curva na bateria. Use o menu do ícone para exibir a janela, iniciar a curva salva, devolver o controle à Lenovo ou sair. As preferências ficam em `%LOCALAPPDATA%\FanControlLite\preferences-v4.json`.

A versão instalada registra uma tarefa interativa com privilégio elevado para o usuário atual e aponta para o executável protegido em Arquivos de Programas. Use o instalador para ativar essa opção. A versão portátil oferece abertura manual e funcionamento na bandeja. O painel Sistema conserva a consulta de drivers, o pulso de 8 s, a exportação do registro e os modos de energia do Windows na tomada.

## Build local para desenvolvimento

Windows x64 com .NET SDK 10. Para gerar também o instalador, instale Inno Setup 6.

```powershell
dotnet run --project tests/CurveChecks -c Release
dotnet publish src/FanControlLite/FanControlLite.csproj -c Release -r win-x64 --self-contained true -o out/publish
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer/FanControlLite.iss
```

O pacote NuGet e a versão de System.Management estão fixados no projeto. Consulte [as dependências](THIRD-PARTY.md). O repositório contém o código e os arquivos de compilação. A validação física de leitura de CPU, renovação do modo alto e logon precisa ser feita no IdeaPad.
