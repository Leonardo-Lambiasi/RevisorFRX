using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RevisorFRX.Core.Models;

namespace RevisorFRX.Core.Services;

/// <summary>
/// Gera uma versão enxuta do .frx removendo do Dictionary as colunas e os
/// BusinessObjectDataSource aninhados que o relatório não referencia.
///
/// Campos referenciados nunca são removidos. Os demais são mantidos enquanto estiverem
/// dentro do filtro de <see cref="SchemaExtractorOptions"/> (mesma regra do Explorador de
/// Schema: profundidade até MaxDepth e fora de ExcludedSegments), para continuarem
/// disponíveis no designer. MaxDepth = 0 mantém apenas os campos usados.
///
/// O sistema registra os business objects com RegisterData(..., maxNestingLevel) e o
/// FastReport serializa a árvore inteira — 5.000 a 26.000 colunas, quando o layout usa
/// algumas dezenas. É isso que faz o arquivo passar de alguns KB para vários MB.
///
/// O XDocument só decide O QUE remover; a remoção é feita recortando trechos do texto
/// original. Regravar o XML pelo .NET trocaria escapes (&amp;#13;&amp;#10; → &amp;#xD;&amp;#xA;)
/// e o parser próprio do FastReport não é garantido para essas variações.
/// </summary>
public static class DictionaryOptimizer
{
    private const string BusinessObjectDataSource = "BusinessObjectDataSource";

    // Regras que dependem do Dictionary — usadas para provar que nada foi quebrado.
    private static readonly string[] RegrasDeReferencia = ["Ref-2", "Expr-1", "Expr-2", "Format-1"];

    private static readonly Regex PalavraRegex = new(@"[\p{L}\p{N}_]+", RegexOptions.Compiled);

    private static readonly Regex AcessoDinamicoRegex =
        new(@"\b(GetColumnValue|GetDataSource)\s*\(\s*(?<arg>[^)]{0,80})\)", RegexOptions.Compiled);

    /// <param name="verificarRegras">
    /// false pula a comparação de regras (Regressions fica vazio) — para prévia de tamanho
    /// na tela. Antes de gravar a cópia, sempre chamar com true.
    /// </param>
    public static DictionaryOptimizationResult Optimize(string frxContent,
        SchemaExtractorOptions? options = null, bool verificarRegras = true)
    {
        options ??= SchemaExtractorOptions.Default;
        var doc = XDocument.Parse(frxContent);
        var dictionary = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Dictionary");
        var raizes = dictionary?.Elements().Where(IsBusinessObjectSource).ToList() ?? [];

        var caminhos = new Dictionary<XElement, string>();
        foreach (var raiz in raizes)
            MapearCaminhos(raiz, "", caminhos);

        var colunasAntes = caminhos.Keys.Count(e => e.Name.LocalName == "Column");
        var fontesAntes = caminhos.Keys.Count(IsBusinessObjectSource);

        if (raizes.Count == 0)
            return SemAlteracao(frxContent, colunasAntes, fontesAntes);

        var textoForaDoSchema = ColetarTextoForaDoSchema(doc.Root!, raizes.ToHashSet());
        var manter = ColetarCaminhosReferenciados(textoForaDoSchema, raizes);

        // Bandas referenciam BusinessObjectDataSource aninhados pelo Name
        // (DataBand DataSource="BusinessObjectDataSource74"), não pelo caminho.
        var palavras = PalavraRegex.Matches(textoForaDoSchema).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var (elemento, caminho) in caminhos)
        {
            if (!IsBusinessObjectSource(elemento)) continue;
            var nome = elemento.Attribute("Name")?.Value;
            if (!string.IsNullOrEmpty(nome) && palavras.Contains(nome))
                AdicionarComPrefixos(caminho, manter);
        }

        var remover = new HashSet<XElement>();
        foreach (var raiz in raizes)
            MarcarRemocao(raiz, caminhos, manter, options, remover);

        if (remover.Count == 0)
            return SemAlteracao(frxContent, colunasAntes, fontesAntes);

        var otimizado = RecortarElementos(frxContent, doc.Root!, remover);
        ConferirCopia(otimizado, caminhos, remover);

        var colunasRemovidas = remover.Sum(e => e.DescendantsAndSelf().Count(d => d.Name.LocalName == "Column"));
        var fontesRemovidas = remover.Sum(e => e.DescendantsAndSelf().Count(IsBusinessObjectSource));

        return new DictionaryOptimizationResult
        {
            Content = otimizado,
            OriginalBytes = Encoding.UTF8.GetByteCount(frxContent),
            OptimizedBytes = Encoding.UTF8.GetByteCount(otimizado),
            ColumnsBefore = colunasAntes,
            ColumnsAfter = colunasAntes - colunasRemovidas,
            DataSourcesBefore = fontesAntes,
            DataSourcesAfter = fontesAntes - fontesRemovidas,
            ReferencedPaths = manter.Where(caminhos.Values.ToHashSet(StringComparer.Ordinal).Contains).OrderBy(p => p, StringComparer.Ordinal).ToList(),
            Regressions = verificarRegras ? CompararRegras(frxContent, otimizado) : [],
            Warnings = DetectarAcessoDinamico(doc)
        };
    }

    private static bool IsBusinessObjectSource(XElement e) => e.Name.LocalName == BusinessObjectDataSource;

    // Mesma regra de nomes do SchemaBuilder: Alias quando existe, senão Name; a raiz
    // ("Dados") não entra no caminho.
    private static void MapearCaminhos(XElement elemento, string caminhoAtual, Dictionary<XElement, string> caminhos)
    {
        foreach (var filho in elemento.Elements())
        {
            var nome = filho.Attribute("Alias")?.Value;
            if (string.IsNullOrEmpty(nome))
                nome = filho.Attribute("Name")?.Value;
            if (string.IsNullOrEmpty(nome)) continue;

            var caminho = string.IsNullOrEmpty(caminhoAtual) ? nome : $"{caminhoAtual}.{nome}";
            caminhos[filho] = caminho;
            MapearCaminhos(filho, caminho, caminhos);
        }
    }

    // Tudo que não é a árvore de business objects: layout, ScriptText, Totals, Parameters...
    private static string ColetarTextoForaDoSchema(XElement raizDoDocumento, HashSet<XElement> fontes)
    {
        var sb = new StringBuilder();

        void Visitar(XElement elemento)
        {
            if (fontes.Contains(elemento)) return;

            foreach (var atributo in elemento.Attributes())
                sb.Append(atributo.Value).Append('\n');

            foreach (var no in elemento.Nodes())
            {
                if (no is XText texto) sb.Append(texto.Value).Append('\n');
                else if (no is XElement filho) Visitar(filho);
            }
        }

        Visitar(raizDoDocumento);
        return sb.ToString();
    }

    // Captura "Dados.A.B.C" em expressões [Dados.A.B.C], DataColumn="Dados.A.B" e
    // strings do script GetColumnValue("Dados.A.B"). Guarda todos os prefixos: para
    // manter A.B.C é preciso manter A e A.B. Aceita espaços em volta dos pontos
    // ("[Dados. Protesto . Valor ]"), como o Expr-1 aceita.
    private static HashSet<string> ColetarCaminhosReferenciados(string texto, List<XElement> raizes)
    {
        var manter = new HashSet<string>(StringComparer.Ordinal);

        var nomesRaiz = raizes
            .SelectMany(r => new[] { r.Attribute("Alias")?.Value, r.Attribute("Name")?.Value })
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.Ordinal);

        foreach (var nomeRaiz in nomesRaiz)
        {
            var regex = new Regex(
                $@"(?<![\p{{L}}\p{{N}}_.]){Regex.Escape(nomeRaiz!)}((?:[ \t]*\.[ \t]*[\p{{L}}\p{{N}}_]+)+)");

            foreach (Match match in regex.Matches(texto))
            {
                var caminho = string.Concat(match.Groups[1].Value.Where(c => c is not (' ' or '\t')));
                AdicionarComPrefixos(caminho.TrimStart('.'), manter);
            }
        }

        return manter;
    }

    private static void AdicionarComPrefixos(string caminho, HashSet<string> manter)
    {
        var fim = -1;
        while ((fim = caminho.IndexOf('.', fim + 1)) >= 0)
            manter.Add(caminho[..fim]);
        manter.Add(caminho);
    }

    // Marca só o elemento mais alto de cada ramo descartado — os filhos saem junto.
    // Profundidade e segmentos excluídos só crescem ao descer na árvore, então um ramo
    // fora do filtro nunca tem filho dentro dele; e todo prefixo de um campo usado está
    // em `manter`, então um campo usado nunca fica abaixo de um ramo descartado.
    private static void MarcarRemocao(XElement elemento, Dictionary<XElement, string> caminhos,
        HashSet<string> manter, SchemaExtractorOptions options, HashSet<XElement> remover)
    {
        foreach (var filho in elemento.Elements())
        {
            if (!caminhos.TryGetValue(filho, out var caminho)) continue;

            var removivel = filho.Name.LocalName == "Column" || IsBusinessObjectSource(filho);
            var manterElemento = manter.Contains(caminho) || !SchemaExtractor.DeveFiltrar(caminho, options);
            if (removivel && !manterElemento)
                remover.Add(filho);
            else
                MarcarRemocao(filho, caminhos, manter, options, remover);
        }
    }

    /// <summary>
    /// Corta o trecho [início da tag de abertura, fim da tag de fechamento] de cada elemento
    /// marcado, localizado pelo <see cref="FrxTagScanner"/>. Quando o elemento ocupa a linha
    /// sozinho, a linha sai inteira.
    /// </summary>
    private static string RecortarElementos(string texto, XElement raizDoDocumento, HashSet<XElement> remover)
    {
        var posicoes = FrxTagScanner.Mapear(texto, raizDoDocumento);

        var faixas = remover.Select(e =>
        {
            var (inicio, fim) = ExpandirParaLinha(texto, posicoes[e].AberturaInicio, posicoes[e].ElementoFim);
            return (inicio, fim, "");
        });

        return FrxTagScanner.Aplicar(texto, faixas);
    }

    /// <summary>
    /// Conferência independente do recorte: relê a cópia do zero e exige que ela tenha
    /// exatamente os caminhos que deveriam ficar — nem um a menos (campo usado perdido),
    /// nem um a mais (recorte incompleto). Não depende da varredura de referências nem
    /// das regras; pega erro no recorte de texto. Lança em vez de devolver uma cópia ruim.
    /// </summary>
    private static void ConferirCopia(string otimizado, Dictionary<XElement, string> caminhosOriginais,
        HashSet<XElement> remover)
    {
        var esperados = caminhosOriginais
            .Where(kv => !kv.Key.AncestorsAndSelf().Any(remover.Contains))
            .Select(kv => kv.Value)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        var copia = XDocument.Parse(otimizado);
        var raizesCopia = copia.Descendants().FirstOrDefault(e => e.Name.LocalName == "Dictionary")?
            .Elements().Where(IsBusinessObjectSource).ToList() ?? [];
        var caminhosCopia = new Dictionary<XElement, string>();
        foreach (var raiz in raizesCopia)
            MapearCaminhos(raiz, "", caminhosCopia);

        var obtidos = caminhosCopia.Values.OrderBy(p => p, StringComparer.Ordinal).ToList();
        if (!esperados.SequenceEqual(obtidos, StringComparer.Ordinal))
            throw new InvalidOperationException(
                $"Conferência da cópia falhou: esperados {esperados.Count} caminhos no Dictionary, " +
                $"encontrados {obtidos.Count}. Nenhuma alteração foi feita.");
    }

    private static (int Inicio, int Fim) ExpandirParaLinha(string texto, int inicio, int fim)
    {
        var novoInicio = inicio;
        while (novoInicio > 0 && texto[novoInicio - 1] is ' ' or '\t')
            novoInicio--;

        if (novoInicio > 0 && texto[novoInicio - 1] != '\n')
            return (inicio, fim);

        var novoFim = fim;
        if (novoFim < texto.Length && texto[novoFim] == '\r') novoFim++;
        if (novoFim < texto.Length && texto[novoFim] == '\n') novoFim++;
        return (novoInicio, novoFim);
    }

    private static List<RuleResult> CompararRegras(string original, string otimizado)
    {
        var config = new RuleConfig();
        foreach (var codigo in RegrasDeReferencia)
            config.EnabledRules[codigo] = true;

        var analyzer = new FrxAnalyzer();
        var antes = analyzer.Analyze(original, config)
            .Select(Chave)
            .ToHashSet(StringComparer.Ordinal);

        return analyzer.Analyze(otimizado, config)
            .Where(r => !antes.Contains(Chave(r)))
            .ToList();

        static string Chave(RuleResult r) => $"{r.RuleCode}|{r.ComponentName}|{r.Message}";
    }

    private static List<string> DetectarAcessoDinamico(XDocument doc)
    {
        var script = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "ScriptText")?.Value;
        if (string.IsNullOrEmpty(script)) return [];

        var avisos = new List<string>();
        foreach (Match match in AcessoDinamicoRegex.Matches(script))
        {
            var metodo = match.Groups[1].Value;
            var arg = match.Groups["arg"].Value.Trim();

            // Get...("Dados.X.Y") é capturado pela varredura de caminhos; o resto não.
            var literalComCaminho = arg.StartsWith('"') && arg.EndsWith('"') && arg.Contains('.');
            if (literalComCaminho) continue;

            avisos.Add($"Script: {metodo}({arg}) — não é possível confirmar estaticamente quais campos são usados.");
        }

        return avisos.Distinct(StringComparer.Ordinal).ToList();
    }

    private static DictionaryOptimizationResult SemAlteracao(string frxContent, int colunas, int fontes)
    {
        var bytes = Encoding.UTF8.GetByteCount(frxContent);
        return new DictionaryOptimizationResult
        {
            Content = frxContent,
            OriginalBytes = bytes,
            OptimizedBytes = bytes,
            ColumnsBefore = colunas,
            ColumnsAfter = colunas,
            DataSourcesBefore = fontes,
            DataSourcesAfter = fontes
        };
    }
}
