using System.Text.RegularExpressions;
using RevisorFRX.Core.Models;

namespace RevisorFRX.Core.Services;

/// <summary>
/// Interpreta a saída de "RevisorFRX.Preview.exe --compilar" (a mensagem do CompilerException
/// do FastReport) como achados da regra Comp-1.
///
/// Formatos de linha produzidos pelo FastReport 2022 (AssemblyDescriptor):
///   (Componente): Error CS0103: ...      erro numa expressão daquele componente
///   (linha,coluna): Error CS1002: ...    erro no ScriptText
/// "Error" vem localizado (Res.Get("Messages,Error")), por isso não é fixado na regex.
/// </summary>
public static class FastReportCompilerOutput
{
    public const string RuleCode = "Comp-1";

    private static readonly Regex LinhaScript =
        new(@"^\((?<linha>\d+),(?<coluna>\d+)\):\s*\S+\s+(?<codigo>CS\d{4}):\s*(?<msg>.*)$", RegexOptions.Compiled);

    private static readonly Regex LinhaComponente =
        new(@"^\((?<obj>[^()]*)\):\s*\S+\s+(?<codigo>CS\d{4}):\s*(?<msg>.*)$", RegexOptions.Compiled);

    // Erros que, fora do sistema, indicam falta de DLL do sistema — não defeito do relatório:
    // CS0006 metadata não encontrado, CS0012 tipo em assembly não referenciado,
    // CS0246/CS0234 tipo ou namespace não encontrado.
    private static readonly HashSet<string> CodigosDeAmbiente =
        new(StringComparer.Ordinal) { "CS0006", "CS0012", "CS0246", "CS0234" };

    // Avisos do compilador C#, não erros. O FastReport 2022 falha com qualquer item em
    // CompilerResults.Errors (AssemblyDescriptor.InternalCompile: Errors.Count != 0); conforme
    // o provider (ex.: Mono), avisos entram nessa lista. Modelos em produção que compilam no
    // sistema geram esses códigos fora dele (Intimação: CS0472 em "long != null") — ignorados
    // para a Comp-1 acusar só o que de fato quebra.
    private static readonly HashSet<string> CodigosDeAviso = new(StringComparer.Ordinal)
    {
        "CS0078", "CS0105", "CS0108", "CS0109", "CS0114", "CS0162", "CS0164", "CS0168", "CS0169",
        "CS0183", "CS0184", "CS0197", "CS0219", "CS0251", "CS0252", "CS0253", "CS0278", "CS0414",
        "CS0429", "CS0464", "CS0465", "CS0469", "CS0472", "CS0612", "CS0618", "CS0628", "CS0642",
        "CS0649", "CS0652", "CS0659", "CS0660", "CS0661", "CS0665", "CS0672", "CS0675", "CS0693",
        "CS0728", "CS1030", "CS1058", "CS1522", "CS1587", "CS1591", "CS1717", "CS1718", "CS1720",
        "CS1762", "CS1998", "CS4014"
    };

    public static List<RuleResult> Interpretar(string saida, bool temDllsDoSistema)
    {
        var resultados = new List<RuleResult>();
        if (string.IsNullOrWhiteSpace(saida)) return resultados;

        if (saida.StartsWith("ERRO\t", StringComparison.Ordinal))
        {
            resultados.Add(new RuleResult
            {
                RuleCode = RuleCode,
                Severity = Severity.Warning,
                ComponentName = "Compilação",
                Message = "Não foi possível compilar o relatório para verificação.",
                Detail = saida[5..].Trim()
            });
            return resultados;
        }

        var ambiente = new List<string>();
        // O FastReport repete a linha quando o mesmo erro aparece em várias expressões do mesmo
        // componente ("[A/B] e [A/C]") — sem linha/coluna, as cópias são idênticas.
        var vistos = new HashSet<string>(StringComparer.Ordinal);

        foreach (var bruta in saida.Split('\n'))
        {
            var linha = bruta.Trim();
            if (linha.Length == 0) continue;

            string componente, codigo, msg, onde;
            var m = LinhaScript.Match(linha);
            if (m.Success)
            {
                componente = "ScriptText";
                codigo = m.Groups["codigo"].Value;
                msg = m.Groups["msg"].Value;
                onde = $"ScriptText, linha {m.Groups["linha"].Value}, coluna {m.Groups["coluna"].Value}";
            }
            else if ((m = LinhaComponente.Match(linha)).Success)
            {
                componente = m.Groups["obj"].Value;
                codigo = m.Groups["codigo"].Value;
                msg = m.Groups["msg"].Value;
                onde = $"expressão do componente {componente}";
            }
            else
            {
                resultados.Add(new RuleResult
                {
                    RuleCode = RuleCode,
                    Severity = Severity.Error,
                    ComponentName = "Compilação",
                    Message = "Erro de compilação do FastReport.",
                    Detail = linha
                });
                continue;
            }

            if (CodigosDeAviso.Contains(codigo)) continue;
            if (!vistos.Add($"{onde}\n{codigo}\n{msg}")) continue;

            // Sem as DLLs do sistema, esses erros são esperados — agrupa num aviso só.
            if (!temDllsDoSistema && CodigosDeAmbiente.Contains(codigo))
            {
                ambiente.Add($"{codigo}: {msg}");
                continue;
            }

            resultados.Add(new RuleResult
            {
                RuleCode = RuleCode,
                Severity = Severity.Error,
                ComponentName = componente,
                Message = $"Não compila ({codigo}): {msg}",
                Detail = $"Erro do compilador do FastReport em {onde} — o sistema falharia ao gerar este relatório."
            });
        }

        if (ambiente.Count > 0)
        {
            var distintos = ambiente.Distinct().ToList();
            resultados.Add(new RuleResult
            {
                RuleCode = RuleCode,
                Severity = Severity.Warning,
                ComponentName = "ScriptText",
                Message = "Script usa tipos do sistema — compilação completa exige as DLLs do sistema (⚙ → DLLs do sistema).",
                Detail = string.Join(" | ", distintos.Take(3)) + (distintos.Count > 3 ? $" (+{distintos.Count - 3})" : "")
            });
        }

        return resultados;
    }
}
