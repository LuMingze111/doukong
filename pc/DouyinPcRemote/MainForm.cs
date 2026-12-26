using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace DouyinPcRemote;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(11, 11, 17);
    public static readonly Color Card = Color.FromArgb(21, 21, 31);
    public static readonly Color CardRaised = Color.FromArgb(29, 29, 43);
    public static readonly Color Border = Color.FromArgb(43, 43, 61);
    public static readonly Color Ink = Color.FromArgb(246, 246, 251);
    public static readonly Color Muted = Color.FromArgb(151, 151, 172);
    public static readonly Color Subtle = Color.FromArgb(101, 101, 124);
    public static readonly Color Accent = Color.FromArgb(254, 44, 85);
    public static readonly Color AccentHover = Color.FromArgb(255, 67, 102);
    public static readonly Color AccentPressed = Color.FromArgb(220, 36, 73);
    public static readonly Color Teal = Color.FromArgb(37, 244, 238);
    public static readonly Color Amber = Color.FromArgb(255, 209, 102);
    public static readonly Color Danger = Color.FromArgb(255, 125, 145);

    public static Font UiFont(float size, FontStyle style = FontStyle.Regular) =>
        new("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
}

internal sealed class RoundedPanel : Panel
{
    public int CornerRadius { get; set; } = 24;
    public Color FillColor { get; set; } = Theme.Card;
    public Color BorderColor { get; set; } = Theme.Border;
    public float BorderWidth { get; set; } = 1f;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float scale = DeviceDpi / 96f;
        RectangleF rect = new(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using GraphicsPath path = RoundedPath(rect, CornerRadius * scale);
        using SolidBrush fill = new(FillColor);
        g.FillPath(fill, path);
        if (BorderWidth > 0)
        {
            using Pen pen = new(BorderColor, BorderWidth * scale);
            g.DrawPath(pen, path);
        }
    }

    internal static GraphicsPath RoundedPath(RectangleF rect, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        GraphicsPath path = new();
        if (d <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class RoundedButton : Button
{
    private bool _hover;
    private bool _down;

    public Color FillColor { get; set; } = Theme.CardRaised;
    public Color HoverColor { get; set; } = Color.FromArgb(42, 42, 61);
    public Color PressedColor { get; set; } = Color.FromArgb(36, 36, 54);
    public Color OutlineColor { get; set; } = Theme.Border;
    public float OutlineWidth { get; set; } = 1f;
    public int CornerRadius { get; set; } = 16;

    public RoundedButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.Ink;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        TabStop = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _down = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _down = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        // Button has transparent corners; always clear the whole surface first so old
        // layout/text pixels can never linger just outside the rounded path.
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        RectangleF rect = new(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using GraphicsPath path = RoundedPanel.RoundedPath(rect, CornerRadius * scale);
        Color fill = !Enabled ? Color.FromArgb(34, 34, 48)
            : _down ? PressedColor
            : _hover ? HoverColor
            : FillColor;
        using SolidBrush brush = new(fill);
        g.FillPath(brush, path);
        if (OutlineWidth > 0)
        {
            using Pen pen = new(OutlineColor, OutlineWidth * scale);
            g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues)
        {
            using Pen focus = new(Color.FromArgb(180, Theme.Teal), 1.2f * scale)
            {
                DashStyle = DashStyle.Dot,
            };
            RectangleF inner = RectangleF.Inflate(rect, -4 * scale, -4 * scale);
            using GraphicsPath innerPath = RoundedPanel.RoundedPath(inner,
                Math.Max(2, CornerRadius * scale - 4 * scale));
            g.DrawPath(focus, innerPath);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle,
            Enabled ? ForeColor : Theme.Subtle,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class StatusPill : Control
{
    private string _text = "启动中";
    private Color _dotColor = Theme.Amber;

    public StatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Theme.UiFont(9.5f, FontStyle.Bold);
        Enabled = false;
    }

    public void SetState(string text, Color dotColor)
    {
        _text = text;
        _dotColor = dotColor;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        RectangleF rect = new(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using GraphicsPath path = RoundedPanel.RoundedPath(rect, Height / 2f);
        using SolidBrush bg = new(Color.FromArgb(30, _dotColor.R, _dotColor.G, _dotColor.B));
        using Pen border = new(Color.FromArgb(95, _dotColor.R, _dotColor.G, _dotColor.B), scale);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        float diameter = 8 * scale;
        using SolidBrush dot = new(_dotColor);
        g.FillEllipse(dot, 16 * scale, (Height - diameter) / 2f, diameter, diameter);
        Rectangle textRect = new((int)(32 * scale), 0, Width - (int)(42 * scale), Height);
        TextRenderer.DrawText(g, _text, Font, textRect, Theme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix);
    }
}

internal sealed class PhonePickerForm : Form
{
    private sealed class Choice
    {
        public required PairedPhone Phone { get; init; }
        public override string ToString() => $"{Phone.Name}   ·   {Phone.FormattedAddress}";
    }

    public PairedPhone? SelectedPhone { get; private set; }

    public PhonePickerForm(IReadOnlyList<PairedPhone> phones, ulong preferredAddress, string? note)
    {
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "选择要连接的手机";
        BackColor = Theme.Bg;
        ForeColor = Theme.Ink;
        Font = Theme.UiFont(10f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        DoubleBuffered = true;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Optional cosmetic icon.
        }

        Label title = new()
        {
            Text = "选择你的手机",
            AutoSize = true,
            Location = new Point(24, 18),
            Font = Theme.UiFont(18f, FontStyle.Bold),
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
        };
        Label hint = new()
        {
            Text = "先在手机「抖控」点“开启等待连接”，看到“等待电脑连接…”后，在这里选择手机并点“连接这台手机”。",
            Location = new Point(26, 62),
            Size = new Size(508, 42),
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9.5f),
        };
        Controls.Add(title);
        Controls.Add(hint);

        int listY = 108;
        if (!string.IsNullOrWhiteSpace(note))
        {
            Label noteLabel = new()
            {
                Text = "上次自动连接没有成功：" + note,
                Location = new Point(26, 102),
                Size = new Size(508, 36),
                ForeColor = Theme.Amber,
                BackColor = Color.Transparent,
                Font = Theme.UiFont(8.8f),
                AutoEllipsis = true,
            };
            Controls.Add(noteLabel);
            listY = 140;
        }

        ListBox list = new()
        {
            Location = new Point(24, listY),
            Size = new Size(512, 242),
            BackColor = Color.FromArgb(23, 23, 34),
            ForeColor = Theme.Ink,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.UiFont(10.5f),
            IntegralHeight = false,
            TabStop = true,
        };
        int selectedIndex = 0;
        for (int i = 0; i < phones.Count; i++)
        {
            list.Items.Add(new Choice { Phone = phones[i] });
            if (phones[i].Address == preferredAddress) selectedIndex = i;
        }
        list.SelectedIndex = selectedIndex;
        Controls.Add(list);

        RoundedButton connect = new()
        {
            Text = "连接这台手机",
            Location = new Point(224, listY + 260),
            Size = new Size(176, 44),
            FillColor = Theme.Accent,
            HoverColor = Theme.AccentHover,
            PressedColor = Theme.AccentPressed,
            OutlineColor = Theme.Accent,
            OutlineWidth = 0,
            ForeColor = Color.White,
            Font = Theme.UiFont(10f, FontStyle.Bold),
        };
        RoundedButton cancel = new()
        {
            Text = "取消",
            Location = new Point(412, listY + 260),
            Size = new Size(124, 44),
            FillColor = Theme.CardRaised,
            HoverColor = Color.FromArgb(41, 41, 61),
            PressedColor = Color.FromArgb(35, 35, 52),
            Font = Theme.UiFont(10f, FontStyle.Bold),
            DialogResult = DialogResult.Cancel,
        };
        Controls.Add(connect);
        Controls.Add(cancel);
        AcceptButton = connect;
        CancelButton = cancel;

        connect.Click += (_, _) =>
        {
            if (list.SelectedItem is Choice choice)
            {
                SelectedPhone = choice.Phone;
                DialogResult = DialogResult.OK;
                Close();
            }
        };
        list.DoubleClick += (_, _) => connect.PerformClick();
        ClientSize = new Size(560, listY + 260 + 44 + 24);
    }
}

public sealed class MainForm : Form
{
    private readonly RemoteSettings _settings;
    private readonly DouyinController _controller;
    private readonly BluetoothRfcommClient _phoneClient;
    private readonly System.Windows.Forms.Timer _targetTimer;
    private readonly SynchronizationContext _uiContext;

    private StatusPill _headerPill = null!;
    private Label _bluetoothTitle = null!;
    private Label _bluetoothDetail = null!;
    private Label _targetTitle = null!;
    private Label _targetDetail = null!;
    private Label _targetBadge = null!;
    private Label _commandTitle = null!;
    private Label _commandDetail = null!;
    private Label _commandBadge = null!;
    private RoundedButton _btnRetry = null!;
    private RoundedButton _btnLaunchDouyin = null!;
    private bool _phoneConnecting;
    private bool _launchingDouyin;
    private bool _closing;

    public MainForm()
    {
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _settings = SettingsStore.Load();
        _controller = new DouyinController(_settings);
        _phoneClient = new BluetoothRfcommClient(cmd => _controller.ExecuteAsync(cmd));

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "抖控";
        ClientSize = new Size(780, 676);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Ink;
        Font = Theme.UiFont(10f);
        DoubleBuffered = true;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // The window still works if the shell cannot extract the icon.
        }

        BuildUi();
        WireEvents();

        _targetTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _targetTimer.Tick += (_, _) =>
        {
            if (!_launchingDouyin) UpdateTargetStatus();
        };
        Shown += (_, _) =>
        {
            UpdateTargetStatus();
            _targetTimer.Start();
            ShowReadyForPhone();
        };
        FormClosing += (_, _) =>
        {
            _controller.ReleaseMouseButtons();
            _closing = true;
            _targetTimer.Stop();
            _phoneClient.Dispose();
        };
    }

    private void BuildUi()
    {
        Label title = MakeLabel("抖控", 33f, FontStyle.Bold, Theme.Ink, 28, 18);
        Label subtitle = MakeLabel("电脑端 · 抖音遥控与电脑触控板", 10f, FontStyle.Regular, Theme.Muted, 32, 75);
        Controls.Add(title);
        Controls.Add(subtitle);

        _headerPill = new StatusPill
        {
            Location = new Point(544, 30),
            Size = new Size(208, 38),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        _headerPill.SetState("等待连接", Theme.Amber);
        Controls.Add(_headerPill);

        RoundedPanel bluetoothCard = new()
        {
            Location = new Point(28, 112),
            Size = new Size(724, 126),
            CornerRadius = 24,
        };
        bluetoothCard.Controls.Add(MakeLabel("蓝牙连接", 9.5f, FontStyle.Regular, Theme.Muted, 20, 13));
        _bluetoothTitle = MakeLabel("等待连接手机…", 17f, FontStyle.Bold, Theme.Ink, 20, 35);
        _bluetoothDetail = MakeLabel("先在手机「抖控」点“开启等待连接”，再点下方“查找并连接手机”", 9.5f,
            FontStyle.Regular, Theme.Muted, 20, 74);
        _bluetoothDetail.AutoSize = false;
        _bluetoothDetail.Size = new Size(680, 30);
        _bluetoothDetail.AutoEllipsis = true;
        bluetoothCard.Controls.Add(_bluetoothTitle);
        bluetoothCard.Controls.Add(_bluetoothDetail);
        Controls.Add(bluetoothCard);

        RoundedPanel targetCard = new()
        {
            Location = new Point(28, 250),
            Size = new Size(724, 110),
            CornerRadius = 24,
        };
        targetCard.Controls.Add(MakeLabel("遥控目标", 9.5f, FontStyle.Regular, Theme.Muted, 20, 13));
        _targetTitle = MakeLabel("正在查找抖音电脑版…", 15f, FontStyle.Bold, Theme.Ink, 20, 34);
        _targetDetail = MakeLabel("只控制 douyin.exe 桌面窗口，不会操作浏览器", 9.5f,
            FontStyle.Regular, Theme.Muted, 20, 68);
        _targetDetail.AutoSize = false;
        _targetDetail.Size = new Size(680, 26);
        _targetDetail.AutoEllipsis = true;
        _targetBadge = MakeLabel("检测中", 9.5f, FontStyle.Bold, Theme.Amber, 624, 13);
        _targetBadge.AutoSize = false;
        _targetBadge.Size = new Size(80, 24);
        _targetBadge.TextAlign = ContentAlignment.MiddleRight;
        targetCard.Controls.Add(_targetTitle);
        targetCard.Controls.Add(_targetDetail);
        targetCard.Controls.Add(_targetBadge);
        Controls.Add(targetCard);

        RoundedPanel commandCard = new()
        {
            Location = new Point(28, 372),
            Size = new Size(724, 110),
            CornerRadius = 24,
        };
        commandCard.Controls.Add(MakeLabel("最近指令", 9.5f, FontStyle.Regular, Theme.Muted, 20, 13));
        _commandTitle = MakeLabel("等待手机指令…", 15f, FontStyle.Bold, Theme.Ink, 20, 34);
        _commandDetail = MakeLabel("连接后可用播放控制切视频、调倍速和音量，或用精选、推荐、消息等快捷操作", 9.5f,
            FontStyle.Regular, Theme.Muted, 20, 68);
        _commandDetail.AutoSize = false;
        _commandDetail.Size = new Size(680, 26);
        _commandDetail.AutoEllipsis = true;
        _commandBadge = MakeLabel("—", 9.5f, FontStyle.Bold, Theme.Subtle, 624, 13);
        _commandBadge.AutoSize = false;
        _commandBadge.Size = new Size(80, 24);
        _commandBadge.TextAlign = ContentAlignment.MiddleRight;
        commandCard.Controls.Add(_commandTitle);
        commandCard.Controls.Add(_commandDetail);
        commandCard.Controls.Add(_commandBadge);
        Controls.Add(commandCard);

        RoundedButton btnHelp = new()
        {
            Text = "用法与连接步骤",
            Location = new Point(28, 498),
            Size = new Size(150, 46),
            FillColor = Theme.Accent,
            HoverColor = Theme.AccentHover,
            PressedColor = Theme.AccentPressed,
            OutlineColor = Theme.Accent,
            OutlineWidth = 0,
            ForeColor = Color.White,
            Font = Theme.UiFont(9.5f, FontStyle.Bold),
        };
        btnHelp.Click += (_, _) => ShowHelp();
        Controls.Add(btnHelp);

        RoundedButton btnBluetoothSettings = new()
        {
            Text = "Windows 蓝牙设置",
            Location = new Point(188, 498),
            Size = new Size(170, 46),
            FillColor = Theme.CardRaised,
            HoverColor = Color.FromArgb(41, 41, 61),
            PressedColor = Color.FromArgb(35, 35, 52),
            Font = Theme.UiFont(9.5f, FontStyle.Bold),
        };
        btnBluetoothSettings.Click += (_, _) => OpenBluetoothSettings();
        Controls.Add(btnBluetoothSettings);

        _btnRetry = new RoundedButton
        {
            Text = "查找并连接手机",
            Location = new Point(368, 498),
            Size = new Size(182, 46),
            FillColor = Theme.CardRaised,
            HoverColor = Color.FromArgb(41, 41, 61),
            PressedColor = Color.FromArgb(35, 35, 52),
            Font = Theme.UiFont(9.5f, FontStyle.Bold),
        };
        _btnRetry.Click += async (_, _) => await ConnectPhoneAsync();
        Controls.Add(_btnRetry);

        _btnLaunchDouyin = new RoundedButton
        {
            Text = "启动抖音",
            Location = new Point(560, 498),
            Size = new Size(192, 46),
            FillColor = Theme.CardRaised,
            HoverColor = Color.FromArgb(41, 41, 61),
            PressedColor = Color.FromArgb(35, 35, 52),
            Font = Theme.UiFont(9.5f, FontStyle.Bold),
        };
        _btnLaunchDouyin.Click += async (_, _) => await LaunchDouyinFromUiAsync();
        Controls.Add(_btnLaunchDouyin);

        Panel divider = new()
        {
            Location = new Point(28, 566),
            Size = new Size(724, 1),
            BackColor = Color.FromArgb(36, 36, 51),
        };
        Controls.Add(divider);
        Controls.Add(MakeLabel("保持本窗口运行  ·  抖音遥控只控制 douyin.exe · 触控板可控制整台电脑鼠标", 9f,
            FontStyle.Regular, Theme.Muted, 28, 579));
        Controls.Add(MakeLabel("连接顺序：系统蓝牙配对 → 手机点「开启等待连接」→ 电脑点「查找并连接手机」",
            9f, FontStyle.Regular, Theme.Subtle, 28, 601));

        LinkLabel logLink = new()
        {
            Text = "打开日志文件夹",
            AutoSize = true,
            Location = new Point(28, 622),
            LinkColor = Color.FromArgb(132, 132, 164),
            ActiveLinkColor = Theme.Teal,
            VisitedLinkColor = Color.FromArgb(132, 132, 164),
            LinkBehavior = LinkBehavior.HoverUnderline,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(8.5f),
            TabStop = false,
        };
        logLink.LinkClicked += (_, _) => OpenDataFolder();
        Controls.Add(logLink);
    }

    private Label MakeLabel(string text, float size, FontStyle style, Color color, int x, int y)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Location = new Point(x, y),
            Font = Theme.UiFont(size, style),
            ForeColor = color,
            BackColor = Color.Transparent,
            UseMnemonic = false,
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int enabled = 1;
            // Windows 11 uses attribute 20; Windows 10 2004+ uses 19.
            if (Native.DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
            {
                Native.DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
            }
        }
        catch
        {
            // A classic title bar is fine on older Windows builds.
        }
    }

    private void WireEvents()
    {
        _phoneClient.ConnectionChanged += (connected, detail) =>
            PostToUi(() => OnPhoneConnectionChanged(connected, detail));
        _phoneClient.CommandCompleted += (outcome, _) =>
            PostToUi(() => OnServerCommand(outcome));
        _phoneClient.Diagnostic += message => AppLog.Write("手机连接：" + message);
    }

    private void PostToUi(Action action)
    {
        if (_closing || IsDisposed) return;
        try
        {
            _uiContext.Post(_ =>
            {
                if (!_closing && !IsDisposed) action();
            }, null);
        }
        catch
        {
            // Form is going away.
        }
    }

    private static ulong ParsePhoneAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0;
        return ulong.TryParse(value.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture,
            out ulong address) ? address : 0;
    }

    private void ShowReadyForPhone(string? customDetail = null)
    {
        if (_phoneClient.HasClient || _closing) return;
        string? detail = customDetail;
        if (detail == null)
        {
            string previous = _settings.PhoneName;
            detail = string.IsNullOrWhiteSpace(previous)
                ? "先在手机「抖控」点“开启等待连接”，再点下方“查找并连接手机”"
                : "先在手机点“开启等待连接”，再点“查找并连接手机” （上次："
                  + previous + "）";
        }
        SetBluetoothState("等待连接手机…", detail, "等待连接", Theme.Amber);
        if (!_phoneConnecting) _btnRetry.Text = "查找并连接手机";
    }

    private void ShowConnected(string phoneName)
    {
        SetBluetoothState("已连接 · " + phoneName,
            "蓝牙链路已建立，正在等待手机指令",
            "手机已连接", Theme.Teal);
        _commandTitle.Text = "等待手机指令…";
        _commandDetail.Text = "已连接手机，可以用手机上的播放控制和快捷操作";
        _commandBadge.Text = "—";
        _commandBadge.ForeColor = Theme.Subtle;
        _commandTitle.ForeColor = Theme.Ink;
        _btnRetry.Text = "断开手机连接";
    }

    private async Task ConnectPhoneAsync()
    {
        if (_phoneConnecting) return;
        if (_phoneClient.HasClient)
        {
            _phoneClient.Disconnect();
            return;
        }

        _phoneConnecting = true;
        _btnRetry.Enabled = false;
        _btnRetry.Text = "正在连接…";
        SetBluetoothState("正在查找并连接手机…",
            "请保持手机「抖控」显示“等待电脑连接…”，正在查询手机串口服务",
            "正在连接手机…", Theme.Amber);
        try
        {
            ulong preferred = ParsePhoneAddress(_settings.PhoneAddress);
            string? savedAttemptError = null;

            if (preferred != 0)
            {
                string savedName = string.IsNullOrWhiteSpace(_settings.PhoneName)
                    ? "上次连接的手机" : _settings.PhoneName;
                PhoneConnectResult savedResult =
                    await _phoneClient.ConnectAsync(new PairedPhone(preferred, savedName));
                if (savedResult.Success)
                {
                    ShowConnected(savedName);
                    return;
                }
                savedAttemptError = savedResult.Message;
                AppLog.Write("上次手机未连上，打开设备选择：" + savedResult.Message);
            }

            List<PairedPhone> phones = await BluetoothRfcommClient.GetPairedPhonesAsync(preferred);
            AppLog.Write($"枚举到已配对蓝牙设备 {phones.Count} 个");
            if (phones.Count == 0)
            {
                SetBluetoothState("没有已配对的蓝牙设备",
                    "请打开 Windows 蓝牙设置，先与手机配对；再在手机点“开启等待连接”，最后回来重试。",
                    "未连接", Theme.Danger);
                return;
            }

            PairedPhone? selected;
            using (PhonePickerForm picker = new(phones, preferred, savedAttemptError))
            {
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedPhone == null)
                {
                    ShowReadyForPhone();
                    return;
                }
                selected = picker.SelectedPhone;
            }

            SetBluetoothState("正在连接 " + selected.Name + "…",
                "正在查询手机串口服务并建立蓝牙连接，请保持手机停留在“等待电脑连接…”",
                "正在连接手机…", Theme.Amber);
            PhoneConnectResult result = await _phoneClient.ConnectAsync(selected);
            if (result.Success)
            {
                _settings.PhoneAddress = selected.AddressHex;
                _settings.PhoneName = selected.Name;
                SettingsStore.Save(_settings);
                ShowConnected(selected.Name);
                return;
            }

            AppLog.Write("连接手机失败：" + result.Message);
            SetBluetoothState("连接手机失败", result.Message, "连接失败", Theme.Danger);
        }
        catch (Exception ex)
        {
            AppLog.Write("连接手机过程异常：" + ex);
            SetBluetoothState("连接手机失败",
                "发生了未预期的错误：" + ex.Message + "。请重试，或打开日志文件夹查看 remote.log。",
                "连接失败", Theme.Danger);
        }
        finally
        {
            _phoneConnecting = false;
            if (!_closing)
            {
                _btnRetry.Enabled = true;
                _btnRetry.Text = _phoneClient.HasClient ? "断开手机连接" : "查找并连接手机";
            }
        }
    }

    private void SetBluetoothState(string title, string detail, string pill, Color pillColor)
    {
        _bluetoothTitle.Text = title;
        _bluetoothDetail.Text = detail;
        _headerPill.SetState(pill, pillColor);
    }

    private void OnPhoneConnectionChanged(bool connected, string detail)
    {
        if (connected)
        {
            ShowConnected(detail);
        }
        else
        {
            _controller.ReleaseMouseButtons();
            ShowReadyForPhone("手机端连接已结束。请重新在手机点“开启等待连接”，再点“查找并连接手机”。");
            _commandTitle.Text = "等待手机连接…";
            _commandDetail.Text = "重新连接后，最近指令会显示在这里";
            _commandBadge.Text = "—";
            _commandBadge.ForeColor = Theme.Subtle;
            _commandTitle.ForeColor = Theme.Ink;
        }
    }

    private void OnServerCommand(CommandOutcome outcome)
    {
        string stamp = DateTime.Now.ToString("HH:mm:ss");
        if (outcome.Success)
        {
            _commandTitle.Text = "✓ " + outcome.DisplayName;
            _commandTitle.ForeColor = Theme.Ink;
            _commandDetail.Text = stamp + "  ·  手机指令已执行";
            _commandBadge.Text = "成功";
            _commandBadge.ForeColor = Theme.Teal;
        }
        else
        {
            _commandTitle.Text = "✕ " + outcome.DisplayName;
            _commandTitle.ForeColor = Theme.Danger;
            _commandDetail.Text = stamp + "  ·  " + outcome.Message;
            _commandBadge.Text = "失败";
            _commandBadge.ForeColor = Theme.Danger;
        }
    }

    private void UpdateTargetStatus()
    {
        if (_closing) return;
        TargetWindow? target = _controller.FindDouyinWindow();
        if (target == null)
        {
            SetTextIfChanged(_targetTitle, "未检测到抖音电脑版");
            SetTextIfChanged(_targetDetail, "点下方「启动抖音」自动查找并启动；收到其它遥控指令时也会先尝试启动");
            SetBadge("未找到", Theme.Amber);
            return;
        }

        SetTextIfChanged(_targetTitle, "抖音电脑版 · 已就绪");
        string detail = target.IsMinimized
            ? $"进程 douyin.exe  ·  窗口已最小化，收到指令时会自动恢复"
            : $"进程 douyin.exe  ·  窗口 {target.Width}×{target.Height}  ·  导航文字自动识别  ·  只控制抖音";
        SetTextIfChanged(_targetDetail, detail);
        SetBadge("在线", Theme.Teal);
    }

    private async Task LaunchDouyinFromUiAsync()
    {
        if (_launchingDouyin) return;
        if (_controller.FindDouyinWindow() != null)
        {
            UpdateTargetStatus();
            MessageBox.Show(this, "抖音电脑版已经在运行。", "抖控",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _launchingDouyin = true;
        _btnLaunchDouyin.Enabled = false;
        _btnLaunchDouyin.Text = "正在启动…";
        SetTextIfChanged(_targetTitle, "正在启动抖音电脑版…");
        SetTextIfChanged(_targetDetail, "正在自动查找安装位置并启动，请稍候（最多约 12 秒）");
        SetBadge("启动中", Theme.Amber);
        try
        {
            LaunchResult result = await Task.Run(() =>
                DouyinLauncher.LaunchAndWait(() => _controller.FindDouyinWindow()));
            UpdateTargetStatus();
            if (!result.Success)
            {
                MessageBox.Show(this, result.Message, "抖控 · 启动抖音",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("手动启动抖音异常：" + ex);
            UpdateTargetStatus();
            MessageBox.Show(this, "启动抖音时发生错误：" + ex.Message, "抖控",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _launchingDouyin = false;
            if (!_closing)
            {
                _btnLaunchDouyin.Enabled = true;
                _btnLaunchDouyin.Text = "启动抖音";
            }
        }
    }

    private void SetBadge(string text, Color color)
    {
        if (_targetBadge.Text == text && _targetBadge.ForeColor == color) return;
        _targetBadge.Text = text;
        _targetBadge.ForeColor = color;
    }

    private static void SetTextIfChanged(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    private void ShowHelp()
    {
        string instructions =
            "首次使用，按这三步来：\n\n" +
            "1. 电脑和手机配对蓝牙\n" +
            "   电脑打开「设置 → 蓝牙和其他设备 → 添加设备 → 蓝牙」，选择手机；手机确认配对码。\n\n" +
            "2. 保持这个电脑端窗口运行，并打开抖音电脑版。\n" +
            "   注意：是桌面客户端 douyin.exe，不是浏览器里的抖音网页。\n\n" +
            "3. 手机打开「抖控」点“开启等待连接”，看到“等待电脑连接…”后，在电脑端点下方“查找并连接手机”，选择你的手机。\n\n" +
            "连接成功后：\n" +
            "• 播放控制：最上方是醒目的「播放 / 暂停」，右边是倍速按钮；下面是「上一个视频」「下一个视频」和音量 − / +。\n" +
            "• 点赞 / 评论 / 收藏 / 弹幕：电脑端通过 Windows UI Automation 找到界面上的对应控件后点击，不再使用 Z / X / C / B 快捷键。弹幕按钮位于收藏之后。\n" +
            "• 精选、推荐、消息、关注、朋友、我的：直达抖音电脑版对应页面。推荐页里点手机「上一个视频 / 下一个视频」切视频；精选是视频广场。\n" +
            "• 窗口全屏：点一下进入，再点一下退出。它是抖音的窗口内全屏，不是“进入全屏”。\n" +
            "• 窗口控制：可最小化、最大化、关闭抖音或启动抖音。\n" +
            "• 播放 / 暂停：切换当前视频的播放状态。\n\n" +
            "• 电脑触控板：手机顶部切到「电脑触控板」，连接后即可使用，不需要在电脑上另外开启。\n" +
            "   触摸板单指滑动移动鼠标；单指点按 = 左键；双指点按 = 右键；双指上下滑 = 滚轮。\n" +
            "   下方还能点「左键 / 右键 / 双击 / 滚轮 / 按住左键拖动」。断开蓝牙或关闭本窗口会自动松开按键。\n" +
            "   全局鼠标可以操作整台电脑，但不能点击管理员权限确认框（UAC）；要控制管理员窗口，请用管理员身份运行抖控。\n\n" +
            "电脑端会用 Windows UI Automation 按控件名称和实时位置查找按钮，窗口大小或 DPI 变化不受影响。窗口全屏时左侧栏隐藏，快捷操作会先发送 Esc 退出全屏再重新识别；仍然找不到就报错，不会按旧坐标盲点。\n\n" +
            "如果连接失败：保持手机停在“等待电脑连接…”，再点电脑端“查找并连接手机”。" +
            "仍然失败时，在系统蓝牙里取消旧配对并重新配对，然后重新让手机开启等待连接。\n" +
            "如果提示找不到窗口：点下方「启动抖音」会自动搜索安装位置并启动；" +
            "其它遥控指令在找不到窗口时也会自动尝试启动。\n\n" +
            "隐私：所有指令只通过本机蓝牙传送，不需要 Wi-Fi、账号或互联网。";
        MessageBox.Show(this, instructions, "抖控 · 用法与连接步骤",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenBluetoothSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开 Windows 蓝牙设置，请手动在“设置”里打开蓝牙。\n\n" + ex.Message,
                "抖控", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.DataDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开日志文件夹：\n" + AppPaths.DataDir + "\n\n" + ex.Message,
                "抖控", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
