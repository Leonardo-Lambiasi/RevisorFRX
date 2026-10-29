using RevisorFRX.Core.Models;
using RevisorFRX.Core.Services;

namespace RevisorFRX.App;

public class OtimizarForm : Form
{
    private const string Titulo = "Otimizar Dictionary";

    private readonly string _filePath;
    private string? _conteudo;
    private bool _temBom;

    // Cada recálculo incrementa a versão; resultado de uma versão antiga é descartado.
    private int _versaoPrevia;

    private readonly NumericUpDown _nudDepth;
    private readonly CheckBox _chkValidation;
    private readonly Label _lblPrevia;
    private readonly Button _btnSalvar;
    private readonly Button _btnRestaurar;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 250 };

    public OtimizarForm(string filePath)
    {
        _filePath = filePath;

        SuspendLayout();

        Text = Titulo;
        ClientSize = new Size(480, 330);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(248, 249, 250);

        var titleLabel = new Label
        {
            Text = "Otimizar Dictionary",
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            Location = new Point(16, 12),
            AutoSize = true,
            ForeColor = Color.FromArgb(33, 37, 41)
        };

        var subtitleLabel = new Label
        {
            Text = Path.GetFileName(filePath),
            Location = new Point(16, 36),
            Size = new Size(448, 18),
            AutoEllipsis = true,
            ForeColor = Color.Gray
        };

        var lblDepth = new Label
        {
            Text = "Profundidade máxima:",
            Location = new Point(16, 74),
            AutoSize = true
        };

        _nudDepth = new NumericUpDown
        {
            Location = new Point(160, 71),
            Size = new Size(55, 23),
            Minimum = 0,
            Maximum = 15,
            Value = SchemaExtractorOptions.Default.MaxDepth
        };

        var lblDepthHint = new Label
        {
            Text = "0 = manter só os campos usados",
            Location = new Point(225, 74),
            AutoSize = true,
            ForeColor = Color.Gray
        };

        _chkValidation = new CheckBox
        {
            Text = "Remover ramos ValidationResult (infraestrutura, nunca usados no layout)",
            Location = new Point(16, 104),
            AutoSize = true,
            Checked = true
        };

        var lblInfo = new Label
        {
            Text = "Campos usados pelo relatório são sempre mantidos, em qualquer profundidade. " +
                   "Os demais ficam se estiverem dentro do limite — continuam disponíveis no designer. " +
                   "O arquivo original não é alterado.",
            Location = new Point(16, 132),
            Size = new Size(448, 46),
            ForeColor = Color.FromArgb(73, 80, 87)
        };

        var grpPrevia = new GroupBox
        {
            Text = "Prévia",
            Location = new Point(16, 182),
            Size = new Size(448, 94),
            Font = Font
        };

        _lblPrevia = new Label
        {
            Text = "Carregando arquivo...",
            Location = new Point(10, 20),
            Size = new Size(428, 68),
            ForeColor = Color.FromArgb(33, 37, 41)
        };
        grpPrevia.Controls.Add(_lblPrevia);

        _btnRestaurar = new Button
        {
            Text = "Restaurar padrão",
            Location = new Point(16, 288),
            Size = new Size(130, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        _btnRestaurar.FlatAppearance.BorderSize = 0;
        _btnRestaurar.Click += (_, _) =>
        {
            _nudDepth.Value = SchemaExtractorOptions.Default.MaxDepth;
            _chkValidation.Checked = true;
        };

        _btnSalvar = new Button
        {
            Text = "💾 Salvar cópia...",
            Location = new Point(244, 288),
            Size = new Size(134, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(25, 135, 84),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Enabled = false
        };
        _btnSalvar.FlatAppearance.BorderSize = 0;
        _btnSalvar.Click += BtnSalvar_Click;

        var btnCancelar = new Button
        {
            Text = "Cancelar",
            Location = new Point(384, 288),
            Size = new Size(80, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            DialogResult = DialogResult.Cancel
        };
        btnCancelar.FlatAppearance.BorderSize = 0;
        CancelButton = btnCancelar;

        Controls.AddRange(new Control[]
        {
            titleLabel, subtitleLabel, lblDepth, _nudDepth, lblDepthHint, _chkValidation,
            lblInfo, grpPrevia, _btnRestaurar, _btnSalvar, btnCancelar
        });

        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            AtualizarPrevia();
        };
        _nudDepth.ValueChanged += (_, _) => AgendarPrevia();
        _chkValidation.CheckedChanged += (_, _) => AgendarPrevia();

        Shown += async (_, _) => await CarregarAsync();
        FormClosed += (_, _) => _debounce.Dispose();

        ResumeLayout(false);
    }

    private SchemaExtractorOptions OpcoesAtuais() => new()
    {
        MaxDepth = (int)_nudDepth.Value,
        ExcludedSegments = _chkValidation.Checked ? SchemaExtractorOptions.Default.ExcludedSegments : []
    };

    private async Task CarregarAsync()
    {
        try
        {
            (_conteudo, _temBom) = await Task.Run(() =>
            {
                var bytes = File.ReadAllBytes(_filePath);
                var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                return (File.ReadAllText(_filePath), bom);
            });
            AtualizarPrevia();
        }
        catch (Exception ex)
        {
            _lblPrevia.Text = $"Erro ao ler o arquivo: {ex.Message}";
        }
    }

    private void AgendarPrevia()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    // Prévia sem a comparação de regras — só tamanho e contagens, para responder rápido
    // enquanto o usuário ajusta a profundidade. A comparação completa roda ao salvar.
    private async void AtualizarPrevia()
    {
        if (_conteudo == null) return;

        var versao = ++_versaoPrevia;
        var conteudo = _conteudo;
        var options = OpcoesAtuais();

        _btnSalvar.Enabled = false;
        _lblPrevia.Text = "Calculando...";

        try
        {
            var r = await Task.Run(() => DictionaryOptimizer.Optimize(conteudo, options, verificarRegras: false));
            if (versao != _versaoPrevia || IsDisposed) return;

            if (!r.HasChanges)
            {
                _lblPrevia.Text = "Nada a remover com essas opções — todos os campos ficam dentro do limite.";
                return;
            }

            var texto = Resumo(r);
            if (r.Warnings.Count > 0)
                texto += $"\n⚠ {r.Warnings.Count} acesso(s) dinâmico(s) no script — detalhes ao salvar.";
            _lblPrevia.Text = texto;
            _btnSalvar.Enabled = true;
        }
        catch (Exception ex)
        {
            if (versao == _versaoPrevia && !IsDisposed)
                _lblPrevia.Text = $"Erro ao calcular: {ex.Message}";
        }
    }

    private static string Resumo(DictionaryOptimizationResult r)
    {
        var reducao = 100.0 * (r.OriginalBytes - r.OptimizedBytes) / r.OriginalBytes;
        return $"Tamanho: {r.OriginalBytes / 1024.0:N0} KB → {r.OptimizedBytes / 1024.0:N0} KB  (−{reducao:N0}%)\n" +
               $"Colunas no Dictionary: {r.ColumnsBefore:N0} → {r.ColumnsAfter:N0}\n" +
               $"Fontes de dados aninhadas: {r.DataSourcesBefore:N0} → {r.DataSourcesAfter:N0}";
    }

    private async void BtnSalvar_Click(object? sender, EventArgs e)
    {
        if (_conteudo == null) return;

        var conteudo = _conteudo;
        var options = OpcoesAtuais();

        SetControlesHabilitados(false);
        Cursor = Cursors.WaitCursor;
        DictionaryOptimizationResult resultado;
        try
        {
            resultado = await Task.Run(() => DictionaryOptimizer.Optimize(conteudo, options));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao otimizar o arquivo:\n{ex.Message}",
                Titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally
        {
            Cursor = Cursors.Default;
            SetControlesHabilitados(true);
        }

        // Rede de segurança: se alguma regra de referência passou a acusar algo, a remoção
        // tirou um campo que o relatório usa — não oferece salvar.
        if (resultado.Regressions.Count > 0)
        {
            var lista = string.Join("\n", resultado.Regressions.Take(10)
                .Select(r => $"  [{r.RuleCode}] {r.ComponentName}: {r.Message}"));
            MessageBox.Show(
                "A otimização foi cancelada: a cópia quebraria referências que funcionam no original.\n\n" +
                lista + "\n\nNenhum arquivo foi gravado.",
                Titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (resultado.Warnings.Count > 0)
        {
            var avisos = string.Join("\n", resultado.Warnings.Take(5).Select(w => "  • " + w));
            var continuar = MessageBox.Show(
                "O script acessa dados de forma que a análise estática não consegue confirmar:\n\n" +
                avisos + "\n\nConfira a cópia no sistema antes de usar. Continuar?",
                Titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (continuar != DialogResult.Yes) return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "FastReport (*.frx)|*.frx",
            Title = "Salvar cópia otimizada",
            InitialDirectory = Path.GetDirectoryName(_filePath),
            FileName = Path.GetFileNameWithoutExtension(_filePath) + ".otimizado.frx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        if (string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(_filePath), StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("Escolha um nome diferente do arquivo original.",
                Titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, resultado.Content, new System.Text.UTF8Encoding(_temBom));
            MessageBox.Show($"Cópia otimizada salva em:\n{dialog.FileName}\n\n{Resumo(resultado)}",
                Titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao salvar:\n{ex.Message}",
                Titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetControlesHabilitados(bool habilitado)
    {
        _nudDepth.Enabled = habilitado;
        _chkValidation.Enabled = habilitado;
        _btnRestaurar.Enabled = habilitado;
        _btnSalvar.Enabled = habilitado;
    }
}
