using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FastReport;

namespace RevisorFRX.Preview;

/// <summary>
/// Carrega e prepara (gera as páginas) um relatório no modo layout, com dados de exemplo e
/// marcas opcionais. Usado pela janela de preview e pelo modo --pdf, para os dois se
/// comportarem igual.
///
/// Dados de exemplo são "melhor esforço": uma expressão que o relatório só consegue calcular
/// no sistema (campo que não existe no Dictionary, função do script, valor que estoura uma
/// função de texto) derruba a geração. Nesse caso o relatório é refeito no modo nomes
/// ([Dados.X]) e o motivo vai para o resultado — o usuário vê o layout em vez de um erro.
/// </summary>
internal static class Geracao
{
    public sealed class Resultado : IDisposable
    {
        public Report Report { get; set; } = null!;
        public LayoutMode.Resumo Resumo { get; set; } = null!;
        public List<string> NaoLocalizados { get; set; } = new();

        /// <summary>Preenchido quando os dados de exemplo falharam e o modo nomes foi usado.</summary>
        public string? MotivoSemExemplo { get; set; }

        public void Dispose() => Report.Dispose();

        public string Aviso()
        {
            var partes = new List<string>();
            if (MotivoSemExemplo != null)
                partes.Add("Dados de exemplo indisponíveis para este relatório — gerado com os nomes dos campos. Motivo: " + MotivoSemExemplo);
            if (Resumo.Removidos.Count > 0 || Resumo.Pendentes.Count > 0)
                partes.Add(Resumo.ToString());
            if (NaoLocalizados.Count > 0)
                partes.Add("Achados sem componente no layout (não marcados): " + string.Join(", ", NaoLocalizados));
            return string.Join(Environment.NewLine + Environment.NewLine, partes);
        }
    }

    public static Resultado Preparar(string frxPath, bool dadosExemplo, string? arquivoDeMarcas)
    {
        LimparTemporariosAntigos();

        if (!dadosExemplo)
            return PrepararUmaVez(frxPath, comExemplo: false, comFuncoes: false, arquivoDeMarcas);

        // Recuo em três níveis: com funções padrão → só caminhos simples → nomes dos campos.
        // Uma função pode estourar com o valor fictício (ex.: Substring além do tamanho).
        try
        {
            return PrepararUmaVez(frxPath, comExemplo: true, comFuncoes: true, arquivoDeMarcas);
        }
        catch
        {
            // tenta sem as funções
        }

        try
        {
            return PrepararUmaVez(frxPath, comExemplo: true, comFuncoes: false, arquivoDeMarcas);
        }
        catch (Exception ex)
        {
            var semExemplo = PrepararUmaVez(frxPath, comExemplo: false, comFuncoes: false, arquivoDeMarcas);
            semExemplo.MotivoSemExemplo = PreviewForm.Descrever(ex).Split('\n')[0].Trim();
            return semExemplo;
        }
    }

    private static Resultado PrepararUmaVez(string frxPath, bool comExemplo, bool comFuncoes, string? arquivoDeMarcas)
    {
        var report = new Report();
        try
        {
            Carregar(report, frxPath);

            // Dados de exemplo antes do modo layout: o RegisterData precisa do Dictionary intacto.
            var assemblyExemplo = comExemplo ? DadosExemplo.Registrar(report) : null;
            var resumo = LayoutMode.Aplicar(report, assemblyExemplo, comFuncoes);
            var naoLocalizados = arquivoDeMarcas != null && File.Exists(arquivoDeMarcas)
                ? Marcas.Aplicar(report, arquivoDeMarcas)
                : new List<string>();

            report.Prepare();
            return new Resultado { Report = report, Resumo = resumo, NaoLocalizados = naoLocalizados };
        }
        catch
        {
            report.Dispose();
            throw;
        }
    }

    // Logo depois de salvar no designer, o arquivo pode ficar travado por uma fração de segundo.
    private static void Carregar(Report report, string frxPath)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                report.Load(frxPath);
                return;
            }
            catch (IOException) when (tentativa < 4)
            {
                System.Threading.Thread.Sleep(200);
            }
        }
    }

    // %TEMP%\RevisorFRX acumula PDFs, imagens e as DLLs das classes de exemplo. Apaga o que tem
    // mais de 1 dia; arquivo em uso (PDF aberto no leitor, DLL carregada) fica para a próxima.
    private static void LimparTemporariosAntigos()
    {
        try
        {
            var pasta = Path.Combine(Path.GetTempPath(), "RevisorFRX");
            if (!Directory.Exists(pasta)) return;
            var limite = DateTime.Now.AddDays(-1);
            foreach (var arquivo in Directory.GetFiles(pasta).Where(f => File.GetLastWriteTime(f) < limite))
            {
                try { File.Delete(arquivo); }
                catch { /* em uso */ }
            }
        }
        catch
        {
            // Limpeza é conveniência — nunca impede a geração.
        }
    }
}
