using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Aliases de propósito: o namespace FastReport tem tipos com o mesmo nome de
// tipos do WinForms (ex.: Padding), então não importamos o namespace inteiro.
using FRReport = FastReport.Report;
using FRConfig = FastReport.Utils.Config;
using FRPreview = FastReport.Preview.PreviewControl;
using FRPdfExport = FastReport.Export.Pdf.PDFExport;

namespace RevisorFRX.Preview;

public sealed class PreviewForm : Form
{
    private readonly FRPreview _preview = new() { Dock = DockStyle.Fill };
    private readonly TextBox _log = new()
    {
        Dock = DockStyle.Bottom,
        Height = 110,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f)
    };
    private readonly Label _lblFile = new() { AutoSize = true, Text = "(nenhum .frx aberto)" };
    private readonly CheckBox _chkAuto = new() { Text = "Recarregar ao salvar", Checked = true, AutoSize = true };
    private readonly CheckBox _chkExemplo = new() { Text = "Dados de exemplo", AutoSize = true };
    private readonly Button _btnPdf = new() { Text = "Exportar PDF...", AutoSize = true, Enabled = false };

    private readonly FileSystemWatcher _watcher = new()
    {
        NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
    };

    // O designer salva em vários eventos seguidos; o debounce junta tudo em um reload.
    private readonly Timer _debounce = new() { Interval = 400 };

    private string? _frxPath;
    private FRReport? _current;

    public PreviewForm(string? initialPath)
    {
        Text = "RevisorFRX — Preview de layout";
        Width = 1200;
        Height = 820;
        KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;

        FRConfig.ReportSettings.ShowProgress = false;

        var btnOpen = new Button { Text = "Abrir .frx...", AutoSize = true };
        var btnReload = new Button { Text = "Recarregar (F5)", AutoSize = true };
        var btnDesigner = new Button { Text = "Designer (F6)", AutoSize = true };
        btnDesigner.Click += (_, _) => AbrirDesigner();
        btnOpen.Click += (_, _) => PickFile();
        btnReload.Click += (_, _) => Reload();
        _btnPdf.Click += (_, _) => ExportarPdf();

        _chkAuto.Margin = new Padding(10, 6, 0, 0);
        _chkExemplo.Margin = new Padding(10, 6, 0, 0);
        _chkExemplo.CheckedChanged += (_, _) => Reload();
        _lblFile.Margin = new Padding(12, 8, 0, 0);

        var aviso = new Label
        {
            AutoSize = true,
            ForeColor = Color.FromArgb(108, 117, 125),
            Margin = new Padding(16, 8, 0, 0),
            Text = "Modo layout: campos como [Dados.X] — ou valores fictícios com \"Dados de exemplo\""
        };

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(6)
        };
        top.Controls.AddRange(new Control[] { btnOpen, btnReload, btnDesigner, _btnPdf, _chkAuto, _chkExemplo, aviso, _lblFile });

        // Ordem importa no docking: o Fill entra primeiro.
        Controls.AddRange(new Control[] { _preview, _log, top });

        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (_chkAuto.Checked) Reload();
        };

        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Renamed += OnFileEvent;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5) Reload();
            else if (e.KeyCode == Keys.F6) AbrirDesigner();
        };

        FormClosed += (_, _) =>
        {
            _watcher.Dispose();
            _debounce.Dispose();
            _current?.Dispose();
        };

        Shown += (_, _) =>
        {
            if (!string.IsNullOrEmpty(initialPath)) OpenFile(initialPath!);
            else PickFile();
        };
    }

    // ---------------------------------------------------------------- arquivo

    private void PickFile()
    {
        using var dlg = new OpenFileDialog { Filter = "Relatórios FastReport (*.frx)|*.frx" };
        if (dlg.ShowDialog(this) == DialogResult.OK) OpenFile(dlg.FileName);
    }

    private void OpenFile(string path)
    {
        _frxPath = Path.GetFullPath(path);
        _lblFile.Text = _frxPath;
        Text = $"RevisorFRX — Preview de layout — {Path.GetFileName(_frxPath)}";

        // Observa a pasta inteira (e filtra no handler): designers costumam
        // salvar via arquivo temporário + rename.
        _watcher.EnableRaisingEvents = false;
        _watcher.Path = Path.GetDirectoryName(_frxPath);
        _watcher.Filter = "*.*";
        _watcher.EnableRaisingEvents = true;

        Reload();
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        // Roda em thread do pool: só reage a este relatório e volta pra UI.
        if (_frxPath == null || !IsHandleCreated) return;
        if (!string.Equals(e.FullPath, _frxPath, StringComparison.OrdinalIgnoreCase)) return;

        BeginInvoke((Action)(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        }));
    }

    // ---------------------------------------------------------------- preview

    private void Reload()
    {
        if (_frxPath == null) return;

        var total = Stopwatch.StartNew();
        try
        {
            // Prepara sem tocar no preview: se falhar, o preview continua mostrando o
            // relatório anterior, que segue vivo.
            var geracao = Geracao.Preparar(_frxPath, _chkExemplo.Checked, arquivoDeMarcas: null);
            Log(geracao.Resumo.ToString());
            if (geracao.MotivoSemExemplo != null)
                Log("⚠ Dados de exemplo indisponíveis — mostrando os nomes dos campos. Motivo: " + geracao.MotivoSemExemplo);

            var novo = geracao.Report;
            novo.Preview = _preview;
            novo.ShowPrepared();

            // Só agora o anterior pode ser descartado — antes disso o preview ainda
            // desenhava as páginas dele.
            var anterior = _current;
            _current = novo;
            anterior?.Dispose();

            _btnPdf.Enabled = true;
            Log($"OK  total {total.ElapsedMilliseconds} ms | páginas {_current.PreparedPages.Count}");
        }
        catch (Exception ex)
        {
            Log("ERRO " + Descrever(ex));
        }
    }

    // Erros de compilação do FastReport trazem os detalhes nas exceções internas.
    internal static string Descrever(Exception ex)
    {
        var partes = new System.Collections.Generic.List<string>();
        for (var e = ex; e != null; e = e.InnerException)
            partes.Add(e.Message.Trim());
        return string.Join(Environment.NewLine + "     → ", partes);
    }

    // ---------------------------------------------------------------- designer

    // Processo separado: o designer edita o arquivo real; ao salvar, o watcher deste
    // preview recarrega sozinho.
    private void AbrirDesigner()
    {
        if (_frxPath == null) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = $"--designer \"{_frxPath}\"",
                UseShellExecute = false
            });
            Log("Designer aberto — ao salvar, o preview recarrega.");
        }
        catch (Exception ex)
        {
            Log("ERRO ao abrir designer: " + Descrever(ex));
        }
    }

    // ---------------------------------------------------------------- PDF

    private void ExportarPdf()
    {
        if (_current == null || _frxPath == null) return;

        using var dlg = new SaveFileDialog
        {
            Filter = "PDF (*.pdf)|*.pdf",
            InitialDirectory = Path.GetDirectoryName(_frxPath),
            FileName = Path.GetFileNameWithoutExtension(_frxPath) + ".layout.pdf"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            using var pdf = new FRPdfExport();
            _current.Export(pdf, dlg.FileName);
            Log($"PDF salvo em {dlg.FileName}");
        }
        catch (Exception ex)
        {
            Log("ERRO ao exportar PDF: " + Descrever(ex));
        }
    }

    // ---------------------------------------------------------------- log

    private void Log(string message)
    {
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }
}
