using System;
using System.IO;
using System.Windows.Forms;

namespace RevisorFRX.Preview;

internal static class Program
{
    /// <summary>
    /// Uso:
    ///   RevisorFRX.Preview.exe [relatorio.frx]
    ///       janela de preview (sem argumento: seletor de arquivo)
    ///
    ///   RevisorFRX.Preview.exe --pdf relatorio.frx saida.pdf [--marcas marcas.tsv]
    ///       gera o PDF do layout sem janela (botões 📄 e "Ver no layout" do RevisorFRX).
    ///       Com saida.png (ou .jpg), gera imagens — uma por página.
    ///       --marcas pinta os componentes com achados (ver Marcas.cs).
    ///       --dados-exemplo preenche os campos com valores de exemplo (ver DadosExemplo.cs).
    ///       Saída 0 = ok, 1 = erro (mensagem em "saida.pdf.erro.txt"); objetos retirados ou
    ///       marcas sem componente correspondente vão para "saida.pdf.aviso.txt".
    ///
    ///   RevisorFRX.Preview.exe --designer relatorio.frx [--selecionar NomeDoComponente]
    ///       abre no Designer do FastReport, com o componente selecionado.
    ///
    ///   RevisorFRX.Preview.exe --compilar relatorio.frx saida.txt [--dlls pasta]
    ///       compila script e expressões como o sistema faz (ver Compilacao.cs).
    ///       Saída 0 = compilou, 2 = erros de compilação, 1 = outra falha.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 3 && args[0] == "--pdf")
            return ExportarPdf(args[1], args[2], Opcao(args, "--marcas"), Array.IndexOf(args, "--dados-exemplo") >= 0);

        if (args.Length >= 3 && args[0] == "--compilar")
            return Compilacao.Verificar(args[1], args[2], Opcao(args, "--dlls"));

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args.Length >= 2 && args[0] == "--designer")
        {
            try
            {
                Designer.Abrir(args[1], Opcao(args, "--selecionar"));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(PreviewForm.Descrever(ex), "RevisorFRX — Designer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        Application.Run(new PreviewForm(args.Length > 0 ? args[0] : null));
        return 0;
    }

    private static string? Opcao(string[] args, string nome)
    {
        var i = Array.IndexOf(args, nome);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static int ExportarPdf(string frxPath, string pdfPath, string? arquivoDeMarcas, bool dadosExemplo)
    {
        try
        {
            FastReport.Utils.Config.ReportSettings.ShowProgress = false;

            using var geracao = Geracao.Preparar(frxPath, dadosExemplo, arquivoDeMarcas);
            var report = geracao.Report;

            // Formato pela extensão: .png/.jpg geram imagem (uma por página) — útil para
            // miniaturas e para testar fora do Windows (o PDFExport usa usp10.dll do Windows).
            var extensao = Path.GetExtension(pdfPath).ToLowerInvariant();
            using FastReport.Export.ExportBase exportacao = extensao is ".png" or ".jpg" or ".jpeg"
                ? new FastReport.Export.Image.ImageExport
                {
                    ImageFormat = extensao == ".png"
                        ? FastReport.Export.Image.ImageExportFormat.Png
                        : FastReport.Export.Image.ImageExportFormat.Jpeg,
                    SeparateFiles = true,
                    Resolution = 96
                }
                : new FastReport.Export.Pdf.PDFExport();
            report.Export(exportacao, pdfPath);

            var aviso = geracao.Aviso();
            if (aviso.Length > 0)
                File.WriteAllText(pdfPath + ".aviso.txt", aviso);

            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(pdfPath + ".erro.txt", PreviewForm.Descrever(ex));
                // Pilha completa à parte: a mensagem curta vai para a tela, o detalhe para diagnóstico.
                File.WriteAllText(pdfPath + ".erro.detalhe.txt", ex.ToString());
            }
            catch { /* sem onde gravar o erro: o código de saída já indica a falha */ }
            return 1;
        }
    }
}
