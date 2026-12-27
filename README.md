# Kiwi

[![build](https://github.com/caiosaraiv1/kiwi/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/caiosaraiv1/kiwi/actions/workflows/build.yml)
[![versão](https://img.shields.io/github/v/release/caiosaraiv1/kiwi?include_prereleases&label=vers%C3%A3o)](https://github.com/caiosaraiv1/kiwi/releases)
[![licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-blue)](LICENSE)

Monitor leve de desempenho para jogos no Windows 11. Ele fica na bandeja, mede a sessão sozinho e, quando você fecha o jogo, entrega um relatório que diz **o que aconteceu e o que fazer**.

**[Baixar o Kiwi](https://github.com/caiosaraiv1/kiwi/releases)** · [Como usar](#uso) · [Como funciona](#como-funciona) · [Documentação](#documentação)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/relatorio-escuro.png">
  <img src="docs/imagens/relatorio-claro.png" alt="Relatório de exemplo. Título: A placa de vídeo segurou o jogo por 21 minutos. Abaixo, os números comparados com a sessão anterior, a sugestão de reduzir as sombras e o gráfico de FPS.">
</picture>

*Relatório gerado a partir de uma sessão de exemplo.*

> [!NOTE]
> **O Kiwi está em pré-lançamento.** Foi testado em um único computador, com Ryzen 7 5700X e Radeon RX 9060 XT, inclusive em uma sessão de 1 hora do Red Dead Redemption 2. Placas NVIDIA e processadores Intel ainda não foram testados.

## O que ele faz

- **Mede sozinho.** Reconhece jogos da Steam, Epic, GOG, Ubisoft, EA, Riot, Battle.net, Roblox e Xbox. Para qualquer outro, use "Monitorar o app atual" na bandeja.
- **Aponta a causa.** Mostra o pior trecho da sessão e indica se a placa de vídeo ou, possivelmente, o processador segurou o jogo. Quando os dados não permitem concluir, ele diz isso.
- **Sugere ajustes.** Cada sugestão cita a medição que a motivou.
- **Compara.** Mostra o que mudou desde a sessão anterior do mesmo jogo.
- **Fica no seu computador.** O relatório é um arquivo HTML que funciona sem internet.

## Instalação

1. Baixe o `.zip` na [página de versões](https://github.com/caiosaraiv1/kiwi/releases) e extraia tudo em uma pasta.
2. Abra o `Kiwi.exe` e aceite a permissão de administrador, necessária para medir jogos que também rodam como administrador.

Não é preciso instalar mais nada.

O programa não tem assinatura digital, então o Windows pode mostrar "O Windows protegeu o computador". Para abrir mesmo assim, clique em **Mais informações** e em **Executar assim mesmo**. Baixe só da página de versões deste repositório.

**Temperatura do processador (opcional):** precisa do driver [PawnIO](https://pawnio.eu/). Sem ele, o relatório apenas omite esse dado.

## Uso

1. Abra o Kiwi. Ele aparece só na bandeja, perto do relógio.
2. Jogue por pelo menos 5 minutos. Sessões mais curtas são descartadas.
3. Feche o jogo. Uma notificação avisa que o relatório está pronto; clique nela para abrir.

Em **Configurações**, no menu da bandeja, você muda a meta de FPS de cada jogo (o padrão é 60), adiciona jogos e escolhe os que devem ser ignorados.

### Jogos online

Ficam **desligados** até você ativar cada um. Quando ativados, usam o modo seguro: o Kiwi mede só o FPS, a placa de vídeo e a memória do computador, sem consultar o processador.

> [!WARNING]
> O Kiwi não injeta nada no jogo, mas nenhuma ferramenta desse tipo pode garantir risco zero com sistemas antitrapaça. A decisão de ativar é sua.
>
> O Red Dead Redemption 2 é medido normalmente, porque o modo história e o Red Dead Online usam o mesmo programa. Se você joga online, escolha "Ignorar este jogo".

### Seus dados

Tudo fica em `%LOCALAPPDATA%\Kiwi`. Os quadros de cada sessão são apagados após 30 dias; os resumos e os relatórios ficam guardados até você apagar.

## Consumo

| | Limite do projeto | Medido |
|---|---|---|
| Memória | 50 MB | até 24,5 MB |
| Processador | 1% | cerca de 0,1% |

Medido com o app completo, somando o PresentMon, em um teste de 5 minutos com uma janela a 100 FPS. A medição detalhada em uma sessão longa ainda está pendente. Os detalhes estão em [app montado](docs/etapa-3.md#consumo).

## Como funciona

O Kiwi é escrito em C# com .NET 10. O FPS vem do PresentMon, que usa os eventos do Windows, e os sensores vêm do LibreHardwareMonitor.

```mermaid
flowchart LR
    A[Jogo abre] --> B[Mede quadros<br>e sensores]
    B --> C[(SQLite)]
    C --> D[Jogo fecha:<br>análise]
    D --> E[Relatório HTML<br>e notificação]
```

| Projeto | Responsabilidade |
|---|---|
| `Kiwi.Core` | Modelos, contratos, cálculos e regras de diagnóstico |
| `Kiwi.Capture` | Quadros do jogo, pelo PresentMon |
| `Kiwi.Sensors` | Processador e placa de vídeo, pelo LibreHardwareMonitor, e memória RAM, pelo Windows |
| `Kiwi.Detection` | Qual jogo abriu, fechou ou está em primeiro plano |
| `Kiwi.Storage` | Sessões e escolhas, em SQLite |
| `Kiwi.Report` | Relatório em HTML |
| `Kiwi.App` | Bandeja, configurações e ciclo da sessão |

Cada projeto depende só do `Kiwi.Core`, e apenas o `Kiwi.App` conhece todos.

## Desenvolvimento

Com o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
git clone https://github.com/caiosaraiv1/kiwi.git
cd kiwi
powershell -ExecutionPolicy Bypass -File scripts/get-presentmon.ps1
dotnet publish src/Kiwi.App -c Release -r win-x64 --no-self-contained -o publicado
.\publicado\Kiwi.exe
```

O script baixa o PresentMon, da Intel, e confere se o arquivo é o original (SHA-256).

Para rodar os testes:

```powershell
dotnet test Kiwi.slnx -c Release
```

## Documentação

- [Design e plano](docs/design.md): decisões, regras de diagnóstico e o que falta validar
- [Medições dos protótipos](docs/etapa-0.md)
- [Decisões de cada parte](docs/etapa-2.md)
- [App montado](docs/etapa-3.md): ciclo da sessão e consumo

## Créditos

- [PresentMon](https://github.com/GameTechDev/PresentMon) (MIT)
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0)
- [uPlot](https://github.com/leeoniya/uPlot) (MIT)
- [Inter Tight](https://github.com/rsms/inter-tight) (OFL 1.1)
- [SQLite](https://sqlite.org) (domínio público)

## Licença

O código do Kiwi usa a [licença MIT](LICENSE). Os componentes acima mantêm as próprias licenças.
