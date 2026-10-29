using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using FastReport;

namespace RevisorFRX.Preview;

/// <summary>
/// Pinta no layout os componentes apontados pelas regras do RevisorFRX: borda e fundo
/// translúcido na cor da severidade, e uma etiqueta com os códigos das regras no canto.
/// Aplicado depois do modo layout, em memória.
///
/// Arquivo de marcas (gerado pelo RevisorFRX): uma linha por achado,
///   Componente \t Regra \t Severidade(Error|Warning|Info)
/// </summary>
internal static class Marcas
{
    private static readonly Color CorErro = Color.FromArgb(220, 53, 69);
    private static readonly Color CorAviso = Color.FromArgb(253, 126, 20);
    private static readonly Color CorInfo = Color.FromArgb(13, 110, 253);

    // Classe, não record: records exigem IsExternalInit, ausente no .NET Framework 4.8.
    private sealed class Marca
    {
        public Marca(string componente, string regra, string severidade)
        {
            Componente = componente;
            Regra = regra;
            Severidade = severidade;
        }

        public string Componente { get; }
        public string Regra { get; }
        public string Severidade { get; }
    }

    /// <returns>Componentes citados no arquivo que não existem no layout (ex.: "Script").</returns>
    public static List<string> Aplicar(Report report, string arquivoDeMarcas)
    {
        var marcas = File.ReadAllLines(arquivoDeMarcas)
            .Select(l => l.Split('\t'))
            .Where(p => p.Length >= 3 && p[0].Length > 0)
            .Select(p => new Marca(p[0], p[1], p[2]))
            .ToList();

        var naoLocalizados = new List<string>();
        var contador = 0;

        foreach (var grupo in marcas.GroupBy(m => m.Componente, StringComparer.Ordinal))
        {
            if (report.FindObject(grupo.Key) is not ReportComponentBase componente)
            {
                naoLocalizados.Add(grupo.Key);
                continue;
            }

            var cor = grupo.Any(m => m.Severidade == "Error") ? CorErro
                    : grupo.Any(m => m.Severidade == "Warning") ? CorAviso
                    : CorInfo;

            componente.Border.Lines = BorderLines.All;
            componente.Border.Color = cor;
            componente.Border.Width = 2;
            componente.Fill = new SolidFill(Color.FromArgb(45, cor));

            // Etiqueta só dentro de bandas — em células de tabela não cabe outro objeto.
            if (componente.Parent is not BandBase banda) continue;

            var regras = string.Join(" · ", grupo.Select(m => m.Regra).Distinct());
            var etiqueta = new TextObject
            {
                Name = $"RevisorFRX_Marca{++contador}",
                Left = componente is BandBase ? 0 : componente.Left,
                Top = componente is BandBase ? 0 : componente.Top,
                Width = Math.Max(30, regras.Length * 5.2f + 6),
                Height = 11,
                Text = regras,
                AllowExpressions = false,
                Font = new Font("Arial", 6f, FontStyle.Bold),
                TextColor = Color.White,
                Fill = new SolidFill(cor),
                WordWrap = false,
                Padding = new System.Windows.Forms.Padding(2, 0, 2, 0)
            };
            etiqueta.Parent = banda;
        }

        return naoLocalizados;
    }
}
