using RevisorFRX.Core;
using RevisorFRX.Core.Models;

namespace RevisorFRX.App;

public class ConfigForm : Form
{
    private readonly CheckedListBox _ruleList;
    private readonly RuleConfig _config;
    private readonly TextBox _txtPreview;
    private readonly TextBox _txtDlls;

    public RuleConfig Config { get; private set; } = null!;

    /// <summary>Caminho do RevisorFRX.Preview.exe escolhido; vazio = automático.</summary>
    public string PreviewExePath { get; private set; } = "";

    /// <summary>Pasta das DLLs do sistema para a Comp-1; vazio = sem.</summary>
    public string DllsSistemaPath { get; private set; } = "";

    public ConfigForm(RuleConfig current, string previewExePath, string dllsSistemaPath)
    {
        _config = new RuleConfig();
        foreach (var kvp in current.EnabledRules)
            _config.EnabledRules[kvp.Key] = kvp.Value;

        SuspendLayout();

        Text = "Configuração — Regras";
        ClientSize = new Size(460, 556);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(248, 249, 250);

        var titleLabel = new Label
        {
            Text = "Ativar / Desativar Regras",
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            Location = new Point(16, 12),
            AutoSize = true,
            ForeColor = Color.FromArgb(33, 37, 41)
        };

        var subtitleLabel = new Label
        {
            Text = "Marque as regras que deseja ativar durante a análise.",
            Font = new Font("Segoe UI", 9),
            Location = new Point(16, 36),
            AutoSize = true,
            ForeColor = Color.Gray
        };

        var btnSelectAll = new Button
        {
            Text = "Selecionar tudo",
            Location = new Point(16, 60),
            Size = new Size(130, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(13, 110, 253),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnSelectAll.FlatAppearance.BorderSize = 0;
        btnSelectAll.Click += (_, _) => SetAllChecked(true);

        var btnDeselectAll = new Button
        {
            Text = "Desmarcar tudo",
            Location = new Point(156, 60),
            Size = new Size(130, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnDeselectAll.FlatAppearance.BorderSize = 0;
        btnDeselectAll.Click += (_, _) => SetAllChecked(false);

        var btnRestaurar = new Button
        {
            Text = "Restaurar padrões",
            Location = new Point(296, 60),
            Size = new Size(130, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(25, 135, 84),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnRestaurar.FlatAppearance.BorderSize = 0;
        btnRestaurar.Click += (_, _) => RestaurarPadroes();

        _ruleList = new CheckedListBox
        {
            Location = new Point(16, 96),
            Size = new Size(428, 272),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            CheckOnClick = true,
            Font = new Font("Segoe UI", 9.5F),
            IntegralHeight = false
        };

        PopulateList();

        // Índice da Fix-1 na lista (dinâmico — não hardcoded)
        var fix1Index = RuleRegistry.GetAll()
            .Select((r, i) => (r, i))
            .First(x => x.r.Code == "Fix-1").i;

        var btnEditFix1 = new Button
        {
            Text      = "✏ Fix-1...",
            Location  = new Point(16, 512),
            Size      = new Size(110, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(60, 60, 60),
            ForeColor = Color.White,
            Cursor    = Cursors.Hand,
            Enabled   = false,   // habilitado apenas quando Fix-1 está selecionada na lista
            UseVisualStyleBackColor = false
        };
        btnEditFix1.FlatAppearance.BorderSize = 0;

        // Habilita o botão apenas quando a linha da Fix-1 está selecionada
        _ruleList.SelectedIndexChanged += (_, _) =>
            btnEditFix1.Enabled = _ruleList.SelectedIndex == fix1Index;

        btnEditFix1.Click += (_, _) =>
        {
            var configPath = Path.Combine(AppContext.BaseDirectory, "hard1-config.json");
            if (!File.Exists(configPath))
            {
                MessageBox.Show(
                    $"Arquivo de configuração não encontrado:\n{configPath}\n\n" +
                    "Verifique se hard1-config.json está na pasta do executável.",
                    "Fix-1 — Config",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            System.Diagnostics.Process.Start("notepad.exe", configPath);
        };

        var toolTip = new ToolTip();
        toolTip.SetToolTip(btnEditFix1, "Editar configuração da regra Fix-1 (hard1-config.json)");

        // --- Preview (👁 / 📄) ---
        var lblPreview = new Label
        {
            Text = "Preview (👁 / 📄) — caminho do RevisorFRX.Preview.exe:",
            Location = new Point(16, 380),
            AutoSize = true,
            ForeColor = Color.FromArgb(33, 37, 41)
        };

        _txtPreview = new TextBox
        {
            Location = new Point(16, 400),
            Size = new Size(380, 23),
            Text = previewExePath,
            PlaceholderText = @"(automático: Preview\ ao lado do RevisorFRX.exe)"
        };

        var btnProcurarPreview = new Button
        {
            Text = "...",
            Location = new Point(402, 399),
            Size = new Size(42, 25),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnProcurarPreview.FlatAppearance.BorderSize = 0;
        btnProcurarPreview.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "RevisorFRX.Preview.exe|RevisorFRX.Preview.exe|Executáveis (*.exe)|*.exe",
                Title = "Localizar RevisorFRX.Preview.exe"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _txtPreview.Text = dlg.FileName;
        };

        var lblPreviewHint = new Label
        {
            Text = "Deixe vazio para usar a pasta Preview\\ que vem no pacote.",
            Location = new Point(16, 427),
            AutoSize = true,
            ForeColor = Color.Gray
        };

        var lblDlls = new Label
        {
            Text = "DLLs do sistema (Comp-1 — compilar scripts que usam tipos do sistema):",
            Location = new Point(16, 452),
            AutoSize = true,
            ForeColor = Color.FromArgb(33, 37, 41)
        };

        _txtDlls = new TextBox
        {
            Location = new Point(16, 472),
            Size = new Size(380, 23),
            Text = dllsSistemaPath,
            PlaceholderText = "(opcional: pasta com as DLLs que o script referencia)"
        };

        var btnProcurarDlls = new Button
        {
            Text = "...",
            Location = new Point(402, 471),
            Size = new Size(42, 25),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnProcurarDlls.FlatAppearance.BorderSize = 0;
        btnProcurarDlls.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Pasta com as DLLs do sistema referenciadas pelos scripts",
                UseDescriptionForTitle = true
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _txtDlls.Text = dlg.SelectedPath;
        };

        toolTip.SetToolTip(btnProcurarDlls, "Sem esta pasta, a Comp-1 avisa quando o script usa tipos do sistema, em vez de acusar erro");
        toolTip.SetToolTip(btnProcurarPreview, "Procurar o RevisorFRX.Preview.exe (útil se as DLLs do FastReport ficam em outra pasta)");

        var btnOk = new Button
        {
            Text = "OK",
            Location = new Point(192, 512),
            Size = new Size(80, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(25, 135, 84),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnOk.FlatAppearance.BorderSize = 0;
        btnOk.Click += BtnOk_Click;

        var btnCancel = new Button
        {
            Text = "Cancelar",
            Location = new Point(286, 512),
            Size = new Size(80, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(108, 117, 125),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnCancel.FlatAppearance.BorderSize = 0;
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

        AcceptButton = btnOk;
        CancelButton = btnCancel;

        Controls.AddRange(new Control[]
        {
            titleLabel, subtitleLabel,
            btnSelectAll, btnDeselectAll, btnRestaurar,
            _ruleList, btnEditFix1, lblPreview, _txtPreview, btnProcurarPreview, lblPreviewHint,
            lblDlls, _txtDlls, btnProcurarDlls,
            btnOk, btnCancel
        });

        ResumeLayout(true);
    }

    private void PopulateList()
    {
        _ruleList.Items.Clear();
        foreach (var rule in RuleRegistry.GetAll())
        {
            var severity = rule.DefaultSeverity switch
            {
                Severity.Error   => "🔴",
                Severity.Warning => "🟡",
                Severity.Info    => "🔵",
                _ => ""
            };
            _ruleList.Items.Add($"{severity} {rule.Code,-8} — {rule.Description}");
        }

        var rules = RuleRegistry.GetAll();
        for (int i = 0; i < rules.Count; i++)
            _ruleList.SetItemChecked(i, _config.IsEnabled(rules[i].Code));
    }

    private void RestaurarPadroes()
    {
        var rules = RuleRegistry.GetAll();
        for (int i = 0; i < rules.Count; i++)
            _ruleList.SetItemChecked(i, rules[i].DefaultEnabled);
    }

    private void SetAllChecked(bool value)
    {
        for (int i = 0; i < _ruleList.Items.Count; i++)
            _ruleList.SetItemChecked(i, value);
    }

    private void BtnOk_Click(object? sender, EventArgs e)
    {
        var preview = _txtPreview.Text.Trim().Trim('"');
        if (preview.Length > 0 && !File.Exists(preview))
        {
            MessageBox.Show(this, $"Arquivo não encontrado:\n{preview}\n\nCorrija o caminho ou deixe vazio para o automático.",
                "Preview", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        PreviewExePath = preview;

        var dlls = _txtDlls.Text.Trim().Trim('"');
        if (dlls.Length > 0 && !Directory.Exists(dlls))
        {
            MessageBox.Show(this, $"Pasta não encontrada:\n{dlls}\n\nCorrija ou deixe vazio.",
                "DLLs do sistema", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DllsSistemaPath = dlls;

        var rules = RuleRegistry.GetAll();
        for (int i = 0; i < rules.Count; i++)
            _config.EnabledRules[rules[i].Code] = _ruleList.GetItemChecked(i);
        Config = _config;
        DialogResult = DialogResult.OK;
    }
}
