# Etapa 2: decisões e pendências

**Situação:** as seis trilhas foram concluídas em 25/12/2026. Juntas, passam em 264 testes. **Nenhuma foi testada ainda com um jogo aberto:** isso depende da integração (etapa 3) e da validação (etapa 4).

## Captura (2A)
- **Linhas fora de ordem:** o PresentMon escreve algumas linhas com até 222 ms de atraso, o que cria quadros longos que nunca existiram. A captura espera 1 s, ordena e mede entre horários consecutivos.
- **Troca de swap chain:** a captura segue o jogo quando ele recria a superfície.
- **Queda do PresentMon:** até 3 reinícios. O quadro seguinte é marcado como `AfterGap` e fica fora das contas.
- **Sem solução:** períodos de vários segundos sem quadros, de causa desconhecida, não se distinguem de um congelamento real.

## Sensores (2B)
- **Modo seguro:** o suporte ao processador nunca é ligado. Mesmo assim, a biblioteca lê os dados da BIOS (SMBIOS) e cria mutexes globais ao abrir. Não prometer mais do que "não consulta o processador".
- **Sem PawnIO:** o clock do processador vem dos contadores do Windows; a temperatura do processador fica indisponível.
- **Memória:** só com os sensores, o programa de teste estabiliza em 15,5 MB privados. Os protótipos da etapa 0 mediam menos, por motivo não descoberto.
- **Distribuição:** publicar com `-r win-x64`, ou vão junto cerca de 9 MB de arquivos de outros sistemas.

## Detecção (2C)
- **Ordem:** escolha do usuário, lista de jogos do Windows, pastas das lojas e "monitorar o app atual".
- Na lista do Windows e nas pastas das lojas, o programa também precisa ter janela visível e não estar na lista de programas que nunca são jogos.
- **Jogos online** começam desligados. O GTA V está na lista porque o modo história e o online usam o mesmo executável. O RDR2 está na mesma situação e ficou de fora de propósito.
- As escolhas são guardadas pelo caminho do executável. O Roblox muda de pasta a cada atualização e perde a escolha.

## Armazenamento (2D)
- SQLite em modo WAL, com os quadros em blocos sem perda: cerca de 10 MB para 3 horas a 144 FPS.
- O fim forçado do processo não perde o que já foi gravado. Queda de energia pode perder os últimos momentos (não testado).
- Um arquivo ilegível é renomeado, nunca apagado, e um novo toma o lugar dele. Dano só no meio do arquivo não é percebido ao abrir.

## Análise (2E)
- **Travadinha:** quadro que leva pelo menos o dobro da mediana dos quadros recentes e 8 ms a mais que ela. Quadros lentos a menos de 500 ms um do outro contam como uma só.
- **Regra de travadinhas:** ignora os 3 primeiros minutos, por causa das telas de carregamento.
- **Pior trecho:** o período contínuo, de pelo menos 2 minutos, que mais ficou abaixo da meta. Também ignora os 3 primeiros minutos.
- Os limiares ficam em `Thresholds.cs`. Os de aquecimento e de limite no processador ainda não foram conferidos com sessões reais.

## Relatório (2F)
- Um arquivo HTML de cerca de 200 KB, sem acesso à rede, fiel às telas do Penpot.
- **Diferenças do design:** a faixa do FPS desce até o quadro mais lento de cada momento; travadinhas próximas dividem uma semente; há frases próprias para sessão sem sugestão.
- Só foi conferido no Edge.

## Para a etapa 3
- Consumir os quadros sem travar e não iniciar `WatchAsync` na thread da interface. `Open` dos sensores leva até 0,7 s.
- Gravar o relatório antes de `SaveSummary`: sem resumo, a sessão continua pendente e pode ser refeita.
- Apagar as sessões pendentes em que `Load` devolve `null` e descartar as que têm menos de 5 minutos.
- Avisar o usuário quando `SetAsidePath` indicar que o histórico foi separado.
- Ler uma sessão de 3 horas leva o processo a 57 MB depois que o jogo fecha. Liberar os dados logo após o relatório.
- Medir de novo o limite de 50 MB com o app completo.
