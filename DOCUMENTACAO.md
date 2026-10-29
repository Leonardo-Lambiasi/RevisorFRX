# RevisorFRX — Documentação Técnica

Como o projeto funciona internamente, como cada regra opera e como publicar.

---

## Arquitetura

O projeto é dividido em duas camadas, mais um executável auxiliar:

```
RevisorFRX.Core     →   Lógica pura. Sem dependência de UI, sem WinForms.
RevisorFRX.App      →   Interface WinForms. Apenas chama o Core e exibe resultados.
RevisorFRX.Preview  →   Preview de layout com o FastReport real (net48, processo separado,
                        fora do .sln). Lançado pelo botão 👁 do App.
```

Isso permite reutilizar o Core em outros contextos (CLI, testes, integração CI) sem
arrastar dependências de interface.

**Por que o preview é um processo separado:** a `FastReport.dll` 2022.2.9 usada pelos
modelos é .NET Framework 4.0. Ela não roda no processo .NET 8 do App — o FastReport compila
o `ScriptText` de todo relatório com CodeDom, que não existe no .NET 8. O `RevisorFRX.Preview`
é net48, referencia as DLLs por `-p:FastReportDir` e fica fora do `.sln` para que quem não
tem as DLLs comerciais continue compilando o resto.

Dentro do Core existem dois helpers de schema independentes:

```
SchemaBuilder.BuildTypeMap(doc)
    → Dictionary<string, string>   (caminho → DataType)
    normaliza DataType="null" → ""
    usado por: Expr1Rule (existência de campos) e Format1Rule (tipos formatáveis)

SchemaExtractor.Extract(doc)
    → List<SchemaField>
    preserva DataType="null" para detectar não-escalares
    recursão nos filhos de Column (sub-colunas aninhadas)
    enriquece com lista de TextObjects que referenciam cada campo
    usado por: SchemaExplorerForm (visualização interativa do Dictionary)

SchemaExtractorOptions
    → configuração de filtro para SchemaExtractor
    MaxDepth: profundidade máxima de entidades extraídas (padrão: 5)
    ExcludedSegments: segmentos de nome que causam exclusão (padrão: ["ValidationResult"])
    Unrestricted: extrai absolutamente tudo (diagnóstico/testes)
    Motivação: arquivos reais têm 8.000–26.000 campos mapeados pelo EF Core;
               o filtro padrão reduz ~82% do ruído sem perder campos de negócio.
               Validado com arquivos reais: campos em profundidade 5 são legítimos
               (ValorTotal, Data, CEP em Intimação); profundidade 6+ são artefatos
               (ImagemFoto, UsuarioQueFezOhCadastro, ValidationResult.*).
    Também usado pelo DictionaryOptimizer (via SchemaExtractor.DeveFiltrar, internal):
    "manter até profundidade N" segue exatamente a mesma regra do Explorador.

DictionaryOptimizer.Optimize(frxContent, options, verificarRegras)
    → DictionaryOptimizationResult   (conteúdo otimizado + tamanhos, contagens,
                                      regressões e avisos)
    remove do Dictionary as colunas e os BusinessObjectDataSource aninhados que o
    relatório não usa e que estão fora do filtro de SchemaExtractorOptions
    usado por: OtimizarForm (🗜) e TestRunner --otimizar
```

`SchemaField` (modelo em `RevisorFRX.Core.Models`):
```csharp
EntityAlias       // Ex: "ItenPedido" ou "DadosDoCartorio.Endereco"
FieldName         // Ex: "ValorTotal"
DataType          // Ex: "System.Decimal" ou "null"
FullPath          // → "[Dados.ItenPedido.ValorTotal]"
DisplayType       // → "Decimal", "String", "⚠ null (objeto)", etc.
IsNonScalar       // DataType == "null"
UsedInComponents  // nomes dos TextObjects que referenciam este campo
IsUsed            // UsedInComponents.Count > 0
```

---

## Tela de Ajuda (HelpForm)

Aberta pelo botão `[?]` na toolbar. Tema claro, consistente com MainForm e ConfigForm.

Estrutura: `TabControl` com 4 abas, `RichTextBox` read-only em cada aba
(Segoe UI 10pt, sem borda, fundo 248,249,250).

| Aba | Conteúdo |
|-----|----------|
| Visão Geral | O que o sistema faz, quando usar, o que não faz, tipos de resultado |
| Passo a Passo | Fluxo de uso numerado, colunas do grid, botões, 12 verificações |
| Busca de Dados | Explorador de Schema explicado sem jargão, status dos campos, filtros avançados |
| Glossário | 15 termos do FastReport em linguagem simples |

Paleta de cores do conteúdo:
- Títulos: azul `(13, 110, 253)`
- Texto corrido: quase preto `(33, 37, 41)`
- Severidade Error: vermelho escuro `(180, 35, 35)`
- Severidade Warning: âmbar escuro `(160, 100, 0)`
- Dimmed/secundário: cinza médio `(108, 117, 125)`

---

## Fluxo de execução

### Análise de regras

```
Usuário clica "Analisar"
       │
       ▼
MainForm.AnalyzeButton_Click
       │  File.ReadAllText(path)
       │  await Task.Run(...)     ← análise roda em background (não trava UI)
       ▼
FrxAnalyzer.Analyze(frxContent)
       │  XDocument.Parse(frxContent)   ← parse do XML
       │  foreach regra → Check(doc)
       │  OrderBy(Severity)
       ▼
List<RuleResult>
       │
       ▼
MainForm.PopulateGrid()   ← volta para o thread de UI após await
MainForm.UpdateBadges()
```

```
Proteção contra double-click:
  _analisandoArquivo = true antes do primeiro await
  AnalyzeButton_Click verifica _analisandoArquivo no início:
    → se true: chama _cts?.Cancel() e retorna sem reiniciar
  _cts anterior é cancelado e descartado antes de criar novo
  _analisandoArquivo = false no finally de FinalizarModoAnalise()
```

### Explorador de Schema

```
Usuário clica "🔍" (habilitado apenas com arquivo único selecionado)
       │
       ▼
MainForm.BtnSchema_Click
       │  XDocument.Load(path)  ← dentro de Task.Run (não trava UI)
       ▼
SchemaExtractor.Extract(doc, SchemaExtractorOptions.Default)
       │  navega <Dictionary> (Alias-first, recursivo)
       │  aplica filtro: MaxDepth=5, ExcludedSegments=["ValidationResult"]
       │  extrai List<SchemaField> com EntityAlias + FieldName + DataType
       │  enriquece UsedInComponents via TextObject.Text (case-sensitive)
       ▼
List<SchemaField>  (~3.000–4.000 campos após filtro vs 8.000–26.000 sem filtro)
       │
       ▼
SchemaExplorerForm(fields, fileName, frxPath).ShowDialog()
        │  Foco automático no campo de busca ao abrir (Shown += Focus())
        │  Janela redimensionável (Sizable, MaximizeBox=true, MinimumSize = tamanho inicial)
        │  filtro assíncrono com Task.Run + CancellationToken
        │  debounce 150ms no campo de busca, botão [✕] para limpar e devolver o foco
        │  filtros: texto livre, tipo, entidade, status, null-only, used-only
        │  Status: "✅ Em uso" / "⚪ Disponível"
        │  0 resultados + busca preenchida + Status ≠ "(todos)" → mensagem específica
        │    sugerindo trocar Status para "(todos)" (campo pode existir mas estar oculto)
        │  coluna "Usado em": nome (1), "N componentes" (2+) com tooltip
        │  duplo-clique / Enter / botão copia FullPath para clipboard
        │  exporta CSV (UTF-8 BOM, separador ";", campos filtrados)
        │  painel "⚙ Avançado": MaxDepth e ExcludedSegments configuráveis
        │    → "Reaplicar": async, reextrai sem bloquear UI; trava busca/combos/checkboxes
        │      durante a reextração (SetFiltrosHabilitados) para não filtrar sobre uma lista
        │      prestes a ser substituída
        │    → "Restaurar padrões": volta para SchemaExtractorOptions.Default
        │  banner de aviso automático para schemas > 5.000 campos
        │  filtro Status abre em "Disponível" por padrão
```

### Otimizar Dictionary (🗜)

**Problema:** o sistema registra os business objects com `RegisterData(..., maxNestingLevel)` e o
FastReport serializa a árvore inteira no `<Dictionary>`. Em modelos reais, ele é >80% do arquivo
(5.000–26.000 colunas, profundidade até 8) e o layout usa 18–77 campos. Um modelo de 24 MB tem
menos de 200 KB de relatório de fato.

```
Usuário clica 🗜 (arquivo único)
       │
       ▼
OtimizarForm(filePath).ShowDialog()
       │  lê o arquivo uma vez (guarda se tinha BOM)
       │  Profundidade (0–15, padrão 5) + ☑ remover ValidationResult
       │  → SchemaExtractorOptions { MaxDepth, ExcludedSegments }
       │
       │  Prévia: a cada mudança (debounce 250ms), Task.Run →
       │    DictionaryOptimizer.Optimize(conteudo, options, verificarRegras: false)
       │    contador de versão descarta resultado de prévia antiga
       ▼
"Salvar cópia..." → Optimize(conteudo, options, verificarRegras: true)
       │  Regressions > 0 → cancela, nada é gravado
       │  Warnings > 0    → confirmação (acesso dinâmico no script)
       │  SaveFileDialog "Nome.otimizado.frx" — recusa o caminho do original
       ▼
File.WriteAllText(cópia, Content, UTF8 com/sem BOM igual ao original)
```

**Dentro de `DictionaryOptimizer.Optimize`:**

```
1. XDocument.Parse(frx) → raízes = BusinessObjectDataSource filhos diretos do Dictionary
2. MapearCaminhos: cada Column/BO aninhado → caminho relativo à raiz
     (Alias quando existe, senão Name — mesma regra do SchemaBuilder; a raiz "Dados" não entra)
3. ColetarTextoForaDoSchema: concatena atributos e textos de TUDO que não é árvore de
     business objects — layout, ScriptText, Totals, Parameters, Relations
4. ColetarCaminhosReferenciados: regex  (?<![\p{L}\p{N}_.])Dados((\s*\.\s*\w+)+)
     captura [Dados.A.B], DataColumn="Dados.A.B", GetColumnValue("Dados.A.B"),
     aceita espaços em volta dos pontos ("[Dados. Protesto . Valor ]", como o Expr-1)
     → guarda o caminho E todos os prefixos (A, A.B, A.B.C)
5. BO aninhados citados pelo Name (DataBand DataSource="BusinessObjectDataSource74")
     → caminho do BO + prefixos entram em "manter"
6. MarcarRemocao: Column/BO sai se NÃO está em "manter" E está fora do filtro
     (SchemaExtractor.DeveFiltrar). Marca só o mais alto de cada ramo — filhos saem junto.
     Seguro porque profundidade e segmento excluído só crescem ao descer, e todo
     prefixo de um campo usado está em "manter".
7. RecortarElementos: percorre as tags do TEXTO original na mesma ordem do XDocument
     (pula comentários, CDATA, <?...?>), respeitando aspas (atributo pode ter '>').
     Corta [abertura, fechamento] de cada marcado; se ocupa a linha sozinho, a linha sai
     inteira (indentação + CRLF). Contagem de elementos não bate → aborta.
8. ConferirCopia: relê a cópia do zero e exige EXATAMENTE os caminhos esperados
     (nem um a menos, nem um a mais) — independente da varredura e das regras
9. CompararRegras (se verificarRegras): Ref-2, Expr-1, Expr-2, Format-1 no original e
     na cópia; achado presente só na cópia = regressão
10. DetectarAcessoDinamico: GetColumnValue/GetDataSource no script sem caminho literal
```

**Por que recortar texto em vez de regravar o XML:** o FastReport usa um parser XML próprio.
Regravar pelo `XmlWriter` do .NET trocaria escapes (`&#13;&#10;` → `&#xD;&#xA;`), aspas e
quebras de linha — variações que não há garantia de o parser do FastReport aceitar. Recortando,
tudo fora dos trechos removidos fica idêntico byte a byte.

**Validação:** 147 modelos reais (533 MB) → 82 MB (prof. 5) / 26 MB (prof. 0), 0 erros,
0 regressões. Teste de 5 modelos × 5 loops × prof. 0 e 5: saída determinística (mesmo hash),
idempotente (reotimizar não muda nada), análise de todas as regras idêntica ao original e
cópia = original com linhas removidas, em ordem.

**Na execução pelo sistema:** confirmado descompilando a `FastReport.dll` 2022.2.9 —
`Dictionary.RegisterBusinessObject` acha a fonte pelo `ReferenceName` e chama
`BusinessObjectConverter.UpdateExistingObjects`, que **cria toda coluna que falta**
(`FindByPropName` não achou → `new Column()`) a partir das propriedades dos objetos do sistema.
A cópia enxuta volta ao catálogo completo em memória. No FastReport real (via Mono), a cópia
com profundidade 0 gera **imagem idêntica** à do original, com os nomes dos campos e com dados
de exemplo.

A varredura de tags (`FrxTagScanner`) foi extraída do otimizador e é compartilhada com a
correção automática; a saída do otimizador continuou idêntica byte a byte após a extração.

### Preview de layout (👁) e PDF direto (📄)

```
Usuário clica 👁 ou 📄 (arquivo único)
       │
       ▼
AppSettings.LocalizarPreview()
       │  1. PreviewExePath de %APPDATA%\RevisorFRX\settings.json (configurado em ⚙), se preenchido
       │  2. <pasta do exe>\Preview\RevisorFRX.Preview.exe
       │  3. <pasta do exe>\RevisorFRX.Preview.exe
       │  ausente → mensagem dizendo onde copiar ou que o caminho do ⚙ não existe mais
       │
       ├── 📄 MainForm.BtnPdf_Click (async)
       │     Process.Start(Preview.exe --pdf "<frx>" "%TEMP%\RevisorFRX\Nome.layout.<data-hora>.pdf")
       │       no Preview.exe, sem janela: Load → LayoutMode.Aplicar → Prepare → PDFExport
       │       saída 0 = ok; 1 = erro, mensagem em <pdf>.erro.txt
       │       objetos retirados pela rede de segurança → <pdf>.aviso.txt
       │     WaitForExitAsync com limite de 2 min (passou → Kill da árvore de processos + aviso)
       │     ok → abre o PDF no leitor padrão (UseShellExecute) + mostra o aviso, se houver
       │
       └── 👁 MainForm.BtnPreview_Click
       ▼
Process.Start(RevisorFRX.Preview.exe "<caminho.frx>")   ← processo net48 separado
       │
       ▼
PreviewForm.Reload()
       │  novo = new Report(); novo.Load(frx)     (tenta 4x: arquivo pode estar travado após save)
       │  LayoutMode.Aplicar(novo)                (em memória — o .frx não é tocado)
       │  novo.Prepare()                          (SEM preview: se falhar, o anterior continua na tela)
       │  novo.Preview = previewControl; novo.ShowPrepared()
       │  só então descarta o relatório anterior  (antes disso o preview ainda desenhava as páginas dele)
       ▼
Log: resumo do modo layout + tempo de prepare + nº de páginas (erros com exceções internas)

FileSystemWatcher na pasta (designer salva via temp + rename) → debounce 400ms → Reload
[Exportar PDF...] → PDFExport → <nome>.layout.pdf
```

**`LayoutMode.Aplicar` — gerar sem os dados do sistema:**

Os modelos usam `BusinessObjectDataSource` preenchido pelo `RegisterData` do sistema. Sem
ele, a DataBand principal não imprime e o preview sai em branco.

| Ajuste | Por quê |
|--------|---------|
| `TextObjectBase.AllowExpressions = false` (TextObject, TableCell, HtmlObject, RichObject…) | Mostra `[Dados.X]` cru em vez de calcular |
| `TextObject.Highlight.Clear()` | Condições avaliadas com dados |
| `DataBand.DataSource = null`, `RowCount = 1`, `Filter = ""`, `Sort.Clear()` | Sem fonte, o FastReport cria uma `VirtualDataSource` com `RowCount` linhas |
| `GroupHeaderBand.Condition = "1"` | Grupo imprime uma vez |
| Strings `*Event` limpas (reflexão) | Apontam para métodos do script, que é substituído |
| Strings `*Expression` limpas (reflexão) + `Bookmark` + `Hyperlink.Expression` | `VisibleExpression`, `PrintableExpression`, `ExportableExpression`, `OutlineExpression`, `Expression` de Barcode/CheckBox… |
| `Parameter.Expression = ""` (recursivo) | Parâmetros também são compilados |
| `Dictionary.Totals.Clear()` e todas as fontes `Enabled = false` | Dependem de dados |
| `DialogPage` removidas | Abririam janelas pedindo dados |
| `ScriptText` → script vazio padrão, C#, `ReferencedAssemblies` só do .NET | O script original referencia assemblies do sistema, que não existem fora dele |

**Rede de segurança:** o FastReport compila toda expressão que encontra; uma única que cite
uma fonte desligada derruba o `Prepare`. No fim, cada objeto é conferido com `GetExpressions()`
— o mesmo método que o FastReport usa para montar a compilação. Objeto que ainda cite uma fonte
(Name/Alias) ou um total, ou que tenha `DataSource` próprio (MatrixObject, gráficos), sai do
preview (`Parent = null`) e é listado no log. Bandas e páginas não são retiradas (levariam
conteúdo junto) — só reportadas.

Verificado por descompilação da `FastReport.dll` 2022.2.9: `TextObject.GetExpressions()` só
inclui o texto quando `AllowExpressions` é true (então a rede não remove textos);
`ReportComponentBase.GetExpressions()` inclui `Hyperlink.Expression`, `Bookmark` e
`ExportableExpression`; `DataBand.InitDataSource()` cria `VirtualDataSource` com `RowCount`
quando `DataSource` é null; `Report.Prepare()` não toca no `Preview`.

**`Geracao.Preparar` — caminho único** usado pela janela e pelo `--pdf`: carrega (tenta 4×, o
arquivo pode estar travado logo após salvar), aplica dados de exemplo / modo layout / marcas e
chama `Prepare()`. Apaga de `%TEMP%\RevisorFRX` o que tem mais de 1 dia. No Mono, exportar para
**PDF** falha (`PDFExport.GetGlobalFont` chama `usp10.dll`); `.png`/`.jpg` usam `ImageExport`.

### Dados de exemplo (📄 → 🧪, caixa "Dados de exemplo" no preview)

```
DadosExemplo.Registrar(report)               ← antes do LayoutMode: precisa do Dictionary intacto
  1. CaminhosUsados: expressões (GetExpressions), textos, DataColumn, DataSource das bandas,
     Totals, Parameters e ScriptText → caminhos "Dados.A.B" + prefixos (mesma regra do otimizador)
  2. GerarClasse (recursivo, só caminhos usados):
       Column folha              → propriedade do tipo da coluna (tipo do sistema → string)
       Column com filhos         → classe
       BusinessObjectDataSource  → List<classe>
  3. Compila com CSharpCodeProvider em %TEMP%\RevisorFRX\RevisorFRXExemplo.<guid>.dll
  4. Preenche: valor pelo nome (CPF, CNPJ, CEP, telefone, e-mail, endereço, cidade, UF,
     linha digitável, código de barras...) e pelo tipo (decimal 1234,56; data 28/10/2026...);
     listas com 1 item (cada banda aparece uma vez, como no modo nomes)
  5. Raiz sem ReferenceName recebe o Name — FindDataComponent procura pelo ReferenceName;
     sem isso o FastReport criaria "Dados1" em vez de ligar à fonte do layout
  6. report.RegisterData(List<Raiz>, ReferenceName, 12)  ← mesmo caminho do sistema
LayoutMode.Aplicar(report, assembly, comFuncoes)
  fontes ligadas, DataBand mantém DataSource (repete por item), Filter/Sort limpos
  texto calculado se TODAS as expressões forem:
     simples ([Dados.X.Y], [Page#], [TotalPages], [NomeDoTotal]), ou
     (comFuncoes) só caminhos + literais + operadores + funções padrão do FastReport
     (FormatDateTime, PadLeft, IIf, Substring...) + membros .NET (.ToString(), Math.Round)
  senão, mostrado cru; totais mantidos se expressão simples/contagem e sem EvaluateCondition
  assembly gerado entra em ReferencedAssemblies ([Dados.Devedor] compila como o tipo gerado)
```

**Recuo em 3 níveis** (`Geracao`): com funções → só caminhos simples → nomes dos campos (com o
motivo). Cobre função que estoura com valor fictício e campo que não existe no Dictionary
(caso Expr-1: a classe não é gerada e a expressão não compila).

### Marcas no layout (🖍)

O App grava `Componente \t Regra \t Severidade` por achado (sem "ScriptText"/"Compilação") e
chama `--pdf ... --marcas`. `Marcas.Aplicar`, depois do modo layout: borda de 2px e fundo
translúcido na cor da severidade (vermelho Error, laranja Warning) e uma etiqueta com os
códigos das regras no canto — só dentro de bandas (em célula de tabela não cabe outro objeto).
Componentes inexistentes vão para o aviso.

### Designer

`--designer <frx> [--selecionar Nome]`: `DesignerForm` com o relatório real (sem modo layout),
`Compressed = false`. Seleção: `ActiveReportTab` e o tipo `ReportTab` são internal no
FastReport 2022 → reflexão para trocar a página ativa; depois `SelectedObjects.Add` +
`SelectionChanged`. Se a API interna mudar, abre sem seleção.

### Compilação real — Comp-1

```
App (análise de arquivo/pasta, regra ativa e Preview.exe encontrado)
  PreviewRunner.CompilarAsync → Preview.exe --compilar <frx> <saida.txt> [--dlls pasta]
    Report.Load; ReferencedAssemblies apontadas para a pasta de DLLs do sistema (se houver)
    Report.Compile() (internal → reflexão; Prepare() geraria sem dados)
    CompilerException → ConfirmarComponentes → saída 2
  FastReportCompilerOutput.Interpretar → RuleResult "Comp-1"
```

O FastReport falha com **qualquer** item em `CompilerResults.Errors`
(`AssemblyDescriptor.InternalCompile`: `Errors.Count != 0`), inclusive avisos conforme o
provider — o interpretador ignora códigos de aviso do C# (`CS0472`, `CS0168`...). Sem DLLs do
sistema, `CS0006/CS0012/CS0246/CS0234` viram um único aviso de ambiente. Linhas repetidas
(mesmo erro em várias expressões do mesmo componente, sem linha/coluna) viram um achado só.

Limite: 2 min por arquivo (`PreviewRunner.ExecutarAsync`). Ao estourar, `Kill(entireProcessTree:
true)` — no Windows o FastReport compila chamando o `csc.exe` como processo filho, que ficaria
órfão com um `Kill()` simples.

Mono x Windows: o `mcs` do Mono acusa `CS0121` em `Variant / decimal` (`[Total]/ToDecimal([X])`);
o Roslyn compila o mesmo trecho contra o FastReport.dll sem erro. Achado só do teste no Linux.

**Confirmação do componente** (`Compilacao.ConfirmarComponentes`): o FastReport atribui o erro
pela linha no código gerado (`GetErrorObjectName`), e no Mono isso cai no componente vizinho.
Critério "compila limpo?" (não a contagem — erro de sintaxe é em cascata): desligar expressões
só remove erros; o menor prefixo da lista de textos com expressão cujo desligamento compila
limpo termina num culpado (busca binária). Os demais culpados estão antes dele. Depois, cada
culpado é compilado sozinho, o que revela inclusive erros escondidos pela cascata. Teto de 10
culpados por arquivo. Testado com 1, 2 e 3 erros plantados: componente exato em todos.

### Correção automática (🔧)

`FrxAutoFixer.Corrigir(frx, achados)`: agrupa por componente, localiza a tag com o
`FrxTagScanner` e reescreve só os atributos (leitura ancorada com `\G` — um `x='1'` dentro do
valor de `Text` nunca é confundido com atributo). Format-1 remove `Format`/`Format.*` existentes
e insere o formato novo logo após `Text`. Verificação: analisa original e cópia (todas as regras
menos Fix-1) — achado corrigido precisa sumir; achado novo = regressão (não salva).

### Análise de pasta (batch)

```
Usuário clica "Selecionar pasta"
       │
       ▼
MainForm.BatchButton_Click
       │  Directory.GetFiles("*.frx") ordenado por nome
       │  Exibe lista de arquivos no ListBox antes de analisar
       │  Habilita botão "Analisar"
       ▼
Usuário clica "Analisar"
       │  _batchCts = new CancellationTokenSource()
       │  Botão "✕ Cancelar" fica visível
       ▼
AnalisarPastaAsync(arquivos[], token)
       │
       └── Para cada arquivo (sequencial, um por vez):
              │  Atualiza ProgressBar + label "Analisando arquivo N de M — Nome.frx"
              │
              ▼
           Task.Run(token):
              │  XDocument.Load(caminho)   ← local ao lambda, GC coleta antes do próximo
              │  FrxAnalyzer.Analyze(doc, _ruleConfig)
              ▼
           List<RuleResult>
              │
              ▼
           AdicionarResultadosAoGrid()   ← incrementalmente, não só ao final
              │
              ▼
           _progressBar.Value++

       │  (após todos os arquivos)
       ▼
ReordenarGridPorSeveridade()   ← ordena _results e reconstrói grid
       │
       ▼
"Concluído — N arquivo(s) analisado(s)"  ← label permanece visível
Botão "✕ Cancelar" some

Cancelamento:
  Usuário clica "✕ Cancelar"
       │  _batchCts.Cancel()
       │  OperationCanceledException propagada
       ▼
  "Análise cancelada pelo usuário."
  Resultados parciais já exibidos permanecem no grid
```

---

## Estrutura do arquivo .frx

Um `.frx` é um XML com esta estrutura:

```xml
<Report>
  <Dictionary>
    <!-- Declara todas as fontes de dados -->
    <BusinessObjectDataSource Name="Dados" ...>
      <BusinessObjectDataSource Name="Apontamentos" ...>
        <Column Name="DataDoProtocolo" DataType="System.DateTime"/>
        <Column Name="Titulo" DataType="null">
          <Column Name="ValorAProtestar" DataType="System.Decimal"/>
        </Column>
      </BusinessObjectDataSource>
    </BusinessObjectDataSource>
  </Dictionary>

  <ReportPage Name="Page1">
    <DataBand Name="Data1" DataSource="Apontamentos">
      <TextObject Name="Text1"
                  Text="[Dados.Apontamentos.DataDoProtocolo]"
                  Format="Date"
                  Format.Pattern="dd/MM/yyyy"
                  BeforePrintEvent="FormatarData"/>
    </DataBand>
  </ReportPage>

  <ScriptText><![CDATA[
    private void FormatarData(object sender, EventArgs e) { ... }
  ]]></ScriptText>
</Report>
```

### Pontos-chave do formato

| Conceito | Onde no XML | O que é |
|----------|------------|---------|
| Schema de dados | `<Dictionary>` | Todas as entidades e campos disponíveis |
| Expressão de campo | `Text="[Dados.X.Y]"` | Referência a um campo do schema |
| Evento | `BeforePrintEvent="Metodo"` | Nome do método no ScriptText |
| Formatação | `Format="Currency"` | Tipo de formato a exibir |
| Código C# | `<ScriptText>` | Bloco compilado em runtime pelo FastReport |
| DataSource | `DataSource="Apontamentos"` | Nome do BODS que alimenta a banda |

### Paths de campos vs. atributos Name/Alias

Os caminhos nas expressões `[Dados.X.Y]` usam o **Alias** dos `BusinessObjectDataSource`
(quando presente) e o **Name** das colunas (`Column`):

```xml
<!-- Alias="Apresentantes" → expressão usa [Dados.Apontamentos.Apresentantes.Nome] -->
<BusinessObjectDataSource Name="BusinessObjectDataSource659"
                          Alias="Apresentantes" ...>
  <Column Name="Nome" DataType="System.String"/>
</BusinessObjectDataSource>
```

O RevisorFRX constrói o schema interno priorizando `Alias` sobre `Name` para corresponder
ao comportamento real do FastReport Designer.

---

## Como cada regra funciona

### Ref-1 — MasterComponent inválido

```
1. Coleta todos os atributos Name de todos os elementos do doc → HashSet
2. Varre elementos com atributo MasterComponent
3. Se MasterComponent não está no HashSet → Erro
```

Exemplo de detecção:
```xml
<DataBand MasterComponent="DataBand99"/>
<!-- "DataBand99" não existe no relatório → Ref-1 Error -->
```

---

### Ref-2 — DataSource não declarado

```
1. Coleta todos os BusinessObjectDataSource/TableDataSource/CsvDataSource declarados
2. Varre elementos com atributo DataSource
   (ignora elementos dentro do Dictionary e os próprios tipos de fonte)
3. Se DataSource não está nos declarados → Erro
```

Exemplo:
```xml
<DataBand DataSource="FonteQueNaoExiste"/>
<!-- → Ref-2 Error -->
```

---

### Format-6 — Tags HTML sem HtmlTags ativado

```
1. Para cada TextObject com atributo Text:
2.   Aplica regex em busca de tags HTML (<b>, <i>, <u>, <font>, <div>, <p>, etc.)
3.   Se encontrou tags E o atributo TextRenderType NÃO é "HtmlTags" → Aviso
```

Tags HTML sem `TextRenderType="HtmlTags"` são exibidas como texto literal.

```xml
<TextObject Text="&lt;b&gt;Nome:&lt;/b&gt; [Dados.X]" .../>
<!-- sem TextRenderType="HtmlTags" → Format-6 Warning -->
```

### Ref-12 — CanGrow/CanShrink inconsistente entre TextObject e banda

```
1. Para cada TextObject com CanGrow="true" ou CanShrink="true":
2.   Sobe na árvore até achar a DataBand/GroupHeader/ChildBand mais próxima
3.   Se a banda não tem a mesma propriedade ativa → Aviso
```

Se o TextObject cresce mas a banda não, o texto extravasa e sobrepõe
os componentes abaixo.

```xml
<DataBand Name="Data1" ...>                    <!-- sem CanGrow -->
  <TextObject Name="Text1" CanGrow="true" .../> <!-- Ref-12 Warning -->
</DataBand>
```

### Code-2 — Cast direto em Row[] + .Value sem HasValue (Roslyn semântico)

```
1. Parseia ScriptText com Roslyn
2. Constrói CSharpCompilation + SemanticModel com a referência System.Runtime do pacote
   Basic.Reference.Assemblies.Net80 (embutida — não lida do disco; em single-file,
   typeof(object).Assembly.Location é "" e a análise falhava)
3. Navega DescendantNodes().OfType<CastExpressionSyntax>()
4. Para cada cast, obtém o TypeInfo via SemanticModel.GetTypeInfo()
5. Se o tipo resolvido é um value type (struct, primitivo, enum)
   E o operando contém "Row[" → Erro
6. Navega DescendantNodes().OfType<MemberAccessExpressionSyntax>()
7. Para cada acesso a ".Value" em expressão contendo "Row[":
8.   Se o ancestral NÃO tem um MemberAccessExpressionSyntax ".HasValue"
     (diferente do próprio .Value) → Erro
```

Usa TypeInfo do SemanticModel, não lista fixa de tipos.
Qualquer value type (int, decimal, struct personalizado) é detectado — sem falsos negativos.
Tipos seguros como string (reference type) são automaticamente ignorados pelo mesmo motivo.
Conversões seguras (Convert.ToBoolean, as? operator) não disparam o cast direto.

---

### Code-3 — Métodos obrigatórios ausentes

```
1. Extrai <ScriptText>
2. Se ausente ou vazio → Erro único "ScriptText ausente ou vazio"
3. Parseia com Roslyn → HashSet de nomes de métodos declarados
4. Para cada método em {AplicarMascaraDeDocumento,
   ExtrairCaracteresNumericos, AplicarMascaraDeCNPJ, AplicarMascaraDeCPF}:
   Se não está no HashSet → Erro
```

---

### Code-4 — CNPJ alfanumérico

```
1. VerificarScriptText: busca padrões no código C#:
   a. Regex \d{14} ou [0-9]{14} → validação que rejeita letras
   b. .Length == 14 ou .Count == 14 → contagem fixa que falha com letras
2. VerificarTextObjects: busca máscara ##.###.###/####-## no Text ou Format
3. VerificarDictionary: campos com nome contendo cnpj/cgc/cpf e tipo numérico
```

A IN 2117/2023 da Receita Federal permite letras no CNPJ.
Validações que assumem apenas dígitos precisam ser revisadas.

---

### Format-7 — Barcode sem Checksum=false

```
1. Para cada BarcodeObject:
2.   Lê atributo Barcode.CalcCheckSum
3.   Se valor não é "false" → Aviso
```

Checksum habilitado pode gerar códigos de barras inválidos para leitura.

```xml
<BarcodeObject Name="Cod1" Barcode.CalcCheckSum="true" .../>
<!-- → Format-7 Warning -->
```

---
### Expr-1 — Campo ausente no schema

```
1. Constrói HashSet com todos os caminhos de campos do Dictionary via SchemaBuilder
   (Alias-first para BODS, Name para Column, sem o prefixo "Dados.")
2. Para cada TextObject com Text contendo [Dados.X.Y]:
   a. Aplica regex \[Dados\.([^\]\[()]+)\]
   b. Verifica se caminho capturado existe no HashSet
   c. Se não existe → Aviso
```

Expressões com funções (parênteses no regex) são automaticamente ignoradas
porque o character class `[^\]\[()]` rejeita `(`.

---

### Ref-10 — Colchetes desbalanceados

```
1. Para cada TextObject com atributo Text:
2.   Conta quantos '[' e quantos ']' existem no valor
3.   Se a contagem difere → Aviso
```

Exemplo:
```xml
<TextObject Text="[Dados.Apontamentos.Valor" .../>
<!-- 1 abre, 0 fecha → Ref-10 Warning -->
```

---

### Expr-2 — Campo não escalar em expressão

```
1. Constrói mapa caminho→DataType via SchemaBuilder (mesmo hashSet do Expr-1)
2. Filtra apenas campos com DataType vazio (= "null" no XML)
3. Para cada TextObject com [Dados.X.Y]:
4.   Se o campo está no filtro → Aviso
```

Campos com `DataType="null"` são objetos intermediários (não escalares).
Exibi-los como texto não funciona em runtime.

Exemplo:
```xml
<Column Name="Endereco" DataType="null">
  <Column Name="Cep" DataType="System.String"/>
</Column>

<TextObject Text="[Dados.Pessoa.Endereco]" .../>
<!-- Endereco é objeto, não string → Expr-2 Warning -->
<!-- Correto: [Dados.Pessoa.Endereco.Cep] -->

---

### Format-1 — Formatação ausente ou incorreta

```
1. Constrói mapa caminho→DataType via SchemaBuilder (compartilhado com Expr-1)
   Filtra apenas colunas com DataType preenchido e diferente de "null"
2. Para cada TextObject:
   a. Aplica regex em todos os matches de [Dados.X.Y] no Text
   b. Skipa match individual se precedido por '(' (ex: FormatDateTime([...]))
   c. Busca DataType no mapa
   d. Coleta problemas de Decimal e DateTime em listas separadas
   e. Gera UM resultado por tipo de problema por TextObject com resumo no Detail:
      — 1 campo afetado: nomeia o campo e recomendação
      — N campos afetados: lista todos no Detail
```

Detecta Nullable<T> via `Contains("Decimal") && Contains("Nullable")`.
O agrupamento por TextObject reduz ruído — um componente com múltiplos campos
sem Format gera um único aviso em vez de N.

**Nota sobre DateTime:** a regra aceita qualquer valor de `Format` que não seja
`Currency`, `Number` ou `Boolean`. `Format.Pattern` não é exigido — o FastReport
omite esse atributo no XML quando o padrão `dd/MM/yyyy` está em uso.

**TextObjects ignorados pelo Format-1:**
- Text com `[[` → expressão matemática (`[[Dados.A] + [Dados.B]]`)
- Text com texto estático misturado (`Protocolo: [Dados.X] - [Dados.Data]`) — detectado
  removendo todos os matches `[Dados.X.Y]` do Text e verificando se sobra conteúdo não-branco.
  Nesses casos o `Format` age sobre o valor já resolvido; use `[Format([Dados.Data], 'dd/MM/yyyy')]`.
- Text com chamada de função (`(` detectado na regex)

---

### Fix-1 — Valor fixo no layout

**Desabilitada por padrão.** Ative em ⚙ quando necessário.
Configurável via `hard1-config.json` na pasta do executável.

```
1. Para cada TextObject:
   a. Se Text contém [Dados. → skip (expressão do schema)
   b. Se Text contém qualquer item da whitelist → skip
   c. Aplica detectores habilitados em Fix1Config:
      CNPJ:     \d{2}\.\d{3}\.\d{3}\/\d{4}-\d{2}
      CPF:      \b\d{3}\.\d{3}\.\d{3}-\d{2}\b
      CEP:      \bCEP\s*:?\s*\d{5}-\d{3}\b  (exige label "CEP:")
      Telefone: \(\d{2}\)\s*\d{4,5}-\d{4}
      Data:     \b\d{2}/\d{2}/\d{4}\b + sem '[' no Text
      Valor R$: R\$\s*\d+ + Text.Length <= 120
      Ordinal:  \d+[oOºª°]\s+(Tabelionato|Cartório|...)
                palavras configuráveis em PalavrasServentia
      Agência:  \bAg[eê]ncia\s+\d+\b
2. Para cada PictureObject:
   Se Image preenchido E DataColumn vazio
   E sem AfterDataEvent → Warning (imagem embutida em base64)
```

**Regex de ordinal:** compilado sob demanda e cacheado por instância de
`Fix1Rule`. Recompila apenas se `PalavrasServentia` mudar entre chamadas.

**Configuração (`hard1-config.json`):**
- `deteccao`: liga/desliga cada detector individualmente
- `palavras_serventia`: lista extensível de tipos de serventia
- `whitelist_textos`: textos que nunca devem ser flagados
  (padrão: "Certifico e dou fé", "1º Via", "2º Via"...)
- Se o arquivo não existir: usa defaults silenciosamente, sem erro

**Limite conhecido:** texto livre sem padrão estrutural (nome de tabelião,
endereço sem CEP, nome de município) não é detectado — requer lista curada.

---

## Modelo de dados

```csharp
public enum Severity { Error, Warning, Info }

public class RuleResult
{
    public string RuleCode      { get; set; }   // "Ref-1", "Code-2", etc.
    public Severity Severity    { get; set; }   // Error, Warning, Info
    public string ComponentName { get; set; }   // Nome do elemento afetado
    public string Message       { get; set; }   // Descrição curta
    public string Detail        { get; set; }   // Contexto adicional (linha, valor)
}

public class SchemaField
{
    public string EntityAlias        { get; init; }  // Ex: "Titulo" ou "Titulo.Devedor"
    public string FieldName          { get; init; }  // Ex: "ValorTotal"
    public string DataType           { get; init; }  // Ex: "System.Decimal" ou "null"
    public string FullPath           { get; }        // "[Dados.Titulo.ValorTotal]"
    public string DisplayType        { get; }        // "Decimal", "⚠ null (objeto)", etc.
    public bool   IsNonScalar        { get; }        // DataType == "null"
    public List<string> UsedInComponents { get; init; } // TextObjects que referenciam
    public bool   IsUsed             { get; }        // UsedInComponents.Count > 0
}

public class DictionaryOptimizationResult
{
    public string Content              { get; init; }  // .frx otimizado (original fora dos cortes)
    public long   OriginalBytes        { get; init; }
    public long   OptimizedBytes       { get; init; }
    public int    ColumnsBefore        { get; init; }
    public int    ColumnsAfter         { get; init; }
    public int    DataSourcesBefore    { get; init; }  // BusinessObjectDataSource aninhados
    public int    DataSourcesAfter     { get; init; }
    public List<string> ReferencedPaths { get; init; } // caminhos usados pelo relatório
    public List<RuleResult> Regressions { get; init; } // não vazio = não salvar
    public List<string> Warnings       { get; init; }  // acesso dinâmico no script
    public bool   HasChanges           { get; }
}
```

---

## Considerações de performance

### Análise de regras
- Roda em `Task.Run` — UI não trava durante análise
- `XDocument` declarado dentro do lambda: sai de escopo ao fim, GC coleta antes do próximo arquivo
- Arquivo único: `_analisandoArquivo` previne análises paralelas por double-click
- Fix-1: regex estáticos com `RegexOptions.Compiled`; regex de ordinal cacheado por instância — recompila apenas quando `PalavrasServentia` mudar entre execuções

### Explorador de Schema
- `DataGridView` em Virtual Mode: renderiza apenas as ~20 linhas visíveis na tela, independente do volume total
- Filtro assíncrono com `Task.Run` + `CancellationToken`: LINQ roda em background, último filtro vence
- Debounce 150ms no `TextChanged`: evita rebuild do grid a cada tecla
- `SchemaExtractorOptions.Default` (MaxDepth=5): reduz ~82% dos campos antes de qualquer filtro de UI
- `BtnReaplicar` é `async`: reextração com `Unrestricted` (~26.000 campos) não congela a janela
- Janela é `Sizable` com `Anchor` nos controles principais (grid Top+Bottom+Left+Right; banner,
  separador e painel avançado Top+Left+Right; barra inferior Bottom). A altura do grid é
  recalculada em runtime por `ComputeGridHeight()` a partir de `ClientSize.Height` — nunca por
  um valor fixo — porque o painel avançado e o banner de schema grande alteram `_grid.Top`
  dinamicamente, e um valor de altura fixo desfaria qualquer redimensionamento manual da janela
  feito pelo usuário antes de alternar esses painéis.

### Otimizar Dictionary
- Otimização completa (com conferência e comparação de regras) em ~0,3 s num arquivo de 3 MB;
  ~2 s no maior modelo real (24,6 MB), quase tudo leitura e parse do XML
- Prévia sem a comparação de regras (`verificarRegras: false`), com debounce de 250ms e
  descarte por versão — responde enquanto o usuário ajusta a profundidade
- O recorte é linear no tamanho do texto (uma passada); os cortes nunca se sobrepõem

### Recursos com o FastReport (Preview.exe)
- Cada chamada é um processo novo (~1 s no Windows; no Mono ~1–2 s, modelo de 24 MB ~5 s)
- Dados de exemplo geram classes só para os caminhos usados: modelo de 24 MB caiu de ~28 s
  para ~5 s, com imagem idêntica à da geração completa
- Comp-1 adiciona ~1–2 s por arquivo à análise; a confirmação do culpado custa ~log2(n)
  compilações por componente com erro (só quando há erro). No Mono: modelo de 24 MB ~15–25 s;
  modelo com 9 componentes com erro ~10 s
- Auditoria 5×5 (5 modelos de 0,6 a 24 MB × 5 rodadas: otimizar p0/p5, corrigir, Comp-1, PNG
  layout/exemplo/marcas, cópia otimizada x original): 225 verificações OK, saída idêntica em
  todas as rodadas, cópia otimizada gera imagem idêntica à do original

### Batch (pasta)
- Processamento sequencial intencional: evita acúmulo de múltiplos `XDocument` grandes em memória
- Resultados adicionados ao grid incrementalmente: usuário vê progresso em tempo real
- `CancellationToken` propagado por todo o loop: cancelamento responde imediatamente

---

## Bugs corrigidos

> O histórico completo de bugs corrigidos (changelog) foi movido para o
> `README.md`, seção **"Bugs corrigidos"**.

---

## Considerações para repositório público

O projeto não contém:
- Strings de conexão com banco de dados
- Nomes de servidores internos
- Credenciais ou tokens
- Caminhos de rede internos

O `RevisorFRX.Core` opera exclusivamente sobre o XML do arquivo `.frx` passado
como string — sem acesso a banco, rede ou sistema de arquivos além do arquivo analisado.

Ficam **fora do git** (`.gitignore`):
- `*.dll` e `lib/` — as DLLs do FastReport são **comerciais** (Fast Reports Inc., assinadas
  digitalmente; incluem componentes da DevComponents e da Quantum Whale cobertos pela mesma
  licença). Distribuir o pacote com o preview só dentro da empresa licenciada.
- `ArquivoFRXTeste/teste/` — modelos reais de clientes usados para testes em volume.
