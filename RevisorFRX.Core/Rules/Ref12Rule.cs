using System.Globalization;
using System.Xml.Linq;
using RevisorFRX.Core.Models;

namespace RevisorFRX.Core.Rules;

public class Ref12Rule
{
    private static readonly HashSet<string> BandasQueCrescem =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "DataBand",
            "GroupHeader",
            "ChildBand"
        };

    // Folga vertical mínima (mesma unidade do .frx) considerada "espaço reservado" para o texto crescer.
    private const double MargemMinima = 3.0;

    public List<RuleResult> Check(XDocument doc)
    {
        var results = new List<RuleResult>();

        CheckCanGrowInconsistente(doc, results);
        CheckSobreposicaoPorCoordenadas(doc, results);

        return results;
    }

    private void CheckCanGrowInconsistente(XDocument doc, List<RuleResult> results)
    {
        var textos = doc.Descendants()
            .Where(e => e.Name.LocalName == "TextObject");

        foreach (var texto in textos)
        {
            var canGrow = texto.Attribute("CanGrow")?.Value;
            var canShrink = texto.Attribute("CanShrink")?.Value;

            bool textoCresce = string.Equals(canGrow, "true", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(canShrink, "true", StringComparison.OrdinalIgnoreCase);

            if (!textoCresce) continue;

            var nome = texto.Attribute("Name")?.Value ?? "(sem nome)";

            foreach (var prop in new[] { "CanGrow", "CanShrink" })
            {
                var valorTexto = texto.Attribute(prop)?.Value;
                if (!string.Equals(valorTexto, "true", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Sobe na árvore até achar a banda mais próxima
                var banda = texto.Ancestors()
                    .FirstOrDefault(a => BandasQueCrescem.Contains(a.Name.LocalName));

                if (banda == null) continue;

                var valorBanda = banda.Attribute(prop)?.Value;
                if (string.Equals(valorBanda, "true", StringComparison.OrdinalIgnoreCase))
                    continue;

                var nomeBanda = banda.Attribute("Name")?.Value ?? banda.Name.LocalName;

                results.Add(new RuleResult
                {
                    RuleCode = "Ref-12",
                    Severity = Severity.Warning,
                    ComponentName = nome,
                    Message = $"TextObject tem {prop}=\"true\" mas a banda '{nomeBanda}' não.",
                    Detail = $"O TextObject '{nome}' pode crescer/encolher, mas a banda '{nomeBanda}' " +
                             $"não acompanha — o texto pode sobrepor componentes abaixo."
                });
            }
        }
    }

    private void CheckSobreposicaoPorCoordenadas(XDocument doc, List<RuleResult> results)
    {
        var bandas = doc.Descendants()
            .Where(e => e.Name.LocalName.EndsWith("Band", StringComparison.Ordinal));

        foreach (var banda in bandas)
        {
            // Se a banda já acompanha o crescimento, o espaço é ajustado em runtime — nada a checar aqui.
            var bandaCresce = string.Equals(banda.Attribute("CanGrow")?.Value, "true", StringComparison.OrdinalIgnoreCase);
            if (bandaCresce) continue;

            var objetos = banda.Elements()
                .Select(e => new PosicionavelInfo(
                    e,
                    ParseDouble(e.Attribute("Left")?.Value),
                    ParseDouble(e.Attribute("Top")?.Value),
                    ParseDouble(e.Attribute("Width")?.Value),
                    ParseDouble(e.Attribute("Height")?.Value)))
                .Where(o => o.Left.HasValue && o.Top.HasValue && o.Width.HasValue && o.Height.HasValue)
                .ToList();

            var nomeBanda = banda.Attribute("Name")?.Value ?? banda.Name.LocalName;

            foreach (var obj in objetos)
            {
                if (!string.Equals(obj.Element.Attribute("CanGrow")?.Value, "true", StringComparison.OrdinalIgnoreCase))
                    continue;

                var objLeft = obj.Left!.Value;
                var objRight = objLeft + obj.Width!.Value;
                var objBottom = obj.Top!.Value + obj.Height!.Value;

                var maisProximoAbaixo = objetos
                    .Where(o => !ReferenceEquals(o.Element, obj.Element))
                    .Where(o => o.Top!.Value > obj.Top!.Value)
                    .Where(o => SobrepoeHorizontalmente(objLeft, objRight, o.Left!.Value, o.Left!.Value + o.Width!.Value))
                    .OrderBy(o => o.Top!.Value)
                    .FirstOrDefault();

                if (maisProximoAbaixo == null) continue;

                var folga = maisProximoAbaixo.Top!.Value - objBottom;
                if (folga >= MargemMinima) continue;

                var nomeObj = obj.Element.Attribute("Name")?.Value ?? "(sem nome)";
                var nomeAbaixo = maisProximoAbaixo.Element.Attribute("Name")?.Value ?? "(sem nome)";

                results.Add(new RuleResult
                {
                    RuleCode = "Ref-12",
                    Severity = Severity.Warning,
                    ComponentName = nomeObj,
                    Message = $"'{nomeObj}' pode crescer e sobrepor '{nomeAbaixo}' na banda '{nomeBanda}'.",
                    Detail = $"'{nomeObj}' tem CanGrow=\"true\" e está a apenas {folga:F1} unidade(s) de " +
                             $"'{nomeAbaixo}', que ocupa a mesma coluna horizontal logo abaixo — sem margem " +
                             $"reservada para o crescimento, e a banda '{nomeBanda}' não tem CanGrow habilitado " +
                             $"para acomodar isso."
                });
            }
        }
    }

    private static bool SobrepoeHorizontalmente(double left1, double right1, double left2, double right2) =>
        left1 < right2 && left2 < right1;

    private static double? ParseDouble(string? valor) =>
        double.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out var resultado)
            ? resultado
            : null;

    private sealed record PosicionavelInfo(XElement Element, double? Left, double? Top, double? Width, double? Height);
}
