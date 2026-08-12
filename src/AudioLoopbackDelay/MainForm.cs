using System.Globalization;
using System.Text;
using AudioLoopbackDelay.Audio;
using AudioLoopbackDelay.Controls;
using AudioLoopbackDelay.Core;

namespace AudioLoopbackDelay;

internal sealed class MainForm : Form
{
    private readonly ComboBox backendCombo = Combo();
    private readonly ComboBox outputCombo = Combo();
    private readonly ComboBox inputCombo = Combo();
    private readonly ComboBox outputChannelCombo = Combo();
    private readonly ComboBox inputChannelCombo = Combo();
    private readonly ComboBox sampleRateCombo = Combo();
    private readonly NumericUpDown bufferMilliseconds = Numeric(3, 200, 10);
    private readonly NumericUpDown maximumDelayMilliseconds = Numeric(10, 1_300, 250);
    private readonly NumericUpDown signalLevelDb = Numeric(-40, -3, -18);
    private readonly Button startButton = Button("开始测量", UiTheme.Accent);
    private readonly Button refreshButton = Button("刷新设备", UiTheme.PanelRaised);
    private readonly Button exportButton = Button("导出 CSV", UiTheme.PanelRaised);
    private readonly Label latencyLabel = Label("—", 38, FontStyle.Bold, UiTheme.Text);
    private readonly Label sampleLabel = Label("— samples", 12, FontStyle.Regular, UiTheme.Muted);
    private readonly Label jitterLabel = Label("—", 18, FontStyle.Bold, UiTheme.Text);
    private readonly Label snrLabel = Label("—", 18, FontStyle.Bold, UiTheme.Text);
    private readonly Label correlationLabel = Label("—", 18, FontStyle.Bold, UiTheme.Text);
    private readonly Label statusLabel = Label("准备就绪", 11, FontStyle.Bold, UiTheme.Muted);
    private readonly Label backendStatusLabel = Label("", 9, FontStyle.Regular, UiTheme.Muted);
    private readonly Panel statusDot = new() { Width = 10, Height = 10, BackColor = UiTheme.Muted };
    private readonly HistoryChart chart = new() { Dock = DockStyle.Fill };
    private readonly List<DelayMeasurement> history = [];
    private readonly object historySync = new();

    private IAudioMeasurementSession? session;
    private bool measuring;

    public MainForm()
    {
        Text = "Loopback Lab — 音频延迟测试";
        MinimumSize = new Size(980, 720);
        Size = new Size(1180, 790);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;
        Font = UiTheme.Font(10);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        backendCombo.Items.AddRange(["ASIO（推荐，精确同步）", "WASAPI（兼容模式）"]);
        backendCombo.SelectedIndex = 0;
        sampleRateCombo.Items.AddRange(["44100", "48000", "88200", "96000", "192000"]);
        sampleRateCombo.SelectedItem = "48000";
        sampleRateCombo.SelectedIndexChanged += (_, _) => UpdateMaximumDelayRange();
        FillChannels(outputChannelCombo, 16);
        FillChannels(inputChannelCombo, 16);
        backendCombo.SelectedIndexChanged += (_, _) => RefreshDevices();
        outputCombo.SelectedIndexChanged += (_, _) => UpdateDeviceChannels();
        inputCombo.SelectedIndexChanged += (_, _) => UpdateDeviceChannels();
        refreshButton.Click += (_, _) => RefreshDevices();
        startButton.Click += (_, _) => ToggleMeasurement();
        exportButton.Click += (_, _) => ExportCsv();
        FormClosing += (_, _) => StopMeasurement();
        Shown += (_, _) => RefreshDevices();
        UpdateMaximumDelayRange();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(28, 20, 28, 22),
            BackColor = UiTheme.Background
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background };
        header.Controls.Add(Label("LOOPBACK LAB", 21, FontStyle.Bold, UiTheme.Text, 0, 2));
        header.Controls.Add(Label("Windows 音频往返延迟分析器", 10, FontStyle.Regular, UiTheme.Muted, 2, 38));
        var safety = Label("⚠ 测试前请将输出音量调低", 9, FontStyle.Bold, UiTheme.Warning);
        safety.AutoSize = true;
        safety.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        safety.Location = new Point(0, 17);
        header.Controls.Add(safety);
        header.Resize += (_, _) => safety.Left = header.ClientSize.Width - safety.Width;
        root.Controls.Add(header, 0, 0);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = UiTheme.Background };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(content, 0, 1);

        var settingsCard = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 18, 0), Padding = new Padding(22) };
        content.Controls.Add(settingsCard, 0, 0);
        var settingsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Panel,
            Padding = new Padding(0)
        };
        settingsCard.Controls.Add(settingsFlow);
        settingsFlow.Controls.Add(Label("音频设置", 15, FontStyle.Bold, UiTheme.Text));
        settingsFlow.Controls.Add(Field("驱动模式", backendCombo));
        settingsFlow.Controls.Add(Field("输出设备 / ASIO 驱动", outputCombo));
        settingsFlow.Controls.Add(Field("输入设备", inputCombo));

        var channels = new TableLayoutPanel { Width = 292, Height = 62, ColumnCount = 2 };
        channels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        channels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        channels.Controls.Add(Field("输出通道", outputChannelCombo, 136), 0, 0);
        channels.Controls.Add(Field("输入通道", inputChannelCombo, 136), 1, 0);
        settingsFlow.Controls.Add(channels);

        var format = new TableLayoutPanel { Width = 292, Height = 62, ColumnCount = 2 };
        format.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        format.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        format.Controls.Add(Field("采样率", sampleRateCombo, 136), 0, 0);
        format.Controls.Add(Field("缓冲 (ms)", bufferMilliseconds, 136), 1, 0);
        settingsFlow.Controls.Add(format);

        var range = new TableLayoutPanel { Width = 292, Height = 62, ColumnCount = 2 };
        range.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        range.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        range.Controls.Add(Field("最大延迟 (ms)", maximumDelayMilliseconds, 136), 0, 0);
        range.Controls.Add(Field("信号电平 (dBFS)", signalLevelDb, 136), 1, 0);
        settingsFlow.Controls.Add(range);

        var guide = new RoundedPanel { Width = 292, Height = 98, BackColor = UiTheme.PanelRaised, BorderColor = UiTheme.Border, Padding = new Padding(12) };
        guide.Controls.Add(Label("物理连接", 9, FontStyle.Bold, UiTheme.AccentBlue, 12, 10));
        guide.Controls.Add(Label("所选输出  →  音频线缆/被测设备  →  所选输入\n\n建议关闭 Windows 音效、监听和自动增益。", 8.5f, FontStyle.Regular, UiTheme.Muted, 12, 34));
        settingsFlow.Controls.Add(guide);

        var buttons = new FlowLayoutPanel { Width = 292, Height = 42, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 12, 0, 0) };
        startButton.Width = 158;
        refreshButton.Width = 120;
        buttons.Controls.Add(startButton);
        buttons.Controls.Add(refreshButton);
        settingsFlow.Controls.Add(buttons);

        var dashboard = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, BackColor = UiTheme.Background };
        dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute, 220));
        dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        content.Controls.Add(dashboard, 1, 0);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, BackColor = UiTheme.Background };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17.33f));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17.33f));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17.33f));
        metrics.Controls.Add(MetricCard("往返延迟", latencyLabel, sampleLabel, true), 0, 0);
        metrics.Controls.Add(MetricCard("抖动 σ", jitterLabel, Label("ms", 9, FontStyle.Regular, UiTheme.Muted)), 1, 0);
        metrics.Controls.Add(MetricCard("信噪比", snrLabel, Label("dB", 9, FontStyle.Regular, UiTheme.Muted)), 2, 0);
        metrics.Controls.Add(MetricCard("相关度", correlationLabel, Label("0 — 1", 9, FontStyle.Regular, UiTheme.Muted)), 3, 0);
        dashboard.Controls.Add(metrics, 0, 0);

        var chartCard = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 16, 0, 16), Padding = new Padding(14) };
        var chartLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, BackColor = UiTheme.Panel };
        chartLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var chartHeader = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Panel };
        chartHeader.Controls.Add(Label("延迟稳定性", 11, FontStyle.Bold, UiTheme.Text, 4, 3));
        exportButton.Width = 94;
        exportButton.Height = 30;
        exportButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        chartHeader.Controls.Add(exportButton);
        chartHeader.Resize += (_, _) => exportButton.Left = chartHeader.ClientSize.Width - exportButton.Width;
        chartLayout.Controls.Add(chartHeader, 0, 0);
        chartLayout.Controls.Add(chart, 0, 1);
        chartCard.Controls.Add(chartLayout);
        dashboard.Controls.Add(chartCard, 0, 1);

        var statusCard = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 10) };
        statusDot.Location = new Point(18, 22);
        statusCard.Controls.Add(statusDot);
        statusLabel.Location = new Point(40, 13);
        statusLabel.AutoSize = true;
        backendStatusLabel.Location = new Point(40, 39);
        backendStatusLabel.AutoSize = true;
        statusCard.Controls.Add(statusLabel);
        statusCard.Controls.Add(backendStatusLabel);
        dashboard.Controls.Add(statusCard, 0, 2);

        var footer = Label(
            "参考 jack_delay 的实测理念 · ASIO 模式用于精确测量，WASAPI 模式结果包含 Windows 调度误差",
            8.5f,
            FontStyle.Regular,
            UiTheme.Muted);
        footer.Dock = DockStyle.Fill;
        footer.TextAlign = ContentAlignment.MiddleCenter;
        root.Controls.Add(footer, 0, 2);
    }

    private void RefreshDevices()
    {
        if (measuring)
        {
            return;
        }

        UseWaitCursor = true;
        try
        {
            outputCombo.Items.Clear();
            inputCombo.Items.Clear();
            var useAsio = backendCombo.SelectedIndex == 0;
            if (useAsio)
            {
                var devices = AudioDeviceService.GetAsioDevices();
                outputCombo.Items.AddRange(devices.Cast<object>().ToArray());
                inputCombo.Items.AddRange(devices.Cast<object>().ToArray());
                inputCombo.Enabled = false;
                bufferMilliseconds.Enabled = false;
                backendStatusLabel.Text = devices.Count > 0
                    ? "ASIO：输入输出共用同一硬件时钟，适合精确往返延迟测量"
                    : "未发现 ASIO 驱动；可切换到 WASAPI 兼容模式";
            }
            else
            {
                outputCombo.Items.AddRange(AudioDeviceService.GetWasapiOutputs().Cast<object>().ToArray());
                inputCombo.Items.AddRange(AudioDeviceService.GetWasapiInputs().Cast<object>().ToArray());
                inputCombo.Enabled = true;
                bufferMilliseconds.Enabled = true;
                backendStatusLabel.Text = "WASAPI 共享模式：兼容性好，结果会受独立流启动时间和系统调度影响";
            }

            if (outputCombo.Items.Count > 0)
            {
                outputCombo.SelectedIndex = 0;
            }

            if (inputCombo.Items.Count > 0)
            {
                inputCombo.SelectedIndex = 0;
            }

            SetStatus(outputCombo.Items.Count > 0 ? "准备就绪" : "没有可用设备", outputCombo.Items.Count > 0 ? UiTheme.Muted : UiTheme.Warning);
        }
        catch (Exception exception)
        {
            SetStatus("设备枚举失败", UiTheme.Danger);
            MessageBox.Show(this, exception.Message, "设备错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void ToggleMeasurement()
    {
        if (measuring)
        {
            StopMeasurement();
            return;
        }

        if (outputCombo.SelectedItem is not AudioDeviceInfo output)
        {
            MessageBox.Show(this, "请先选择可用的输出设备。", "无法开始", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var useAsio = backendCombo.SelectedIndex == 0;
        var input = useAsio ? output : inputCombo.SelectedItem as AudioDeviceInfo;
        if (input is null)
        {
            MessageBox.Show(this, "请先选择可用的输入设备。", "无法开始", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var settings = new MeasurementSettings(
            useAsio ? AudioBackendKind.Asio : AudioBackendKind.Wasapi,
            output.Id,
            input.Id,
            outputChannelCombo.SelectedIndex,
            inputChannelCombo.SelectedIndex,
            int.Parse((string)sampleRateCombo.SelectedItem!, CultureInfo.InvariantCulture),
            (int)bufferMilliseconds.Value,
            (int)maximumDelayMilliseconds.Value,
            (double)signalLevelDb.Value);

        try
        {
            lock (historySync)
            {
                history.Clear();
            }
            chart.ClearMeasurements();
            session = settings.Backend == AudioBackendKind.Asio
                ? new AsioMeasurementSession(settings)
                : new WasapiMeasurementSession(settings);
            session.MeasurementAvailable += OnMeasurementAvailable;
            session.Failed += OnSessionFailed;
            session.Start();
            measuring = true;
            SetSettingsEnabled(false);
            startButton.Text = "停止测量";
            startButton.BackColor = UiTheme.Danger;
            SetStatus("正在寻找环回信号…", UiTheme.Warning);
            backendStatusLabel.Text = session.BackendDescription;
        }
        catch (Exception exception)
        {
            session?.Dispose();
            session = null;
            MessageBox.Show(this, ExplainAudioError(exception), "无法启动音频", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus("启动失败", UiTheme.Danger);
        }
    }

    private void StopMeasurement()
    {
        if (session is not null)
        {
            session.MeasurementAvailable -= OnMeasurementAvailable;
            session.Failed -= OnSessionFailed;
            session.Dispose();
            session = null;
        }

        measuring = false;
        SetSettingsEnabled(true);
        startButton.Text = "开始测量";
        startButton.BackColor = UiTheme.Accent;
        SetStatus("测量已停止", UiTheme.Muted);
    }

    private void OnMeasurementAvailable(object? sender, DelayMeasurement measurement)
    {
        if (IsDisposed)
        {
            return;
        }

        BeginInvoke(() =>
        {
            if (!measuring)
            {
                return;
            }

            if (measurement.IsLocked)
            {
                lock (historySync)
                {
                    history.Add(measurement);
                }
                latencyLabel.Text = $"{measurement.DelayMilliseconds:F3} ms";
                sampleLabel.Text = $"{measurement.DelaySamples:F2} samples  @  {measurement.SampleRate / 1000.0:0.#} kHz";
                snrLabel.Text = $"{measurement.SignalToNoiseDb:F1}";
                correlationLabel.Text = $"{measurement.Correlation:F3}";
                var recent = history.TakeLast(30).Select(item => item.DelayMilliseconds);
                jitterLabel.Text = $"{MeasurementStatistics.StandardDeviation(recent):F3}";
                chart.AddMeasurement(measurement);
                SetStatus(measurement.Detail, UiTheme.Accent);
            }
            else
            {
                snrLabel.Text = measurement.SignalLevelDbFs <= -100 ? "—" : $"{measurement.SignalToNoiseDb:F1}";
                correlationLabel.Text = measurement.Correlation <= 0 ? "—" : $"{measurement.Correlation:F3}";
                SetStatus(measurement.Detail, UiTheme.Warning);
            }
        });
    }

    private void OnSessionFailed(object? sender, Exception exception)
    {
        if (IsDisposed)
        {
            return;
        }

        BeginInvoke(() =>
        {
            StopMeasurement();
            MessageBox.Show(this, ExplainAudioError(exception), "音频流错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        });
    }

    private void ExportCsv()
    {
        DelayMeasurement[] snapshot;
        lock (historySync)
        {
            snapshot = history.ToArray();
        }

        if (snapshot.Length == 0)
        {
            MessageBox.Show(this, "当前还没有可导出的有效测量结果。", "导出", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件 (*.csv)|*.csv",
            FileName = $"loopback-delay-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var csv = new StringBuilder("timestamp,sample_rate,delay_samples,delay_ms,jitter_ms,correlation,snr_db,input_level_dbfs,gain_db\r\n");
        var accumulated = new List<double>();
        foreach (var item in snapshot)
        {
            accumulated.Add(item.DelayMilliseconds);
            csv.Append(CultureInfo.InvariantCulture, $"{item.Timestamp:O},{item.SampleRate},{item.DelaySamples:F6},{item.DelayMilliseconds:F6},{MeasurementStatistics.StandardDeviation(accumulated.TakeLast(30)):F6},{item.Correlation:F6},{item.SignalToNoiseDb:F3},{item.SignalLevelDbFs:F3},{item.GainDb:F3}\r\n");
        }

        File.WriteAllText(dialog.FileName, csv.ToString(), new UTF8Encoding(true));
        SetStatus($"已导出 {snapshot.Length} 条记录", UiTheme.AccentBlue);
    }

    private void SetSettingsEnabled(bool enabled)
    {
        backendCombo.Enabled = enabled;
        outputCombo.Enabled = enabled;
        inputCombo.Enabled = enabled && backendCombo.SelectedIndex == 1;
        outputChannelCombo.Enabled = enabled;
        inputChannelCombo.Enabled = enabled;
        sampleRateCombo.Enabled = enabled;
        bufferMilliseconds.Enabled = enabled && backendCombo.SelectedIndex == 1;
        maximumDelayMilliseconds.Enabled = enabled;
        signalLevelDb.Enabled = enabled;
        refreshButton.Enabled = enabled;
    }

    private void SetStatus(string text, Color color)
    {
        statusLabel.Text = text;
        statusLabel.ForeColor = color == UiTheme.Muted ? UiTheme.Text : color;
        statusDot.BackColor = color;
    }

    private void UpdateMaximumDelayRange()
    {
        if (sampleRateCombo.SelectedItem is not string selected ||
            !int.TryParse(selected, CultureInfo.InvariantCulture, out var sampleRate))
        {
            return;
        }

        // Keep the correlation search below one ranging-sequence period so the
        // delay peak remains unambiguous at high sample rates.
        var unambiguousMilliseconds = Math.Max(
            maximumDelayMilliseconds.Minimum,
            (decimal)Math.Floor(RangingSignal.Period * 0.9 * 1000.0 / sampleRate));
        maximumDelayMilliseconds.Maximum = unambiguousMilliseconds;
        if (maximumDelayMilliseconds.Value > unambiguousMilliseconds)
        {
            maximumDelayMilliseconds.Value = unambiguousMilliseconds;
        }
    }

    private void UpdateDeviceChannels()
    {
        var outputChannels = (outputCombo.SelectedItem as AudioDeviceInfo)?.ChannelCount ?? 0;
        var inputChannels = (inputCombo.SelectedItem as AudioDeviceInfo)?.ChannelCount ?? 0;
        FillChannels(outputChannelCombo, outputChannels > 0 ? outputChannels : 16);
        FillChannels(inputChannelCombo, inputChannels > 0 ? inputChannels : 16);
    }

    private static string ExplainAudioError(Exception exception)
    {
        var prefix = exception.Message;
        if (exception.Message.Contains("format", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("AUDCLNT", StringComparison.OrdinalIgnoreCase))
        {
            prefix += "\n\n请在 Windows 声音设置中将输入和输出设为相同采样率，或改用 48 kHz。";
        }
        else if (exception.Message.Contains("ASIO", StringComparison.OrdinalIgnoreCase))
        {
            prefix += "\n\n请关闭正在独占该 ASIO 驱动的 DAW，或打开驱动面板检查采样率与缓冲设置。";
        }

        return prefix;
    }

    private static RoundedPanel MetricCard(string title, Label value, Label subtitle, bool accent = false)
    {
        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 10, 0),
            Padding = new Padding(18),
            BorderColor = accent ? Color.FromArgb(80, UiTheme.Accent) : UiTheme.Border
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, BackColor = UiTheme.Panel };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        var heading = Label(title, 10, FontStyle.Bold, accent ? UiTheme.Accent : UiTheme.Muted);
        heading.Dock = DockStyle.Fill;
        value.Dock = DockStyle.Fill;
        value.TextAlign = ContentAlignment.MiddleLeft;
        subtitle.Dock = DockStyle.Fill;
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(value, 0, 1);
        layout.Controls.Add(subtitle, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private static Control Field(string title, Control control, int width = 292)
    {
        var panel = new Panel { Width = width, Height = 62, Margin = new Padding(0, 6, 0, 0), BackColor = UiTheme.Panel };
        var label = Label(title, 8.5f, FontStyle.Regular, UiTheme.Muted, 0, 0);
        label.AutoSize = true;
        control.Location = new Point(0, 24);
        control.Width = width;
        panel.Controls.Add(label);
        panel.Controls.Add(control);
        return panel;
    }

    private static ComboBox Combo() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat,
        BackColor = UiTheme.PanelRaised,
        ForeColor = UiTheme.Text,
        Font = UiTheme.Font(9),
        Height = 30
    };

    private static NumericUpDown Numeric(decimal minimum, decimal maximum, decimal value) => new()
    {
        Minimum = minimum,
        Maximum = maximum,
        Value = value,
        BackColor = UiTheme.PanelRaised,
        ForeColor = UiTheme.Text,
        BorderStyle = BorderStyle.FixedSingle,
        Font = UiTheme.Font(9),
        Height = 30
    };

    private static Button Button(string text, Color background) => new()
    {
        Text = text,
        Height = 38,
        FlatStyle = FlatStyle.Flat,
        BackColor = background,
        ForeColor = background == UiTheme.Accent ? UiTheme.Background : UiTheme.Text,
        Font = UiTheme.Font(9, FontStyle.Bold),
        Cursor = Cursors.Hand,
        FlatAppearance = { BorderSize = 0 }
    };

    private static Label Label(string text, float size, FontStyle style, Color color, int x = 0, int y = 0) => new()
    {
        Text = text,
        AutoSize = false,
        Font = UiTheme.Font(size, style),
        ForeColor = color,
        BackColor = Color.Transparent,
        Location = new Point(x, y),
        Size = new Size(620, Math.Max(24, (int)(size * 2.3)))
    };

    private static void FillChannels(ComboBox combo, int count)
    {
        combo.Items.Clear();
        for (var index = 0; index < count; index++)
        {
            combo.Items.Add($"{index + 1}");
        }
        combo.SelectedIndex = 0;
    }
}
