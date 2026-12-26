---
name: kiwi-design
description: Desenha ou altera telas do Kiwi no Penpot reutilizando o sistema de design do projeto (página "Sistema": tokens de cor, tipografia, espaços, raios e componentes). Use sempre que o pedido envolver design, tela, layout, protótipo, componente, cor ou fonte do Kiwi, inclusive ao planejar a interface de uma feature nova.
---

# Design do Kiwi

O design mora no Penpot, no arquivo **kiwi**. A página **Sistema** é a fonte da verdade; a página **Telas** guarda as telas aprovadas. Toda tela nova parte do Sistema: procure lá antes de desenhar qualquer coisa. Desenhar não inclui escrever código do produto, a menos que o usuário peça.

## 1. Conectar

1. Carregue as ferramentas `mcp__penpot__*` e leia `high_level_overview` uma vez por sessão.
2. Confira que `penpot.currentFile.name` é `kiwi`. Se nenhuma sessão estiver conectada, peça ao usuário para abrir o arquivo no navegador, conectar o MCP e deixar a aba visível. Não use o Paper: foi abandonado.

## 2. Consultar o Sistema

Leia `docs/design.md` para saber o que está no escopo. Depois faça o inventário ao vivo, porque o Sistema pode ter mudado desde que esta skill foi escrita:

```js
const lib = penpot.library.local;
return {
  componentes: lib.components.map(c => [c.name, c.isVariant() ? c.variants.variantComponents().map(v => v.variantProps) : null]),
  tipografias: lib.typographies.map(t => `${t.path} / ${t.name}`),
  tokens: lib.tokens.sets.find(s => s.name === 'kiwi').tokens.map(t => `${t.name} = ${t.value}`),
};
```

Exporte com `export_shape` a tela aprovada mais parecida e os componentes que pretende usar. As regras de uso estão no board "Medidas e regras".

## 3. Escolher as peças

Siga esta ordem e pare na primeira que resolver:

1. Um componente existente, na variante certa.
2. Uma composição de componentes existentes.
3. Uma variante nova de um componente existente.
4. Um componente novo, feito só com tokens e tipografias do Sistema.

Nos casos 3 e 4, crie a peça na página Sistema, use-a na tela por instância e conte ao usuário o que foi acrescentado e por quê. Cor, fonte ou medida nova só com a aprovação do usuário.

| Para | Componente |
|---|---|
| Ação | Botão, Item de menu |
| Ligar, desligar, ajustar | Chave, Campo de FPS |
| Navegar numa janela | Aba, Janela, barra de título |
| Listar jogos | Linha de jogo |
| Confirmar | Diálogo |
| Bandeja e notificações | Menu da bandeja, Ícone da bandeja, Aviso do sistema |
| Relatório | Número, Sugestão, Legenda de série, Gráfico de linha, Fatia da sessão |
| Marca | Símbolo do Kiwi |

## 4. Montar

Só dá para alterar a página ativa. Cole estas funções na chamada que monta a tela:

```js
await penpot.openPage(penpotUtils.getPageByName('Telas'));
const lib = penpot.library.local;
// Instância de um componente. textos = { 'nome da camada de texto': 'novo texto' }
const usar = (nome, variante = {}, textos = {}) => {
  const c = lib.components.find(c => c.name === nome);
  if (!c) throw new Error(`Componente ausente: ${nome}`);
  const alvo = c.isVariant()
    ? c.variants.variantComponents().find(v => Object.entries(variante).every(([k, x]) => v.variantProps[k] === x))
    : c;
  if (!alvo) throw new Error(`Variante ausente em ${nome}: ${JSON.stringify(variante)}`);
  const i = alvo.instance();
  for (const [camada, texto] of Object.entries(textos)) {
    const t = penpotUtils.findShape(s => s.type === 'text' && s.name === camada, i);
    if (!t) throw new Error(`Camada ausente em ${nome}: ${camada}`);
    t.characters = texto;
  }
  return i;
};
const pintar = (forma, token, prop = 'fill') => forma.applyToken(penpotUtils.findTokenByName(token), [prop]);
const estilo = (texto, path, nome) => lib.typographies.find(t => t.path === path && t.name === nome).applyToText(texto);
// Exemplo: usar('Botão', { Tipo: 'Principal', Estado: 'Normal' }, { 'Rótulo': 'Salvar' })
```

- Ligue cores, espaços e raios a tokens (`claro.*`, `escuro.*`, `espaco.*`, `raio.*`) e textos a tipografias. Nada de hex solto.
- Tokens com transparência: aplique o token e reduza `opacity` da forma. `fillOpacity` desfaz o vínculo.
- Não solte (`detach`) instâncias. Se o texto se repete no componente, como os itens do Menu da bandeja, localize a camada pela ordem.
- Gráfico e Fatia têm curvas de exemplo fixas. Em outra sessão de exemplo, redesenhe as curvas para baterem com os números do texto.
- Posicione a tela nova num espaço vazio da página, perto do grupo a que pertence, sem mexer nas aprovadas. Nome: "Grupo, estado", como "Configurações, geral".
- Divida o trabalho em chamadas pequenas. Várias telas de uma vez fazem a chamada expirar. Se isso acontecer, leia a página antes de repetir, para não duplicar boards.

## 5. Decisões que valem em toda tela

- **Superfícies:** relatório em Inter Tight, com temas claro e escuro. Bandeja, avisos e janelas seguem as convenções do Windows 11, em Open Sans no Penpot e Segoe UI no programa.
- **Cor:** `kiwi` é ação ou FPS, nunca "bom". `gpu` é placa de vídeo e `cpu` é processador. `alert` vem sempre com texto ou ícone.
- **Hierarquia:** primeiro o que aconteceu, depois o que fazer, por fim os dados. No máximo um botão principal por tela.
- **Estilo:** calmo e direto. Sem sombra, vidro, gradiente ou cartão dentro de cartão.
- **Itens que não se aplicam** ficam desabilitados e visíveis.
- **Texto:** português do Brasil, maiúscula só na primeira palavra, botões com verbo. "Travadinhas", "placa de vídeo" e "processador" são os termos do produto.
- **Dados de exemplo** precisam ser coerentes entre texto, números e gráficos.

Para dúvidas de princípio que o Sistema não responde, use a skill `apple-design`, se estiver instalada. Se ela e o Sistema divergirem, vale o Sistema.

## 6. Conferir e entregar

Exporte cada tela e olhe a imagem: cortes, alinhamento, espaçamento, contraste e textos longos. Confira também que as peças repetidas são instâncias (`isComponentCopyInstance()`). Corrija antes de entregar.

No resumo ao usuário, diga quais telas foram criadas, o que entrou de novo no Sistema e quais decisões dependem dele.
