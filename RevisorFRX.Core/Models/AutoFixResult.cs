namespace RevisorFRX.Core.Models;

public class AutoFixResult
{
    /// <summary>Conteúdo corrigido. Fora das tags alteradas, é idêntico ao original.</summary>
    public string Content { get; init; } = "";

    /// <summary>O que foi corrigido, uma linha por correção ("[Format-6] Text12: TextRenderType=HtmlTags").</summary>
    public List<string> Aplicadas { get; init; } = [];

    /// <summary>Achados que não puderam ser corrigidos automaticamente, com o motivo.</summary>
    public List<string> NaoAplicadas { get; init; } = [];

    /// <summary>
    /// Achados que aparecem na cópia corrigida e não no original. Não vazio = a correção
    /// causou outro problema; a cópia não deve ser salva.
    /// </summary>
    public List<RuleResult> Regressions { get; init; } = [];

    /// <summary>Achados que deveriam ter sumido com a correção e continuam lá.</summary>
    public List<RuleResult> NaoResolvidos { get; init; } = [];

    public bool HasChanges => Aplicadas.Count > 0;
}
