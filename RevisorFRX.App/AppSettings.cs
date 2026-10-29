using System.Text.Json;

namespace RevisorFRX.App;

/// <summary>
/// Preferências do usuário, em %APPDATA%\RevisorFRX\settings.json — não ao lado do .exe,
/// porque a pasta do RevisorFRX pode estar num compartilhamento só de leitura.
/// </summary>
internal sealed class AppSettings
{
    /// <summary>
    /// Caminho do RevisorFRX.Preview.exe. Vazio = automático: subpasta Preview\ ao lado
    /// do RevisorFRX.exe (ou o próprio diretório do RevisorFRX.exe).
    /// </summary>
    public string PreviewExePath { get; set; } = "";

    /// <summary>
    /// Pasta com as DLLs do sistema que os scripts dos relatórios referenciam. Usada pela
    /// Comp-1: sem ela, scripts que usam tipos do sistema não compilam fora dele.
    /// </summary>
    public string DllsSistemaPath { get; set; } = "";

    private static string Caminho => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RevisorFRX", "settings.json");

    public static AppSettings Carregar()
    {
        try
        {
            if (File.Exists(Caminho))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Caminho)) ?? new AppSettings();
        }
        catch
        {
            // Arquivo corrompido ou ilegível: segue com os padrões em vez de impedir a abertura.
        }
        return new AppSettings();
    }

    public void Salvar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
        File.WriteAllText(Caminho, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Candidatos automáticos, em ordem de preferência.</summary>
    public static string[] CaminhosPadraoDoPreview() =>
    [
        Path.Combine(AppContext.BaseDirectory, "Preview", "RevisorFRX.Preview.exe"),
        Path.Combine(AppContext.BaseDirectory, "RevisorFRX.Preview.exe")
    ];

    /// <summary>O executável do preview a usar, ou null se não for encontrado.</summary>
    public string? LocalizarPreview()
    {
        if (!string.IsNullOrWhiteSpace(PreviewExePath))
            return File.Exists(PreviewExePath) ? PreviewExePath : null;

        return CaminhosPadraoDoPreview().FirstOrDefault(File.Exists);
    }
}
