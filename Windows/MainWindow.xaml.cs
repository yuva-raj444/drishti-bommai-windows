using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

using Forms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfColor = System.Windows.Media.Color;

using LuckyCharm.Physics;
using LuckyCharm.Rendering;

namespace LuckyCharm.Windows;

public partial class MainWindow : Window
{
    private readonly LanyardSimulation _simulation = new();
    private readonly LanyardRenderer _renderer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CharmSettings _settings;

    private double _lastTime;

    private WpfPoint _pressPoint;
    private WpfPoint _lastMouse;
    private Vec3 _grabOffset;
    private DateTime _lastDragUpdate;

    private bool _dragging;
    private bool _moved;

    private const double DragThreshold = 5.0;

    private Forms.NotifyIcon? _tray;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();

        _settings = CharmSettings.Load();

        Topmost = _settings.Topmost;

        _renderer = new LanyardRenderer(Viewport, _simulation);

        _renderer.SetFrontImage(_settings.FrontImage);
        _renderer.SetBackImage(_settings.BackImage);

        ApplySavedColors();

        Loaded += (_, _) =>
        {
            DesktopWindow.MakeClickFriendly(this);

            RestorePosition();
            SetupTray();
            ApplyStartupRegistration();

            _lastTime = _clock.Elapsed.TotalSeconds;

            CompositionTarget.Rendering += OnRendering;
        };

        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;
            _tray?.Dispose();
        };

        Closing += OnClosing;

        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        MouseRightButtonUp += OnRightClick;
    }

    // ------------------------------------------------------------
    // COLORS
    // ------------------------------------------------------------

    private void ApplySavedColors()
    {
        if (TryParseColor(_settings.CardColor, out var card))
        {
            _renderer.SetCardColor(card);
        }

        if (TryParseColor(_settings.StrapColor, out var strap))
        {
            _renderer.SetStrapColor(strap);
        }
    }

    private static bool TryParseColor(
        string text,
        out WpfColor color)
    {
        try
        {
            color = (WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(text)!;
            return true;
        }
        catch
        {
            color = Colors.White;
            return false;
        }
    }

    // ------------------------------------------------------------
    // RENDER / PHYSICS LOOP
    // ------------------------------------------------------------

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;

        var dt = Math.Clamp(
            now - _lastTime,
            0.001,
            0.033);

        _lastTime = now;

        _simulation.Step(dt);

        _renderer.Render(dt);
    }

    // ------------------------------------------------------------
    // POSITION — the desktop anchor is fixed at the screen's top-right
    // ------------------------------------------------------------

    private void PositionAtTopRight()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 2;
        Top = work.Top;
    }

    private void RestorePosition()
    {
        // This app is a hanging desktop ornament, so its anchor must never move
        // with the cursor. Always restore it to the top-right screen corner.
        PositionAtTopRight();
        _simulation.SetAnchor(new Vec3(1.18, 2.50, 0));
    }

    private void SavePosition()
    {
        // Deliberately do not persist a draggable window position. The physical
        // anchor belongs to the top-right corner of the desktop.
    }

    // ------------------------------------------------------------
    // SYSTEM TRAY
    // ------------------------------------------------------------

    private void SetupTray()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Lucky Charm",
            Visible = true
        };

        _tray.DoubleClick += (_, _) =>
        {
            ShowCharm();
        };

        var menu = new Forms.ContextMenuStrip();

        menu.Items.Add(
            "Show charm",
            null,
            (_, _) => ShowCharm());

        menu.Items.Add(
            "Move to top right",
            null,
            (_, _) => PositionAtTopRight());

        menu.Items.Add(
            "Start with Windows",
            null,
            (_, _) => ToggleStartup());

        menu.Items.Add(
            "Always on top",
            null,
            (_, _) => ToggleTopmost());

        menu.Items.Add(
            new Forms.ToolStripSeparator());

        menu.Items.Add(
            "Exit",
            null,
            (_, _) =>
            {
                _allowClose = true;
                Close();
            });

        _tray.ContextMenuStrip = menu;
    }

    private void ShowCharm()
    {
        Show();

        WindowState = WindowState.Normal;

        Activate();
    }

    // ------------------------------------------------------------
    // CLOSE / TRAY BEHAVIOR
    // ------------------------------------------------------------

    private void OnClosing(
        object? sender,
        System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;

            Hide();

            return;
        }

        SavePosition();
    }

    // ------------------------------------------------------------
    // START WITH WINDOWS
    // ------------------------------------------------------------

    private static string RunKey =>
        @"Software\Microsoft\Windows\CurrentVersion\Run";

    private void ApplyStartupRegistration()
    {
        try
        {
            using var key =
                Registry.CurrentUser.OpenSubKey(
                    RunKey,
                    writable: true);

            if (key == null)
                return;

            var value = key.GetValue("LuckyCharm");

            var processPath = Environment.ProcessPath;

            if (string.IsNullOrWhiteSpace(processPath))
                return;

            var expected = $"\"{processPath}\"";

            if (_settings.StartWithWindows &&
                value is null)
            {
                key.SetValue(
                    "LuckyCharm",
                    expected);
            }

            if (!_settings.StartWithWindows &&
                value is not null)
            {
                key.DeleteValue(
                    "LuckyCharm",
                    throwOnMissingValue: false);
            }
        }
        catch
        {
            // Startup registration is optional.
        }
    }

    private void ToggleStartup()
    {
        _settings.StartWithWindows =
            !_settings.StartWithWindows;

        try
        {
            using var key =
                Registry.CurrentUser.OpenSubKey(
                    RunKey,
                    writable: true);

            if (key != null)
            {
                var processPath =
                    Environment.ProcessPath;

                if (!string.IsNullOrWhiteSpace(processPath))
                {
                    if (_settings.StartWithWindows)
                    {
                        key.SetValue(
                            "LuckyCharm",
                            $"\"{processPath}\"");
                    }
                    else
                    {
                        key.DeleteValue(
                            "LuckyCharm",
                            throwOnMissingValue: false);
                    }
                }
            }
        }
        catch
        {
            // Ignore registry failures.
        }

        _settings.Save();
    }

    // ------------------------------------------------------------
    // PHYSICAL DRAGGING — never move the transparent window
    // ------------------------------------------------------------

    private void OnMouseDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        _pressPoint = e.GetPosition(Viewport);
        _lastMouse = _pressPoint;
        _moved = false;
        _dragging = true;
        _lastDragUpdate = DateTime.UtcNow;

        // Preserve the exact point where the user grabbed the charm.
        // The tail/attachment point is then offset from the cursor by the same amount.
        var cursor = _renderer.WorldToPhysics(
            _pressPoint,
            Viewport.RenderSize);

        var tail = _simulation.Nodes[^1].Position;
        _grabOffset =
            tail - new Vec3(cursor.X, cursor.Y, 0);

        _simulation.BeginTailGrab(
            tail);

        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(
        object sender,
        WpfMouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
            return;

        var point = e.GetPosition(Viewport);
        var delta = point - _lastMouse;

        if (delta.Length > 0.01)
            _moved = true;

        var cursor = _renderer.WorldToPhysics(
            point,
            Viewport.RenderSize);

        var target =
            new Vec3(cursor.X, cursor.Y, 0)
            + _grabOffset;

        var now = DateTime.UtcNow;
        var dt = Math.Max(
            (now - _lastDragUpdate).TotalSeconds,
            1.0 / 240.0);
        _lastDragUpdate = now;

        _simulation.UpdateTailGrab(
            target,
            dt);

        _lastMouse = point;
        e.Handled = true;
    }

    private void OnMouseUp(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        ReleaseMouseCapture();
        _simulation.ReleaseTailGrab();
        _dragging = false;
        e.Handled = true;
    }

    // ------------------------------------------------------------
    // RIGHT CLICK MENU
    // ------------------------------------------------------------

    private void OnRightClick(
        object sender,
        MouseButtonEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu();

        menu.Items.Add(
            MenuItem(
                "Set front image…",
                (_, _) => ChooseImage(true)));

        menu.Items.Add(
            MenuItem(
                "Set back image…",
                (_, _) => ChooseImage(false)));

        menu.Items.Add(
            MenuItem(
                "Clear images",
                (_, _) => ClearImages()));

        menu.Items.Add(
            new System.Windows.Controls.Separator());

        menu.Items.Add(
            MenuItem(
                "Move to top right",
                (_, _) => PositionAtTopRight()));

        menu.Items.Add(
            MenuItem(
                Topmost
                    ? "Disable always on top"
                    : "Enable always on top",
                (_, _) => ToggleTopmost()));

        menu.Items.Add(
            MenuItem(
                _settings.StartWithWindows
                    ? "Disable start with Windows"
                    : "Start with Windows",
                (_, _) => ToggleStartup()));

        menu.Items.Add(
            MenuItem(
                "Exit",
                (_, _) =>
                {
                    _allowClose = true;
                    Close();
                }));

        ContextMenu = menu;

        menu.IsOpen = true;

        e.Handled = true;
    }

    private static System.Windows.Controls.MenuItem MenuItem(
        string header,
        RoutedEventHandler click)
    {
        var item = new System.Windows.Controls.MenuItem
        {
            Header = header
        };

        item.Click += click;

        return item;
    }

    // ------------------------------------------------------------
    // IMAGE SELECTION
    // ------------------------------------------------------------

    private void ChooseImage(bool front)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter =
                "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp|" +
                "All files|*.*",

            Title = front
                ? "Choose front image"
                : "Choose back image"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        if (front)
        {
            _settings.FrontImage = dialog.FileName;

            _renderer.SetFrontImage(
                dialog.FileName);
        }
        else
        {
            _settings.BackImage = dialog.FileName;

            _renderer.SetBackImage(
                dialog.FileName);
        }

        _settings.Save();
    }

    private void ClearImages()
    {
        _settings.FrontImage = null;
        _settings.BackImage = null;

        _renderer.SetFrontImage(null);
        _renderer.SetBackImage(null);

        _settings.Save();
    }

    // ------------------------------------------------------------
    // TOPMOST
    // ------------------------------------------------------------

    private void ToggleTopmost()
    {
        Topmost = !Topmost;

        _settings.Topmost = Topmost;

        _settings.Save();
    }
}