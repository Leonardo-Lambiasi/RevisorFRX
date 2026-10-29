using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Xml.Linq;
using RevisorFRX.Core;
using RevisorFRX.Core.Models;
using RevisorFRX.Core.Services;

namespace RevisorFRX.App;

public class MainForm : Form
{
    private string? _selectedFilePath;
    private string? _selectedFolderPath;
    private string[]? _frxFiles;
    private List<RuleResult> _results = new();
    private RuleConfig _ruleConfig = RuleConfig.DefaultUI();
    private readonly AppSettings _settings = AppSettings.Carregar();
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _batchCts;
    private bool _analisandoArquivo;
    private bool _temResultado;     // houve análise concluída (ou parcial) para o que está selecionado
    private bool _arrastando;       // há um arquivo/pasta sendo arrastado sobre a janela
    private bool _gerandoPdf;       // um Preview.exe --pdf está rodando
    private bool _reconstruindoGrid;
    private readonly System.Windows.Forms.Timer _timerBusca = new() { Interval = 250 };
    private Severity? _filtroSeveridade;

    // --- Paleta: uma cor de destaque (azul) para ações; vermelho/amarelo/azul-claro só para severidade ---
    private static readonly Color _corFundo       = Color.FromArgb(246, 247, 249);
    private static readonly Color _corSuperficie  = Color.White;
    private static readonly Color _corBorda       = Color.FromArgb(222, 226, 230);
    private static readonly Color _corTexto       = Color.FromArgb(33, 37, 41);
    private static readonly Color _corTextoSec    = Color.FromArgb(108, 117, 125);
    private static readonly Color _corPrimaria    = Color.FromArgb(13, 110, 253);
    private static readonly Color _corPrimariaHover = Color.FromArgb(11, 94, 215);
    private static readonly Color _corDesabilitado = Color.FromArgb(173, 181, 189);
    private static readonly Color _corPerigo      = Color.FromArgb(220, 53, 69);
    private static readonly Color _corSucesso     = Color.FromArgb(25, 135, 84);
    private static readonly Color _corHover       = Color.FromArgb(241, 243, 245);
    private static readonly Color _corSelecao     = Color.FromArgb(225, 236, 255);

    private enum EstiloBotao { Primario, Secundario, Perigo }

    private readonly CartaoPanel _cardArquivo;
    private readonly Label _iconeArquivo;
    private readonly Label _fileLabel;
    private readonly Label _pathLabel;
    private readonly Button _selectButton;
    private readonly Button _batchButton;
    private readonly Button _analyzeButton;
    private readonly Button _btnAjuda;
    private readonly Button _btnConfig;
    private readonly Button _btnSchema;
    private readonly Button _btnOtimizar;
    private readonly Button _btnPreview;
    private readonly Button _btnPdf;
    private readonly Button _chipTodos;
    private readonly Button _chipErros;
    private readonly Button _chipAvisos;
    private readonly Button _chipInfo;
    private readonly TextBox _txtBusca;
    private readonly SplitContainer _split;
    private readonly DataGridView _grid;
    private readonly ListBox _frxListBox;
    private readonly Label _emptyLabel;
    private readonly Panel _progressPanel;
    private readonly ProgressBar _progressBar;
    private readonly Label _lblProgress;
    private readonly Label _lblDetalheTitulo;
    private readonly TextBox _txtDetalhe;
    private readonly Button _btnDetDesigner;
    private readonly Button _btnDetLayout;
    private readonly Button _btnDetCorrigir;
    private readonly Button _exportButton;
    private readonly Button _btnCorrigir;
    private readonly Button _btnVerLayout;
    private readonly ToolStripStatusLabel _lblStatus;
    private readonly ToolStripStatusLabel _lblRegras;
    private readonly ToolTip _toolTip = new();

    public MainForm()
    {
        SuspendLayout();

        Text = "RevisorFRX";
        ClientSize = new Size(1040, 720);
        MinimumSize = new Size(900, 620);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        BackColor = _corFundo;

        var raiz = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(16, 12, 16, 8)
        };
        raiz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        raiz.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // cabeçalho
        raiz.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // arquivo
        raiz.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // ferramentas
        raiz.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // filtros
        raiz.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // resultados + detalhe
        raiz.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // ações

        // --- Cabeçalho ---
        var cabecalho = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0)
        };
        cabecalho.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cabecalho.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titulos = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0)
        };
        titulos.Controls.Add(new Label
        {
            Text = "RevisorFRX",
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = _corTexto,
            AutoSize = true,
            Margin = new Padding(0)
        });
        titulos.Controls.Add(new Label
        {
            Text = "Análise estática de relatórios FastReport (.frx)",
            ForeColor = _corTextoSec,
            AutoSize = true,
            Margin = new Padding(2, 0, 0, 0)
        });

        _btnConfig = CriarBotao("⚙ Configurações", EstiloBotao.Secundario, BtnConfig_Click);
        _toolTip.SetToolTip(_btnConfig, "Regras ativas e caminhos do módulo Preview");
        _btnAjuda = CriarBotao("? Ajuda", EstiloBotao.Secundario, BtnAjuda_Click);
        _btnAjuda.Cursor = Cursors.Help;
        _toolTip.SetToolTip(_btnAjuda, "Guia de regras e glossário de termos FastReport");

        var botoesCabecalho = CriarLinhaDeBotoes(_btnConfig, _btnAjuda);
        botoesCabecalho.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        cabecalho.Controls.Add(titulos, 0, 0);
        cabecalho.Controls.Add(botoesCabecalho, 1, 0);

        // --- Cartão do arquivo (também é a área de soltar) ---
        _cardArquivo = new CartaoPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 10, 0, 8),
            BackColor = _corSuperficie,
            CorBorda = _corBorda
        };
        _cardArquivo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _cardArquivo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _cardArquivo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _iconeArquivo = new Label
        {
            Text = "📄",
            Font = new Font("Segoe UI", 18),
            ForeColor = _corTextoSec,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0)
        };

        var info = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Height = 44
        };
        info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        info.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        info.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        _fileLabel = new Label
        {
            Text = "Nenhum arquivo selecionado",
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = _corTexto,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0)
        };
        _pathLabel = new Label
        {
            Text = "Arraste um .frx ou uma pasta para cá, ou use Abrir arquivo (Ctrl+O)",
            ForeColor = _corTextoSec,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.TopLeft,
            Margin = new Padding(0)
        };
        info.Controls.Add(_fileLabel, 0, 0);
        info.Controls.Add(_pathLabel, 0, 1);

        _selectButton = CriarBotao("Abrir arquivo…", EstiloBotao.Secundario, SelectButton_Click);
        _toolTip.SetToolTip(_selectButton, "Abrir um arquivo .frx (Ctrl+O)");
        _batchButton = CriarBotao("📁 Abrir pasta…", EstiloBotao.Secundario, BatchButton_Click);
        _toolTip.SetToolTip(_batchButton, "Analisar todos os .frx de uma pasta (Ctrl+Shift+O)");
        _analyzeButton = CriarBotao("▶ Analisar", EstiloBotao.Primario, AnalyzeButton_Click);
        _analyzeButton.MinimumSize = new Size(120, 32);
        _analyzeButton.Enabled = false;
        _toolTip.SetToolTip(_analyzeButton, "Analisar (F5) — Esc cancela");

        var botoesArquivo = CriarLinhaDeBotoes(_selectButton, _batchButton, _analyzeButton);
        botoesArquivo.Anchor = AnchorStyles.Right;

        _cardArquivo.Controls.Add(_iconeArquivo, 0, 0);
        _cardArquivo.Controls.Add(info, 1, 0);
        _cardArquivo.Controls.Add(botoesArquivo, 2, 0);

        // --- Ferramentas do arquivo (só no modo arquivo único) ---
        _btnPreview = CriarBotao("👁 Preview", EstiloBotao.Secundario, BtnPreview_Click);
        _toolTip.SetToolTip(_btnPreview, "Preview do layout — abre o relatório no FastReport, com os campos como [Dados.X]");
        _btnPdf = CriarBotao("📄 PDF ▾", EstiloBotao.Secundario, BtnPdf_Click);
        _toolTip.SetToolTip(_btnPdf, "PDF do layout — com os nomes dos campos ([Dados.X]) ou com dados de exemplo; abre no leitor de PDF");
        _btnOtimizar = CriarBotao("🗜 Otimizar Dictionary", EstiloBotao.Secundario, BtnOtimizar_Click);
        _toolTip.SetToolTip(_btnOtimizar, "Gera uma cópia do .frx sem os campos que o relatório não usa");
        _btnSchema = CriarBotao("🔍 Schema", EstiloBotao.Secundario, BtnSchema_Click);
        _toolTip.SetToolTip(_btnSchema, "Explorador de Schema — visualize e pesquise todos os campos do Dictionary deste .frx");

        var ferramentas = CriarLinhaDeBotoes(_btnPreview, _btnPdf, _btnOtimizar, _btnSchema);
        ferramentas.Margin = new Padding(0, 0, 0, 10);
        foreach (Control c in ferramentas.Controls)
            c.Margin = new Padding(0, 0, 6, 0);

        // --- Filtros: contadores clicáveis + busca ---
        var barraFiltro = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 8)
        };
        barraFiltro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barraFiltro.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320));

        _chipTodos  = CriarChip(null);
        _chipErros  = CriarChip(Severity.Error);
        _chipAvisos = CriarChip(Severity.Warning);
        _chipInfo   = CriarChip(Severity.Info);
        var chips = CriarLinhaDeBotoes(_chipTodos, _chipErros, _chipAvisos, _chipInfo);
        foreach (Control c in chips.Controls)
            c.Margin = new Padding(0, 0, 6, 0);

        _txtBusca = new TextBox
        {
            PlaceholderText = "🔎 Filtrar achados  (Ctrl+F)",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.75F),
            Margin = new Padding(0, 3, 0, 0)
        };
        _toolTip.SetToolTip(_txtBusca, "Busca em regra, componente, mensagem, detalhe e arquivo");
        // Espera uma pausa na digitação antes de remontar a tabela.
        _txtBusca.TextChanged += (_, _) =>
        {
            _timerBusca.Stop();
            _timerBusca.Start();
        };
        _timerBusca.Tick += (_, _) =>
        {
            _timerBusca.Stop();
            AplicarFiltro();
        };

        barraFiltro.Controls.Add(chips, 0, 0);
        barraFiltro.Controls.Add(_txtBusca, 1, 0);

        // --- Área de resultados ---
        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 34,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            BorderStyle = BorderStyle.None,
            BackgroundColor = _corSuperficie,
            GridColor = Color.FromArgb(237, 239, 242),
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles = false
        };
        _grid.RowTemplate.Height = 30;
        // Sem double buffer o DataGridView deixa restos de pintura ao redimensionar/maximizar.
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(_grid, true);
        _grid.Resize += (_, _) => _grid.Invalidate();
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        _grid.DefaultCellStyle.ForeColor = _corTexto;
        _grid.DefaultCellStyle.SelectionBackColor = _corSelecao;
        _grid.DefaultCellStyle.SelectionForeColor = _corTexto;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 250);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = _corTextoSec;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(248, 249, 250);
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);

        _grid.Columns.AddRange(
            new DataGridViewTextBoxColumn { Name = "Sev",        HeaderText = "",           Width = 34, Resizable = DataGridViewTriState.False },
            new DataGridViewTextBoxColumn { Name = "Regra",      HeaderText = "Regra",      Width = 95 },
            new DataGridViewTextBoxColumn { Name = "Arquivo",    HeaderText = "Arquivo",    Width = 200, Visible = false },
            new DataGridViewTextBoxColumn { Name = "Componente", HeaderText = "Componente", Width = 150 },
            new DataGridViewTextBoxColumn { Name = "Mensagem",   HeaderText = "Mensagem",   AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill }
        );
        _grid.Columns["Regra"]!.DefaultCellStyle.Font = new Font("Segoe UI Semibold", 9F);
        _grid.CellPainting += Grid_CellPainting;
        _grid.SelectionChanged += (_, _) =>
        {
            if (!_reconstruindoGrid) AtualizarDetalhe();
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) AbrirSelecionadoNoDesigner();
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            AbrirSelecionadoNoDesigner();
        };

        _frxListBox = new ListBox
        {
            Dock = DockStyle.Fill,
            Visible = false,
            BackColor = _corSuperficie,
            ForeColor = _corTexto,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.75F),
            IntegralHeight = false,
            SelectionMode = SelectionMode.None
        };

        _emptyLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 11F),
            ForeColor = _corTextoSec,
            BackColor = _corSuperficie
        };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Fill, Style = ProgressBarStyle.Continuous, Minimum = 0, Value = 0,
            Margin = new Padding(0, 4, 12, 4)
        };
        _lblProgress = new Label
        {
            Dock = DockStyle.Fill, ForeColor = _corTexto, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, Margin = new Padding(0)
        };
        var progressLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        progressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        progressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        progressLayout.Controls.Add(_progressBar, 0, 0);
        progressLayout.Controls.Add(_lblProgress, 1, 0);
        _progressPanel = new Panel
        {
            Dock = DockStyle.Top, Height = 40, Visible = false, Padding = new Padding(12, 6, 12, 6),
            BackColor = Color.FromArgb(248, 249, 250)
        };
        _progressPanel.Controls.Add(progressLayout);

        var areaResultados = new Panel { Dock = DockStyle.Fill, BackColor = _corSuperficie };
        // Fill antes, Top por último: o Top é encaixado primeiro e os Fill ocupam o resto.
        areaResultados.Controls.AddRange(new Control[] { _grid, _frxListBox, _emptyLabel, _progressPanel });

        // --- Detalhe do achado selecionado ---
        _lblDetalheTitulo = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        };
        _btnDetCorrigir = CriarBotao("🔧 Corrigir este", EstiloBotao.Secundario, (_, _) => CorrigirSelecionado());
        _toolTip.SetToolTip(_btnDetCorrigir, "Corrige só este achado numa cópia do .frx — o original não é alterado");
        _btnDetLayout = CriarBotao("🖍 Ver no layout", EstiloBotao.Secundario, async (_, _) => await VerSelecionadoNoLayoutAsync());
        _toolTip.SetToolTip(_btnDetLayout, "PDF do layout com este componente contornado");
        _btnDetDesigner = CriarBotao("✏ Abrir no Designer", EstiloBotao.Secundario, (_, _) => AbrirSelecionadoNoDesigner());
        _toolTip.SetToolTip(_btnDetDesigner, "Abre o .frx no Designer do FastReport, neste componente (Enter ou duplo clique)");

        var cabecalhoDetalhe = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 6)
        };
        cabecalhoDetalhe.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cabecalhoDetalhe.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        cabecalhoDetalhe.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        cabecalhoDetalhe.Controls.Add(_lblDetalheTitulo, 0, 0);
        cabecalhoDetalhe.Controls.Add(CriarLinhaDeBotoes(_btnDetCorrigir, _btnDetLayout, _btnDetDesigner), 1, 0);

        _txtDetalhe = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = _corSuperficie,
            ForeColor = _corTexto,
            Font = new Font("Segoe UI", 9.75F),
            ScrollBars = ScrollBars.None,
            Margin = new Padding(0)
        };
        _txtDetalhe.Resize += (_, _) => AjustarRolagemDetalhe();

        var detalhe = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = _corSuperficie,
            Padding = new Padding(12, 6, 12, 8)
        };
        detalhe.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detalhe.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detalhe.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detalhe.Controls.Add(cabecalhoDetalhe, 0, 0);
        detalhe.Controls.Add(_txtDetalhe, 0, 1);

        // Os dois painéis com 1px de borda (padding sobre fundo na cor da borda).
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            FixedPanel = FixedPanel.Panel2,
            SplitterWidth = 8,
            BackColor = _corFundo,
            Margin = new Padding(0)
        };
        _split.Panel1.BackColor = _corBorda;
        _split.Panel1.Padding = new Padding(1);
        _split.Panel1.Controls.Add(areaResultados);
        _split.Panel2.BackColor = _corBorda;
        _split.Panel2.Padding = new Padding(1);
        _split.Panel2.Controls.Add(detalhe);

        // --- Ações sobre os resultados ---
        _btnCorrigir = CriarBotao("🔧 Corrigir automaticamente", EstiloBotao.Primario,
            (_, _) => CorrigirAchados(_results.Where(FrxAutoFixer.PodeCorrigir).ToList()));
        _toolTip.SetToolTip(_btnCorrigir, "Corrige Format-1, Format-6 e Format-7 numa cópia do .frx — o original não é alterado");
        _btnVerLayout = CriarBotao("🖍 Ver achados no layout", EstiloBotao.Secundario,
            async (_, _) => await GerarPdfAsync(_results, "Achados no layout"));
        _toolTip.SetToolTip(_btnVerLayout, "PDF do layout com cada componente apontado contornado na cor da severidade e o código da regra");
        _exportButton = CriarBotao("Exportar CSV", EstiloBotao.Secundario, ExportButton_Click);
        _toolTip.SetToolTip(_exportButton, "Exportar todos os achados para CSV (Ctrl+E)");

        var acoes = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0, 8, 0, 0),
            MinimumSize = new Size(0, 32)
        };
        acoes.Controls.AddRange(new Control[] { _btnCorrigir, _btnVerLayout, _exportButton });
        foreach (Control c in acoes.Controls)
            c.Margin = new Padding(6, 0, 0, 0);

        // --- Menu de contexto da tabela ---
        var menuGrid = new ContextMenuStrip();
        var itemCorrigir = new ToolStripMenuItem("🔧 Corrigir este achado automaticamente");
        itemCorrigir.Click += (_, _) => CorrigirSelecionado();
        var itemVerLayout = new ToolStripMenuItem("🖍 Ver este achado no layout (PDF)");
        itemVerLayout.Click += async (_, _) => await VerSelecionadoNoLayoutAsync();
        var itemDesigner = new ToolStripMenuItem("✏ Abrir no Designer, neste componente") { ShortcutKeyDisplayString = "Enter" };
        itemDesigner.Click += (_, _) => AbrirSelecionadoNoDesigner();
        var itemCopiar = new ToolStripMenuItem("📋 Copiar mensagem e detalhe");
        itemCopiar.Click += (_, _) =>
        {
            if (_grid.CurrentRow?.Tag is RuleResult r) Clipboard.SetText(TextoDoAchado(r));
        };
        menuGrid.Items.Add(itemCorrigir);
        menuGrid.Items.Add(new ToolStripSeparator());
        menuGrid.Items.Add(itemVerLayout);
        menuGrid.Items.Add(itemDesigner);
        menuGrid.Items.Add(new ToolStripSeparator());
        menuGrid.Items.Add(itemCopiar);
        menuGrid.Opening += (_, e) =>
        {
            if (_grid.CurrentRow?.Tag is not RuleResult r) { e.Cancel = true; return; }
            itemCorrigir.Enabled = PodeCorrigir(r);
            itemVerLayout.Enabled = PodeVerNoLayout(r);
            itemDesigner.Enabled = PodeAbrirNoDesigner();
        };
        _grid.ContextMenuStrip = menuGrid;
        // Clique direito seleciona a linha antes de abrir o menu.
        _grid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells["Regra"];
        };

        // --- Barra de status ---
        _lblStatus = new ToolStripStatusLabel("Pronto") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _lblRegras = new ToolStripStatusLabel { ForeColor = _corTextoSec };
        var status = new StatusStrip { BackColor = _corSuperficie, SizingGrip = true, Padding = new Padding(12, 0, 4, 0) };
        status.Items.AddRange(new ToolStripItem[] { _lblStatus, _lblRegras });

        raiz.Controls.Add(cabecalho, 0, 0);
        raiz.Controls.Add(_cardArquivo, 0, 1);
        raiz.Controls.Add(ferramentas, 0, 2);
        raiz.Controls.Add(barraFiltro, 0, 3);
        raiz.Controls.Add(_split, 0, 4);
        raiz.Controls.Add(acoes, 0, 5);

        Controls.Add(raiz);
        Controls.Add(status);

        // Arrastar e soltar: eventos de arraste não sobem para o pai, então cada controle precisa dos seus.
        HabilitarArrastar(this);

        AtualizarFerramentas();
        AtualizarBotaoAnalisar();
        AtualizarContagens();
        AtualizarAcoes();
        AtualizarAreaConteudo();
        AtualizarDetalhe();
        AtualizarRegrasAtivas();

        ResumeLayout(false);
        PerformLayout();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Só depois do layout: antes disso o SplitContainer tem tamanho padrão e recusa os mínimos.
        _split.Panel1MinSize = 140;
        _split.Panel2MinSize = 110;
        _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - 160 - _split.SplitterWidth);
    }

    // =====================================================================
    // Componentes visuais
    // =====================================================================

    /// <summary>TableLayoutPanel com borda de 1px (2px tracejada ao arrastar um arquivo por cima).</summary>
    private sealed class CartaoPanel : TableLayoutPanel
    {
        public Color CorBorda { get; set; }
        public bool Destaque { get; set; }

        public CartaoPanel()
        {
            ResizeRedraw = true;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Destaque ? _corPrimaria : CorBorda, Destaque ? 2 : 1);
            if (Destaque) pen.DashStyle = DashStyle.Dash;
            var ajuste = Destaque ? 1 : 0;
            e.Graphics.DrawRectangle(pen, ajuste, ajuste, Width - 1 - ajuste * 2, Height - 1 - ajuste * 2);
        }
    }

    private static Button CriarBotao(string texto, EstiloBotao estilo, EventHandler? click = null)
    {
        var b = new Button
        {
            Text = texto,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 32),
            Padding = new Padding(8, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(6, 0, 0, 0),
            Tag = estilo
        };
        AplicarEstilo(b, estilo);
        b.EnabledChanged += (_, _) => AplicarEstilo(b, (EstiloBotao)b.Tag!);
        if (click != null) b.Click += click;
        return b;
    }

    private static void AplicarEstilo(Button b, EstiloBotao estilo)
    {
        b.Tag = estilo;
        switch (estilo)
        {
            case EstiloBotao.Primario:
            case EstiloBotao.Perigo:
                var cor = estilo == EstiloBotao.Primario ? _corPrimaria : _corPerigo;
                b.BackColor = b.Enabled ? cor : _corDesabilitado;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = estilo == EstiloBotao.Primario
                    ? _corPrimariaHover : Color.FromArgb(187, 45, 59);
                b.FlatAppearance.MouseDownBackColor = b.FlatAppearance.MouseOverBackColor;
                break;
            default:
                b.BackColor = _corSuperficie;
                b.ForeColor = _corTexto;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = _corBorda;
                b.FlatAppearance.MouseOverBackColor = _corHover;
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(233, 236, 239);
                break;
        }
    }

    private static FlowLayoutPanel CriarLinhaDeBotoes(params Control[] botoes)
    {
        var flow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        flow.Controls.AddRange(botoes);
        return flow;
    }

    private Button CriarChip(Severity? severidade)
    {
        var chip = new Button
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 30),
            Padding = new Padding(6, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };
        chip.Click += (_, _) =>
        {
            _filtroSeveridade = severidade;
            AplicarFiltro();
        };
        return chip;
    }

    private void EstilizarChip(Button chip, Severity? severidade, string texto)
    {
        var selecionado = _filtroSeveridade == severidade;
        var (forte, textoCor, fundo) = severidade.HasValue
            ? CoresSeveridade(severidade.Value)
            : (_corTexto, _corTexto, Color.FromArgb(233, 236, 239));
        chip.Text = texto;
        chip.ForeColor = textoCor;
        chip.BackColor = selecionado ? fundo : _corSuperficie;
        chip.FlatAppearance.BorderColor = selecionado ? forte : _corBorda;
        chip.FlatAppearance.BorderSize = 1;
        chip.FlatAppearance.MouseOverBackColor = selecionado ? fundo : _corHover;
    }

    /// <returns>(cor forte do ícone, cor de texto legível, fundo claro)</returns>
    private static (Color Forte, Color Texto, Color Fundo) CoresSeveridade(Severity s) => s switch
    {
        Severity.Error   => (_corPerigo,                   Color.FromArgb(176, 42, 55),  Color.FromArgb(248, 215, 218)),
        Severity.Warning => (Color.FromArgb(255, 176, 0),  Color.FromArgb(133, 100, 4),  Color.FromArgb(255, 243, 205)),
        _                => (_corPrimaria,                 Color.FromArgb(10, 88, 202),  Color.FromArgb(207, 226, 255))
    };

    private static string NomeSeveridade(Severity s) => s switch
    {
        Severity.Error   => "Erro",
        Severity.Warning => "Aviso",
        _                => "Info"
    };

    // Severidade como ícone: círculo (erro), triângulo (aviso), círculo com "i" (info).
    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != _grid.Columns["Sev"]!.Index) return;
        if (_grid.Rows[e.RowIndex].Tag is not RuleResult r) return;

        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var g = e.Graphics!;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        const int tam = 12;
        var x = e.CellBounds.Left + (e.CellBounds.Width - tam) / 2;
        var y = e.CellBounds.Top + (e.CellBounds.Height - tam) / 2;
        using var pincel = new SolidBrush(CoresSeveridade(r.Severity).Forte);

        if (r.Severity == Severity.Warning)
        {
            g.FillPolygon(pincel, new[]
            {
                new PointF(x + tam / 2f, y - 1), new PointF(x + tam + 1, y + tam), new PointF(x - 1, y + tam)
            });
        }
        else
        {
            g.FillEllipse(pincel, x, y, tam, tam);
            if (r.Severity == Severity.Info)
            {
                using var fonte = new Font("Segoe UI", 7F, FontStyle.Bold);
                TextRenderer.DrawText(g, "i", fonte, new Rectangle(x, y, tam, tam), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        e.Handled = true;
    }

    // =====================================================================
    // Estado da tela
    // =====================================================================

    private bool Ocupado => _analisandoArquivo || _batchCts != null;

    private void AtualizarBotaoAnalisar()
    {
        if (Ocupado)
        {
            _analyzeButton.Text = "✕ Cancelar";
            _analyzeButton.Enabled = true;
            AplicarEstilo(_analyzeButton, EstiloBotao.Perigo);
        }
        else
        {
            _analyzeButton.Text = "▶ Analisar";
            _analyzeButton.Enabled = !string.IsNullOrEmpty(_selectedFilePath) || _frxFiles is { Length: > 0 };
            AplicarEstilo(_analyzeButton, EstiloBotao.Primario);
        }
        _selectButton.Enabled = !Ocupado;
        _batchButton.Enabled = !Ocupado;
    }

    private void AtualizarFerramentas()
    {
        var arquivo = !string.IsNullOrEmpty(_selectedFilePath);
        _btnPreview.Enabled = arquivo;
        _btnPdf.Enabled = arquivo;
        _btnOtimizar.Enabled = arquivo;
        _btnSchema.Enabled = arquivo;
    }

    private void AtualizarContagens()
    {
        var e = _results.Count(r => r.Severity == Severity.Error);
        var w = _results.Count(r => r.Severity == Severity.Warning);
        var i = _results.Count(r => r.Severity == Severity.Info);
        var habilitado = _temResultado || _batchCts != null;

        EstilizarChip(_chipTodos,  null,             habilitado ? $"Todos  {_results.Count}" : "Todos");
        EstilizarChip(_chipErros,  Severity.Error,   $"●  {(habilitado ? e : 0)} Erro{(e != 1 ? "s" : "")}");
        EstilizarChip(_chipAvisos, Severity.Warning, $"▲  {(habilitado ? w : 0)} Aviso{(w != 1 ? "s" : "")}");
        EstilizarChip(_chipInfo,   Severity.Info,    $"ⓘ  {i} Info");
        _chipInfo.Visible = i > 0 || _filtroSeveridade == Severity.Info;

        foreach (var chip in new[] { _chipTodos, _chipErros, _chipAvisos, _chipInfo })
            chip.Enabled = habilitado;
        _txtBusca.Enabled = habilitado;
    }

    private void AtualizarAcoes()
    {
        var tem = _temResultado && _results.Count > 0 && _batchCts == null;
        var arquivoUnico = !string.IsNullOrEmpty(_selectedFilePath);
        // Só no modo arquivo único: a correção grava uma cópia daquele arquivo.
        var corrigiveis = arquivoUnico ? _results.Count(FrxAutoFixer.PodeCorrigir) : 0;

        _exportButton.Visible = tem;
        _btnCorrigir.Text = $"🔧 Corrigir automaticamente ({corrigiveis})";
        _btnCorrigir.Visible = tem && corrigiveis > 0;
        _btnVerLayout.Visible = tem && arquivoUnico;
    }

    /// <summary>Decide o que ocupa a área central: tabela, lista de arquivos da pasta ou mensagem.</summary>
    private void AtualizarAreaConteudo()
    {
        string? mensagem = null;
        var cor = _corTextoSec;
        var lista = false;

        if (_analisandoArquivo)
            mensagem = $"⏳  Analisando {Path.GetFileName(_selectedFilePath)}…";
        else if (_batchCts != null)
            mensagem = null;
        else if (!_temResultado)
        {
            if (_frxFiles is { Length: > 0 })
                lista = true;
            else if (!string.IsNullOrEmpty(_selectedFilePath))
                mensagem = "Pronto para analisar.\n\nClique em ▶ Analisar ou pressione F5.";
            else
                mensagem = "Arraste um arquivo .frx ou uma pasta para cá\n\n" +
                           "ou use  Abrir arquivo (Ctrl+O)  ·  Abrir pasta (Ctrl+Shift+O)";
        }
        else if (_results.Count == 0)
        {
            mensagem = "✅  Nenhum problema encontrado.";
            cor = _corSucesso;
        }
        else if (_grid.Rows.Count == 0)
            mensagem = "Nenhum achado corresponde ao filtro.";

        _emptyLabel.Text = mensagem ?? "";
        _emptyLabel.ForeColor = cor;
        _frxListBox.Visible = lista;
        _emptyLabel.Visible = mensagem != null && !lista;
        _grid.Visible = mensagem == null && !lista;
    }

    private void AtualizarDetalhe()
    {
        var r = _grid.Visible ? _grid.CurrentRow?.Tag as RuleResult : null;
        var arquivoUnico = !string.IsNullOrEmpty(_selectedFilePath);

        if (r == null)
        {
            _lblDetalheTitulo.Text = _grid.Visible && _grid.Rows.Count > 0
                ? "Selecione um achado para ver os detalhes."
                : "Detalhes do achado";
            _lblDetalheTitulo.ForeColor = _corTextoSec;
            _txtDetalhe.Text = "";
            _txtDetalhe.ScrollBars = ScrollBars.None;
            _btnDetCorrigir.Visible = _btnDetLayout.Visible = _btnDetDesigner.Visible = false;
            return;
        }

        var partes = new List<string> { r.RuleCode, NomeSeveridade(r.Severity) };
        if (!string.IsNullOrEmpty(r.ComponentName)) partes.Add(r.ComponentName);
        if (!arquivoUnico && !string.IsNullOrEmpty(r.FileName)) partes.Add(r.FileName);
        _lblDetalheTitulo.Text = string.Join("  ·  ", partes);
        _lblDetalheTitulo.ForeColor = CoresSeveridade(r.Severity).Texto;
        _txtDetalhe.Text = TextoDoAchado(r);
        AjustarRolagemDetalhe();

        _btnDetCorrigir.Visible = PodeCorrigir(r);
        _btnDetLayout.Visible = arquivoUnico && TemComponenteNoLayout(r);
        _btnDetLayout.Enabled = PodeVerNoLayout(r);
        _btnDetDesigner.Visible = PodeAbrirNoDesigner();
    }

    // Ações sobre o achado selecionado — usadas pelo painel de detalhe, pelo menu e pelo teclado.
    // Corrigir, PDF e Designer trabalham sobre um arquivo: só valem no modo arquivo único.
    private bool PodeCorrigir(RuleResult r) => !string.IsNullOrEmpty(_selectedFilePath) && FrxAutoFixer.PodeCorrigir(r);
    private bool PodeVerNoLayout(RuleResult r) => !string.IsNullOrEmpty(_selectedFilePath) && TemComponenteNoLayout(r) && !_gerandoPdf;
    private bool PodeAbrirNoDesigner() => !string.IsNullOrEmpty(_selectedFilePath);

    private void CorrigirSelecionado()
    {
        if (_grid.CurrentRow?.Tag is RuleResult r && PodeCorrigir(r)) CorrigirAchados([r]);
    }

    private async Task VerSelecionadoNoLayoutAsync()
    {
        if (_grid.CurrentRow?.Tag is RuleResult r && PodeVerNoLayout(r)) await GerarPdfAsync([r], "Achado no layout");
    }

    private void AbrirSelecionadoNoDesigner()
    {
        if (_grid.CurrentRow?.Tag is RuleResult r && PodeAbrirNoDesigner()) AbrirNoDesigner(r.ComponentName);
    }

    // Barra de rolagem só quando o texto não cabe.
    private void AjustarRolagemDetalhe()
    {
        var largura = Math.Max(1, _txtDetalhe.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
        var altura = TextRenderer.MeasureText(_txtDetalhe.Text, _txtDetalhe.Font, new Size(largura, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
        var precisa = altura > _txtDetalhe.ClientSize.Height;
        if (precisa != (_txtDetalhe.ScrollBars == ScrollBars.Vertical))
            _txtDetalhe.ScrollBars = precisa ? ScrollBars.Vertical : ScrollBars.None;
    }

    private static string TextoDoAchado(RuleResult r)
        => string.IsNullOrWhiteSpace(r.Detail) ? r.Message : r.Message + Environment.NewLine + Environment.NewLine + r.Detail;

    // "ScriptText"/"Compilação" não são componentes do layout — não há o que pintar.
    private static bool TemComponenteNoLayout(RuleResult r)
        => !string.IsNullOrEmpty(r.ComponentName) && r.ComponentName is not ("ScriptText" or "Compilação");

    private void AtualizarRegrasAtivas()
    {
        var todas = RuleRegistry.GetAll();
        var ativas = todas.Count(r => _ruleConfig.IsEnabled(r.Code));
        _lblRegras.Text = $"{ativas} de {todas.Count} regras ativas";
    }

    private bool PassaFiltro(RuleResult r)
    {
        if (_filtroSeveridade.HasValue && r.Severity != _filtroSeveridade.Value) return false;
        var busca = _txtBusca.Text.Trim();
        if (busca.Length == 0) return true;
        return r.RuleCode.Contains(busca, StringComparison.OrdinalIgnoreCase)
            || r.ComponentName.Contains(busca, StringComparison.OrdinalIgnoreCase)
            || r.Message.Contains(busca, StringComparison.OrdinalIgnoreCase)
            || r.Detail.Contains(busca, StringComparison.OrdinalIgnoreCase)
            || r.FileName.Contains(busca, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Remonta a tabela a partir de _results, respeitando severidade e busca; mantém a seleção.</summary>
    private void AplicarFiltro()
    {
        var selecionado = _grid.CurrentRow?.Tag as RuleResult;

        // Sem atualizar o detalhe a cada linha: só uma vez no fim.
        _reconstruindoGrid = true;
        try
        {
            _grid.Rows.Clear();
            foreach (var r in _results)
                if (PassaFiltro(r))
                    AdicionarLinhaAoGrid(r);
        }
        finally
        {
            _reconstruindoGrid = false;
        }

        if (selecionado != null)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag != selecionado) continue;
                _grid.CurrentCell = row.Cells["Regra"];
                break;
            }
        }

        AtualizarContagens();
        AtualizarAreaConteudo();
        AtualizarDetalhe();
    }

    private void AdicionarLinhaAoGrid(RuleResult r)
    {
        var idx = _grid.Rows.Add((int)r.Severity, r.RuleCode, r.FileName, r.ComponentName, r.Message);
        var row = _grid.Rows[idx];
        row.Tag = r;
        row.Cells["Sev"].ToolTipText = NomeSeveridade(r.Severity);
        if (!string.IsNullOrWhiteSpace(r.Detail))
            row.Cells["Mensagem"].ToolTipText = r.Detail;
    }

    private void AdicionarResultadosAoGrid(List<RuleResult> resultados)
    {
        foreach (var r in resultados)
            if (PassaFiltro(r))
                AdicionarLinhaAoGrid(r);

        AtualizarContagens();
    }

    private void ReordenarGridPorSeveridade()
    {
        // OrderBy é estável: dentro da mesma severidade, mantém a ordem dos arquivos.
        _results = _results.OrderBy(r => r.Severity).ToList();
        AplicarFiltro();
    }

    // Ao trocar de arquivo/pasta, um filtro antigo esconderia achados do novo sem aviso.
    private void LimparFiltros()
    {
        _filtroSeveridade = null;
        _txtBusca.Clear();
        _timerBusca.Stop();   // o Clear acima dispara TextChanged
    }

    private void LimparResultados()
    {
        _results.Clear();
        _grid.Rows.Clear();
        _temResultado = false;
        _lblProgress.Text = "";
        AtualizarContagens();
        AtualizarAcoes();
        AtualizarAreaConteudo();
        AtualizarDetalhe();
    }

    // =====================================================================
    // Teclado
    // =====================================================================

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O:
                if (!Ocupado) SelectButton_Click(this, EventArgs.Empty);
                return true;
            case Keys.Control | Keys.Shift | Keys.O:
                if (!Ocupado) BatchButton_Click(this, EventArgs.Empty);
                return true;
            case Keys.F5:
                if (!Ocupado && _analyzeButton.Enabled) AnalyzeButton_Click(this, EventArgs.Empty);
                return true;
            case Keys.Escape:
                if (Ocupado) { AnalyzeButton_Click(this, EventArgs.Empty); return true; }
                if (_txtBusca.Focused && _txtBusca.TextLength > 0) { _txtBusca.Clear(); return true; }
                break;
            case Keys.Control | Keys.F:
                if (_txtBusca.Enabled) { _txtBusca.Focus(); _txtBusca.SelectAll(); }
                return true;
            case Keys.Control | Keys.E:
                if (_exportButton.Visible) ExportButton_Click(this, EventArgs.Empty);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // =====================================================================
    // Arrastar e soltar
    // =====================================================================

    private void HabilitarArrastar(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += OnDragEnter;
        c.DragLeave += OnDragLeave;
        c.DragDrop += OnDragDrop;
        foreach (Control filho in c.Controls)
            HabilitarArrastar(filho);
    }

    private static string? CaminhoArrastado(IDataObject? dados)
    {
        if (dados?.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } caminhos) return null;
        var caminho = caminhos[0];
        if (Directory.Exists(caminho)) return caminho;
        if (File.Exists(caminho) && string.Equals(Path.GetExtension(caminho), ".frx", StringComparison.OrdinalIgnoreCase))
            return caminho;
        return null;
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        var aceita = !Ocupado && CaminhoArrastado(e.Data) != null;
        e.Effect = aceita ? DragDropEffects.Copy : DragDropEffects.None;
        DefinirArrastando(aceita);
    }

    private void OnDragLeave(object? sender, EventArgs e) => DefinirArrastando(false);

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        DefinirArrastando(false);
        var caminho = CaminhoArrastado(e.Data);
        if (caminho == null || Ocupado) return;

        // Fora do evento: uma MessageBox aqui travaria o Explorer, que espera o fim do drop.
        BeginInvoke(() =>
        {
            Activate();
            if (Directory.Exists(caminho))
                SelecionarPasta(caminho);
            else
            {
                SelecionarArquivo(caminho);
                AnalyzeButton_Click(this, EventArgs.Empty);
            }
        });
    }

    private void DefinirArrastando(bool valor)
    {
        if (_arrastando == valor) return;
        _arrastando = valor;
        _cardArquivo.Destaque = valor;
        _cardArquivo.BackColor = valor ? Color.FromArgb(240, 246, 255) : _corSuperficie;
        _cardArquivo.Invalidate();
    }

    // =====================================================================
    // Seleção e análise
    // =====================================================================

    private void SelectButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "FastReport (*.frx)|*.frx|Todos os arquivos (*.*)|*.*",
            Title = "Selecionar arquivo .frx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        SelecionarArquivo(dialog.FileName);
        AnalyzeButton_Click(this, EventArgs.Empty);
    }

    private void SelecionarArquivo(string caminho)
    {
        _selectedFilePath = caminho;
        _selectedFolderPath = null;
        _frxFiles = null;
        _iconeArquivo.Text = "📄";
        _fileLabel.Text = Path.GetFileName(caminho);
        _pathLabel.Text = Path.GetDirectoryName(caminho);
        _toolTip.SetToolTip(_fileLabel, caminho);
        _toolTip.SetToolTip(_pathLabel, caminho);
        _grid.Columns["Arquivo"]!.Visible = false;
        _lblStatus.Text = "Pronto";
        LimparFiltros();

        AtualizarFerramentas();
        LimparResultados();
        AtualizarBotaoAnalisar();
    }

    private void BatchButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Selecionar pasta com arquivos .frx",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        SelecionarPasta(dialog.SelectedPath);
    }

    private void SelecionarPasta(string pasta)
    {
        _selectedFolderPath = pasta;
        _selectedFilePath = null;
        _frxFiles = null;
        _iconeArquivo.Text = "📁";
        _fileLabel.Text = Path.GetFileName(pasta.TrimEnd(Path.DirectorySeparatorChar));
        _pathLabel.Text = pasta;
        _toolTip.SetToolTip(_fileLabel, pasta);
        _toolTip.SetToolTip(_pathLabel, pasta);
        _grid.Columns["Arquivo"]!.Visible = true;
        _frxListBox.Items.Clear();
        LimparFiltros();
        AtualizarFerramentas();

        try
        {
            _frxFiles = Directory.GetFiles(pasta, "*.frx", SearchOption.TopDirectoryOnly)
                                 .OrderBy(f => Path.GetFileName(f))
                                 .ToArray();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao ler a pasta:\n{ex.Message}", "RevisorFRX",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            _pathLabel.Text = $"{pasta}  (erro ao ler)";
        }

        if (_frxFiles is { Length: 0 })
        {
            _frxFiles = null;
            _pathLabel.Text = $"{pasta}  (nenhum .frx)";
            MessageBox.Show(this, "Nenhum arquivo .frx encontrado na pasta.", "RevisorFRX",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else if (_frxFiles != null)
        {
            _pathLabel.Text = $"{pasta}  ·  {_frxFiles.Length} arquivo(s) .frx — clique em ▶ Analisar (F5)";
            foreach (var f in _frxFiles)
                _frxListBox.Items.Add("   📄  " + Path.GetFileName(f));
        }

        _lblStatus.Text = "Pronto";
        LimparResultados();
        AtualizarBotaoAnalisar();
    }

    private async void AnalyzeButton_Click(object? sender, EventArgs e)
    {
        // Durante a análise o botão vira "Cancelar".
        if (_batchCts != null)
        {
            _batchCts.Cancel();
            return;
        }
        if (_analisandoArquivo)
        {
            _cts?.Cancel();
            return;
        }

        if (!string.IsNullOrEmpty(_selectedFolderPath) && _frxFiles != null && _frxFiles.Length > 0)
        {
            await AnalisarPastaAsync(_frxFiles);
            return;
        }

        if (string.IsNullOrEmpty(_selectedFilePath)) return;

        IniciarModoAnalise();
        var cronometro = Stopwatch.StartNew();

        try
        {
            var content = await File.ReadAllTextAsync(_selectedFilePath, _cts!.Token);
            if (string.IsNullOrWhiteSpace(content))
            {
                _lblStatus.Text = "O arquivo selecionado está vazio.";
                MessageBox.Show(this, "O arquivo selecionado está vazio.", "RevisorFRX",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var resultados = await Task.Run(() => new FrxAnalyzer().Analyze(content, _ruleConfig), _cts.Token);
            _cts.Token.ThrowIfCancellationRequested();
            var compilacao = await CompilarSeAtivoAsync(_selectedFilePath!, avisarSemModulo: true, _cts.Token);
            if (compilacao.Count > 0)
                resultados = resultados.Concat(compilacao).OrderBy(r => r.Severity).ToList();
            var fileName = Path.GetFileName(_selectedFilePath!);
            foreach (var r in resultados) r.FileName = fileName;

            _results = resultados;
            _temResultado = true;
            _lblStatus.Text = $"Analisado em {cronometro.Elapsed.TotalSeconds:0.0} s  ·  {_results.Count} achado(s)  ·  {DateTime.Now:HH:mm}";
        }
        catch (OperationCanceledException)
        {
            _lblStatus.Text = "Análise cancelada.";
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "Erro ao analisar o arquivo.";
            MessageBox.Show(this, $"Erro ao analisar o arquivo:\n{ex.Message}", "Erro",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            FinalizarModoAnalise();
        }
    }

    private async Task AnalisarPastaAsync(string[] arquivos)
    {
        _batchCts = new CancellationTokenSource();
        var token = _batchCts.Token;

        LimparResultados();
        _results = new List<RuleResult>();
        _progressBar.Maximum = arquivos.Length;
        _progressBar.Value = 0;
        _progressPanel.Visible = true;
        _lblStatus.Text = "Analisando pasta…";
        AtualizarBotaoAnalisar();
        AtualizarContagens();
        AtualizarAreaConteudo();
        Cursor = Cursors.AppStarting;

        var totalArquivos = arquivos.Length;
        var cronometro = Stopwatch.StartNew();
        var concluidos = 0;

        try
        {
            for (int i = 0; i < totalArquivos; i++)
            {
                token.ThrowIfCancellationRequested();

                var caminho = arquivos[i];
                var fileName = Path.GetFileName(caminho);

                _lblProgress.Text = $"Analisando {i + 1} de {totalArquivos} — {fileName}";

                List<RuleResult> resultados;
                try
                {
                    resultados = await Task.Run(() =>
                    {
                        var content = File.ReadAllText(caminho);
                        return new FrxAnalyzer().Analyze(content, _ruleConfig);
                    }, token);
                    resultados.AddRange(await CompilarSeAtivoAsync(caminho, avisarSemModulo: false, token));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    resultados = new List<RuleResult>
                    {
                        new RuleResult
                        {
                            RuleCode = "ERRO",
                            Severity = Severity.Error,
                            ComponentName = "",
                            Message = $"Falha ao analisar: {ex.Message}",
                            FileName = fileName
                        }
                    };
                }

                token.ThrowIfCancellationRequested();

                foreach (var r in resultados)
                    r.FileName = fileName;

                _results.AddRange(resultados);
                AdicionarResultadosAoGrid(resultados);
                _progressBar.Value = i + 1;
                concluidos = i + 1;
            }

            _temResultado = true;
            ReordenarGridPorSeveridade();
            _lblStatus.Text = $"Concluído — {totalArquivos} arquivo(s) em {cronometro.Elapsed.TotalSeconds:0.0} s  ·  {_results.Count} achado(s)";
        }
        catch (OperationCanceledException)
        {
            _temResultado = _results.Count > 0;
            ReordenarGridPorSeveridade();
            _lblStatus.Text = $"Análise cancelada — {concluidos} de {totalArquivos} arquivo(s) analisado(s).";
        }
        finally
        {
            _progressPanel.Visible = false;
            _batchCts?.Dispose();
            _batchCts = null;
            Cursor = Cursors.Default;
            AtualizarBotaoAnalisar();
            AtualizarContagens();
            AtualizarAcoes();
            AtualizarAreaConteudo();
            AtualizarDetalhe();
        }
    }

    private void IniciarModoAnalise()
    {
        _analisandoArquivo = true;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _lblStatus.Text = "Analisando…";
        Cursor = Cursors.AppStarting;
        LimparResultados();
        AtualizarBotaoAnalisar();
    }

    private void FinalizarModoAnalise()
    {
        _analisandoArquivo = false;
        _cts?.Dispose();
        _cts = null;
        Cursor = Cursors.Default;
        AtualizarBotaoAnalisar();
        AtualizarAcoes();
        AplicarFiltro();
    }

    private void ExportButton_Click(object? sender, EventArgs e)
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var baseName = _selectedFilePath != null
            ? Path.GetFileNameWithoutExtension(_selectedFilePath)
            : _selectedFolderPath != null
                ? Path.GetFileName(_selectedFolderPath)
                : "relatorio";
        var suggestedName = $"RevisorFRX_{baseName}_{timestamp}.csv";

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv|Todos os arquivos (*.*)|*.*",
            FileName = suggestedName,
            Title = "Exportar relatório CSV"
        };
        if (dialog.ShowDialog() != DialogResult.OK) return;

        if (_results.Count == 0)
        {
            MessageBox.Show("Nenhum resultado para exportar.", "RevisorFRX",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            ExportarCsv(_results, dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Não foi possível salvar o CSV (o arquivo está aberto em outro programa?):\n{ex.Message}",
                "Exportar relatório CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _lblStatus.Text = $"CSV exportado: {dialog.FileName}";
        MessageBox.Show("Relatório exportado com sucesso!", "RevisorFRX",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void ExportarCsv(List<RuleResult> results, string filePath)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Arquivo;Regra;Severidade;Componente;Mensagem;Detalhe");

        foreach (var r in results)
        {
            var linha = string.Join(";", new[]
            {
                Escapar(r.FileName),
                Escapar(r.RuleCode),
                Escapar(r.Severity.ToString()),
                Escapar(r.ComponentName),
                Escapar(r.Message),
                Escapar(r.Detail)
            });
            sb.AppendLine(linha);
        }

        File.WriteAllText(filePath, sb.ToString(),
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Escapar(string valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        if (valor.Contains(';') || valor.Contains('"') || valor.Contains('\n'))
            return $"\"{valor.Replace("\"", "\"\"")}\"";
        return valor;
    }

    // Fechar no meio de uma análise: cancela para não deixar o Preview.exe (Comp-1) rodando à toa.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        _batchCts?.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _timerBusca.Dispose();
            _cts?.Dispose();
            _batchCts?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void BtnConfig_Click(object? sender, EventArgs e)
    {
        using var configForm = new ConfigForm(_ruleConfig, _settings.PreviewExePath, _settings.DllsSistemaPath);
        if (configForm.ShowDialog(this) == DialogResult.OK)
        {
            _ruleConfig = configForm.Config;
            AtualizarRegrasAtivas();

            if (configForm.PreviewExePath != _settings.PreviewExePath ||
                configForm.DllsSistemaPath != _settings.DllsSistemaPath)
            {
                _settings.PreviewExePath = configForm.PreviewExePath;
                _settings.DllsSistemaPath = configForm.DllsSistemaPath;
                try
                {
                    _settings.Salvar();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"A configuração vale nesta sessão, mas não foi salva:\n{ex.Message}",
                        "Configuração", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    private void BtnAjuda_Click(object? sender, EventArgs e)
    {
        using var help = new HelpForm();
        help.ShowDialog(this);
    }

    // O preview usa a FastReport.dll 2022 (.NET Framework 4.0), que não carrega neste
    // processo .NET 8 — por isso é um executável à parte (RevisorFRX.Preview, net48).
    private void BtnPreview_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedFilePath)) return;

        var exe = LocalizarPreviewOuAvisar("Preview do layout");
        if (exe == null) return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"\"{_selectedFilePath}\"",
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao abrir o preview:\n{ex.Message}",
                "Preview do layout", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? LocalizarPreviewOuAvisar(string titulo)
    {
        var exe = _settings.LocalizarPreview();
        if (exe != null) return exe;

        var onde = string.IsNullOrWhiteSpace(_settings.PreviewExePath)
            ? "Copie a pasta Preview (com as DLLs do FastReport) para:\n" + AppSettings.CaminhosPadraoDoPreview()[0]
            : "O caminho configurado em ⚙ Configurações não existe mais:\n" + _settings.PreviewExePath;

        MessageBox.Show(
            "O módulo de preview não foi encontrado.\n\n" + onde +
            "\n\nOu indique o RevisorFRX.Preview.exe em ⚙ Configurações → Preview.",
            titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
        return null;
    }

    // Gera o PDF do layout sem abrir a janela do preview: chama o Preview.exe em modo
    // --pdf (sem interface) e abre o resultado no leitor de PDF padrão do Windows.
    private void BtnPdf_Click(object? sender, EventArgs e)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("📄 Com os nomes dos campos  ([Dados.X])", null,
            async (_, _) => await GerarPdfAsync(marcas: null, "PDF do layout"));
        menu.Items.Add("🧪 Com dados de exemplo  (valores fictícios formatados)", null,
            async (_, _) => await GerarPdfAsync(marcas: null, "PDF com dados de exemplo", dadosExemplo: true));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_btnPdf, new Point(0, _btnPdf.Height));
    }

    /// <param name="marcas">Achados a pintar no layout (null = PDF limpo).</param>
    /// <param name="dadosExemplo">Preenche os campos com valores de exemplo em vez de [Dados.X].</param>
    private async Task GerarPdfAsync(IReadOnlyCollection<RuleResult>? marcas, string titulo, bool dadosExemplo = false)
    {
        if (string.IsNullOrEmpty(_selectedFilePath) || _gerandoPdf) return;

        var exe = LocalizarPreviewOuAvisar(titulo);
        if (exe == null) return;

        var frxPath = _selectedFilePath;
        var sufixo = marcas != null ? "achados" : dadosExemplo ? "exemplo" : "layout";
        // Nome com horário: o PDF anterior pode estar aberto (travado) no leitor.
        var pdfPath = Path.Combine(PreviewRunner.PastaTemporaria,
            $"{Path.GetFileNameWithoutExtension(frxPath)}.{sufixo}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.pdf");

        // Um PDF por vez: todos os pontos que geram PDF consultam _gerandoPdf.
        _gerandoPdf = true;
        _btnPdf.Enabled = false;
        _btnVerLayout.Enabled = false;
        AtualizarDetalhe();
        Cursor = Cursors.WaitCursor;
        try
        {
            var args = $"--pdf \"{frxPath}\" \"{pdfPath}\"";
            if (dadosExemplo)
                args += " --dados-exemplo";
            if (marcas != null)
            {
                var arquivoMarcas = pdfPath + ".marcas.tsv";
                await File.WriteAllLinesAsync(arquivoMarcas, marcas
                    .Where(TemComponenteNoLayout)
                    .Select(m => $"{m.ComponentName}\t{m.RuleCode}\t{m.Severity}"));
                args += $" --marcas \"{arquivoMarcas}\"";
            }

            var codigo = await PreviewRunner.ExecutarAsync(exe, args, TimeSpan.FromMinutes(2));
            if (codigo == null)
            {
                MessageBox.Show(this, "A geração do PDF passou de 2 minutos e foi interrompida.",
                    titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (codigo != 0 || !File.Exists(pdfPath))
            {
                var erroPath = pdfPath + ".erro.txt";
                var detalhe = File.Exists(erroPath) ? File.ReadAllText(erroPath) : $"código de saída {codigo}";
                MessageBox.Show(this, $"Não foi possível gerar o PDF:\n\n{detalhe}\n\nO botão 👁 Preview abre o preview com o log completo.",
                    titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pdfPath) { UseShellExecute = true });

            var avisoPath = pdfPath + ".aviso.txt";
            if (File.Exists(avisoPath))
                MessageBox.Show(this, "PDF gerado, com observações:\n\n" + File.ReadAllText(avisoPath),
                    titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao gerar o PDF:\n{ex.Message}",
                titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
            _gerandoPdf = false;
            _btnPdf.Enabled = !string.IsNullOrEmpty(_selectedFilePath);
            _btnVerLayout.Enabled = true;
            AtualizarDetalhe();
        }
    }

    private void AbrirNoDesigner(string? componente)
    {
        if (string.IsNullOrEmpty(_selectedFilePath)) return;
        var exe = LocalizarPreviewOuAvisar("Designer");
        if (exe == null) return;

        try
        {
            PreviewRunner.AbrirDesigner(exe, _selectedFilePath, componente);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao abrir o designer:\n{ex.Message}", "Designer",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Comp-1: compila com o FastReport real. Sem o módulo Preview, devolve vazio — a regra
    /// simplesmente não roda (no modo arquivo único, avisa uma vez).
    /// </summary>
    private async Task<List<RuleResult>> CompilarSeAtivoAsync(string frxPath, bool avisarSemModulo,
        CancellationToken token)
    {
        if (!_ruleConfig.IsEnabled(FastReportCompilerOutput.RuleCode)) return [];

        var exe = _settings.LocalizarPreview();
        if (exe == null)
        {
            return avisarSemModulo
                ? [new RuleResult
                  {
                      RuleCode = FastReportCompilerOutput.RuleCode,
                      Severity = Severity.Info,
                      ComponentName = "Compilação",
                      Message = "Comp-1 não executada: módulo Preview não encontrado (ver ⚙ Configurações → Preview).",
                  }]
                : [];
        }

        try
        {
            return await PreviewRunner.CompilarAsync(exe, frxPath, _settings.DllsSistemaPath, token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return [new RuleResult
            {
                RuleCode = FastReportCompilerOutput.RuleCode,
                Severity = Severity.Warning,
                ComponentName = "Compilação",
                Message = "Não foi possível executar a verificação de compilação.",
                Detail = ex.Message
            }];
        }
    }


    private void CorrigirAchados(List<RuleResult> alvos)
    {
        if (string.IsNullOrEmpty(_selectedFilePath) || alvos.Count == 0) return;

        var filePath = _selectedFilePath;
        const string titulo = "Corrigir automaticamente";

        AutoFixResult resultado;
        bool temBom;
        try
        {
            var bytes = File.ReadAllBytes(filePath);
            temBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            resultado = FrxAutoFixer.Corrigir(File.ReadAllText(filePath), alvos);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao corrigir:\n{ex.Message}", titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        static string Lista(IEnumerable<string> itens, int max)
        {
            var l = itens.ToList();
            var texto = string.Join("\n", l.Take(max).Select(i => "  • " + i));
            return l.Count > max ? texto + $"\n  … e mais {l.Count - max}" : texto;
        }

        if (!resultado.HasChanges)
        {
            MessageBox.Show(this, "Nenhuma correção pôde ser aplicada:\n\n" + Lista(resultado.NaoAplicadas, 10),
                titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Rede de segurança: a correção não pode criar problema novo.
        if (resultado.Regressions.Count > 0)
        {
            MessageBox.Show(this,
                "A correção foi cancelada: a cópia passaria a ter achados que o original não tem.\n\n" +
                Lista(resultado.Regressions.Select(r => $"[{r.RuleCode}] {r.ComponentName}: {r.Message}"), 10) +
                "\n\nNenhum arquivo foi gravado.",
                titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var resumo = $"{resultado.Aplicadas.Count} correção(ões):\n" + Lista(resultado.Aplicadas, 12);
        if (resultado.NaoAplicadas.Count > 0)
            resumo += "\n\nNão corrigidos (fazer no designer):\n" + Lista(resultado.NaoAplicadas, 6);
        if (resultado.NaoResolvidos.Count > 0)
            resumo += "\n\n⚠ Continuam aparecendo na análise:\n" +
                      Lista(resultado.NaoResolvidos.Select(r => $"[{r.RuleCode}] {r.ComponentName}"), 6);

        if (MessageBox.Show(this, resumo + "\n\nSalvar a cópia corrigida? (o original não é alterado)", titulo,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        using var dialog = new SaveFileDialog
        {
            Filter = "FastReport (*.frx)|*.frx",
            Title = "Salvar cópia corrigida",
            InitialDirectory = Path.GetDirectoryName(filePath),
            FileName = Path.GetFileNameWithoutExtension(filePath) + ".corrigido.frx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        if (string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Escolha um nome diferente do arquivo original.", titulo,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, resultado.Content, new System.Text.UTF8Encoding(temBom));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao salvar:\n{ex.Message}", titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (MessageBox.Show(this, $"Cópia salva em:\n{dialog.FileName}\n\nAbrir a cópia corrigida e analisar agora?",
                titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
        {
            SelecionarArquivo(dialog.FileName);
            AnalyzeButton_Click(this, EventArgs.Empty);
        }
    }

    private void BtnOtimizar_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedFilePath)) return;

        using var form = new OtimizarForm(_selectedFilePath);
        form.ShowDialog(this);
    }

    private async void BtnSchema_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedFilePath)) return;

        var filePath = _selectedFilePath;
        var fileName = Path.GetFileName(filePath);

        Cursor = Cursors.WaitCursor;
        try
        {
            var fields = await Task.Run(() =>
            {
                var xml = File.ReadAllText(filePath);
                var doc = XDocument.Parse(xml);
                return SchemaExtractor.Extract(doc);
            });

            if (fields.Count == 0)
            {
                MessageBox.Show("Nenhum campo foi encontrado no Dictionary deste arquivo .frx.",
                    "Explorador de Schema", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var form = new SchemaExplorerForm(fields, fileName);
            form.ShowDialog(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao carregar o schema:\n{ex.Message}",
                "Explorador de Schema", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
