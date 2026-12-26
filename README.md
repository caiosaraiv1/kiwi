# Kiwi

Monitor leve de desempenho para jogos no Windows. Ele fica na bandeja, percebe quando um jogo abre, mede a sessão e, quando você fecha o jogo, entrega um relatório que diz **o que aconteceu e o que fazer**, em vez de só mostrar números.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/relatorio-escuro.png">
  <img src="docs/imagens/relatorio-claro.png" alt="Relatório de exemplo. Título: A placa de vídeo segurou o jogo por 21 minutos. Abaixo, os números comparados com a sessão anterior, a sugestão de reduzir as sombras e o gráfico de FPS.">
</picture>

*Relatório gerado a partir de uma sessão de exemplo.*

> **Em desenvolvimento.** O Kiwi foi feito e testado em um único computador (Ryzen 7 5700X, Radeon RX 9060 XT). O app completo ainda não passou por uma sessão longa com jogo real, e outras peças não foram testadas.

## O que ele faz

- **Mede sozinho.** Reconhece jogos da Steam, Epic, GOG, Ubisoft, EA, Riot, Battle.net, Roblox e Xbox. Para qualquer outro, use "Monitorar o app atual" na bandeja.
- **Aponta a causa.** Mostra o pior trecho da sessão e indica se a placa de vídeo ou, possivelmente, o processador segurou o jogo. Quando os dados não permitem concluir, ele diz isso.
- **Compara.** Cada sessão é comparada com a anterior do mesmo jogo.
- **Guarda tudo no seu computador.** O relatório é um arquivo HTML que funciona sem internet.
- **Pesa pouco.** O limite é 50 MB de memória e 1% de processador durante o jogo. Num teste de 5 minutos com o app completo, usou até 24,5 MB e cerca de 0,1%.

## Instalação

1. Baixe o `.zip` na [página de versões](https://github.com/caiosaraiv1/kiwi/releases) e extraia tudo em uma pasta.
2. Abra o `Kiwi.exe` e aceite a permissão de administrador, necessária para medir jogos que também rodam como administrador.

Não é preciso instalar mais nada. O Kiwi funciona no Windows 11.

O programa não tem assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Para abrir mesmo assim, clique em **Mais informações** e em **Executar assim mesmo**.

### Compilar o código

Com o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
git clone https://github.com/caiosaraiv1/kiwi.git
cd kiwi
powershell -ExecutionPolicy Bypass -File scripts/get-presentmon.ps1
dotnet publish src/Kiwi.App -c Release -r win-x64 --no-self-contained -o publicado
.\publicado\Kiwi.exe
```

O script baixa o PresentMon, da Intel, e confere se o arquivo é o original (SHA-256).

## Uso

1. Abra o Kiwi. Ele aparece só na bandeja, perto do relógio.
2. Jogue por pelo menos 5 minutos. Sessões mais curtas são descartadas.
3. Feche o jogo. Uma notificação avisa que o relatório está pronto; clique nela para abrir.

Em **Configurações**, você muda a meta de FPS de cada jogo (o padrão é 60), adiciona jogos e escolhe os que devem ser ignorados.

### Jogos online

Ficam **desligados** até você ativar cada um. Quando ativados, usam o modo seguro: o Kiwi mede só o FPS e a placa de vídeo, sem consultar o processador. Ele não injeta nada no jogo, mas nenhuma ferramenta desse tipo pode garantir risco zero com sistemas antitrapaça. A decisão é sua.

O RDR2 é medido normalmente, porque o modo história e o Red Dead Online usam o mesmo programa. Se você joga online, escolha "Ignorar este jogo".

### Temperatura do processador

Precisa do driver [PawnIO](https://pawnio.eu/), que é opcional. Sem ele, o relatório apenas omite esse dado.

## Seus dados

Tudo fica em `%LOCALAPPDATA%\Kiwi`. Os quadros de cada sessão são apagados após 30 dias; os resumos e os relatórios ficam guardados até você apagar.

## Como funciona

| Projeto | Responsabilidade |
|---|---|
| `Kiwi.Core` | Modelos, contratos, cálculos e regras de diagnóstico |
| `Kiwi.Capture` | Quadros do jogo, pelo PresentMon |
| `Kiwi.Sensors` | Processador e placa de vídeo, pelo LibreHardwareMonitor |
| `Kiwi.Detection` | Qual jogo abriu, fechou ou está em primeiro plano |
| `Kiwi.Storage` | Sessões e escolhas, em SQLite |
| `Kiwi.Report` | Relatório em HTML |
| `Kiwi.App` | Bandeja, configurações e ciclo da sessão |

Cada projeto depende só do `Kiwi.Core`, e apenas o `Kiwi.App` conhece todos.

Para rodar os testes:

```powershell
dotnet test Kiwi.slnx -c Release
```

Documentação: [design e plano](docs/design.md), [medições dos protótipos](docs/etapa-0.md), [decisões de cada parte](docs/etapa-2.md) e [app montado](docs/etapa-3.md).

## Créditos

- [PresentMon](https://github.com/GameTechDev/PresentMon) (MIT)
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0)
- [uPlot](https://github.com/leeoniya/uPlot) (MIT)
- [Inter Tight](https://github.com/rsms/inter-tight) (OFL 1.1)
- [SQLite](https://sqlite.org) (domínio público)

## Licença

O código do Kiwi usa a [licença MIT](LICENSE). Os componentes acima mantêm as próprias licenças.
