using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using FastReport;
using FastReport.Data;

namespace RevisorFRX.Preview;

/// <summary>
/// Gera dados de exemplo a partir do Dictionary e os entrega ao FastReport como o sistema faz.
///
/// O sistema chama RegisterData com objetos C# reais; o FastReport casa cada coluna do
/// Dictionary com a propriedade de mesmo nome (BusinessObjectConverter.UpdateExistingObjects).
/// Aqui as classes são recriadas a partir da árvore do Dictionary — Column vira propriedade,
/// Column com filhos vira classe, BusinessObjectDataSource aninhado vira List — compiladas em
/// memória, preenchidas com valores plausíveis (pelo nome e pelo tipo do campo) e registradas.
/// </summary>
internal static class DadosExemplo
{
    // Um item por lista, como o modo nomes (RowCount=1): com 2, toda banda ligada a uma lista
    // saía repetida — e quando a banda é o documento inteiro (uma intimação por devedor), a
    // página toda aparecia duplicada.
    private const int ItensPorLista = 1;
    private const int ProfundidadeMaxima = 12;

    private sealed class Classe
    {
        public string Nome = "";
        public readonly List<(string Nome, string Tipo, string? ClasseFilha, bool Lista)> Propriedades = new();
    }

    /// <returns>Caminho do assembly gerado (para ReferencedAssemblies), ou null se não havia business objects.</returns>
    public static string? Registrar(Report report)
    {
        var raizes = report.Dictionary.DataSources.OfType<BusinessObjectDataSource>().ToList();
        if (raizes.Count == 0) return null;

        // Só os caminhos que o relatório usa: modelos reais têm 5.000–26.000 colunas no
        // Dictionary e o layout usa dezenas — gerar tudo levava ~30 s. Colunas sem
        // propriedade correspondente o próprio RegisterData descarta (UpdateExistingObjects).
        var usados = CaminhosUsados(report, raizes);

        var classes = new List<Classe>();
        var nomesUsados = new HashSet<string>(StringComparer.Ordinal);
        var raizesGeradas = raizes.Select(r => (Raiz: r, Classe: GerarClasse(r, "", usados, classes, nomesUsados, 0))).ToList();

        var assembly = Compilar(classes, out var caminho);

        foreach (var (raiz, nomeClasse) in raizesGeradas)
        {
            var tipo = assembly.GetType("RevisorFRXExemplo." + nomeClasse)!;
            var lista = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tipo))!;
            lista.Add(Preencher(tipo, 0, 0));

            // FindDataComponent procura pelo ReferenceName; sem ele, o FastReport criaria
            // uma fonte nova ("Dados1") em vez de ligar os dados à que o layout usa.
            if (string.IsNullOrEmpty(raiz.ReferenceName))
                raiz.ReferenceName = raiz.Name;
            raiz.Enabled = true;

            report.RegisterData(lista, raiz.ReferenceName, ProfundidadeMaxima);
        }

        return caminho;
    }

    // ------------------------------------------------------------------ geração das classes

    private static string GerarClasse(Column no, string caminho, HashSet<string> usados, List<Classe> classes,
        HashSet<string> nomesUsados, int profundidade)
    {
        var classe = new Classe { Nome = NomeUnico("C_" + Identificador(string.IsNullOrEmpty(no.Alias) ? no.Name : no.Alias), nomesUsados) };
        classes.Add(classe);
        var props = new HashSet<string>(StringComparer.Ordinal);

        foreach (Column filho in no.Columns)
        {
            var nome = string.IsNullOrEmpty(filho.PropName) ? filho.Name : filho.PropName;
            var caminhoFilho = Caminho(caminho, filho);
            if (!usados.Contains(caminhoFilho)) continue;
            if (!EhIdentificador(nome) || !props.Add(nome)) continue;

            var ehLista = filho is BusinessObjectDataSource;
            if ((ehLista || filho.Columns.Count > 0) && profundidade < ProfundidadeMaxima)
            {
                var classeFilha = GerarClasse(filho, caminhoFilho, usados, classes, nomesUsados, profundidade + 1);
                classe.Propriedades.Add((nome, classeFilha, classeFilha, ehLista));
            }
            else
            {
                classe.Propriedades.Add((nome, TipoEscalar(filho.DataType), null, false));
            }
        }

        return classe.Nome;
    }

    // Mesma regra de caminho do RevisorFRX (SchemaBuilder/DictionaryOptimizer): Alias quando
    // existe, senão Name; a raiz ("Dados") não entra no caminho.
    private static string Caminho(string pai, Column filho)
    {
        var nome = string.IsNullOrEmpty(filho.Alias) ? filho.Name : filho.Alias;
        return pai.Length == 0 ? nome : pai + "." + nome;
    }

    /// <summary>
    /// Caminhos (e todos os prefixos) citados em qualquer expressão, texto, DataColumn, filtro,
    /// total, parâmetro ou no script — mais as fontes aninhadas que as bandas usam pelo Name.
    /// </summary>
    private static HashSet<string> CaminhosUsados(Report report, List<BusinessObjectDataSource> raizes)
    {
        var textos = new StringBuilder(report.ScriptText ?? "");
        foreach (Base obj in report.AllObjects)
        {
            try { foreach (var e in obj.GetExpressions() ?? Array.Empty<string>()) textos.Append('\n').Append(e); }
            catch { /* objeto sem expressões avaliáveis */ }
            if (obj is TextObjectBase t) textos.Append('\n').Append(t.Text);
            if (obj is DataBand b && b.DataSource != null) textos.Append('\n').Append(b.DataSource.Name);
            if (obj.GetType().GetProperty("DataColumn")?.GetValue(obj) is string coluna) textos.Append('\n').Append(coluna);
        }
        foreach (Total total in report.Dictionary.Totals) textos.Append('\n').Append(total.Expression);
        foreach (Parameter parametro in report.Dictionary.Parameters) textos.Append('\n').Append(parametro.Expression);
        var texto = textos.ToString();

        var usados = new HashSet<string>(StringComparer.Ordinal);
        void AdicionarComPrefixos(string caminho)
        {
            var partes = caminho.Split('.');
            for (var i = 1; i <= partes.Length; i++)
                usados.Add(string.Join(".", partes.Take(i)));
        }

        foreach (var raiz in raizes)
        {
            foreach (var nomeRaiz in new[] { raiz.Alias, raiz.Name }.Where(n => !string.IsNullOrEmpty(n)).Distinct())
            {
                var regex = new Regex($@"(?<![\p{{L}}\p{{N}}_.]){Regex.Escape(nomeRaiz)}((?:[ \t]*\.[ \t]*[\p{{L}}\p{{N}}_]+)+)");
                foreach (Match m in regex.Matches(texto))
                    AdicionarComPrefixos(Regex.Replace(m.Groups[1].Value, @"[ \t]", "").TrimStart('.'));
            }

            // Fontes aninhadas citadas pelo Name (DataBand DataSource="BusinessObjectDataSource74").
            void Visitar(Column no, string caminho)
            {
                foreach (Column filho in no.Columns)
                {
                    var c = Caminho(caminho, filho);
                    if (filho is BusinessObjectDataSource && Regex.IsMatch(texto, $@"\b{Regex.Escape(filho.Name)}\b"))
                        AdicionarComPrefixos(c);
                    Visitar(filho, c);
                }
            }
            Visitar(raiz, "");
        }

        return usados;
    }

    private static readonly Type[] TiposSimples =
    {
        typeof(string), typeof(int), typeof(long), typeof(short), typeof(byte), typeof(decimal),
        typeof(double), typeof(float), typeof(DateTime), typeof(bool), typeof(Guid), typeof(char), typeof(TimeSpan)
    };

    // Tipos do sistema (enums, entidades) não existem aqui — viram string, que imprime igual.
    private static string TipoEscalar(Type? tipo)
    {
        if (tipo == null) return "string";
        var baseNullable = Nullable.GetUnderlyingType(tipo);
        if (baseNullable != null && TiposSimples.Contains(baseNullable))
            return $"System.Nullable<{baseNullable.FullName}>";
        if (TiposSimples.Contains(tipo)) return tipo.FullName!;
        if (tipo == typeof(byte[])) return "byte[]";
        return "string";
    }

    private static Assembly Compilar(List<Classe> classes, out string caminho)
    {
        var codigo = new StringBuilder();
        codigo.AppendLine("using System; using System.Collections.Generic;");
        codigo.AppendLine("namespace RevisorFRXExemplo {");
        foreach (var c in classes)
        {
            codigo.Append("public class ").Append(c.Nome).AppendLine(" {");
            foreach (var p in c.Propriedades)
            {
                var tipo = p.Lista ? $"List<{p.Tipo}>" : p.Tipo;
                codigo.Append("  public ").Append(tipo).Append(" @").Append(p.Nome).AppendLine(" { get; set; }");
            }
            codigo.AppendLine("}");
        }
        codigo.AppendLine("}");

        var pasta = Path.Combine(Path.GetTempPath(), "RevisorFRX");
        Directory.CreateDirectory(pasta);
        caminho = Path.Combine(pasta, $"RevisorFRXExemplo.{Guid.NewGuid():N}.dll");

        using var provider = new Microsoft.CSharp.CSharpCodeProvider();
        var parametros = new CompilerParameters
        {
            GenerateInMemory = false,
            OutputAssembly = caminho,
            TreatWarningsAsErrors = false
        };
        parametros.ReferencedAssemblies.Add("System.dll");
        parametros.ReferencedAssemblies.Add("System.Core.dll");

        var resultado = provider.CompileAssemblyFromSource(parametros, codigo.ToString());
        var erros = resultado.Errors.Cast<CompilerError>().Where(e => !e.IsWarning).ToList();
        if (erros.Count > 0)
            throw new InvalidOperationException("Falha ao gerar as classes de exemplo: " +
                string.Join("; ", erros.Take(3).Select(e => e.ErrorText)));

        return Assembly.LoadFrom(caminho);
    }

    private static readonly Regex IdentificadorRegex = new(@"^[\p{L}_][\p{L}\p{N}_]*$", RegexOptions.Compiled);
    private static bool EhIdentificador(string nome) => !string.IsNullOrEmpty(nome) && IdentificadorRegex.IsMatch(nome);

    private static string Identificador(string nome) =>
        Regex.Replace(nome ?? "", @"[^\p{L}\p{N}_]", "_") is var s && s.Length > 0 ? s : "Item";

    private static string NomeUnico(string nome, HashSet<string> usados)
    {
        var candidato = nome;
        for (var i = 2; !usados.Add(candidato); i++)
            candidato = nome + "_" + i;
        return candidato;
    }

    // ------------------------------------------------------------------ valores

    private static object Preencher(Type tipo, int profundidade, int indice)
    {
        var obj = Activator.CreateInstance(tipo)!;
        if (profundidade >= ProfundidadeMaxima) return obj;

        foreach (var prop in tipo.GetProperties())
        {
            var t = prop.PropertyType;
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                var itemTipo = t.GetGenericArguments()[0];
                var lista = (IList)Activator.CreateInstance(t)!;
                for (var i = 0; i < ItensPorLista; i++)
                    lista.Add(Preencher(itemTipo, profundidade + 1, i));
                prop.SetValue(obj, lista);
            }
            else if (t.Namespace == "RevisorFRXExemplo")
            {
                prop.SetValue(obj, Preencher(t, profundidade + 1, indice));
            }
            else
            {
                prop.SetValue(obj, ValorExemplo(prop.Name, t, indice));
            }
        }
        return obj;
    }

    private static object? ValorExemplo(string nome, Type tipo, int indice)
    {
        var baseTipo = Nullable.GetUnderlyingType(tipo) ?? tipo;
        var n = nome.ToLowerInvariant();

        if (baseTipo == typeof(string)) return TextoExemplo(nome, n, indice);
        if (baseTipo == typeof(DateTime)) return new DateTime(2026, 10, 28).AddDays(n.Contains("venc") || n.Contains("prazo") ? 10 : -indice);
        if (baseTipo == typeof(decimal)) return 1234.56m + indice * 100;
        if (baseTipo == typeof(double)) return 1234.56 + indice * 100;
        if (baseTipo == typeof(float)) return 1234.56f + indice * 100;
        if (baseTipo == typeof(bool)) return true;
        if (baseTipo == typeof(Guid)) return new Guid("6f9619ff-8b86-d011-b42d-00c04fc964ff");
        if (baseTipo == typeof(char)) return 'A';
        if (baseTipo == typeof(TimeSpan)) return new TimeSpan(9, 0, 0);
        if (baseTipo == typeof(int) || baseTipo == typeof(long) || baseTipo == typeof(short) || baseTipo == typeof(byte))
        {
            long valor = n.Contains("quantidade") || n.Contains("qtd") ? 2
                       : n.Contains("ano") ? 2026
                       : n.Contains("cep") && baseTipo != typeof(byte) && baseTipo != typeof(short) ? 29100000
                       : 1234 + indice;
            return Convert.ChangeType(valor, baseTipo, CultureInfo.InvariantCulture);
        }
        return null; // byte[] (imagens) e afins: sem exemplo
    }

    private static string TextoExemplo(string nome, string n, int indice)
    {
        string? valor =
            n.Contains("cnpj") ? "12.345.678/0001-95" :
            n.Contains("cpf") ? "123.456.789-09" :
            n.Contains("documento") ? "123.456.789-09" :
            n.Contains("cep") ? "29100-000" :
            n.Contains("telefone") || n.Contains("fone") || n.Contains("celular") ? "(27) 3333-4444" :
            n.Contains("email") || n.Contains("e_mail") ? "contato@exemplo.com.br" :
            n.Contains("site") || n.Contains("url") ? "www.exemplo.com.br" :
            n.Contains("linhadigitavel") ? "23793.38128 60000.000003 00000.000400 1 84340000012345" :
            n.Contains("codigodebarras") || n.Contains("barcode") ? "23791843400000123453381286000000000000000040" :
            n.Contains("bairro") ? "Centro" :
            n.Contains("cidade") || n.Contains("municipio") ? "Vitória" :
            n == "estado" || n == "uf" || n.EndsWith("uf") ? "ES" :
            n.Contains("complemento") ? "Sala 101" :
            n.Contains("numero") ? (1234 + indice).ToString(CultureInfo.InvariantCulture) :
            n.Contains("endereco") || n.Contains("logradouro") || n.Contains("rua") ? "Rua das Palmeiras" :
            n.Contains("protocolo") ? (987654 + indice).ToString(CultureInfo.InvariantCulture) :
            n.Contains("codigo") || n == "id" ? (1001 + indice).ToString(CultureInfo.InvariantCulture) :
            n.Contains("data") ? "28/10/2026" :
            n.Contains("valor") ? "1.234,56" :
            n.Contains("sigla") ? "DM" :
            n.Contains("nome") ? (indice == 0 ? "Maria Aparecida da Silva" : "João Carlos Pereira") :
            null;

        // Sem pista no nome: o próprio nome do campo, legível ("NomeDoResponsavel" → "Nome do responsavel").
        return valor ?? Legivel(nome) + (indice > 0 ? $" {indice + 1}" : "");
    }

    private static string Legivel(string nome)
    {
        var palavras = Regex.Replace(nome, @"(?<=[a-z0-9])(?=[A-Z])", " ").ToLowerInvariant();
        return palavras.Length == 0 ? nome : char.ToUpperInvariant(palavras[0]) + palavras.Substring(1);
    }
}
