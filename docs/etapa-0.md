# Etapa 0: protótipos

**Situação:** etapa concluída em 25/12/2026. A 0C foi validada com uma sessão real do RDR2. A 0A e a 0B foram encerradas por decisão do autor, **sem a comparação com o AMD Adrenalin e sem o teste com PawnIO**, que passaram para a etapa 4.

## Sessão com o RDR2 (25/12/2026)

Duração de 12 min 38 s, sem administrador e sem PawnIO, com a configuração ajustada. A medição parou sozinha quando o jogo fechou.

| Consumo (média / pico) | Resultado | Limite |
|---|---|---|
| **Working set privado, total** | **19,68 / 21,89 MB** | 50 MB |
| Bytes privados, total | 23,76 / 25,91 MB | referência |
| Working set, total | 66,13 / 68,15 MB | referência |
| CPU, total | 0,062% | 1% |
| Tendência do WS privado após 2 min | -1,16 MB/h | sem crescimento contínuo |

| Jogo | Resultado |
|---|---|
| FPS no trecho principal (571 s) | média 109,6; 1% low 63,9 |
| FPS no trecho inicial (177 s) | média 86,3 |
| Uso da GPU | 95% ou mais em 96% das leituras após 3 min |
| Temperatura da GPU | máxima de 67 °C |
| Clock da GPU | mediana de 3258 MHz, máximo de 3354 MHz |
| Uso da CPU | média de 37%, máximo de 57% |

- **O jogo recriou a swap chain aos 185 s.** As duas foram usadas em sequência, sem se misturar. O resumo do protótipo considera só a maior e deixa o trecho inicial de fora: a 2A e a 2E precisam juntar trechos em sequência.
- Não houve falha longa de captura. O maior intervalo entre quadros foi de 0,87 s, aos 86 s.

## Como rodar

Na raiz do repositório, com o SDK do .NET 10:

```powershell
.\scripts\get-presentmon.ps1
dotnet build prototypes\LoadTest -c Release
```

| Protótipo | Comando |
|---|---|
| 0A, FPS | `dotnet run --project prototypes\FpsProbe -c Release -- RDR2.exe --seconds 60` |
| 0B, sensores | `dotnet run --project prototypes\SensorProbe -c Release -- --seconds 60` (`--list` mostra todos os sensores) |
| 0C, consumo | `.\prototypes\LoadTest\bin\Release\net10.0-windows\LoadTest.exe RDR2.exe` |

No 0C, rode o `.exe` direto: `dotnet run` acrescenta um processo que consome memória e distorce o teste.

`LoadTest <processo.exe> [--minutes N] [--out-dir pasta]` espera o jogo abrir (ou começa na hora, se já estiver aberto) e para quando ele fecha, no Ctrl+C ou após N minutos. A saída vai para `artifacts\load-<nome>-<data>\`: `resumo.txt`, `consumption.csv`, `sensors.csv` e `frames.csv`.

### Rodada com o RDR2 e comparação com o Adrenalin

1. Feche o que puder, para reduzir ruído. Não use o terminal como administrador nesta primeira rodada.
2. Rode os dois primeiros comandos acima e depois o comando do 0C. Ele fica esperando o `RDR2.exe`.
3. No Adrenalin, abra o overlay de métricas (Ctrl+Shift+O, por padrão) ou Desempenho > Métricas, com FPS, uso, temperatura e clock de CPU e GPU.
4. Abra o RDR2 e jogue por **pelo menos 12 minutos** (2 de aquecimento e 10 de medição). Não minimize.
5. Para comparar o FPS, rode o benchmark do próprio jogo (Configurações > Gráficos) uma vez durante a sessão e anote a média que ele e o Adrenalin mostram, e o horário.
6. Em um momento estável, anote também os valores de CPU e GPU do Adrenalin, com o horário.
7. Feche o jogo. O resumo aparece no terminal e em `resumo.txt`.
8. Compare: as linhas de `sensors.csv` nos horários anotados com o Adrenalin; o FPS do trecho do benchmark em `frames.csv` (coluna `TimeInMs`, contada a partir do início da captura) com a média anotada. O FPS do resumo é o da sessão inteira, incluindo menus e telas de carregamento.
9. Confira se o resumo ou o terminal avisou de `overflowed present events` (ver pendências).

Se o resumo disser que nenhum quadro foi capturado, o jogo provavelmente está elevado ou em outra conta. Repita em um terminal de administrador e registre isso.

## 0C: resultados com a janela de teste

Estes números usam uma janela D3D11 a 144 FPS, que não exige da GPU nem da CPU como um jogo. Serviram para escolher a configuração.

Máquina: Windows 11, 16 threads. Uma execução de 10,5 min por configuração, em sequência, com o PC possivelmente em uso: diferenças de 1 a 2 MB ou de centésimos de % de CPU são ruído. Memória em MB, como média / pico.

| Métrica | Padrão | Ajustada |
|---|---|---|
| Working set privado, host | 24,65 / 27,96 | 12,80 / 14,73 |
| Working set privado, PresentMon | 6,02 / 9,65 | 5,19 / 5,55 |
| Working set privado, conhost | 0,82 / 0,84 | 0,81 / 0,83 |
| **Working set privado, total** | **31,47 / 37,71** | **18,79 / 20,70** |
| Bytes privados, host | 27,73 / 31,08 | 15,80 / 17,64 |
| Bytes privados, PresentMon | 6,56 / 10,46 | 5,73 / 6,39 |
| Bytes privados, conhost | 1,22 / 1,25 | 1,21 / 1,24 |
| **Bytes privados, total** | **35,48 / 41,78** | **22,72 / 24,56** |
| Working set, host | 55,55 / 59,07 | 43,32 / 44,90 |
| Working set, PresentMon | 14,06 / 17,83 | 13,24 / 13,69 |
| Working set, conhost | 7,74 / 7,80 | 7,73 / 7,80 |
| **Working set, total** | **77,23 / 83,95 (fora)** | **64,17 / 65,84 (fora)** |
| Tendência após 2 min, WS privado | +49,27 MB/h (fora) | +0,43 MB/h |
| Tendência após 2 min, bytes privados | +45,47 MB/h (fora) | +0,38 MB/h |
| Tendência após 2 min, working set | +53,40 MB/h (fora) | +3,86 MB/h |
| CPU: host / PresentMon / total | 0,030 / 0,022 / 0,052% | 0,013 / 0,019 / 0,032% |
| Coletas de lixo no host | 2 | 40 |
| FPS médio / 1% low | 133,11 / 15,61 (perdeu eventos) | 144,00 / 134,47 |

Conta como crescimento uma inclinação acima de 5 MB/h que some mais de 1 MB na janela medida.

**Leitura:** com a configuração ajustada, a CPU e a memória ficam dentro dos limites pelo working set privado (o número que o Gerenciador de Tarefas mostra) e pelos bytes privados. A **soma dos working sets fica fora** (cerca de 64 MB). Essa soma conta mais de uma vez as páginas de DLLs compartilhadas entre os processos, mas parte delas é memória que o Kiwi de fato ocupa. **Decisão (25/12/2026):** o limite de 50 MB vale para o working set privado, então a configuração ajustada está dentro. O working set total fica só como referência.

### Configuração ajustada

- `ConcurrentGarbageCollection=false` e `TieredPGO=false` no `LoadTest.csproj`.
- `System.GC.Gen0MaxBudget = 1048576` em `runtimeconfig.template.json`.

O host aloca pouco (cerca de 70 KB/s a 144 FPS, quase tudo uma string por quadro). No padrão, o coletor demora minutos para rodar e a memória sobe nesse intervalo. Com o orçamento de 1 MB, ele roda a cada 12 a 15 segundos (a 144 FPS), sobre um heap de menos de 2 MB.

`System.GC.Gen0Size` é ignorado no runtimeconfig; só a variável `DOTNET_GCgen0size` funciona com esse nome. `Gen0MaxBudget` funciona, mas não é documentado: depois de atualizar o .NET, confira a coluna `gc_count`.

Experimentos curtos (3 min, média do host após 1 min, por variável de ambiente):

| Variação | WS privado | Bytes privados |
|---|---|---|
| Sem GC concorrente | 20,9 | 24,1 |
| + gen0 de 1 MB | 14,2 | 17,5 |
| + gen0 de 4 MB, no lugar de 1 MB | 16,7 | 19,9 |
| + gen0 de 1 MB e TieredPGO desligado | 13,1 | 16,1 |
| + gen0 de 1 MB e `GCConserveMemory=9` | 14,1 | 17,3 |

### Native AOT (só um teste, não adotado)

Publicou e rodou, lendo os mesmos sensores (uso e GPU, sem PawnIO), com 20 avisos de trim/AOT: LibreHardwareMonitor (`OpCode`, `Controller`, `PowerMonitor`, `NvApi`), System.Management (WMI, com COM sem suporte em AOT) e HidSharp. Em 2,5 min: working set do host 27,98 / 32,79 MB, total 47,79 / 53,73 MB; WS privado total 19,68 / 24,80 MB; bytes privados total 23,10 / 28,18 MB; CPU 0,074%. O ajuste de gen0 **não** se aplicou (nenhuma coleta), então esses números não são de regime estável. Com o limite medido pelo working set privado, não é necessário.

## Achados

- A captura funciona sem administrador para processos da mesma conta. Processos elevados ou de outra conta não podem ser escolhidos pelo nome; **jogos elevados não foram testados**.
- Sem administrador, o PresentMon não encerra quando o jogo fecha. O host precisa vigiar o processo.
- O PresentMon cria um `conhost.exe` próprio, que entra na conta dos 50 MB.
- Se o host for morto à força, sobra uma sessão ETW, removida na próxima inicialização.
- Sem PawnIO e administrador não há temperatura nem clock da CPU. Os contadores do Windows deram um clock plausível (3,9 a 4,6 GHz) sem driver.
- O PresentMon pode ficar segundos sem entregar quadros: na rodada padrão, intervalos de 16,7 s, 29 s e 1,7 s, com o apresentador ainda a 144 FPS e o aviso de `overflowed present events`. O quadro seguinte aparece com um frametime enorme e estraga o 1% low. Intervalos menores (1,4 a 2,3 s) apareceram em dois experimentos curtos. A causa não foi identificada (suspeita, não confirmada: uso do desktop durante o teste). Hipótese ainda não confirmada: um quadro sem confirmação de exibição trava a fila do PresentMon até o buffer de 2048 quadros transbordar (14,2 s a 144 FPS). Duas capturas simultâneas de 9 min, com e sem `--no_track_display`, não tiveram nenhum intervalo acima de 100 ms, então a falha não se repetiu e a opção não foi adotada.
- O working set privado vem de `PROCESS_MEMORY_COUNTERS_EX2` e bateu com o contador de desempenho do Windows.

## Fora da conta

Não foram medidos: o custo do ETW e do DWM no kernel, os buffers da sessão ETW, e o que o app final ainda terá (bandeja, detecção, SQLite, relatório).

## Pendências

- Comparar FPS e sensores com o Adrenalin durante o RDR2 (etapa 4).
- Conferir o limite de RAM com o app completo (bandeja, detecção, SQLite e relatório).
- Investigar os intervalos sem quadros e tratar isso na captura (2A). Vale também ler a saída do PresentMon sem alocar uma string por quadro.
- Comparar os sensores com e sem PawnIO, e testar um jogo elevado.
- Sessão longa (1 hora, etapa 4).

## Licenças

- PresentMon: MIT.
- LibreHardwareMonitor: MPL-2.0.
- PawnIO: GPL-2.0-or-later, com exceção para comunicação por device IO control. **Não distribuir o PawnIO junto com o Kiwi.**
