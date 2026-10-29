namespace RevisorFRX.Core.Models;

public class DictionaryOptimizationResult
{
    /// <summary>Conteúdo do .frx otimizado. Fora dos trechos removidos, é idêntico ao original.</summary>
    public string Content { get; init; } = "";

    public long OriginalBytes { get; init; }
    public long OptimizedBytes { get; init; }

    public int ColumnsBefore { get; init; }
    public int ColumnsAfter { get; init; }

    public int DataSourcesBefore { get; init; }
    public int DataSourcesAfter { get; init; }

    /// <summary>Caminhos do Dictionary referenciados pelo relatório (o que foi preservado).</summary>
    public List<string> ReferencedPaths { get; init; } = [];

    /// <summary>
    /// Resultados de regra que aparecem no arquivo otimizado mas não no original.
    /// Não vazio = a otimização quebraria alguma referência; a cópia não deve ser salva.
    /// </summary>
    public List<RuleResult> Regressions { get; init; } = [];

    /// <summary>Avisos de acesso dinâmico no script que a análise estática não consegue garantir.</summary>
    public List<string> Warnings { get; init; } = [];

    public bool HasChanges => ColumnsAfter < ColumnsBefore || DataSourcesAfter < DataSourcesBefore;
}
