using System.Text.RegularExpressions;
using System.Xml.Linq;
using RevisorFRX.Core.Models;

namespace RevisorFRX.Core.Services;

/// <summary>
/// Correção automática dos achados que têm conserto mecânico: Format-1, Format-6 e Format-7.
///
/// Edita só os atributos da tag de abertura do componente apontado; o resto do arquivo fica
/// idêntico (ver <see cref="FrxTagScanner"/>). Os valores gravados são os mais usados nos
/// modelos reais — em formato explícito, que não depende da configuração regional do servidor.
/// Depois de corrigir, analisa original e cópia: o achado corrigido precisa sumir, e nenhum
/// achado novo pode aparecer.
/// </summary>
public static class FrxAutoFixer
{
    public static readonly IReadOnlySet<string> RegrasCorrigiveis =
        new HashSet<string>(StringComparer.Ordinal) { "Format-1", "Format-6", "Format-7" };

    public static bool PodeCorrigir(RuleResult r) => RegrasCorrigiveis.Contains(r.RuleCode);

    // Format-1: mesmas mensagens emitidas pela Format1Rule.
    private const string MensagemDecimal = "Formatação de Decimal incorreta ou ausente.";
    private const string MensagemDateTime = "Formatação de DateTime incorreta ou ausente.";

    // 255 ocorrências nos modelos reais; R$ 1.234,56 sem depender do locale do servidor.
    private static readonly (string Nome, string Valor)[] FormatoMoeda =
    [
        ("Format", "Currency"),
        ("Format.UseLocale", "false"),
        ("Format.DecimalDigits", "2"),
        ("Format.DecimalSeparator", ","),
        ("Format.GroupSeparator", "."),
        ("Format.CurrencySymbol", "R$"),
        ("Format.PositivePattern", "2"),
        ("Format.NegativePattern", "9")
    ];

    // 147 ocorrências; "d" (934) depende do locale do servidor — dd/MM/yyyy não.
    private static readonly (string Nome, string Valor)[] FormatoData =
    [
        ("Format", "Date"),
        ("Format.Format", "dd/MM/yyyy")
    ];

    // \G: cada atributo começa exatamente onde o anterior terminou — um "x='1'" dentro do
    // valor de Text nunca é confundido com atributo.
    private static readonly Regex AtributoRegex =
        new(@"\G\s+(?<nome>[\w.:\-]+)\s*=\s*(?:""(?<valor>[^""]*)""|'(?<valor>[^']*)')", RegexOptions.Compiled);

    private static List<Match> Atributos(string tag)
    {
        var inicio = 1;
        while (inicio < tag.Length && !char.IsWhiteSpace(tag[inicio]) && tag[inicio] is not ('/' or '>'))
            inicio++;

        var lista = new List<Match>();
        for (var m = AtributoRegex.Match(tag, inicio); m.Success; m = m.NextMatch())
            lista.Add(m);
        return lista;
    }

    public static AutoFixResult Corrigir(string frxContent, IEnumerable<RuleResult> achados)
    {
        var alvos = achados.Where(PodeCorrigir).ToList();
        var doc = XDocument.Parse(frxContent);
        var posicoes = FrxTagScanner.Mapear(frxContent, doc.Root!);

        var porNome = doc.Descendants()
            .Where(e => e.Attribute("Name") != null)
            .GroupBy(e => e.Attribute("Name")!.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var trocas = new List<(int Inicio, int Fim, string Novo)>();
        var aplicadas = new List<string>();
        var naoAplicadas = new List<string>();
        var corrigidos = new List<RuleResult>();

        foreach (var grupo in alvos.GroupBy(a => a.ComponentName, StringComparer.Ordinal))
        {
            var nome = grupo.Key;
            if (!porNome.TryGetValue(nome, out var elementos))
            {
                naoAplicadas.AddRange(grupo.Select(a => $"[{a.RuleCode}] {nome}: componente não encontrado no arquivo."));
                continue;
            }
            if (elementos.Count > 1)
            {
                naoAplicadas.AddRange(grupo.Select(a => $"[{a.RuleCode}] {nome}: há {elementos.Count} componentes com esse nome — corrija no designer."));
                continue;
            }

            var elemento = elementos[0];
            var posicao = posicoes[elemento];
            var tag = frxContent[posicao.AberturaInicio..posicao.AberturaFim];
            var novaTag = tag;

            var precisaMoeda = grupo.Any(a => a.RuleCode == "Format-1" && a.Message == MensagemDecimal);
            var precisaData = grupo.Any(a => a.RuleCode == "Format-1" && a.Message == MensagemDateTime);

            foreach (var achado in grupo)
            {
                switch (achado.RuleCode)
                {
                    case "Format-1" when precisaMoeda && precisaData:
                        naoAplicadas.Add($"[Format-1] {nome}: mistura campos Decimal e DateTime no mesmo texto — um único Format não serve aos dois.");
                        continue;

                    case "Format-1" when elemento.Elements().Any(e => e.Name.LocalName == "Formats"):
                        naoAplicadas.Add($"[Format-1] {nome}: usa vários formatos (<Formats>) — corrija no designer.");
                        continue;

                    case "Format-1" when achado.Message == MensagemDecimal:
                        novaTag = DefinirFormato(novaTag, FormatoMoeda);
                        aplicadas.Add($"[Format-1] {nome}: Format=\"Currency\" (R$, 2 casas, separadores pt-BR)");
                        break;

                    case "Format-1" when achado.Message == MensagemDateTime:
                        novaTag = DefinirFormato(novaTag, FormatoData);
                        aplicadas.Add($"[Format-1] {nome}: Format=\"Date\" (dd/MM/yyyy)");
                        break;

                    case "Format-6":
                        novaTag = DefinirAtributo(novaTag, "TextRenderType", "HtmlTags");
                        aplicadas.Add($"[Format-6] {nome}: TextRenderType=\"HtmlTags\"");
                        break;

                    case "Format-7":
                        novaTag = DefinirAtributo(novaTag, "Barcode.CalcCheckSum", "false");
                        aplicadas.Add($"[Format-7] {nome}: Barcode.CalcCheckSum=\"false\"");
                        break;

                    default:
                        naoAplicadas.Add($"[{achado.RuleCode}] {nome}: sem correção automática para \"{achado.Message}\"");
                        continue;
                }
                corrigidos.Add(achado);
            }

            if (novaTag != tag)
                trocas.Add((posicao.AberturaInicio, posicao.AberturaFim, novaTag));
        }

        if (trocas.Count == 0)
            return new AutoFixResult { Content = frxContent, NaoAplicadas = naoAplicadas.Distinct().ToList() };

        var corrigido = FrxTagScanner.Aplicar(frxContent, trocas);
        var (regressoes, naoResolvidos) = Verificar(frxContent, corrigido, corrigidos);

        return new AutoFixResult
        {
            Content = corrigido,
            Aplicadas = aplicadas,
            NaoAplicadas = naoAplicadas.Distinct().ToList(),
            Regressions = regressoes,
            NaoResolvidos = naoResolvidos
        };
    }

    // Remove Format e Format.* existentes (podem ser de outro tipo — ex.: Format="Date" num
    // Decimal) e grava o formato novo logo depois de Text, onde o FastReport costuma escrevê-lo.
    private static string DefinirFormato(string tag, (string Nome, string Valor)[] formato)
    {
        var semFormato = RemoverAtributos(tag, nome => nome == "Format" || nome.StartsWith("Format.", StringComparison.Ordinal));
        var novos = string.Concat(formato.Select(f => $" {f.Nome}=\"{f.Valor}\""));
        return Inserir(semFormato, novos, depoisDe: "Text");
    }

    private static string DefinirAtributo(string tag, string nome, string valor)
    {
        foreach (var m in Atributos(tag))
        {
            if (m.Groups["nome"].Value != nome) continue;
            var v = m.Groups["valor"];
            return tag[..v.Index] + valor + tag[(v.Index + v.Length)..];
        }
        return Inserir(tag, $" {nome}=\"{valor}\"", depoisDe: "Text");
    }

    private static string RemoverAtributos(string tag, Func<string, bool> remover)
    {
        var matches = Atributos(tag).Where(m => remover(m.Groups["nome"].Value)).ToList();
        for (var i = matches.Count - 1; i >= 0; i--)
            tag = tag.Remove(matches[i].Index, matches[i].Length);
        return tag;
    }

    private static string Inserir(string tag, string atributos, string depoisDe)
    {
        var ancora = Atributos(tag).FirstOrDefault(m => m.Groups["nome"].Value == depoisDe);
        if (ancora != null)
        {
            var pos = ancora.Index + ancora.Length;
            return tag[..pos] + atributos + tag[pos..];
        }

        // Sem Text: antes do fechamento da tag ("/>" ou ">").
        var fim = tag.EndsWith("/>", StringComparison.Ordinal) ? tag.Length - 2 : tag.Length - 1;
        while (fim > 0 && char.IsWhiteSpace(tag[fim - 1])) fim--;
        return tag[..fim] + atributos + tag[fim..];
    }

    private static (List<RuleResult> Regressoes, List<RuleResult> NaoResolvidos) Verificar(
        string original, string corrigido, List<RuleResult> corrigidos)
    {
        // Fix-1 depende de arquivo de configuração externo e não é afetada por atributos de formato.
        var config = RuleConfig.AllEnabled();
        config.EnabledRules["Fix-1"] = false;

        var analyzer = new FrxAnalyzer();
        var antes = analyzer.Analyze(original, config).Select(Chave).ToHashSet(StringComparer.Ordinal);
        var depois = analyzer.Analyze(corrigido, config);
        var chavesDepois = depois.Select(Chave).ToHashSet(StringComparer.Ordinal);

        var regressoes = depois.Where(r => !antes.Contains(Chave(r))).ToList();
        var naoResolvidos = corrigidos.Where(r => chavesDepois.Contains(Chave(r))).ToList();
        return (regressoes, naoResolvidos);

        static string Chave(RuleResult r) => $"{r.RuleCode}|{r.ComponentName}|{r.Message}";
    }
}
