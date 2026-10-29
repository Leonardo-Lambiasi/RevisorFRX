using System.Xml.Linq;

namespace RevisorFRX.Core.Services;

/// <summary>
/// Localiza no TEXTO original do .frx a posição de cada elemento do XDocument.
///
/// Base de toda edição "cirúrgica" do RevisorFRX (otimizar o Dictionary, corrigir atributos):
/// o XDocument decide O QUE mudar; a mudança é feita no texto, que fora dos trechos
/// alterados fica idêntico byte a byte. Regravar o XML pelo .NET trocaria escapes
/// (&amp;#13;&amp;#10; → &amp;#xD;&amp;#xA;), aspas e quebras de linha — e o parser próprio do
/// FastReport não é garantido para essas variações.
/// </summary>
internal static class FrxTagScanner
{
    /// <param name="AberturaInicio">Índice do '&lt;' da tag de abertura.</param>
    /// <param name="AberturaFim">Índice logo após o '&gt;' da tag de abertura.</param>
    /// <param name="ElementoFim">Índice logo após o '&gt;' da tag de fechamento (= AberturaFim se autofechado).</param>
    internal readonly record struct PosicaoElemento(int AberturaInicio, int AberturaFim, int ElementoFim, bool AutoFechado);

    /// <summary>
    /// Percorre as tags na mesma ordem em que o XDocument enumera os elementos
    /// (DescendantsAndSelf = ordem das tags de abertura). Pula comentários, CDATA e
    /// &lt;?...?&gt;/&lt;!...&gt;; respeita aspas (atributo pode conter '&gt;', nunca '&lt;').
    /// Lança se a contagem não bater — melhor não editar do que editar o lugar errado.
    /// </summary>
    internal static Dictionary<XElement, PosicaoElemento> Mapear(string texto, XElement raizDoDocumento)
    {
        var elementos = raizDoDocumento.DescendantsAndSelf().ToList();
        var posicoes = new Dictionary<XElement, PosicaoElemento>(elementos.Count);
        var pilha = new Stack<(XElement Elemento, int Inicio, int FimAbertura)>();
        var proximo = 0;
        var i = 0;

        while ((i = texto.IndexOf('<', i)) >= 0)
        {
            if (string.CompareOrdinal(texto, i, "<!--", 0, 4) == 0)
            {
                i = texto.IndexOf("-->", i, StringComparison.Ordinal) + 3;
                continue;
            }
            if (string.CompareOrdinal(texto, i, "<![CDATA[", 0, 9) == 0)
            {
                i = texto.IndexOf("]]>", i, StringComparison.Ordinal) + 3;
                continue;
            }
            if (texto[i + 1] is '?' or '!')
            {
                i = texto.IndexOf('>', i) + 1;
                continue;
            }

            var fimDaTag = FimDaTag(texto, i);

            if (texto[i + 1] == '/')
            {
                var (elemento, inicio, fimAbertura) = pilha.Pop();
                posicoes[elemento] = new PosicaoElemento(inicio, fimAbertura, fimDaTag + 1, AutoFechado: false);
            }
            else
            {
                var elemento = elementos[proximo++];
                if (texto[fimDaTag - 1] == '/')
                    posicoes[elemento] = new PosicaoElemento(i, fimDaTag + 1, fimDaTag + 1, AutoFechado: true);
                else
                    pilha.Push((elemento, i, fimDaTag + 1));
            }

            i = fimDaTag + 1;
        }

        if (proximo != elementos.Count || pilha.Count != 0)
            throw new InvalidOperationException(
                "Estrutura do .frx não reconhecida ao localizar as tags — nenhuma alteração foi feita.");

        return posicoes;
    }

    private static int FimDaTag(string texto, int inicio)
    {
        char? aspas = null;
        for (var i = inicio + 1; i < texto.Length; i++)
        {
            var c = texto[i];
            if (aspas != null)
            {
                if (c == aspas) aspas = null;
            }
            else if (c is '"' or '\'') aspas = c;
            else if (c == '>') return i;
        }
        throw new InvalidOperationException("Tag XML sem fechamento no .frx.");
    }

    /// <summary>Aplica substituições [Inicio, Fim) → Novo, sem sobreposição, sobre o texto original.</summary>
    internal static string Aplicar(string texto, IEnumerable<(int Inicio, int Fim, string Novo)> trocas)
    {
        var sb = new System.Text.StringBuilder(texto.Length);
        var cursor = 0;
        foreach (var (inicio, fim, novo) in trocas.OrderBy(t => t.Inicio))
        {
            if (inicio < cursor)
                throw new InvalidOperationException("Edições sobrepostas no .frx — nenhuma alteração foi feita.");
            sb.Append(texto, cursor, inicio - cursor).Append(novo);
            cursor = fim;
        }
        sb.Append(texto, cursor, texto.Length - cursor);
        return sb.ToString();
    }
}
