using System.Diagnostics;
using RevisorFRX.Core.Models;
using RevisorFRX.Core.Services;

namespace RevisorFRX.App;

/// <summary>
/// Chama o RevisorFRX.Preview.exe (net48, FastReport real) nos modos sem janela.
/// Arquivos temporários ficam em %TEMP%\RevisorFRX.
/// </summary>
internal static class PreviewRunner
{
    public static string PastaTemporaria
    {
        get
        {
            var pasta = Path.Combine(Path.GetTempPath(), "RevisorFRX");
            Directory.CreateDirectory(pasta);
            return pasta;
        }
    }

    /// <returns>Código de saída, ou null se passou do limite (o processo é encerrado).</returns>
    public static async Task<int?> ExecutarAsync(string exe, string argumentos, TimeSpan limite,
        CancellationToken token = default)
    {
        using var processo = Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = argumentos,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        })!;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(limite);
        try
        {
            await processo.WaitForExitAsync(cts.Token);
            return processo.ExitCode;
        }
        catch (OperationCanceledException)
        {
            // Árvore inteira: no Windows o FastReport compila chamando o csc.exe como filho.
            try { processo.Kill(entireProcessTree: true); } catch { /* já terminou */ }
            if (token.IsCancellationRequested) throw;
            return null;
        }
    }

    /// <summary>Abre o designer sem esperar (processo independente).</summary>
    public static void AbrirDesigner(string exe, string frxPath, string? componente)
    {
        var args = $"--designer \"{frxPath}\"";
        if (!string.IsNullOrEmpty(componente))
            args += $" --selecionar \"{componente}\"";

        using var _ = Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = args,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        });
    }

    /// <summary>
    /// Regra Comp-1: compila com o FastReport. Devolve os achados (vazio = compilou).
    /// </summary>
    public static async Task<List<RuleResult>> CompilarAsync(string exe, string frxPath, string? pastaDlls,
        CancellationToken token = default)
    {
        var saida = Path.Combine(PastaTemporaria, $"compilar.{Guid.NewGuid():N}.txt");
        var args = $"--compilar \"{frxPath}\" \"{saida}\"";
        var temDlls = !string.IsNullOrWhiteSpace(pastaDlls) && Directory.Exists(pastaDlls);
        if (temDlls)
            args += $" --dlls \"{pastaDlls!.TrimEnd('\\')}\"";

        try
        {
            var codigo = await ExecutarAsync(exe, args, TimeSpan.FromMinutes(2), token);
            if (codigo == null)
                return [Aviso("A compilação passou de 2 minutos e foi interrompida.")];

            var texto = File.Exists(saida) ? await File.ReadAllTextAsync(saida, token) : "";
            if (codigo != 0 && texto.Length == 0)
                return [Aviso($"O módulo de compilação terminou com código {codigo} sem detalhes.")];

            return FastReportCompilerOutput.Interpretar(texto, temDlls);
        }
        finally
        {
            try { File.Delete(saida); } catch { /* temporário */ }
        }

        static RuleResult Aviso(string msg) => new()
        {
            RuleCode = FastReportCompilerOutput.RuleCode,
            Severity = Severity.Warning,
            ComponentName = "Compilação",
            Message = msg
        };
    }
}
