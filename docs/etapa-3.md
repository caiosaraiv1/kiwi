# Etapa 3: o app montado

**Situação:** concluída em 25/12/2026. O ciclo completo funciona com uma janela de teste. Em 26/12/2026, já como administrador, mediu também uma sessão de 1 hora do RDR2. O andamento da validação está na etapa 4 do [design.md](design.md).

## Como se encaixa
- `Program.cs` monta as peças e garante uma única instância. Abrir o Kiwi de novo mostra as configurações do que já está rodando.
- `Monitoring/` é o ciclo da sessão; `Ui/` é a bandeja, os avisos e a janela de configurações. Os dois só se falam pelo `IMonitor`.
- A bandeja usa a API do Windows diretamente. O WinForms só é carregado ao abrir as configurações.

## Consumo
Medido com o `Kiwi.exe` completo, sem administrador, em uma sessão de 5 min 25 s com uma janela de teste a 100 FPS. Memória privada, somando o PresentMon:

| Situação | Memória |
|---|---|
| Aguardando um jogo | 7 MB |
| Medindo | 20 a 22 MB |
| Medindo, com as configurações abertas | 23 MB, pico de 24,5 MB |
| Depois do relatório | 18 MB, com as configurações abertas |

O uso de processador na sessão ficou em cerca de 0,1% do total. Os limites são 50 MB e 1%.

## Decisões
- **Uma sessão por vez.** Com dois jogos abertos, o primeiro é medido; o segundo começa quando ele fecha.
- **Recuperação antes da detecção:** ler uma sessão longa usa até 57 MB, e isso não pode somar com um jogo em medição.
- **Sessão interrompida:** o aviso diz "A medição foi interrompida", e não "O computador desligou", porque o Kiwi não sabe qual foi a causa.
- **Sessão que quebra o relatório:** é tentada 3 vezes e depois ignorada, sem apagar nada. Erros ficam em `%LOCALAPPDATA%\Kiwi\kiwi.log`.
- **Falha no meio da medição:** o que foi medido é guardado, e o relatório sai quando o jogo fecha.
- **Ignorar um jogo durante a medição** gera o relatório do que já foi medido.
- **"Voltar a medir"** inclui o jogo na lista manual. Voltar à detecção automática poderia não encontrar um app adicionado à mão.
- **Administrador:** o Kiwi abre relatórios e links pelo Explorer, para o navegador não rodar como administrador.

## Diferenças do design
- Os avisos não têm o botão "Abrir relatório": clicar no aviso abre o relatório. O botão exigiria um componente do Windows pesado demais para o limite de memória.
- "Você escolheu este app" aparece só no primeiro minuto. Depois, o menu mostra o tempo de jogo.
- Os textos de falha e o estado "Disponível" da temperatura não existiam no design.

## Para testes
A variável de ambiente `KIWI_DATA` troca a pasta de dados, para não misturar testes com o histórico real.

## O que a etapa 4 precisa conferir
- Sessão longa com jogo real, com o Kiwi como administrador.
- Aparência e clique dos avisos, inclusive pela central de notificações.
- Jogo online ativado em modo seguro. Se um jogo comum e um online estiverem abertos juntos, o comum é medido no modo normal, que consulta o processador.
- Telas com escala diferente de 100% e modo de alto contraste.
