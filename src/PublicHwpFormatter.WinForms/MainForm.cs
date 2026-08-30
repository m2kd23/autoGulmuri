using System.Drawing.Text;
using System.Runtime.InteropServices;
using PublicHwpFormatter.Core.Automation;
using PublicHwpFormatter.Core.Configuration;
using PublicHwpFormatter.Core.Formatting;
using PublicHwpFormatter.WinForms.Hwp;
using PublicHwpFormatter.WinForms.Logging;

namespace PublicHwpFormatter.WinForms;

internal sealed class MainForm : Form
{
    private static readonly Size CommandButtonSize = new(104, 40);
    private const int WmMouseActivate = 0x0021;
    private const int WmHotKey = 0x0312;
    private const int MaNoActivate = 3;
    private const int WsExNoActivate = 0x08000000;
    private const int HotKeyId = 0x4755;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint Vk2 = 0x0032;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Label _statusLabel = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        ForeColor = Color.DimGray,
        TextAlign = ContentAlignment.MiddleLeft,
        Text = "준비됨",
    };

    private readonly Button _convertButton = new NonActivatingButton()
    {
        Text = "변환",
        AutoSize = false,
        Size = CommandButtonSize,
    };

    private readonly SettingsStore _settingsStore;
    private readonly SafeAuditLogger _logger;
    private FormatterSettings _settings;

    public MainForm()
    {
        Text = "오트글머리로 문서작업 편하게";
        var minimumClientSize = new Size(450, 265);
        ClientSize = minimumClientSize;
        MinimumSize = SizeFromClientSize(minimumClientSize);
        MaximumSize = SizeFromClientSize(new Size(650, 380));
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Malgun Gothic", 9F);

        var applicationDirectory = AppContext.BaseDirectory;
        _logger = new SafeAuditLogger();
        var userSettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PublicHwpFormatter",
            "config.json");
        _settingsStore = new SettingsStore(userSettingsPath);
        MigratePackagedSettingsIfNeeded(Path.Combine(applicationDirectory, "config.json"));
        _settings = LoadSettingsOrDefaults();
        TopMost = _settings.AlwaysOnTop;
        CreateDesktopShortcutIfMissing();

        var instruction = new Label
        {
            Text = "한글에서 변환할 문장을 블록 지정한 후\r\n아래 버튼을 눌러주세요.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        var settingsButton = new Button { Text = "설정", AutoSize = false, Size = CommandButtonSize };
        var exitButton = new Button { Text = "종료", AutoSize = false, Size = CommandButtonSize };
        settingsButton.Click += (_, _) => ShowSettings();
        exitButton.Click += (_, _) => Close();
        _convertButton.Click += (_, _) => ConvertSelection();

        var buttonPanel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.None,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(0, 3, 0, 3),
        };
        buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonPanel.Controls.Add(_convertButton, 0, 0);
        buttonPanel.Controls.Add(settingsButton, 1, 0);
        buttonPanel.Controls.Add(exitButton, 2, 0);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 18, 24, 18),
            RowCount = 3,
            ColumnCount = 1,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(instruction, 0, 0);
        layout.Controls.Add(buttonPanel, 0, 1);
        layout.Controls.Add(_statusLabel, 0, 2);
        Controls.Add(layout);
    }

    private void MigratePackagedSettingsIfNeeded(string packagedSettingsPath)
    {
        if (File.Exists(_settingsStore.Path) || !File.Exists(packagedSettingsPath))
        {
            return;
        }

        try
        {
            var packagedSettings = new SettingsStore(packagedSettingsPath).Load();
            _settingsStore.Save(packagedSettings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _logger.Write("config_migration_failed", exception.GetType().Name);
        }
    }

    private FormatterSettings LoadSettingsOrDefaults()
    {
        try
        {
            return _settingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _logger.Write("config_load_failed", exception.GetType().Name);
            MessageBox.Show(this, "config.json을 읽지 못해 기본 설정을 사용합니다.\r\n" + exception.Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return new FormatterSettings();
        }
    }

    private void ConvertSelection()
    {
        _convertButton.Enabled = false;
        try
        {
            _settings.Validate();
            if (!IsFontInstalled(_settings.FontFamily))
            {
                SetStatus($"'{_settings.FontFamily}' 글꼴이 없습니다.");
                _logger.Write("font_missing", "font=" + _settings.FontFamily);
                return;
            }

            var session = HwpRunningObjectFactory.Attach();
            // A non-empty HWP selection itself proves that a document is open. Do not query
            // XHwpDocuments.Count here: in some HWP instances that extra COM request can wait
            // indefinitely while the selection API is already ready to answer.
            SetStatus("한글 연결됨. 선택영역 확인 중...");
            var selection = session.ReadSelectedParagraphs();
            SetStatus("선택영역 확인");

            var applied = new List<AppliedParagraph>();
            // Process from bottom to top. Earlier saved coordinates remain valid even when text length changes.
            foreach (var paragraph in selection.Paragraphs.Reverse())
            {
                var plan = paragraph.IncludesParagraphStart
                    ? ParagraphFormatter.Plan(paragraph.Text, _settings)
                    : new ParagraphPlan(ParagraphDisposition.NoMatchingRule, 0, null, string.Empty);
                var result = session.Apply(paragraph, plan, _settings);
                applied.Add(new AppliedParagraph(paragraph, result));
            }

            var converted = applied.Count(x => x.Result.Success);
            var excluded = selection.Paragraphs.Count - converted;
            var selectionRestored = session.TryRestoreSelection(selection, applied);

            if (converted == 0)
            {
                SetStatus("선택영역에 설정된 선행 공백 수와 일치하는 문단이 없습니다.");
            }
            else
            {
                SetStatus($"총 {selection.Paragraphs.Count}개 문단 중 {converted}개 변환 완료 / {excluded}개 제외"
                    + (selectionRestored ? string.Empty : " (선택영역 복원 불가)"));
            }

            _logger.Write("conversion_finished",
                $"paragraphs={selection.Paragraphs.Count};converted={converted};excluded={excluded};selectionRestored={selectionRestored}");
        }
        catch (HwpNotRunningException exception)
        {
            SetStatus(exception.Message);
            _logger.Write("hwp_not_running", string.Empty);
        }
        catch (HwpAutomationUnavailableException exception)
        {
            SetStatus("한글 Automation 연결 불가");
            MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _logger.Write("automation_unavailable", string.Empty);
        }
        catch (HwpAutomationAmbiguousException exception)
        {
            SetStatus("변환 대상 한글 창을 판단할 수 없습니다.");
            MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _logger.Write("automation_ambiguous", string.Empty);
        }
        catch (NoOpenHwpDocumentException exception)
        {
            SetStatus(exception.Message);
            _logger.Write("document_missing", string.Empty);
        }
        catch (NoHwpSelectionException exception)
        {
            SetStatus(exception.Message);
            _logger.Write("selection_missing", string.Empty);
        }
        catch (HwpSelectionReadException exception)
        {
            SetStatus("선택영역을 읽지 못했습니다.");
            MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _logger.Write("selection_read_failed", exception.Message);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            SetStatus("변환 중 오류가 발생했습니다. 한글 문서 상태를 확인해 주세요.");
            _logger.Write("conversion_failed", exception.GetType().Name);
        }
        finally
        {
            _convertButton.Enabled = true;
        }
    }

    private void ShowSettings()
    {
        using var dialog = new SettingsForm(_settings);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Value is null)
        {
            return;
        }

        try
        {
            _settingsStore.Save(dialog.Value);
            _settings = _settingsStore.Load();
            TopMost = _settings.AlwaysOnTop;
            SetStatus("설정을 저장했습니다. 다음 실행에도 유지됩니다.");
            _logger.Write("settings_saved", "ruleCount=" + _settings.Levels.Count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, "설정을 저장하지 못했습니다.\r\n" + exception.Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            _logger.Write("settings_save_failed", exception.GetType().Name);
        }
    }

    private void SetStatus(string text) => _statusLabel.Text = text;

    private void CreateDesktopShortcutIfMissing()
    {
        var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktopPath))
        {
            return;
        }

        var shortcutPath = Path.Combine(desktopPath, Text + ".lnk");
        if (File.Exists(shortcutPath))
        {
            return;
        }

        object? shellObject = null;
        object? shortcutObject = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return;
            }

            shellObject = Activator.CreateInstance(shellType);
            dynamic shell = shellObject ?? throw new InvalidOperationException("shortcut_shell_unavailable");
            shortcutObject = shell.CreateShortcut(shortcutPath);
            dynamic shortcut = shortcutObject;
            shortcut.TargetPath = Application.ExecutablePath;
            shortcut.WorkingDirectory = AppContext.BaseDirectory;
            shortcut.Description = Text;
            shortcut.IconLocation = Application.ExecutablePath + ",0";
            shortcut.Save();
            _logger.Write("desktop_shortcut_created", "shortcut_created");
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // A restricted desktop or a policy-blocked WScript host must not prevent startup.
            _logger.Write("desktop_shortcut_failed", exception.GetType().Name);
        }
        finally
        {
            if (shortcutObject is not null && Marshal.IsComObject(shortcutObject))
            {
                Marshal.FinalReleaseComObject(shortcutObject);
            }

            if (shellObject is not null && Marshal.IsComObject(shellObject))
            {
                Marshal.FinalReleaseComObject(shellObject);
            }
        }
    }

    // This is a palette-like helper, not an editor. Marking the top-level window as
    // WS_EX_NOACTIVATE prevents Windows from moving keyboard focus away from HWP when the
    // user clicks any child control, including 변환.
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= WsExNoActivate;
            return parameters;
        }
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>
    /// Clicking a child button normally sends WM_MOUSEACTIVATE to this top-level form, not
    /// necessarily to the Button control. Keep HWP active while the user clicks 변환 so its
    /// block selection is still available to Automation. The click itself is still delivered.
    /// </summary>
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmHotKey && message.WParam == (IntPtr)HotKeyId)
        {
            if (_convertButton.Enabled)
            {
                ConvertSelection();
            }
            return;
        }

        if (message.Msg == WmMouseActivate)
        {
            message.Result = (IntPtr)MaNoActivate;
            return;
        }

        base.WndProc(ref message);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!RegisterHotKey(Handle, HotKeyId, ModControl | ModShift, Vk2))
        {
            _logger.Write("hotkey_registration_failed", "Ctrl+Shift+2;error=" + Marshal.GetLastWin32Error());
            SetStatus("Ctrl+Shift+2 단축키를 등록하지 못했습니다.");
        }
        else
        {
            _logger.Write("hotkey_registered", "Ctrl+Shift+2");
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (IsHandleCreated)
        {
            UnregisterHotKey(Handle, HotKeyId);
        }

        base.OnHandleDestroyed(e);
    }

    private static bool IsFontInstalled(string fontFamily)
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(x => string.Equals(x.Name, fontFamily, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Keeps the HWP editor active while the user clicks 변환. Some HWP builds clear a block
    /// selection when another top-level window is activated; MA_NOACTIVATE still delivers the
    /// mouse click to this button without stealing that focus.
    /// </summary>
    private sealed class NonActivatingButton : Button
    {
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmMouseActivate)
            {
                message.Result = (IntPtr)MaNoActivate;
                return;
            }

            base.WndProc(ref message);
        }
    }
}
