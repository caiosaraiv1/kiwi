# Kiwi: design e plano de implementação

Monitor leve que roda em segundo plano durante o jogo, coleta métricas e gera um relatório da sessão com sugestões de melhoria.

Status: design aprovado em 25/12/2026. Etapa 0 concluída: protótipos prontos e consumo validado com o RDR2. A 0A e a 0B foram encerradas sem a comparação com o AMD Adrenalin, que passou para a etapa 4. Resultados em [etapa-0.md](etapa-0.md). Etapas 1, 2 e 3 concluídas. Etapa 4 em andamento: o app já mediu uma sessão de 1 hora do RDR2, e a versão 0.9.0 foi publicada como pré-lançamento em 26/12/2026.

## 1. Decisões

### Escopo
- **Objetivo:** uso próprio e portfólio.
- **Diferencial:** automático, e entrega diagnóstico em vez de só números.
- **Hardware da v1:** Windows 11, Ryzen 7 5700X, Radeon RX 9060 XT. Os sensores ficam atrás de uma interface, para acrescentar NVIDIA/Intel depois.
- **Reutilizar o máximo possível:** o código próprio cobre detecção, coleta, armazenamento, análise e relatório.

### Tecnologia
- **Linguagem:** C# / .NET 10, sem framework de interface pesado.
- **FPS:** PresentMon, que usa eventos do Windows (ETW) e não injeta nada no jogo.
- **Sensores:** LibreHardwareMonitor.
- **Temperatura da CPU:** exige o driver PawnIO, opcional. Sem ele, tudo funciona e o relatório omite esse dado.
- **Armazenamento:** SQLite.

### Limites de consumo
- Até 50 MB de RAM, somando todos os processos (inclusive o PresentMon). A medida é o working set privado, o que o Gerenciador de Tarefas mostra por padrão.
- Menos de 1% de CPU durante o jogo.
- Nenhuma janela aberta, só o ícone na bandeja.

### Execução
- Programa normal: o usuário abre, confirma a permissão de administrador e ele fica na bandeja até ser fechado.
- Se o jogo já estiver aberto, a medição começa a partir daquele momento.

### Detecção do jogo (nesta ordem)
1. Lista manual de incluir/ignorar, que sempre vence.
2. Lista de jogos do Windows: `HKCU\System\GameConfigStore\Children`, valor `MatchedExeFullPath`. Tem falsos positivos (ex.: DS4Windows).
3. Pastas da Steam e de outras lojas.
4. Se nada bater: item "monitorar o app atual" na bandeja, que memoriza a escolha.

### Coleta e sessão
- Tempo de todos os quadros gravado, em disco aos poucos.
- Sensores a cada 2 segundos: uso, temperatura e clock de CPU e GPU, e memória RAM em uso no computador inteiro.
- A sessão dura enquanto o processo do jogo existir.
- Separa tempo total e tempo ativo (jogo em primeiro plano). As estatísticas usam só o ativo.
- Sessões com menos de 5 minutos são descartadas.
- Sessão interrompida (queda do PC ou do Kiwi) é recuperada na próxima abertura.

### Relatório
- Um arquivo HTML local e offline, gerado pelo C# a partir de um modelo fixo, só depois que o jogo fecha.
- Gráficos desenhados pelo navegador com uma biblioteca JavaScript pequena embutida (candidata: uPlot).
- Dados reduzidos a cerca de 2 mil pontos por gráfico, preservando os picos.
- Conteúdo: resumo, gráficos, comparação com a sessão anterior do mesmo jogo e sugestões.
- Uma notificação avisa que está pronto; clicar abre o arquivo.

### Sugestões
- Regras fixas, sempre citando o dado que as motivou.
- Meta padrão de 60 FPS, ajustável por jogo. O relatório mostra a porcentagem do tempo abaixo dela.

### Histórico
- Quadros brutos apagados após 30 dias; resumos mantidos.

### Jogos online
- Desligados até o usuário ativar cada um.
- Modo seguro: só FPS, GPU e a memória do computador (perguntada ao Windows, sem abrir o jogo), sem consultar o driver da CPU. Reduz o risco com anti-cheat, mas não garante risco zero.

### Fora da v1
Overlay, IA, NVIDIA/Intel, painel de histórico, início automático com o Windows.

## 2. Estrutura proposta

| Projeto | Responsabilidade |
|---|---|
| `Kiwi.Core` | Modelos, interfaces, cálculos e regras. Sem dependência do Windows. |
| `Kiwi.Capture` | Executa o PresentMon e lê os quadros. |
| `Kiwi.Sensors` | Lê CPU e GPU. |
| `Kiwi.Detection` | Descobre qual jogo abriu e fechou. |
| `Kiwi.Storage` | SQLite, retenção e recuperação. |
| `Kiwi.Report` | Gera o HTML. |
| `Kiwi.App` | Bandeja, notificação, configuração e ciclo da sessão. |

Cada projeto depende só do `Kiwi.Core`; apenas o `Kiwi.App` conhece todos. É isso que permite o trabalho em paralelo.

## 3. Etapas

```
0A FPS ------+
             +--> 0C consumo --> 1 contratos --> 2A..2F em paralelo --> 3 integração --> 4 validação
0B sensores -+
```

### Etapa 0: protótipo descartável
0A e 0B em paralelo; 0C depois das duas.

- [x] **0A, FPS:** capturar os quadros do RDR2 com o PresentMon. Confirmar também a licença e a permissão exigida.
  - Pronto quando: o FPS medido bate com o de outro medidor.
  - Encerrada em 25/12/2026 sem essa comparação no RDR2; o FPS bateu com o de uma janela de teste de FPS conhecido.
- [x] **0B, sensores:** ler uso, temperatura e clock do 5700X e da 9060 XT, com e sem PawnIO.
  - Pronto quando: os valores são coerentes com os do AMD Adrenalin.
  - Encerrada em 25/12/2026 sem essa comparação e sem o teste com PawnIO; o uso da CPU bateu com o do Windows.
- [x] **0C, consumo:** rodar 0A e 0B juntos com o RDR2 aberto por pelo menos 10 minutos.
  - Pronto quando: fica dentro dos limites de RAM e CPU, sem crescimento contínuo de memória.

**Ponto de decisão:** se algo falhar, rever o design antes de seguir. Alternativas: ADLX para a GPU; Native AOT ou outra linguagem para a memória.

### Etapa 1: contratos (sequencial e curta)
- [x] Criar a solução, os projetos e os projetos de teste.
- [x] Definir no `Kiwi.Core` os modelos (quadro, amostra de sensor, sessão, resumo, sugestão) e as interfaces de captura, sensores, detecção, armazenamento e relatório.
- [x] Salvar uma sessão real da etapa 0 como dado de teste, mais uma sintética com travadinhas.

Pronto quando: tudo compila e as interfaces estão congeladas. Mudá-las depois afeta todas as trilhas.

### Etapa 2: trilhas paralelas
Nenhuma depende da outra; todas usam os contratos e os dados de teste da etapa 1. Decisões e pendências em [etapa-2.md](etapa-2.md).

- [x] **2A, captura (`Kiwi.Capture`):** iniciar e encerrar o PresentMon, ler quadros em fluxo, tratar queda do processo.
- [x] **2B, sensores (`Kiwi.Sensors`):** leitura a cada 2 s, funcionamento sem PawnIO, modo seguro.
- [x] **2C, detecção (`Kiwi.Detection`):** as quatro camadas, abertura e fechamento do jogo, primeiro plano. Testes com listas simuladas, incluindo o falso positivo do DS4Windows.
- [x] **2D, armazenamento (`Kiwi.Storage`):** gravação em lotes, histórico, retenção de 30 dias, recuperação de sessão interrompida.
- [x] **2E, análise (`Kiwi.Core`):** FPS médio, 1% low, travadinhas, tempo abaixo da meta, comparação e regras. Testes com valores calculados à mão.
- [x] **2F, relatório (`Kiwi.Report`):** modelo HTML, redução de pontos, gráficos. Usa um resumo de exemplo, sem esperar a 2E.

### Etapa 3: integração (sequencial)
Decisões e consumo em [etapa-3.md](etapa-3.md).

- [x] Ciclo completo no `Kiwi.App`: detectar, coletar, encerrar, analisar, gerar e notificar.
- [x] Bandeja: estado atual, monitorar o app atual, ignorar jogo, abrir último relatório, sair.
- [x] Configuração por jogo: meta de FPS e ativação de jogos online.

### Etapa 4: validação
Podem ser feitas em qualquer ordem, mas uma de cada vez, porque compartilham o mesmo PC e afetariam as medições.

**Feito**
- [x] **Sessão real de RDR2 com pelo menos 1 hora.** Em 26/12/2026: 1 h 4 min, 59 min em primeiro plano, 450 mil quadros sem falha de captura. O aviso apareceu ao fechar o jogo e o relatório abriu.
- [x] **Alt-tab com jogo real:** o tempo fora do jogo ficou de fora das estatísticas na mesma sessão.
- [x] **Jogo minimizado:** conferido com uma janela de teste.
- [x] **Encerramento forçado do Kiwi:** conferido com uma janela de teste. A sessão foi recuperada, com perda de cerca de 2 s.
- [x] **Execução com PawnIO:** a temperatura do processador apareceu no relatório do RDR2.
- [x] **README** com instalação, uso e capturas do relatório.
- [x] **Versão 0.9.0** em `.zip`, testada com uma janela de FPS conhecido: 100,0 medidos, 100 esperados.

**Falta**
- [ ] **Consumo com jogo real em sessão longa, somando o PresentMon.** Medido só em parte: o `Kiwi.exe` teve pico de cerca de 40 MB de memória reservada (bytes privados, medida mais rigorosa que a do limite) e menos de 0,1% de CPU. O PresentMon não foi medido nessa sessão; nos testes, usou cerca de 5 MB.
- [ ] **Sessão curta no app real.** O descarte abaixo de 5 minutos só passou nos testes automatizados.
- [ ] **App completo sem PawnIO.** Só os protótipos e os testes rodaram sem ele.
- [ ] **FPS e sensores comparados com o AMD Adrenalin** (pendente desde a etapa 0).
- [ ] **Jogo online em modo seguro,** inclusive com um jogo comum aberto junto.
- [ ] **Avisos pela central de notificações.**
- [ ] **Telas com escala diferente de 100%** e modo de alto contraste.
- [ ] **Calibrar os limiares** da seção 4 com mais sessões reais.

**Proposta, a decidir**
- Comparação entre sessões de durações muito diferentes: o relatório de 1 hora disse que o FPS "piorou" em relação a uma sessão de 7 minutos, o que não indica um problema.

## 4. Regras iniciais de diagnóstico
Limiares são ponto de partida, a calibrar com sessões reais.

| Situação | Sinal | Sugestão |
|---|---|---|
| Limite na GPU | GPU acima de 95% e FPS abaixo da meta | Reduzir sombras ou resolução, usar FSR |
| Possível limite na CPU | GPU abaixo de 80% e FPS abaixo da meta, sem limitador de FPS | Reduzir densidade de NPCs, distância de visão |
| Aquecimento | Clock cai enquanto a temperatura sobe | Verificar ventilação e limpeza |
| Travadinhas | 1% low muito abaixo da média | Limitar o FPS, fechar programas em segundo plano |
| Folga | FPS bem acima da meta e GPU com sobra | Aumentar a qualidade gráfica |

O uso total da CPU engana: um jogo pode estar limitado por um único núcleo com a CPU em 30%. Por isso a regra olha para a GPU.

## 5. Riscos em aberto
- O app completo ficou em até 24,5 MB com uma janela de teste. Com o RDR2 por 1 hora, falta a medição que soma o PresentMon (etapa 4).
- A 9060 XT é lida pelo LibreHardwareMonitor, mas os valores ainda não foram comparados com os do Adrenalin.
- O PresentMon já ficou até 29 s sem entregar quadros em testes com uma janela simples, por causa desconhecida. Não se repetiu nas sessões do RDR2, inclusive na de 1 hora.
- Não encontramos posição oficial da Blizzard sobre ferramentas assim no Overwatch. Há relato de que o FACEIT bloqueia o PawnIO.
