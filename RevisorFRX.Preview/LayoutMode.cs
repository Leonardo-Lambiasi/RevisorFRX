using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FastReport;
using FastReport.Barcode;
using FastReport.Data;
using FastReport.Dialog;

namespace RevisorFRX.Preview;

/// <summary>
/// Prepara um relatório para ser gerado SEM os dados do sistema, só para ver o layout.
///
/// Os modelos usam BusinessObjectDataSource: os objetos chegam pelo RegisterData do sistema.
/// Sem eles, a DataBand principal não imprime nada e o preview sai em branco. Aqui, em memória
/// (o .frx no disco não é tocado):
///   - textos mostram a expressão crua ("[Dados.Entidade.Campo]") em vez de calcular o valor;
///   - cada DataBand imprime uma vez, sem fonte de dados;
///   - eventos, expressões, destaques, totais e expressões de parâmetros saem — dependem dos dados;
///   - o script vira o script vazio padrão, com referências só do .NET: o script original
///     costuma referenciar assemblies do sistema, que não existem fora dele.
///
/// O FastReport compila TODA expressão que encontra no relatório; uma única que cite uma
/// fonte de dados desligada derruba o Prepare. Por isso, no fim, cada objeto é conferido com
/// GetExpressions() — o mesmo que o FastReport usa para compilar — e o que ainda depender de
/// dados sai do preview e é listado no log, em vez de impedir o preview inteiro.
/// </summary>
internal static class LayoutMode
{
    private static readonly string[] AssembliesPadrao =
    {
        "System.dll", "System.Drawing.dll", "System.Windows.Forms.dll",
        "System.Data.dll", "System.Xml.dll"
    };

    private const string ScriptVazio =
@"using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;
using System.Drawing;
using System.Data;
using FastReport;
using FastReport.Data;
using FastReport.Dialog;
using FastReport.Barcode;
using FastReport.Table;
using FastReport.Utils;

namespace FastReport
{
  public class ReportScript
  {
  }
}
";

    public sealed class Resumo
    {
        public bool DadosExemplo { get; set; }
        public int Textos { get; set; }
        public int TextosComValor { get; set; }
        public int Bandas { get; set; }
        public int Eventos { get; set; }
        public int Expressoes { get; set; }
        public int Dialogos { get; set; }
        public List<string> Removidos { get; } = new();
        public List<string> Pendentes { get; } = new();

        public override string ToString()
        {
            var texto = DadosExemplo
                ? $"Dados de exemplo: {TextosComValor} texto(s) com valor de exemplo, {Textos} com expressão complexa mostrada crua, " +
                  $"{Bandas} banda(s) de dados, {Eventos} evento(s) e {Expressoes} expressão(ões) condicionais desativados"
                : $"Modo layout: {Textos} texto(s) com expressão crua, {Bandas} banda(s) de dados com 1 linha, " +
                  $"{Eventos} evento(s) e {Expressoes} expressão(ões) desativados";
            texto += (Dialogos > 0 ? $", {Dialogos} diálogo(s) removido(s)" : "") + ".";
            if (Removidos.Count > 0)
                texto += Environment.NewLine + $"  Fora do preview (dependem de dados): {string.Join(", ", Removidos)}";
            if (Pendentes.Count > 0)
                texto += Environment.NewLine + $"  ⚠ Ainda citam dados (podem impedir o preview): {string.Join(", ", Pendentes)}";
            return texto;
        }
    }

    // Expressão "simples": um caminho de dados ou variável ([Dados.Devedor.Nome], [Page#],
    // [TotalPages], [NomeDoTotal]) — calculável só com os dados, sem o script do relatório.
    private static readonly Regex ExpressaoSimples =
        new(@"^\s*[\p{L}_][\p{L}\p{N}_]*#?(\s*\.\s*[\p{L}_][\p{L}\p{N}_]*)*\s*$", RegexOptions.Compiled);

    /// <param name="assemblyExemplo">
    /// Com dados de exemplo (<see cref="DadosExemplo"/>): o caminho do assembly das classes
    /// geradas. As fontes ficam ligadas, as bandas repetem conforme as listas e os textos com
    /// expressões simples mostram o valor formatado; o resto segue o modo layout.
    /// </param>
    /// <param name="comFuncoes">
    /// Com dados de exemplo, também calcula expressões que usam funções padrão do FastReport
    /// (FormatDateTime, PadLeft, IIf...) e métodos .NET — não só caminhos simples.
    /// </param>
    public static Resumo Aplicar(Report report, string? assemblyExemplo = null, bool comFuncoes = false)
    {
        var comDados = assemblyExemplo != null;
        var resumo = new Resumo { DadosExemplo = comDados };

        // Totais calculáveis só com os dados (expressão simples) ficam no modo exemplo; os demais
        // saem — e textos que os citam passam a ser mostrados crus.
        var totaisRemovidos = new HashSet<string>(StringComparer.Ordinal);
        foreach (Total total in report.Dictionary.Totals.Cast<Total>().ToList())
        {
            // A expressão do Total é gravada entre colchetes ("[Dados.X.Valor]").
            var expressao = (total.Expression ?? "").Trim();
            if (expressao.StartsWith("[") && expressao.EndsWith("]"))
                expressao = expressao.Substring(1, expressao.Length - 2);
            // Contagem (TotalType="Count") não tem expressão — só conta as linhas da banda.
            var calculavel = expressao.Length == 0 || ExpressaoSimples.IsMatch(expressao);
            if (comDados && calculavel && string.IsNullOrEmpty(total.EvaluateCondition))
                continue;
            totaisRemovidos.Add(total.Name);
            report.Dictionary.Totals.Remove(total);
        }

        // Nomes que, citados numa expressão, exigem o que não estará disponível: no modo
        // layout, fontes (Name e Alias) e totais; com dados de exemplo, só os totais removidos.
        var nomesDeDados = comDados
            ? totaisRemovidos.Select(n => new Regex($@"(?<![\w.]){Regex.Escape(n)}\b")).ToList()
            : ColetarNomesDeDados(report, totaisRemovidos);

        // Páginas de diálogo abririam janelas pedindo dados antes do preview.
        foreach (var dialogo in report.Pages.OfType<DialogPage>().ToList())
        {
            report.Pages.Remove(dialogo);
            resumo.Dialogos++;
        }

        resumo.Eventos += LimparEventos(report);

        foreach (Base obj in report.AllObjects)
        {
            resumo.Eventos += LimparEventos(obj);
            resumo.Expressoes += LimparExpressoes(obj);

            if (obj is TextObject textoComDestaque)
                textoComDestaque.Highlight.Clear();

            // TextObjectBase cobre TextObject, TableCell, HtmlObject, RichObject...
            if (obj is TextObjectBase textoBase && textoBase.AllowExpressions && textoBase.Text.Contains("["))
            {
                // Com Highlight e expressões condicionais já limpos, GetExpressions() devolve só
                // as expressões do texto — o mesmo que o FastReport compilaria.
                var calculavel = comDados && textoBase.GetExpressions().All(e =>
                    (ExpressaoSimples.IsMatch(e) && !totaisRemovidos.Contains(e.Trim())) ||
                    (comFuncoes && UsaSoFuncoesPadrao(e, totaisRemovidos)));
                if (calculavel) resumo.TextosComValor++;
                else
                {
                    textoBase.AllowExpressions = false;
                    resumo.Textos++;
                }
            }
            else if (obj is TextObjectBase semExpressao)
            {
                semExpressao.AllowExpressions = false;
            }

            switch (obj)
            {
                case BarcodeObject barcode:
                    barcode.AllowExpressions = false;
                    if (!comDados) barcode.DataColumn = "";
                    break;

                case PictureObject imagem:
                    imagem.DataColumn = "";
                    break;

                case CheckBoxObject checkBox:
                    if (!comDados) checkBox.DataColumn = "";
                    break;

                case DataBand banda:
                    // Com dados de exemplo, a banda continua ligada à lista e repete por item.
                    if (!comDados)
                    {
                        banda.DataSource = null;
                        banda.RowCount = 1;
                    }
                    banda.Filter = "";
                    banda.Sort.Clear();
                    resumo.Bandas++;
                    break;

                case GroupHeaderBand grupo:
                    // Condição constante: o grupo imprime uma vez.
                    if (!comDados || !ExpressaoSimples.IsMatch(grupo.Condition ?? ""))
                        grupo.Condition = "1";
                    break;
            }
        }

        LimparParametros(report.Dictionary.Parameters);

        if (!comDados)
            foreach (var fonte in report.Dictionary.AllObjects.OfType<DataSourceBase>())
                fonte.Enabled = false;

        report.ScriptLanguage = Language.CSharp;
        report.ScriptText = ScriptVazio;
        // Com dados de exemplo, colunas do tipo das classes geradas (ex.: [Dados.Devedor])
        // compilam como esse tipo — o assembly precisa estar nas referências.
        report.ReferencedAssemblies = comDados
            ? AssembliesPadrao.Concat(new[] { assemblyExemplo! }).ToArray()
            : AssembliesPadrao;

        RetirarDependentesDeDados(report, nomesDeDados, resumo);

        return resumo;
    }

    // Funções padrão do FastReport (StdFunctions) — disponíveis sem o script do relatório.
    private static readonly HashSet<string> FuncoesPadrao = new(StringComparer.Ordinal)
    {
        "Abs", "Acos", "Asin", "Atan", "Ceiling", "Cos", "Exp", "Floor", "Log", "Maximum", "Minimum",
        "Round", "Sin", "Sqrt", "Tan", "Truncate", "Asc", "Chr", "Insert", "Length", "LowerCase",
        "PadLeft", "PadRight", "Remove", "Replace", "Substring", "TitleCase", "Trim", "UpperCase",
        "AddDays", "AddHours", "AddMinutes", "AddMonths", "AddSeconds", "AddYears", "DateDiff",
        "DateSerial", "Day", "DayOfWeek", "DayOfYear", "DaysInMonth", "Hour", "Minute", "Month",
        "MonthName", "Second", "Year", "Format", "FormatCurrency", "FormatDateTime", "FormatNumber",
        "FormatPercent", "ToBoolean", "ToByte", "ToChar", "ToDateTime", "ToDecimal", "ToDouble",
        "ToInt32", "ToRoman", "ToSingle", "ToString", "ToWords", "Choose", "IIf", "Switch", "IsNull"
    };

    // Identificadores soltos aceitos (literais e classes .NET usadas como Convert.ToString(...)).
    private static readonly HashSet<string> IdentificadoresPermitidos = new(StringComparer.Ordinal)
    {
        "true", "false", "null", "Convert", "String", "string", "Math", "DateTime", "Decimal",
        "decimal", "Int32", "int", "Int64", "long", "Double", "double", "Char", "char", "TimeSpan"
    };

    private static readonly Regex LiteralDeTexto = new(@"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)'", RegexOptions.Compiled);
    private static readonly Regex Identificador = new(@"(?<![\w.])([\p{L}_][\p{L}\p{N}_]*)(?=\s*(\()?)", RegexOptions.Compiled);

    /// <summary>
    /// A expressão usa só: caminhos de dados entre colchetes, literais, operadores, funções
    /// padrão do FastReport e membros .NET (".ToString()", "Math.Round"). Qualquer outro nome
    /// solto pode ser método ou variável do script — que no preview não existe.
    /// </summary>
    private static bool UsaSoFuncoesPadrao(string expressao, HashSet<string> totaisRemovidos)
    {
        var semLiterais = LiteralDeTexto.Replace(expressao, "\"\"");

        // Colchetes internos: caminhos de dados — precisam ser simples e não citar total removido.
        var internos = new List<string>();
        var nivel = 0;
        var inicio = -1;
        for (var i = 0; i < semLiterais.Length; i++)
        {
            if (semLiterais[i] == '[') { if (nivel++ == 0) inicio = i; }
            else if (semLiterais[i] == ']' && nivel > 0 && --nivel == 0) internos.Add(semLiterais.Substring(inicio + 1, i - inicio - 1));
        }
        if (nivel != 0) return false;
        if (internos.Any(c => !ExpressaoSimples.IsMatch(c) || totaisRemovidos.Contains(c.Trim()))) return false;

        var fora = Regex.Replace(semLiterais, @"\[[^\[\]]*\]", "0");
        foreach (Match m in Identificador.Matches(fora))
        {
            var nome = m.Groups[1].Value;
            var chamada = m.Groups[2].Success;
            if (chamada ? !FuncoesPadrao.Contains(nome) && !IdentificadoresPermitidos.Contains(nome)
                        : !IdentificadoresPermitidos.Contains(nome))
                return false;
        }
        return true;
    }

    private static List<Regex> ColetarNomesDeDados(Report report, IEnumerable<string> totaisRemovidos)
    {
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fonte in report.Dictionary.AllObjects.OfType<DataSourceBase>())
        {
            if (!string.IsNullOrEmpty(fonte.Name)) nomes.Add(fonte.Name);
            if (!string.IsNullOrEmpty(fonte.Alias)) nomes.Add(fonte.Alias);
        }
        foreach (var total in totaisRemovidos)
            if (!string.IsNullOrEmpty(total)) nomes.Add(total);

        // Palavra inteira: "Dados" não pode casar com "MeusDados".
        return nomes.Select(n => new Regex($@"(?<![\w.]){Regex.Escape(n)}\b")).ToList();
    }

    // BeforePrintEvent, AfterDataEvent, StartReportEvent... — nomes de métodos do script,
    // que foi substituído. Por reflexão para cobrir todos os tipos de objeto.
    private static int LimparEventos(Base obj) =>
        LimparStrings(obj, nome => nome.EndsWith("Event", StringComparison.Ordinal));

    // VisibleExpression, PrintableExpression, ExportableExpression, OutlineExpression,
    // Expression (Barcode/CheckBox/ZipCode), ImageSourceExpression... — todas avaliadas com
    // dados. Por reflexão porque cada tipo (e cada versão) tem um conjunto diferente.
    private static int LimparExpressoes(Base obj)
    {
        var limpas = LimparStrings(obj, nome => nome.EndsWith("Expression", StringComparison.Ordinal));

        if (obj is ReportComponentBase componente)
        {
            if (!string.IsNullOrEmpty(componente.Bookmark))
            {
                componente.Bookmark = "";
                limpas++;
            }
            if (!string.IsNullOrEmpty(componente.Hyperlink.Expression))
            {
                componente.Hyperlink.Expression = "";
                limpas++;
            }
        }

        return limpas;
    }

    private static int LimparStrings(Base obj, Func<string, bool> filtroDeNome)
    {
        var limpos = 0;
        foreach (var prop in obj.GetType().GetProperties())
        {
            if (prop.PropertyType != typeof(string) || !prop.CanWrite || !prop.CanRead) continue;
            if (prop.GetIndexParameters().Length > 0) continue;
            if (!filtroDeNome(prop.Name)) continue;

            if (prop.GetValue(obj) is string valor && valor.Length > 0)
            {
                prop.SetValue(obj, "");
                limpos++;
            }
        }
        return limpos;
    }

    private static void LimparParametros(ParameterCollection parametros)
    {
        foreach (Parameter parametro in parametros)
        {
            parametro.Expression = "";
            LimparParametros(parametro.Parameters);
        }
    }

    /// <summary>
    /// Rede de segurança. Para cada objeto, pergunta ao FastReport quais expressões ainda
    /// seriam compiladas. Se alguma cita uma fonte de dados ou um total, o objeto sai do
    /// preview (MatrixObject, gráficos e qualquer tipo não previsto acima caem aqui).
    /// Bandas e páginas não são retiradas — levariam conteúdo junto —, só reportadas.
    /// </summary>
    private static void RetirarDependentesDeDados(Report report, List<Regex> nomesDeDados, Resumo resumo)
    {
        if (nomesDeDados.Count == 0) return;

        foreach (Base obj in report.AllObjects.Cast<Base>().ToList())
        {
            if (!DependeDeDados(obj, nomesDeDados)) continue;

            var nome = string.IsNullOrEmpty(obj.Name) ? obj.GetType().Name : obj.Name;
            if (obj is BandBase || obj is PageBase)
            {
                resumo.Pendentes.Add(nome);
                continue;
            }

            obj.Parent = null;
            resumo.Removidos.Add($"{nome} ({obj.GetType().Name})");
        }
    }

    private static bool DependeDeDados(Base obj, List<Regex> nomesDeDados)
    {
        // Objetos ligados direto a uma fonte (MatrixObject, MSChartObject...) dependem de
        // dados mesmo sem expressão.
        var propFonte = obj.GetType().GetProperty("DataSource", typeof(DataSourceBase));
        if (obj is not DataBand && propFonte?.GetValue(obj) != null)
            return true;

        string[] expressoes;
        try
        {
            expressoes = obj.GetExpressions() ?? Array.Empty<string>();
        }
        catch
        {
            return false;
        }

        return expressoes.Any(e => !string.IsNullOrEmpty(e) && nomesDeDados.Any(r => r.IsMatch(e)));
    }
}
