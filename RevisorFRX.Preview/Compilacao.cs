using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FastReport;
using FastReport.Utils;

namespace RevisorFRX.Preview;

/// <summary>
/// Compila o relatório com o compilador do próprio FastReport — o mesmo passo que o sistema
/// executa antes de gerar. Pega erro de script e de expressão que a análise estática não vê.
///
/// Saída (arquivo de texto): vazio = compilou; senão, a mensagem do FastReport, uma linha
/// por erro, nos formatos
///   (Componente): Error CS0103: ...      erro numa expressão de um componente
///   (linha,coluna): Error CS1002: ...    erro no ScriptText
/// </summary>
internal static class Compilacao
{
    private static readonly Regex LinhaDeComponente = new(@"^\((?<obj>[^(),]+)\):", RegexOptions.Compiled);

    /// <param name="pastaDllsSistema">
    /// Pasta com as DLLs do sistema que o script referencia (ReferencedAssemblies). Sem ela,
    /// scripts que usam tipos do sistema não compilam aqui — o RevisorFRX trata esses erros
    /// como "ambiente", não como defeito do relatório.
    /// </param>
    public static int Verificar(string frxPath, string saida, string? pastaDllsSistema)
    {
        try
        {
            using var report = new Report();
            report.Load(frxPath);

            if (!string.IsNullOrEmpty(pastaDllsSistema) && Directory.Exists(pastaDllsSistema))
                ApontarDllsDoSistema(report, pastaDllsSistema!);

            var erros = Compilar(report);
            if (erros == null)
            {
                File.WriteAllText(saida, "");
                return 0;
            }

            File.WriteAllText(saida, ConfirmarComponentes(report, erros));
            return 2;
        }
        catch (Exception ex)
        {
            File.WriteAllText(saida, "ERRO\t" + PreviewForm.Descrever(ex));
            return 1;
        }
    }

    /// <returns>null se compilou; senão, a mensagem de erros do FastReport.</returns>
    private static string? Compilar(Report report)
    {
        // Report.Compile() é internal no FastReport 2022; Prepare() também compila, mas em
        // seguida tentaria gerar sem os dados do sistema.
        var compile = typeof(Report).GetMethod("Compile", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
            ?? throw new MissingMethodException("Report.Compile não encontrado nesta versão do FastReport.");
        try
        {
            compile.Invoke(report, null);
            return null;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is CompilerException ce)
        {
            return ce.Message;
        }
        catch (TargetInvocationException tie) when (tie.InnerException != null)
        {
            throw tie.InnerException;
        }
    }

    /// <summary>
    /// O FastReport descobre o componente pela linha do erro no código gerado; conforme o
    /// compilador (ex.: Mono), essa linha cai noutro componente. Aqui os culpados são
    /// confirmados recompilando com expressões desligadas.
    ///
    /// Critério "compila limpo?" (e não a contagem de erros): erro de sintaxe é em cascata —
    /// tirar um culpado pode revelar o erro do próximo sem mudar a contagem. Desligar expressões
    /// só remove erros, nunca cria; então, na lista de candidatos, o menor prefixo cujo
    /// desligamento faz compilar limpo termina num culpado (busca binária, ~log2(n) compilações).
    /// Repete antes dele para os demais. Por fim, cada culpado é compilado sozinho (os outros
    /// desligados) para saber quais linhas de erro são dele.
    /// </summary>
    private static string ConfirmarComponentes(Report report, string erros)
    {
        var linhas = erros.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (!linhas.Any(l => LinhaDeComponente.IsMatch(l))) return erros;

        var candidatos = report.AllObjects.OfType<TextObjectBase>()
            .Where(t => t.AllowExpressions && t.Text != null && t.Text.Contains("["))
            .ToList();

        string? CompilarDesligando(IEnumerable<TextObjectBase> desligados)
        {
            var lista = desligados.ToList();
            foreach (var t in lista) t.AllowExpressions = false;
            try { return Compilar(report); }
            finally { foreach (var t in lista) t.AllowExpressions = true; }
        }

        // Se nem desligando todos compila limpo, há erro fora dos textos (script, filtro...):
        // a confirmação não se aplica — fica a indicação do FastReport.
        if (CompilarDesligando(candidatos) != null) return erros;

        // O menor prefixo candidatos[0..k] que, desligado junto com os culpados já achados,
        // compila limpo termina num culpado; os que faltam estão ANTES dele (o prefixo até k-1
        // não bastava). Por isso o limite superior encolhe a cada culpado encontrado.
        var culpados = new List<TextObjectBase>();
        var limite = candidatos.Count;
        // Teto: cada culpado custa ~log2(n) compilações; com muitos, o App estouraria o limite
        // de tempo. Os que passarem do teto ficam com a indicação do próprio FastReport.
        const int MaximoDeCulpados = 10;
        while (limite > 0 && culpados.Count < MaximoDeCulpados && CompilarDesligando(culpados) != null)
        {
            int baixo = 0, alto = limite - 1;
            while (baixo < alto)
            {
                var meio = (baixo + alto) / 2;
                var limpo = CompilarDesligando(culpados.Concat(candidatos.Take(meio + 1))) == null;
                if (limpo) alto = meio; else baixo = meio + 1;
            }
            culpados.Add(candidatos[baixo]);
            limite = baixo;
        }

        string Corpo(string linha)
        {
            var m = LinhaDeComponente.Match(linha);
            return m.Success ? linha.Substring(m.Length) : linha;
        }

        // Cada culpado compilado sozinho (os demais desligados): dá as linhas dele, inclusive
        // as que a cascata da compilação conjunta escondeu — todos aparecem de uma vez.
        // Se o teto foi atingido, sobram erros de componentes não confirmados: mantém as linhas
        // originais do FastReport além das confirmadas.
        var confirmouTudo = CompilarDesligando(culpados) == null;
        var resultado = linhas.Where(l => !LinhaDeComponente.IsMatch(l) || !confirmouTudo).ToList();
        foreach (var culpado in culpados)
        {
            var sozinho = CompilarDesligando(culpados.Where(c => c != culpado));
            if (sozinho == null) continue;
            resultado.AddRange(sozinho.Split('\n')
                .Select(x => x.Trim())
                .Where(x => x.Length > 0 && LinhaDeComponente.IsMatch(x))
                .Select(x => "(" + culpado.Name + "):" + Corpo(x)));
        }

        return string.Join("\n", resultado);
    }

    private static void ApontarDllsDoSistema(Report report, string pasta)
    {
        report.ReferencedAssemblies = report.ReferencedAssemblies
            .Select(r =>
            {
                var local = Path.Combine(pasta, Path.GetFileName(r));
                return File.Exists(local) ? local : r;
            })
            .ToArray();

        // Tipos do sistema usados como DataType das colunas também precisam ser carregáveis.
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var arquivo = Path.Combine(pasta, new AssemblyName(args.Name).Name + ".dll");
            return File.Exists(arquivo) ? Assembly.LoadFrom(arquivo) : null;
        };
    }
}
