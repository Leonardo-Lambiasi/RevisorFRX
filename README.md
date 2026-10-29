# RevisorFRX
  
Desenvolvido por **Leonardo Lambiasi**

Ferramenta desktop para análise estática de relatórios **FastReport** (`.frx`).  
Detecta referências quebradas, problemas de layout e código problemático — sem abrir o FastReport Designer.

---

## O que faz

Ao abrir um arquivo `.frx`, o RevisorFRX aplica um conjunto de regras estáticas e exibe os resultados em uma tabela, classificados por severidade. Erros impedem o relatório de funcionar corretamente; avisos indicam comportamento inesperado em runtime.

Todas as regras podem ser ativadas/desativadas individualmente pelo botão **⚙** na tela principal.

---

## Regras implementadas

### 🔴 Erros — impedem o relatório de funcionar corretamente

| Código   | O que verifica |
|----------|----------------|
| `Ref-2`  | Atributo `DataSource` referencia um DataSource não declarado no relatório |
| `Ref-1`  | Atributo `MasterComponent` aponta para um componente inexistente no relatório |
| `Code-2` | Cast direto em `Row[]` sem verificação de nulo (qualquer value type) ou `.Value` sem `HasValue` |
| `Code-3` | Métodos utilitários obrigatórios do template padrão ausentes no `<ScriptText>` |
| `Comp-1` | **Não compila no FastReport**: script e expressões são compilados pelo compilador do próprio FastReport, como o sistema faz antes de gerar — pega o que a análise estática não vê (componente apagado ainda citado no script, expressão com sintaxe inválida...). Requer o módulo Preview; ver [Compilação real](#compilação-real-comp-1) |

### 🟡 Avisos — comportamento inesperado em runtime

| Código     | O que verifica |
|------------|----------------|
| `Format-1` | Campo `Decimal` sem `Format="Currency"` ou campo `DateTime` sem `Format="Date"` |
| `Format-6` | TextObject contém tags HTML (`<b>`, `<i>`, etc.) mas `TextRenderType` não é `HtmlTags` |
| `Format-7` | Barcode com `Barcode.CalcCheckSum` diferente de `false` — checksum habilitado pode gerar códigos inválidos |
| `Expr-1`   | Expressão `[Dados.Entidade.Campo]` referencia campo ausente no schema do Dictionary |
| `Expr-2`   | Expressão `[Dados.Entidade.Campo]` referencia campo com `DataType="null"` (objeto não escalar) |
| `Ref-12`   | TextObject com `CanGrow="true"` dentro de DataBand sem `CanGrow="true"` — texto pode sobrepor |
| `Code-4`  | CNPJ pode conter letras — detecta validações/máscaras que assumem apenas dígitos |
| `Ref-10`  | Colchetes `[` `]` desbalanceados no `Text` — expressão não resolve corretamente |
| `Fix-1` | Valor fixo no layout que deveria vir do schema: CNPJ, CPF, CEP, telefone, data literal, valor R$, ordinal de cartório (ex: "4º Tabelionato"), agência bancária ou imagem embutida em base64. **Desabilitada por padrão** — ative em ⚙ quando necessário. |
---

## Interface

```
┌──────────────────────────────────────────────────────────────────┐
│  RevisorFRX                             [📄][👁][🗜][🔍][⚙][?]   │
│  Análise estática de relatórios FastReport (.frx)                │
│                                                                  │
│  [Selecionar arquivo .frx]  NomeDoArquivo.frx                    │
│  [Selecionar pasta]  [Analisar]  [✕ Cancelar]                    │
│  ──────────────────────────────────────────────────────────────  │
│  📁 C:\Relatorios\  (15 arquivos .frx)                           │
│  ● Boleto.frx                                                    │
│  ● Certidão.frx                                                  │
│  ● Intimação.frx  ...                                            │
│  ──────────────────────────────────────────────────────────────  │
│  [████████████░░░░]  Analisando arquivo 3 de 15 — Boleto.frx     │
│  ──────────────────────────────────────────────────────────────  │
│  [ 3 Erros ] [ 2 Avisos ]                                       │
│                                                                  │
│  Regra  │ Severidade │ Arquivo │ Componente │ Mensagem │ Detalhe  │
│  ───────┼────────────┼─────────┼────────────┼──────────┼───────  │
│  Ref-10 │ Warning    │ rel.frx │ Text364    │ Colch... │ ...     │
│  Ref-1  │ Error      │ rel.frx │ SubReport1 │ Master.. │ ...     │
│                                                                  │
│  [Exportar CSV] [🔧 Corrigir automaticamente (N)] [🖍 Ver achados no layout] │
└──────────────────────────────────────────────────────────────────┘
```

- `[📄]` gera o **PDF do layout** e abre direto no leitor de PDF — menu com duas opções: **com os nomes dos campos** (`[Dados.X]`) ou **com dados de exemplo** (habilitado apenas no modo arquivo único)
- `[👁]` abre o **Preview do layout** no FastReport real (habilitado apenas no modo arquivo único — ver abaixo)
- `[🗜]` abre o **Otimizar Dictionary**: gera uma cópia leve do `.frx` (habilitado apenas no modo arquivo único)
- `[🔍]` abre o Explorador de Schema (habilitado apenas no modo arquivo único)
- `[⚙]` abre configuração de regras
- `[?]` abre a ajuda interativa com tutorial, passo a passo e glossário
- `[✕ Cancelar]` interrompe análise em andamento (visível apenas durante análise)
- Ao selecionar pasta: lista os `.frx` encontrados antes de analisar
- ProgressBar com nome do arquivo atual durante análise de pasta
- Resultados aparecem incrementalmente por arquivo (não só ao final)
- `[🔧 Corrigir automaticamente (N)]` — aparece quando há achados de Format-1/6/7; ver [Correção automática](#correção-automática-)
- `[🖍 Ver achados no layout]` — PDF do layout com cada componente apontado contornado na cor da severidade e o código da regra
- **Clique direito num achado**: corrigir só ele, ver só ele no layout, ou **abrir no Designer do FastReport com o componente já selecionado**

### Explorador de Schema

```
┌────────────────────────────────────────────────────────────────────────┐
│  Explorador de Schema — NomeArquivo.frx                                │
│                                                                        │
│  🔍 [______________][✕]  Tipo: [▼ todos ]  Entidade: [▼ todas ]       │
│  Status: [▼ Disponível ]  □ Apenas ⚠ null    □ Apenas campos usados   │
│  ⚠ Schema grande (26.445 campos). Use os filtros acima.               │
│  [⚙ Avançado ▼]                                                        │
│  ┌─ Filtros avançados ──────────────────────────────────────────────┐  │
│  │  Profundidade máxima: [5 ▲▼]                                     │  │
│  │  Segmentos excluídos: [ValidationResult]                         │  │
│  │                            [Reaplicar]  [Restaurar padrões]      │  │
│  └──────────────────────────────────────────────────────────────────┘  │
│  ──────────────────────────────────────────────────────────────────    │
│  Entidade │ Campo │ Tipo │ Caminho completo │ Usado em │ Status        │
│  ─────────────────────────────────────────────────────────────────     │
│  18 campo(s) exibido(s) de 3.754 extraídos (26.445 no schema completo)│
│                         [📥 Exportar CSV] [📋 Copiar caminho] [Fechar] │
└────────────────────────────────────────────────────────────────────────┘
     (janela redimensionável — arraste a borda ou maximize)
```

- **Foco automático no campo de busca** ao abrir a tela — a busca é a ação mais comum, então o usuário já pode digitar sem clicar em nada primeiro
- Pesquisa em tempo real por entidade, campo ou caminho completo (debounce 150ms), com botão `[✕]` para limpar a busca e devolver o foco ao campo
- Filtro por tipo, entidade e status (`Em uso` / `Disponível`)
- **Status `⚪ Disponível`**: campo mapeado no código mas não usado no layout — acione o time de projetos se precisar
- **Status `✅ Em uso`**: campo já referenciado em algum TextObject do relatório
- **Busca sem resultado + filtro Status ativo**: em vez de uma mensagem genérica, a tela avisa explicitamente que o campo pode existir mas estar oculto pelo filtro Status atual, e sugere trocar para `(todos)` — evita a falsa impressão de que o campo não existe
- Coluna "Usado em": nome do componente (1 uso), "N componentes" (2+) com tooltip da lista completa, ou "—"
- Duplo-clique, Enter ou `[📋 Copiar caminho]` copia `[Dados.Entidade.Campo]` para o clipboard
- `[📥 Exportar CSV]` exporta os campos **atualmente filtrados** (UTF-8 BOM, separador `;`)
- **Filtro padrão**: profundidade máxima 5, exclui segmento `ValidationResult` — reduz ~82% dos campos sem perder campos de negócio (validado com arquivos reais de até 26.445 campos)
- Painel `[⚙ Avançado]`: ajuste de profundidade e segmentos excluídos; "Reaplicar" reextrai sem bloquear a UI; os demais filtros de busca ficam travados durante a reextração para não misturar resultado antigo com o novo schema
- Banner de aviso automático para schemas com mais de 5.000 campos
- Filtro Status abre em `Disponível` por padrão — evita congelar a UI na abertura de schemas grandes
- Contador no rodapé exibe `N em uso • M null (obj)` quando nenhum filtro de status está ativo
- **Janela redimensionável** (arrastar borda ou maximizar) — o grid cresce junto para aproveitar telas grandes; tamanho mínimo igual ao tamanho inicial (920×580)

### Otimizar Dictionary ([🗜])

Modelos `.frx` chegam a **dezenas de MB** porque o sistema registra os business objects com `RegisterData(..., maxNestingLevel)` e o FastReport salva a árvore inteira no `<Dictionary>` — 5.000 a 26.000 colunas, quando o layout usa algumas dezenas. O `[🗜]` gera uma **cópia** sem esse excesso.

```
┌─ Otimizar Dictionary ──────────────────────────────────────────────┐
│  Boleto de Pagamento (12).frx                                      │
│                                                                    │
│  Profundidade máxima: [ 5 ▲▼]   0 = manter só os campos usados    │
│  ☑ Remover ramos ValidationResult (infraestrutura)                 │
│                                                                    │
│  ┌ Prévia ──────────────────────────────────────────────────────┐  │
│  │ Tamanho: 592 KB → 370 KB  (−38%)                             │  │
│  │ Colunas no Dictionary: 5.833 → 3.807                         │  │
│  │ Fontes de dados aninhadas: 383 → ...                         │  │
│  └──────────────────────────────────────────────────────────────┘  │
│  [Restaurar padrão]                 [💾 Salvar cópia...] [Cancelar] │
└────────────────────────────────────────────────────────────────────┘
```

- **Campos usados pelo relatório nunca são removidos**, em qualquer profundidade — layout, expressões, `DataColumn`, filtros, destaques, Totals, Parameters e script (`GetColumnValue("Dados.X.Y")`)
- **Profundidade configurável** (padrão 5, mesma regra do Explorador de Schema): campos dentro do limite continuam disponíveis no designer; `0` mantém só os usados
- **Prévia ao vivo** do tamanho ao mudar as opções
- **O original nunca é alterado** — a cópia sai como `Nome.otimizado.frx` e não pode ser salva por cima do original
- **Só remove**: os trechos são recortados do texto original; o resto do arquivo fica idêntico byte a byte (BOM e CRLF preservados)
- **Duas conferências antes de salvar**: (1) a cópia é relida e precisa conter exatamente os caminhos esperados; (2) Ref-2, Expr-1, Expr-2 e Format-1 rodam no original e na cópia — qualquer achado novo cancela a gravação
- Avisa quando o script acessa dados de forma dinâmica (`GetColumnValue(variavel)`), que a análise estática não consegue garantir

Resultado em 147 modelos reais (533 MB): **82 MB com profundidade 5** (−85%) e **26 MB com profundidade 0** (−95%), sem nenhuma regressão. O maior caso, de 24,6 MB, cai para 518 KB (prof. 5) ou 164 KB (prof. 0).

> **Na execução pelo sistema, a cópia otimizada volta ao catálogo completo em memória**: no `RegisterData`, o FastReport recria toda coluna que falta a partir das propriedades dos objetos do sistema (`BusinessObjectConverter.UpdateExistingObjects` — confirmado descompilando a `FastReport.dll` 2022.2.9). E no FastReport real (via Mono) a cópia otimizada gera **exatamente a mesma imagem** que o original, com os nomes dos campos e com dados de exemplo.

> **Guarde o original.** O designer avulso não consegue recriar campos cortados (não tem as classes do sistema). Para usar um campo que não ficou na cópia, busque-o no original pelo `[🔍]`. Abrir o modelo no designer **pelo sistema** e salvar faz o Dictionary crescer de novo — a causa de fundo é o `maxNestingLevel` do `RegisterData` no sistema.

### Preview do layout ([👁])

Abre o relatório no **FastReport real** para ver o layout como ele sai, e exportar PDF — sem precisar do sistema nem dos dados.

- **Modo layout**: os campos aparecem como `[Dados.Entidade.Campo]` em vez dos valores; cada banda de dados imprime uma vez
- Eventos, expressões condicionais, destaques, totais e o script do relatório são desligados **em memória** (o `.frx` no disco não é tocado) — todos dependem de dados que só o sistema fornece
- Objetos que só funcionam com dados (matrizes, gráficos) saem do preview e são listados no log, em vez de impedir o preview inteiro
- `[Exportar PDF...]` gera o PDF do layout; `F5` recarrega; **"Recarregar ao salvar"** atualiza o preview sozinho quando o `.frx` é salvo no designer
- O log na parte de baixo mostra tempo de geração, páginas e qualquer erro com detalhes

**`[📄]` — PDF direto:** gera o PDF sem abrir a janela do preview e abre no leitor de PDF padrão, **com os nomes dos campos** ou **com dados de exemplo** (menu ao clicar). O arquivo vai para `%TEMP%\RevisorFRX\Nome.<layout|exemplo>.<data-hora>.pdf` (nome com horário porque o PDF anterior pode estar aberto no leitor; arquivos com mais de 1 dia são apagados sozinhos). Se algum objeto ficou de fora (matriz, gráfico), um aviso lista quais. Em caso de erro, a mensagem aparece na tela — para o log completo, use o `[👁]`.

**Dados de exemplo** (`[📄]` → 🧪, ou a caixa **"Dados de exemplo"** na janela do preview): em vez de `[Dados.Devedor.Nome]`, aparece "Maria Aparecida da Silva", "R$ 1.234,56", "28/10/2026"...

- As classes do sistema são **recriadas a partir do Dictionary** (coluna → propriedade, coluna com filhos → classe, fonte aninhada → lista com 1 item), compiladas em memória, preenchidas e entregues ao FastReport com `RegisterData` — o mesmo caminho do sistema. Só os campos que o relatório usa são gerados (modelo de 24 MB: ~5 s)
- Valores pelo nome e tipo do campo: CPF, CNPJ, CEP, telefone, e-mail, endereço, cidade/UF, linha digitável, código de barras, datas, valores…
- **Formatos aplicados** (o Format-1 aparece na prática: data sem formato mostra a hora), **bandas repetindo**, **textos que crescem**, totais e contagens
- Expressões com **funções padrão do FastReport** (`FormatDateTime`, `PadLeft`, `IIf`, somas…) e métodos .NET são calculadas; as que dependem de métodos do script do relatório continuam cruas
- **Recuo automático em 3 níveis**: se algo não fecha com os valores fictícios (ex.: `Substring` além do tamanho, campo que não existe no Dictionary), refaz só com os campos simples; se ainda falhar, gera com os nomes dos campos e diz o motivo

**Designer** (clique direito num achado → *Abrir no Designer*, ou `Designer (F6)` na janela do preview): abre o `.frx` real no Designer do FastReport, com o componente do achado já selecionado. Ao salvar, o preview recarrega sozinho.

O preview é um executável à parte (`RevisorFRX.Preview.exe`, .NET Framework 4.8): a `FastReport.dll` 2022 é .NET Framework 4.0 e não carrega no RevisorFRX (.NET 8). Para quem usa, continua sendo um programa só — os dois botões chamam o `Preview.exe` por baixo.

**Onde o `Preview.exe` é procurado:**
1. O caminho configurado em `[⚙]` → **Preview** (botão `...` para procurar), se preenchido — útil quando o preview e as DLLs ficam numa pasta compartilhada
2. Senão, automático: subpasta `Preview\` ao lado do `RevisorFRX.exe` (é como o `publicar.sh` monta o pacote), depois a própria pasta do `RevisorFRX.exe`

O caminho fica salvo em `%APPDATA%\RevisorFRX\settings.json` — na pasta do usuário, porque a pasta do RevisorFRX pode ser só de leitura. Ver [Como publicar](#como-publicar-exe-autocontido-para-windows).

### Compilação real (Comp-1)

Roda junto com a análise (arquivo único e pasta), se o módulo Preview existir. O FastReport compila o script e todas as expressões; cada erro vira um achado com o componente ou a linha do script.

- **Componente certo**: o FastReport descobre o componente pela linha do erro no código gerado, e conforme o compilador isso cai no vizinho. O RevisorFRX **confirma** desligando as expressões por busca binária e recompilando — "compila limpo?" — e também **revela todos os componentes com erro de uma vez** (erro de sintaxe é em cascata: o compilador para no primeiro)
- **Avisos do compilador não viram erro** (ex.: `CS0472` comparar `long` com `null`, `CS0219` variável não usada), porque no sistema o modelo compila
- **Sem achados repetidos**: o mesmo erro em várias expressões do mesmo componente aparece uma vez só
- **Limite de 2 minutos** por arquivo; se passar, a compilação (inclusive o `csc.exe` que o FastReport chama) é encerrada e vira um aviso
- **DLLs do sistema**: scripts que usam tipos do sistema só compilam com elas. Sem configurar, esses casos viram **um aviso** ("compilação completa exige as DLLs do sistema"), não erros falsos. Configure em `[⚙]` → **DLLs do sistema**
- Validado: 162 modelos; erros plantados de propósito (script, expressão, 2 e 3 componentes ao mesmo tempo) apontados no componente exato; modelos reais em produção compilam limpos; achou erros verdadeiros em arquivos de teste que nenhuma regra estática pegava (script citando componentes apagados; expressão `[Dados. Protesto .Data]` com espaços)

### Correção automática (🔧)

| Regra | O que grava |
|---|---|
| Format-1 (Decimal) | `Format="Currency"` com R$, 2 casas e separadores pt-BR explícitos (não dependem do locale do servidor) |
| Format-1 (DateTime) | `Format="Date" Format.Format="dd/MM/yyyy"` |
| Format-6 | `TextRenderType="HtmlTags"` |
| Format-7 | `Barcode.CalcCheckSum="false"` |

- Muda **só o atributo** daquele componente; o resto do arquivo fica idêntico. Valores escolhidos pelos mais usados nos modelos reais
- Sempre numa **cópia** (`Nome.corrigido.frx`); depois de salvar, oferece abrir e reanalisar a cópia
- Reanalisa a cópia antes de salvar: o achado precisa sumir e **nenhum achado novo** pode aparecer
- Não corrige (avisa e deixa para o designer): componente com vários formatos (`<Formats>`), texto que mistura Decimal e DateTime, nomes de componente duplicados
- Validado em 162 modelos: 25 correções, 0 regressões

### Tela de Ajuda ([?])

A tela de ajuda contém documentação interativa com 4 abas:

- **Visão Geral** — o que o sistema faz, quando usar, o que não faz e tipos de resultado
- **Passo a Passo** — fluxo de uso numerado, colunas do grid, botões e as 12 verificações
- **Busca de Dados** — como usar o Explorador de Schema, status dos campos e filtros avançados explicados sem jargão técnico
- **Glossário** — 15 termos do FastReport explicados em linguagem simples

### Fix-1 — Configuração de detectores

**Desabilitada por padrão.** Ative em ⚙ quando necessário.

Regra detecta valores fixos no layout que deveriam vir do schema:

```
1. Para cada TextObject:
   a. Se Text contém [Dados. → skip (expressão do schema)
   b. Se Text está na whitelist → skip
   c. Aplica detectores habilitados em Fix1Config:
      CNPJ: \d{2}\.\d{3}\.\d{3}\/\d{4}-\d{2}
      CPF:  \b\d{3}\.\d{3}\.\d{3}-\d{2}\b
      CEP:  \bCEP\s*:?\s*\d{5}-\d{3}\b  (exige label CEP)
      Telefone: \(\d{2}\)\s*\d{4,5}-\d{4}
      Data literal: \b\d{2}/\d{2}/\d{4}\b + sem '[' no Text
      Valor R$: R\$\s*\d+ + Text.Length <= 120
      Ordinal cartório: \d+[oºª°]\s+(Tabelionato|Cartório|...)
        palavras configuráveis em hard1-config.json
      Agência: \bAg[eê]ncia\s+\d+\b
2. Para cada PictureObject:
   Se Image preenchido E DataColumn vazio
   E sem AfterDataEvent → Warning (imagem embutida)
```

A regra Fix-1 é configurável via arquivo `hard1-config.json` na mesma pasta do executável. Para editar: abra `⚙`, selecione Fix-1 na lista e clique em `[✏ Fix-1...]`.

O arquivo permite:
- Ligar/desligar cada detector individualmente (`cnpj`, `cpf`, `cep`, `telefone`, `data_literal`, `valor_monetario`, `ordinal_cartorio`, `agencia_bancaria`, `imagem_embutida`)
- Personalizar palavras de serventia para o detector de ordinal (padrão: Tabelionato, Cartório, Ofício, Registro, TPSP...)
- Adicionar textos à whitelist para evitar falsos positivos (padrão: "Certifico e dou fé", "1º Via", "2º Via"...)

**Configuração:** `hard1-config.json` na pasta do executável. Carregado por `Fix1Config.Carregar(path)` — silencioso em qualquer falha (arquivo ausente, JSON inválido), usa defaults.

**Regex de ordinal:** compilado sob demanda e cacheado por instância de `Fix1Rule`. Recompila apenas se `PalavrasServentia` mudar entre chamadas — eficiente em batch.

**Limite conhecido:** texto livre sem padrão estrutural (nomes de tabelião, endereço sem CEP, nome de município) não é detectado — requer lista de termos curados.

---

## Requisitos

| Para usar | Para compilar / publicar |
|-----------|--------------------------|
| Windows 10/11 x64 | .NET SDK 8+ no Windows, Linux ou macOS |
| Sem instalação de .NET necessária | `EnableWindowsTargeting=true` no Linux/macOS |
| **Preview (`[👁]`)**: .NET Framework 4.8 (já vem no Windows 10/11) | **Preview**: DLLs do FastReport .NET **2022.2.9** (licença comercial — não versionadas) |

---

## Como compilar

```bash
git clone <repo>
cd RevisorFRX
dotnet build
```

---

## Como publicar (`.exe` autocontido para Windows)

**Jeito rápido — tudo num zip:** com as DLLs do FastReport em `lib/FastReport/` (fora do git), rode na raiz:

```bash
./publicar.sh                        # ou: ./publicar.sh "/caminho/das/dlls/"
```

Gera `publish/RevisorFRX/` (pasta pronta, com `Preview\`) e `publish/RevisorFRX-AAAA-MM-DD.zip`. É só descompactar no Windows e abrir `RevisorFRX\RevisorFRX.exe`. Sem as DLLs, o pacote sai sem o preview.

Passo a passo manual, se preferir:

```bash
dotnet publish RevisorFRX.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
```

O executável gerado fica em:
```
RevisorFRX.App/bin/Release/net8.0-windows/win-x64/publish/
```

> **Importante:** distribua a pasta `publish/` inteira. O `.exe` precisa das DLLs nativas do WinForms na mesma pasta (`wpfgfx_cor3.dll`, `D3DCompiler_47_cor3.dll`, etc.).

Para gerar um **único `.exe` sem dependências externas** (mais lento para abrir, mas portátil):

```bash
dotnet publish RevisorFRX.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

### Preview (`RevisorFRX.Preview`)

O projeto do preview fica **fora do `RevisorFRX.sln`** (como o TestRunner): ele depende das DLLs comerciais do FastReport, e quem não as tem continua compilando o resto normalmente. Compile apontando para a pasta das DLLs e coloque a saída na subpasta `Preview\` do publish:

```bash
dotnet build RevisorFRX.Preview -c Release \
  -p:FastReportDir="C:\caminho\das\dlls\" \
  -o RevisorFRX.App/bin/Release/net8.0-windows/win-x64/publish/Preview
```

Sem `-p:FastReportDir`, o projeto procura as DLLs em `lib/FastReport/` na raiz do repositório. A pasta precisa ter `FastReport.dll`, `FastReport.Bars.dll`, `FastReport.Compat.dll`, `FastReport.DataVisualization.dll` e `FastReport.Editor.dll` (versão **2022.2.9**, a mesma que gera os modelos). Compila também no Linux, mas só executa no Windows.

Estrutura final para distribuir:

```
publish/
├── RevisorFRX.exe
├── hard1-config.json
├── (DLLs nativas do WinForms)
└── Preview/
    ├── RevisorFRX.Preview.exe
    ├── RevisorFRX.Preview.exe.config
    └── FastReport*.dll
```

> As DLLs do FastReport são **comerciais**: o `.gitignore` já exclui `*.dll` e `lib/`. Distribua o pacote com o preview só dentro da empresa licenciada.

---

## Estrutura do projeto

```
RevisorFRX/
├── RevisorFRX.sln
├── .gitignore
├── README.md
├── DOCUMENTACAO.md               # Como funciona internamente
├── hard1-config.json            # Configuração da Fix-1 (copiado para pasta do executável no publish)
├── RevisorFRX.Core/              # Lógica pura, sem dependência de UI
│   ├── Models/
│   │   ├── RuleResult.cs         # Modelo de resultado (Severity, RuleCode, Message…)
│   │   ├── RuleDefinition.cs     # Metadados de cada regra (código, descrição, severidade)
│   │   ├── RuleConfig.cs         # Estado on/off por regra
│   │   ├── SchemaField.cs        # Campo do Dictionary com tipo, caminho e uso no relatório
│   │   └── DictionaryOptimizationResult.cs  # Resultado da otimização (tamanhos, contagens, regressões)
│   ├── RuleRegistry.cs           # Catálogo central com todas as regras do sistema
│   ├── Rules/
│   │   ├── SchemaBuilder.cs      # Helper compartilhado: constrói mapa de campos do Dictionary
│   │   ├── Ref1Rule.cs           # MasterComponent inválido
│   │   ├── Ref2Rule.cs           # DataSource não declarado
│   │   ├── Code2Rule.cs          # Cast direto em Row[] + .Value sem HasValue (Roslyn semântico)
│   │   ├── Code3Rule.cs          # Métodos obrigatórios ausentes (Roslyn)
│   │   ├── Expr1Rule.cs          # Campo ausente no schema
│   │   ├── Expr2Rule.cs          # Campo não escalar em expressão
│   │   ├── Ref10Rule.cs          # Colchetes desbalanceados
│   │   ├── Format1Rule.cs        # Formatação Decimal/DateTime ausente
│   │   ├── Format6Rule.cs        # Tags HTML sem HtmlTags ativado
│   │   ├── Format7Rule.cs        # Barcode sem Checksum=false
│   │   ├── Code4Rule.cs          # CNPJ alfanumérico (jul/2026)
│   │   ├── Ref12Rule.cs          # CanGrow inconsistente banda vs TextObject
│   │   ├── Fix1Rule.cs           # Detecta valores hardcoded no layout
│   │   └── Fix1Config.cs         # Configuração carregada de hard1-config.json
│   └── Services/
│       ├── FrxAnalyzer.cs        # Orquestra as regras e ordena por severidade
│       ├── SchemaExtractor.cs    # Extrai campos do Dictionary como List<SchemaField>
│       ├── SchemaExtractorOptions.cs   # Configuração de filtro do SchemaExtractor
│       ├── DictionaryOptimizer.cs      # Remove do Dictionary os campos não usados (cópia leve)
│       ├── FrxAutoFixer.cs             # Correção automática de Format-1/6/7 (atributos da tag)
│       ├── FrxTagScanner.cs            # Localiza tags no texto original — base das edições cirúrgicas
│       └── FastReportCompilerOutput.cs # Interpreta a saída do compilador do FastReport (Comp-1)
├── RevisorFRX.App/               # WinForms — apenas UI
│   ├── MainForm.cs               # Janela principal
│   ├── ConfigForm.cs             # Tela de ativação/desativação de regras
│   ├── HelpForm.cs               # Ajuda interativa com 4 abas (tutorial + glossário)
│   ├── SchemaExplorerForm.cs     # Explorador de Schema com filtros e cópia de caminho
│   ├── OtimizarForm.cs           # Tela do Otimizar Dictionary, com prévia ao vivo
│   ├── AppSettings.cs            # Preferências do usuário (%APPDATA%\RevisorFRX\settings.json)
│   ├── PreviewRunner.cs          # Chama o Preview.exe nos modos sem janela (PDF, compilar, designer)
│   └── Program.cs
├── RevisorFRX.Preview/           # Preview de layout (net48, FORA do .sln — exige DLLs do FastReport)
│   ├── PreviewForm.cs            # Janela: PreviewControl, recarregar ao salvar, exportar PDF
│   ├── LayoutMode.cs             # Prepara o relatório em memória para gerar sem os dados do sistema
│   ├── DadosExemplo.cs           # Recria as classes a partir do Dictionary e registra valores de exemplo
│   ├── Geracao.cs                # Carrega + prepara (modo layout/exemplo/marcas) com recuo automático
│   ├── Marcas.cs                 # Pinta no layout os componentes com achados
│   ├── Compilacao.cs             # Comp-1: compila como o sistema e confirma o componente culpado
│   ├── Designer.cs               # Abre no Designer do FastReport com um componente selecionado
│   └── Program.cs                # Janela, ou modos sem interface: --pdf, --compilar, --designer
└── RevisorFRX.TestRunner/        # CLI de testes manuais (fora do .sln)
```

---

## Modo batch (CLI)

O `RevisorFRX.TestRunner` suporta análise em lote via terminal:

```bash
dotnet run                      # Analisa arquivos fixos definidos no código
dotnet run -- --relatorio       # Gera relatório markdown de todos .frx da pasta
dotnet run -- --batch <dir>     # Analisa todos .frx de uma pasta
dotnet run -- --file <caminho>  # Analisa um arquivo específico
dotnet run -- --schema <caminho>          # Exibe e valida o schema de um .frx
dotnet run -- --validar-filtro [dir]      # Valida o filtro do SchemaExtractor
dotnet run -- --otimizar <caminho> [saida|-] [prof]
                                # Otimiza o Dictionary; "-" só mede, sem gravar;
                                # prof 0 = só os campos usados (padrão 5)
dotnet run -- --corrigir <caminho> [saida|-]  # Corrige Format-1/6/7; "-" só mostra
dotnet run -- --compilar <caminho> <RevisorFRX.Preview.exe> [dlls]
                                # Comp-1 pelo FastReport real (fora do Windows, via mono)
```

O relatório markdown (`--relatorio`) inclui tabela de totais
e detalhamento por regra, pronto para colar em issues ou PRs.

---

## Como adicionar uma nova regra

1. Crie `RevisorFRX.Core/Rules/MinhaRegra.cs`:

```csharp
using System.Xml.Linq;
using RevisorFRX.Core.Models;

namespace RevisorFRX.Core.Rules;

public class MinhaRegra
{
    public List<RuleResult> Check(XDocument doc)
    {
        var results = new List<RuleResult>();
        // sua lógica aqui
        return results;
    }
}
```

2. Registre no catálogo central em `RevisorFRX.Core/RuleRegistry.cs`:

```csharp
new() { Code = "XX-N", Description = "Descrição da regra", DefaultSeverity = Severity.Warning },
```

3. Registre em `FrxAnalyzer.cs` — adicione um campo `static readonly` e a chamada no método `Analyze`:

```csharp
private static readonly MinhaRegra MinhaRegra = new();

// Dentro de Analyze():
if (config.IsEnabled("XX-N"))
    results.AddRange(MinhaRegra.Check(doc));
```

A regra aparece automaticamente na tela de configuração (⚙) e pode ser ativada/desativada pelo usuário.

> Para regras que devem vir desabilitadas por padrão na interface, use `DefaultEnabled = false` no `RuleRegistry`. O modo CLI/TestRunner (`AllEnabled()`) sempre executa todas as regras independentemente.

---

## Testes

O diretório `ArquivoFRXTeste/` contém FRX de teste que exercitam todas as regras:

| Arquivo | O que cobre |
|---------|-------------|
| `teste_completo_todas_regras.frx` | **Todas as 11 regras** com casos positivos e negativos — 20 findings esperados |
| `teste_completo.frx` | Regras principais com exemplos isolados |
| `teste_code4.frx` / `teste_code4_expandido.frx` | CNPJ alfanumérico (Code-4) |
| `teste_aninhado.frx` | Schema aninhado (Expr-1, Expr-2, Format-1, Ref-10) |
| `teste_layout.frx` | Layout (Ref-12, Format-6) |
| `teste_ref2_*.frx` | DataSource ausente (Ref-2) |
| `teste/` | Modelos reais de clientes para testar em volume — **fora do git** (`.gitignore`) |

### Testando o FastReport no Linux (Mono)

Com `mono-complete` instalado, o `RevisorFRX.Preview.exe` roda no Linux e dá para testar compilação, layout, marcas e dados de exemplo sem o Windows:

```bash
mono RevisorFRX.Preview.exe --pdf modelo.frx saida.png [--dados-exemplo] [--marcas marcas.tsv]
mono RevisorFRX.Preview.exe --compilar modelo.frx saida.txt
```

Use **`.png`**: no Mono a exportação para **PDF** falha (o `PDFExport` do FastReport chama `usp10.dll`, que só existe no Windows); a geração do relatório em si é a mesma. Diferenças de fonte em relação ao Windows são esperadas — o teste final de aparência é no Windows.

O compilador do Mono (`mcs`) também diverge do Windows em casos raros: acusa `CS0121` ("chamada ambígua") em `[Total]/ToDecimal([X])` — `Variant / decimal` —, que o compilador do Windows aceita. Um Comp-1 desses no Linux não é erro do modelo.

Para validar:
```bash
dotnet run -- -f "ArquivoFRXTeste/teste_completo_todas_regras.frx"
```

---

## Bugs corrigidos

| # | Arquivo | Descrição |
|---|---------|-----------|
| 1 | `FrxAnalyzer.cs` | Resultados não estavam sendo ordenados por severidade |
| 2 | `MainForm.cs` | Botão "Analisar" não era desabilitado antes do `await` (double-click disparava análise dupla) |
| 3 | `Expr1Rule.cs` | Schema construído com prefixo `Dados.` causava falso positivo para todos os campos |
| 4 | `Expr1Rule.cs` | Schema usava `Name` de BusinessObjectDataSource; expressões usam `Alias` — todos os campos com Alias eram falsos positivos |
| 5 | `Ref2Rule.cs` | Elementos dentro do Dictionary com atributo `DataSource` geravam falsos positivos |
| 6 | `Format1Rule.cs` | `System.Nullable<Decimal>` e `System.Nullable<DateTime>` não eram detectados como tipos formatáveis |
| 7 | `Format1Rule.cs` | DateTime com `Format="Date"` sem `Format.Pattern` gerava falso positivo — o FastReport omite o atributo quando é o valor padrão (`dd/MM/yyyy`) |
| 8 | `MainForm.cs` | Rótulo do botão de exportação exibia `.txt` em vez de `CSV` |
| 9 | `Expr2Rule.cs` | `Detail` da regra Expr-2 exibia o literal `{caminho}` em vez do nome do campo — faltava prefixo `$` na string de interpolação |
| 10 | `SchemaExtractor.cs` | Colunas aninhadas dentro de `Column` com `DataType="null"` não eram extraídas — o método retornava cedo sem recursão nos filhos |
| 11 | `Ref12Rule.cs` | `InvalidOperationException` ao reordenar grid por severidade — `Clear()` invalidava as referências das linhas |
| 12 | `Code2Rule.cs` / `Code3Rule.cs` | Roslyn `MethodDeclarationSyntax` não capturava métodos em scripts file-scoped (típico do FastReport) — corrigido com `LocalFunctionStatementSyntax` |
| 13 | `MainForm.cs` | Race condition: `_selectedFilePath` lido dentro de `Task.Run` podia mudar se usuário clicasse em outro arquivo |
| 14 | `SchemaExplorerForm.cs` | `CopySelectedPath()` lançava exceção quando grid estava vazio (coluna "Vazio" não tem campo "Caminho") |
| 15 | MainForm.cs | Double-click em Analisar disparava duas análises simultâneas — _analisandoArquivo + dispose do _cts anterior |
| 16 | MainForm.cs | Botão Cancelar reiniciava análise de arquivo único em vez de cancelar — AnalyzeButton_Click agora detecta _analisandoArquivo e chama _cts?.Cancel() |
| 17 | SchemaExplorerForm.cs | BtnReaplicar bloqueava UI thread — async + Task.Run |
| 18 | SchemaExplorerForm.cs | Banner schema grande não atualizava após Reaplicar — AtualizarBannerSchemaGrande() chamado a cada extração |
| 19 | MainForm.cs | Mensagem "Concluído" sumia imediatamente — _lblProgress.Visible = false removido do finally |
| 20 | MainForm.cs | Botões desabilitados visualmente idênticos aos habilitados — SetButtonEnabled() com cor explícita |
| 21 | SchemaExtractor.cs | EnrichWithUsage usava OrdinalIgnoreCase — divergência com Expr1Rule; corrigido para Ordinal |
| 22 | MainForm.cs | CSV exportado sem BOM UTF-8 — acentos errados no Excel pt-BR |
| 23 | MainForm.cs | ReordenarGridPorSeveridade reutilizava DataGridViewRow após Clear() — reconstruído a partir de _results |
| 24 | `MainForm.cs` | Botão "Exportar CSV" visível mesmo com 0 resultados — ocultado quando `_results.Count == 0` |
| 25 | `MainForm.cs` | Badge "Info" removido da UI — nenhuma regra gera severidade Info atualmente; `Severity.Info` preservado no enum para uso futuro |
| 26 | `Code2Rule.cs` | **No `.exe` publicado como arquivo único, a análise falhava em todo `.frx` com `<ScriptText>`** (`ArgumentException: The value cannot be an empty string`). `typeof(object).Assembly.Location` é vazio em single-file; a referência do Roslyn agora vem embutida (`Basic.Reference.Assemblies.Net80`). Resultados da Code-2 idênticos aos de antes nos arquivos de teste |

---

## Limitações conhecidas

- A análise roda em background (`Task.Run`) — a UI não trava, mas arquivos `.frx` muito grandes podem demorar alguns segundos.
- Análise de código (`Code-2`, `Code-3`) depende do `<ScriptText>` ser C# válido; VB.NET e Delphi não são suportados.
- `Format-1` não analisa TextObjects cujo Text contenha expressões matemáticas (`[[Dados.A] + [Dados.B]]`) ou texto literal misturado com campos (`Protocolo: [Dados.X] - [Dados.Data]`) — nesses casos o `Format` age sobre o valor completo já resolvido, não sobre cada campo individualmente. Use funções de formato na própria expressão: `[Format([Dados.Data], 'dd/MM/yyyy')]`.
- `Format-1` não analisa TextObjects cujo Text contenha chamadas de função (parênteses) para evitar falsos positivos.
- `Format-7` verifica `Barcode.CalcCheckSum` — se o atributo não existe no XML, a regra não dispara (assinatura do FastReport para tipos como QR Code não utilizam este atributo).
- `Ref-3` removido — taxa de falso positivo >70% nos modelos reais (eventos legados/tratados externamente). O código (`Ref3Rule.cs`) permanece no repositório como referência, mas não é registrado.
- O **Explorador de Schema** aplica filtro de profundidade (padrão `MaxDepth=5`) e exclui segmentos de infraestrutura (`ValidationResult`). Campos em profundidade > 5 não aparecem por padrão — ajuste em `[⚙ Avançado]` se necessário. Validado com arquivos reais: campos escalares legítimos (ValorTotal, Data, CEP) aparecem em profundidade 5; profundidade 6+ são artefatos do EF Core.
- O modo batch (pasta) processa arquivos **sequencialmente** — sem paralelismo intencional, para evitar acúmulo de `XDocument` grandes em memória simultaneamente.
- A ordenação por clique no header de coluna no Explorador de Schema não está implementada para o modo de filtro ativo.
- **Otimizar Dictionary**: caminhos montados em código no script (`GetColumnValue("Dados." + x)`) não podem ser verificados estaticamente — a tela avisa antes de salvar. Apelidos de coluna com espaço (`[Dados.Valor Total]`) não são reconhecidos (raro: os campos vêm de propriedades C#).
- **Preview**: com os nomes dos campos, cada banda imprime uma vez e partes condicionais aparecem sempre. Com dados de exemplo, os valores são fictícios e expressões que usam métodos do script do relatório continuam cruas. Matrizes e gráficos não aparecem (dependem de dados reais). Data/hora atual (`[Date]`) muda a cada geração.
- **Comp-1**: scripts que usam tipos do sistema precisam das DLLs do sistema (`[⚙]`) para compilar por completo. A confirmação do componente culpado vale para expressões de texto e para até 10 componentes por arquivo; além disso, fica a indicação do FastReport.

---

## Fluxo de trabalho com branches (GitHub)

```bash
# 1. Criar e trocar para uma nova branch
git checkout -b apresentacao

# 2. Ver o que será commitado
git status
git diff

# 3. Adicionar os arquivos desejados (ou "." para todos)
git add .
# ou adicione arquivos específicos:
# git add README.md RevisorFRX.App/MainForm.cs

# 4. Commit
git commit -m "Versão apresentação: correções de bugs e FRX de cobertura total"

# 5. Subir a branch para o GitHub (primeira vez)
git push -u origin apresentacao

# Nas próximas vezes na mesma branch:
git push

# 6. No GitHub, abra um Pull Request da branch `apresentacao` para `main`
#    (pela interface web)
```

### Comandos úteis do dia a dia

```bash
git branch                  # lista branches locais
git checkout main           # volta para main
git branch -d apresentacao   # deleta branch local (depois de merge)
git log --oneline -10       # ver os últimos 10 commits
```

---

## Tecnologias

- **.NET 8** — runtime e SDK
- **WinForms** — interface desktop nativa
- **LINQ to XML** (`System.Xml.Linq`) — parsing do `.frx`
- **Microsoft.CodeAnalysis.CSharp** (Roslyn) — análise sintática do ScriptText
