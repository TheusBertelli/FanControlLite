# Fan Control Lite

Aplicativo Windows x64 para o Lenovo IdeaPad 1 15IAU7, tipo 82VY, BIOS JKCN54WW. A curva acompanha o sensor Intel **CPU Package** e aplica os modos de ventilação disponíveis através de EnergyDrv. A janela, o executável, o instalador e a bandeja utilizam o mesmo ícone.

## Gerar o instalador no GitHub

1. Extraia o projeto na raiz do seu repositório. Confira se o GitHub mostra `.github/workflows/windows.yml` nessa raiz. Pelo Git, use `git add .` para incluir a pasta oculta.
2. Envie o commit. Em **Actions → Windows build**, acompanhe a compilação. O mesmo workflow aceita execução manual na branch padrão por **Run workflow**.
3. Abra a execução concluída e baixe **FanControlLite-windows-x64** na seção **Artifacts**. Extraia o artefato e execute **FanControlLite-Setup-win-x64.exe**.
4. Para publicar o instalador e a edição portátil na página **Releases**, envie uma tag, por exemplo `git tag v0.4.0` e `git push origin v0.4.0`. A organização precisa permitir a escrita de Releases pelo job da tag.

O workflow roda testes da curva, das transições simuladas do driver e uma checagem do aplicativo publicado. Gera instalador, ZIP portátil e SHA-256. A edição x64 inclui o runtime .NET. Os binários gerados por este projeto são distribuídos sem assinatura Authenticode.

## Primeiro uso

1. Instale o programa e abra-o na conta Windows usada para jogar. O aplicativo solicita elevação para acessar o hardware.
2. Feche os demais controladores de ventoinha. Em **Sistema**, clique em **Ler CPU Package**. Para a leitura direta da CPU, o LibreHardwareMonitorLib 0.9.6 depende do driver PawnIO. Se necessário, use **Página do PawnIO**, instale a versão assinada da fonte oficial e repita a leitura. A biblioteca de sensores está incluída no aplicativo. O programa consulta somente o hardware de CPU.
3. Em **Curva**, edite temperatura e alvo. **Ativar curva** salva e inicia o controle. A linha de status mostra a temperatura, o alvo e o comando aplicado. **Salvar curva** também permite atualizar os pontos enquanto a curva está ativa.
4. **Automático Lenovo** interrompe o controle. **Sair** também solicita a restauração se o aplicativo assumiu a ventilação. A aplicação inicia em modo manual na primeira utilização.

## Como a curva funciona no 82VY

| Temperatura no exemplo | Alvo configurado | Comando do driver |
|---|---|---|
| Abaixo de 60 °C | 50% (primeiro ponto) | Automático Lenovo |
| De 60 °C até antes de 70 °C | 50% | Automático Lenovo |
| A partir de 70 °C | 100% | Alto |

Cada ponto aceita um alvo de 0 a 100%. O driver disponível expõe modos discretos. Para este notebook, a aplicação mapeia todo alvo abaixo de 80% para a regulação do firmware e alvos a partir de 80% para alto. Um alvo de 50% deixa a velocidade física a critério do firmware. O software preserva o controle automático também nos alvos baixos. O sensor de RPM da ventoinha ficou indisponível nos testes anteriores.

**Degraus** é o padrão. Com **Interpolação linear** ativa, os mesmos dois pontos resultam em 75% a 65 °C e 80% a 66 °C. Nesse caso, o modo alto começa a 66 °C. Fora dos extremos, o gráfico estende o primeiro ou o último alvo.

**Histerese e redução.** A ativação ocorre na primeira leitura que atinge o limiar. Para reduzir, a temperatura precisa ficar abaixo do limiar menos a histerese por todo o atraso configurado. Nos valores iniciais (3 °C e 15 s), uma curva em degraus que entra no alto a 70 °C volta ao automático após passar 15 segundos seguidos abaixo de 67 °C. O intervalo de leitura pode variar de 1 a 4 segundos.

**Comportamento físico.** O alto solicita a função de limpeza do driver. Enquanto a curva pede alto, o programa renova o comando aproximadamente a cada 8 s, verificando os estados 3 (alto) e 133 (automático). Os testes anteriores neste notebook registraram dois pulsos de 8 s com retorno 133 → 3 → 133. O usuário observou rotação estável. A regularidade acústica, a temperatura e o consumo em sessões longas precisam de validação no equipamento.

**Falhas.** Uma leitura inválida, erro de comunicação ou controlador concorrente interrompe a curva e dispara a tentativa de retorno quando o programa assumiu o modo alto. Se a confirmação de retorno falhar, a janela indica o problema e oferece **Automático Lenovo** para tentar novamente. Encerramento forçado ou travamento do Windows pode interromper a restauração. Ao suspender, o aplicativo cancela a sessão. Ao retomar, tenta reabrir o sensor antes de voltar à curva que estava ativa. O valor de 27,9 °C de zona ACPI observado na v0.1 não é usado como temperatura de CPU.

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
