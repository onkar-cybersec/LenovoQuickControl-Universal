using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LenovoControl
{
    internal sealed class MainForm : Form
    {
        private const int BasePanelHeight = 780;
        private const int BaseDeviceListHeight = 144;
        private const int BaseStatusTop = 728;
        private const int BaseCreatorTop = 747;
        private static readonly Color Background = Color.FromArgb(13, 18, 27);
        private static readonly Color Card = Color.FromArgb(27, 36, 49);
        private static readonly Color CardLight = Color.FromArgb(36, 48, 64);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color Accent = Color.FromArgb(75, 125, 247);
        private static readonly Color Green = Color.FromArgb(45, 211, 137);
        private static readonly Color Red = Color.FromArgb(248, 91, 107);
        private static readonly Color Yellow = Color.FromArgb(250, 204, 21);
        private static readonly Color Cyan = Color.FromArgb(34, 211, 238);
        private static readonly Color Orange = Color.FromArgb(249, 115, 22);

        private readonly LenovoBatteryController _battery;
        private readonly AudioController _audio = new AudioController();
        private readonly CameraController _camera = new CameraController();
        private readonly BluetoothBatteryReader _bluetooth = new BluetoothBatteryReader();
        private readonly HotkeyModeController _hotkeys = new HotkeyModeController();
        private readonly bool _startHidden;
        private readonly Timer _timer;
        private readonly Timer _privacyTimer;
        private readonly BatteryMiniForm _miniBar;
        private readonly PrivacyOsdForm _privacyOsd;
        private readonly LenovoPrivacyKeyListener _privacyKeys;
        private readonly bool _legacyPrivacyHotkeysSupported;
        private bool _allowExit;
        private bool _refreshing;
        private bool _cameraEnabled;
        private bool _microphoneOn;
        private bool _functionKeysPrimary;
        private bool _hotkeySupported;
        private bool _cameraChanging;
        private bool _hotkeyChanging;
        private bool _chargeModeChanging;
        private bool _powerRefreshPending;
        private bool _revealingWidget;
        private bool _privacyRefreshing;
        private int _lastPanelAutoHideTick;
        private int _lastPrivacyInteractionTick;
        private int _panelDeactivateSerial;
        private int _cameraStateVersion;
        private int _microphoneStateVersion;
        private int _hotkeyStateVersion;
        private bool _deviceRefreshPending;
        private bool _cameraPreferenceInitialized;
        private bool? _preferredCameraEnabled;
        private string _currentMode = string.Empty;

        private BatteryGauge _gauge;
        private Label _batteryCaption;
        private Label _modeCaption;
        private Label _statusLabel;
        private Button _normalButton;
        private Button _rapidButton;
        private Button _conservationButton;
        private Button _microphoneButton;
        private Button _cameraButton;
        private Button _hotkeyModeButton;
        private FlowLayoutPanel _deviceList;
        private Label _deviceSummary;
        private LinkLabel _creatorCredit;

        internal MainForm(bool startHidden)
        {
            _battery = new LenovoBatteryController();
            _startHidden = startHidden;
            _legacyPrivacyHotkeysSupported = SystemModelReader.SupportsLegacyPrivacyHotkeys();
            BuildWindow();
            BuildContent();
            _privacyOsd = new PrivacyOsdForm();
            if (_legacyPrivacyHotkeysSupported)
            {
                _privacyKeys = new LenovoPrivacyKeyListener();
                _privacyKeys.MicrophonePressed += HandleDedicatedMicrophoneKey;
                _privacyKeys.CameraPressed += HandleDedicatedCameraKey;
                _privacyKeys.ListenerFailed += HandlePrivacyKeyFailure;
            }
            _preferredCameraEnabled = UserPreferences.ReadCameraEnabled();
            if (_preferredCameraEnabled.HasValue)
            {
                _cameraEnabled = _preferredCameraEnabled.Value;
                ApplyToggleButton(_cameraButton, _cameraEnabled, "Saved camera preference");
            }
            _miniBar = new BatteryMiniForm();
            _miniBar.UpdatePrivacyStatus(_microphoneOn, _cameraEnabled);
            _miniBar.ActivatedByUser += delegate
            {
                if (Visible) Hide();
                else if (!WasPanelAutoHiddenRecently()) ShowWidget();
            };
            _miniBar.ExitRequested += delegate { ExitApplication(); };
            _miniBar.CompatibilityReportRequested += delegate { SaveCompatibilityReport(); };
            _timer = new Timer();
            _timer.Interval = 30000;
            _timer.Tick += async delegate
            {
                if (Visible) await RefreshAllAsync(false);
                else await RefreshBatteryOnlyAsync();
            };
            _timer.Start();
            _privacyTimer = new Timer();
            _privacyTimer.Interval = 750;
            _privacyTimer.Tick += async delegate { await RefreshPrivacyStateAsync(); };
            VisibleChanged += delegate
            {
                if (_privacyTimer == null) return;
                if (Visible) _privacyTimer.Start(); else _privacyTimer.Stop();
            };

            Shown += async delegate
            {
                if (_privacyKeys != null) _privacyKeys.Start();
                PositionAtBottomRight();
                _miniBar.ShowMini();
                if (_startHidden)
                {
                    // Keep the initially created controller fully transparent until it is
                    // hidden. This prevents a startup frame from flashing behind the gauge.
                    Hide();
                    Opacity = 1;
                }
                else
                {
                    Refresh();
                    Opacity = 1;
                }
                await RefreshAllAsync(true);
                if (Visible) _privacyTimer.Start();
            };
        }

        private void BuildWindow()
        {
            Text = "Quick Control Battery Gauge for Lenovo";
            ClientSize = new Size(430, BasePanelHeight);
            BackColor = Background;
            ForeColor = TextPrimary;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = false;
            Opacity = 0;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            ApplyRoundedWindowRegion();

            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) Hide();
            };
            Activated += delegate { _panelDeactivateSerial++; };
            Deactivate += delegate { AutoHidePanel(); };
        }

        private async void AutoHidePanel()
        {
            if (!Visible || _revealingWidget || _allowExit) return;
            int request = ++_panelDeactivateSerial;
            await Task.Delay(240);
            if (request != _panelDeactivateSerial || !Visible || ContainsFocus ||
                _revealingWidget || _allowExit) return;
            if (ConsumePrivacyDismissSuppression()) return;
            _lastPanelAutoHideTick = Environment.TickCount;
            Hide();
        }

        private void KeepPanelOpenForPrivacyAction()
        {
            if (Visible) _lastPrivacyInteractionTick = Environment.TickCount;
        }

        private bool ConsumePrivacyDismissSuppression()
        {
            int elapsed = unchecked(Environment.TickCount - _lastPrivacyInteractionTick);
            if (_lastPrivacyInteractionTick == 0 || elapsed < 0 || elapsed >= 1600) return false;
            _lastPrivacyInteractionTick = 0;
            return true;
        }

        private bool WasPanelAutoHiddenRecently()
        {
            int elapsed = unchecked(Environment.TickCount - _lastPanelAutoHideTick);
            return _lastPanelAutoHideTick != 0 && elapsed >= 0 && elapsed < 400;
        }

        private void BuildContent()
        {
            Panel header = new Panel { Left = 0, Top = 0, Width = 430, Height = 58, BackColor = Accent };
            header.MouseDown += DragWindow;
            Controls.Add(header);

            Label title = new Label
            {
                AutoSize = true, Left = 20, Top = 16, Text = "Quick Control Battery Gauge for Lenovo",
                ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold)
            };
            title.MouseDown += DragWindow;
            header.Controls.Add(title);

            Label model = new Label
            {
                Left = 200, Top = 20, Width = 210, Height = 22,
                Text = SystemModelReader.ReadDisplayName(), TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                ForeColor = Color.FromArgb(220, 232, 255), Font = new Font("Segoe UI", 8.5f)
            };
            model.MouseDown += DragWindow;
            header.Controls.Add(model);
            ToolTip modelTip = new ToolTip();
            modelTip.SetToolTip(model, model.Text);

            Panel batteryCard = MakeCard(16, 74, 398, 120);
            Controls.Add(batteryCard);
            Label batteryTitle = MakeSectionLabel("MY BATTERY", 16, 12);
            batteryCard.Controls.Add(batteryTitle);
            _gauge = new BatteryGauge { Left = 15, Top = 39, Width = 218, Height = 66, Percentage = 0 };
            batteryCard.Controls.Add(_gauge);
            _batteryCaption = new Label
            {
                Left = 249, Top = 39, Width = 135, Height = 28, ForeColor = TextPrimary,
                Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold), Text = "Reading..."
            };
            batteryCard.Controls.Add(_batteryCaption);
            _modeCaption = new Label
            {
                Left = 249, Top = 67, Width = 135, Height = 38, ForeColor = TextSecondary,
                Font = new Font("Segoe UI", 8.5f), Text = "Charging mode"
            };
            batteryCard.Controls.Add(_modeCaption);

            Label chargeTitle = MakeSectionLabel("CHARGING MODE", 17, 211);
            Controls.Add(chargeTitle);
            _normalButton = MakeModeButton("NORMAL", "Balanced", 16, 237);
            _rapidButton = MakeModeButton("RAPID", "Fast charge", 151, 237);
            _conservationButton = MakeModeButton("CONSERVE", "Battery care", 286, 237);
            Controls.Add(_normalButton);
            Controls.Add(_rapidButton);
            Controls.Add(_conservationButton);
            _normalButton.Click += async delegate { await SetModeAsync(ChargeMode.Normal); };
            _rapidButton.Click += async delegate { await SetModeAsync(ChargeMode.Quick); };
            _conservationButton.Click += async delegate { await SetModeAsync(ChargeMode.Storage); };

            Label quickTitle = MakeSectionLabel("PRIVACY SWITCHES", 17, 321);
            Controls.Add(quickTitle);
            _microphoneButton = MakeToggleButton("MICROPHONE", 16, 347, 193);
            _cameraButton = MakeToggleButton("CAMERA", 221, 347, 193);
            Controls.Add(_microphoneButton);
            Controls.Add(_cameraButton);
            _microphoneButton.Click += delegate { ToggleMicrophone(); };
            _cameraButton.Click += async delegate { await ToggleCameraAsync(); };

            Label hotkeyTitle = MakeSectionLabel("FUNCTION KEY MODE", 17, 438);
            Controls.Add(hotkeyTitle);
            _hotkeyModeButton = MakeHotkeyModeButton(16, 464, 398);
            Controls.Add(_hotkeyModeButton);
            _hotkeyModeButton.Click += async delegate { await ToggleHotkeyModeAsync(); };

            Label btTitle = MakeSectionLabel("BLUETOOTH DEVICES", 17, 545);
            btTitle.ForeColor = Yellow;
            Controls.Add(btTitle);
            _deviceSummary = new Label
            {
                Left = 246, Top = 542, Width = 168, Height = 22, TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Yellow, Font = new Font("Segoe UI", 8f), Text = "Scanning..."
            };
            Controls.Add(_deviceSummary);

            _deviceList = new FlowLayoutPanel
            {
                Left = 16, Top = 572, Width = 398, Height = 144, BackColor = Card,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                Padding = new Padding(10, 8, 7, 8)
            };
            Controls.Add(_deviceList);

            _statusLabel = new Label
            {
                Left = 20, Top = 728, Width = 192, Height = 38,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = TextSecondary,
                Font = new Font("Segoe UI", 8.25f), Text = "Starting battery controls..."
            };
            Controls.Add(_statusLabel);

            _creatorCredit = new LinkLabel
            {
                Left = 217, Top = BaseCreatorTop, Width = 193, Height = 16,
                Text = "Designed & built by Onkar · GitHub", TextAlign = ContentAlignment.MiddleRight,
                LinkColor = Color.FromArgb(100, 116, 139),
                ActiveLinkColor = Accent, VisitedLinkColor = Color.FromArgb(100, 116, 139),
                LinkBehavior = LinkBehavior.HoverUnderline, TabStop = false,
                Font = new Font("Segoe UI", 7.25f, FontStyle.Regular),
                AccessibleDescription = "Open Onkar's GitHub profile"
            };
            _creatorCredit.LinkClicked += delegate
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "https://github.com/onkar-cybersec",
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    SetStatus("Could not open GitHub profile: " + FriendlyError(ex), true);
                }
            };
            Controls.Add(_creatorCredit);
        }

        private async Task RefreshAllAsync(bool userInitiated)
        {
            if (_refreshing) return;
            _refreshing = true;
            int cameraVersion = _cameraStateVersion;
            int microphoneVersion = _microphoneStateVersion;
            int hotkeyVersion = _hotkeyStateVersion;
            bool initializeCameraPreference = !_cameraPreferenceInitialized;
            bool? preferredCameraEnabled = _preferredCameraEnabled;
            if (userInitiated) SetStatus("Refreshing hardware status...", false);
            try
            {
                Task<LaptopBatterySnapshot> batteryTask = Task.Run(delegate { return _battery.Read(); });
                Task<IList<BluetoothBatteryDevice>> bluetoothTask = Task.Run(delegate { return _bluetooth.Read(); });
                Task<CameraSnapshot> cameraTask = Task.Run(delegate
                {
                    CameraSnapshot snapshot = _camera.Read();
                    if (!initializeCameraPreference || snapshot == null) return snapshot;

                    if (!preferredCameraEnabled.HasValue)
                    {
                        UserPreferences.WriteCameraEnabled(snapshot.Enabled);
                        return snapshot;
                    }

                    return snapshot.Enabled == preferredCameraEnabled.Value
                        ? snapshot
                        : _camera.SetEnabled(preferredCameraEnabled.Value);
                });
                Task<bool> microphoneTask = Task.Run(delegate { return !_audio.IsMuted(); });
                Task<HotkeyModeSnapshot> hotkeyTask = Task.Run(delegate { return _hotkeys.Read(); });

                LaptopBatterySnapshot batterySnapshot = null;
                IList<BluetoothBatteryDevice> devices = null;
                CameraSnapshot cameraSnapshot = null;
                bool? microphoneOn = null;
                HotkeyModeSnapshot hotkeySnapshot = null;
                string warning = null;

                try { batterySnapshot = await batteryTask; }
                catch (Exception ex) { warning = "Battery control: " + FriendlyError(ex); }
                try { devices = await bluetoothTask; }
                catch (Exception ex) { warning = "Bluetooth scan: " + FriendlyError(ex); }
                try { cameraSnapshot = await cameraTask; }
                catch (Exception ex) { warning = "Camera status: " + FriendlyError(ex); }
                try { microphoneOn = await microphoneTask; }
                catch (Exception ex) { warning = "Microphone status: " + FriendlyError(ex); }
                try { hotkeySnapshot = await hotkeyTask; }
                catch (Exception ex) { warning = "F-key mode: " + FriendlyError(ex); }

                if (batterySnapshot != null) ApplyBatterySnapshot(batterySnapshot);
                if (devices != null) ApplyBluetoothDevices(devices);
                if (cameraSnapshot != null)
                {
                    if (initializeCameraPreference) _cameraPreferenceInitialized = true;
                    if (cameraVersion == _cameraStateVersion)
                    {
                        _cameraEnabled = cameraSnapshot.Enabled;
                        if (!_preferredCameraEnabled.HasValue)
                            _preferredCameraEnabled = cameraSnapshot.Enabled;
                        ApplyToggleButton(_cameraButton, _cameraEnabled, cameraSnapshot.Name);
                        _cameraButton.Enabled = true;
                    }
                }
                else
                {
                    _cameraEnabled = false;
                    _cameraButton.Enabled = false;
                    _cameraButton.Text = "CAMERA\r\nNot found";
                }
                if (microphoneOn.HasValue && microphoneVersion == _microphoneStateVersion)
                {
                    _microphoneOn = microphoneOn.Value;
                    ApplyToggleButton(_microphoneButton, _microphoneOn, "Default microphone");
                }
                UpdateMiniPrivacyIndicators();
                if (hotkeySnapshot != null && hotkeyVersion == _hotkeyStateVersion)
                    ApplyHotkeyMode(hotkeySnapshot);
                SetStatus(warning ?? "Available controls are ready · connected devices refresh automatically", warning != null);
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void ApplyBatterySnapshot(LaptopBatterySnapshot snapshot)
        {
            _gauge.Percentage = snapshot.Percentage;
            _gauge.IsCharging = snapshot.IsCharging;
            _currentMode = snapshot.Mode ?? string.Empty;
            if (snapshot.FirmwareControlSupported)
            {
                string modeName = HumanMode(_currentMode);
                _batteryCaption.Text = snapshot.Percentage + "%  " + modeName;
                _batteryCaption.ForeColor = ModeColor(_currentMode);
                _modeCaption.Text = snapshot.ChargeStatus +
                    (snapshot.CycleCount.HasValue ? "\r\n" + snapshot.CycleCount.Value + " battery cycles" : string.Empty);
            }
            else
            {
                _batteryCaption.Text = snapshot.Percentage + "%";
                _batteryCaption.ForeColor = TextPrimary;
                _modeCaption.Text = snapshot.ChargeStatus + "\r\nModes unavailable";
            }
            _modeCaption.Tag = snapshot.ControlStatus;
            _normalButton.Enabled = snapshot.SupportsNormal;
            _rapidButton.Enabled = snapshot.SupportsQuick;
            _conservationButton.Enabled = snapshot.SupportsStorage;
            SelectModeButton(_normalButton, string.Equals(_currentMode, "Normal", StringComparison.OrdinalIgnoreCase), Green);
            SelectModeButton(_rapidButton, string.Equals(_currentMode, "Quick", StringComparison.OrdinalIgnoreCase), Cyan);
            SelectModeButton(_conservationButton, string.Equals(_currentMode, "Storage", StringComparison.OrdinalIgnoreCase), Orange);
            _miniBar.UpdateStatus(snapshot.Percentage, _currentMode, snapshot.PluggedIn,
                snapshot.FirmwareControlSupported);
        }

        private async Task RefreshBatteryOnlyAsync()
        {
            if (_powerRefreshPending || IsDisposed) return;
            _powerRefreshPending = true;
            try
            {
                LaptopBatterySnapshot snapshot = await Task.Run(delegate { return _battery.Read(); });
                if (!IsDisposed) ApplyBatterySnapshot(snapshot);
            }
            catch { }
            finally
            {
                _powerRefreshPending = false;
            }
        }

        private void ApplyBluetoothDevices(IList<BluetoothBatteryDevice> devices)
        {
            SuspendLayout();
            _deviceList.SuspendLayout();
            _deviceList.Controls.Clear();
            int connected = 0;
            foreach (BluetoothBatteryDevice device in devices)
            {
                if (!device.Connected) continue;
                connected++;
                _deviceList.Controls.Add(BuildDeviceRow(device));
            }
            if (connected == 0)
            {
                Label empty = new Label
                {
                    Width = 360, Height = 52, TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = TextSecondary, Text = "No Bluetooth device is connected"
                };
                _deviceList.Controls.Add(empty);
            }
            _deviceSummary.Text = connected == 1 ? "1 device connected" : connected + " devices connected";
            UpdateBluetoothPanelHeight(connected);
            _deviceList.ResumeLayout();
            ResumeLayout(false);
        }

        private Control BuildDeviceRow(BluetoothBatteryDevice device)
        {
            Panel row = new Panel { Width = 365, Height = 34, BackColor = CardLight, Margin = new Padding(0, 0, 0, 6) };
            Panel dot = new Panel
            {
                Left = 11, Top = 12, Width = 9, Height = 9,
                BackColor = device.Connected ? Yellow : Color.FromArgb(92, 107, 128)
            };
            dot.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, 9, 9, 9, 9));
            row.Controls.Add(dot);
            Label name = new Label
            {
                Left = 29, Top = 6, Width = 245, Height = 22, Text = device.Name,
                ForeColor = device.Connected ? TextPrimary : TextSecondary,
                Font = new Font("Segoe UI", 8.5f), AutoEllipsis = true
            };
            row.Controls.Add(name);
            Label battery = new Label
            {
                Left = 286, Top = 5, Width = 67, Height = 24,
                Text = device.BatteryLevel.HasValue ? device.BatteryLevel.Value + "%" : "Connected",
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Yellow,
                BackColor = Color.FromArgb(20, 27, 37),
                Font = new Font("Segoe UI Semibold", device.BatteryLevel.HasValue ? 9f : 7.25f, FontStyle.Bold)
            };
            row.Controls.Add(battery);
            ToolTip tip = new ToolTip();
            string detail = device.BatteryLevel.HasValue
                ? "Connected · live battery level"
                : "Connected · this device does not report a battery level";
            tip.SetToolTip(row, detail);
            tip.SetToolTip(name, detail);
            return row;
        }

        private void UpdateBluetoothPanelHeight(int connectedDeviceCount)
        {
            int contentHeight = connectedDeviceCount == 0 ? BaseDeviceListHeight : 16 + connectedDeviceCount * 40;
            int desiredExtra = Math.Max(0, contentHeight - BaseDeviceListHeight);
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int allowedExtra = Math.Max(0, work.Height - 28 - BasePanelHeight);
            int extra = Math.Min(desiredExtra, allowedExtra);

            _deviceList.Height = BaseDeviceListHeight + extra;
            _statusLabel.Top = BaseStatusTop + extra;
            _creatorCredit.Top = BaseCreatorTop + extra;
            int requestedHeight = BasePanelHeight + extra;
            if (ClientSize.Height != requestedHeight)
            {
                ClientSize = new Size(430, requestedHeight);
                ApplyRoundedWindowRegion();
            }
            if (Visible) PositionAtBottomRight();
        }

        private async Task SetModeAsync(ChargeMode mode)
        {
            if (_chargeModeChanging) return;
            _chargeModeChanging = true;
            SetStatus("Changing charging mode in Lenovo firmware...", false);
            try
            {
                string confirmed = await Task.Run(delegate { return SetModeWithOptionalElevation(mode); });
                SetStatus(HumanMode(confirmed) + " mode is active and confirmed", false);
                await RefreshAllAsync(false);
            }
            catch (Exception ex)
            {
                SetStatus("Charging mode failed: " + FriendlyError(ex), true);
            }
            finally
            {
                _chargeModeChanging = false;
            }
        }

        private void ToggleMicrophone()
        {
            KeepPanelOpenForPrivacyAction();
            _microphoneStateVersion++;
            bool previous = _microphoneOn;
            try
            {
                bool newOn = !_microphoneOn;
                _audio.SetMuted(!newOn);
                _microphoneOn = !_audio.IsMuted();
                ApplyToggleButton(_microphoneButton, _microphoneOn, "Default microphone");
                UpdateMiniPrivacyIndicators();
                _privacyOsd.ShowMicrophone(_microphoneOn);
                if (_microphoneOn != previous) PrivacyTonePlayer.Play(_microphoneOn);
                SetStatus(_microphoneOn ? "Microphone is ON" : "Microphone is muted system-wide", false);
            }
            catch (Exception ex)
            {
                SetStatus("Microphone switch failed: " + FriendlyError(ex), true);
            }
            finally
            {
                _microphoneStateVersion++;
            }
        }

        private async Task RefreshPrivacyStateAsync()
        {
            if (_privacyRefreshing || IsDisposed) return;
            _privacyRefreshing = true;
            try
            {
                Task<bool> microphoneTask = Task.Run(delegate { return !_audio.IsMuted(); });
                Task<CameraSnapshot> cameraTask = _cameraChanging
                    ? Task.FromResult<CameraSnapshot>(null)
                    : Task.Run(delegate { return _camera.ReadFast(); });

                bool? microphoneOn = null;
                CameraSnapshot cameraSnapshot = null;
                try { microphoneOn = await microphoneTask; } catch { }
                try { cameraSnapshot = await cameraTask; } catch { }

                bool privacyChanged = false;
                if (microphoneOn.HasValue && microphoneOn.Value != _microphoneOn)
                {
                    KeepPanelOpenForPrivacyAction();
                    _microphoneOn = microphoneOn.Value;
                    ApplyToggleButton(_microphoneButton, _microphoneOn, "Default microphone");
                    _privacyOsd.ShowMicrophone(_microphoneOn);
                    PrivacyTonePlayer.Play(_microphoneOn);
                    privacyChanged = true;
                }

                if (!_cameraChanging && cameraSnapshot != null && cameraSnapshot.Enabled != _cameraEnabled)
                {
                    KeepPanelOpenForPrivacyAction();
                    _cameraEnabled = cameraSnapshot.Enabled;
                    ApplyToggleButton(_cameraButton, _cameraEnabled, cameraSnapshot.Name);
                    PersistExternalCameraState(_cameraEnabled);
                    _privacyOsd.ShowCamera(_cameraEnabled);
                    PrivacyTonePlayer.Play(_cameraEnabled);
                    privacyChanged = true;
                }
                if (privacyChanged) UpdateMiniPrivacyIndicators();
            }
            finally
            {
                _privacyRefreshing = false;
            }
        }

        private void PersistExternalCameraState(bool enabled)
        {
            if (!_cameraPreferenceInitialized || _preferredCameraEnabled == enabled) return;
            try
            {
                UserPreferences.WriteCameraEnabled(enabled);
                _preferredCameraEnabled = enabled;
            }
            catch { }
        }

        private async Task ToggleCameraAsync()
        {
            await SetCameraEnabledAsync(!_cameraEnabled);
        }

        private async Task SetCameraEnabledAsync(bool requested)
        {
            if (_cameraChanging) return;
            KeepPanelOpenForPrivacyAction();
            _cameraChanging = true;
            bool previous = _cameraEnabled;
            _cameraStateVersion++;
            SetStatus(requested ? "Enabling the camera device..." : "Disabling the camera device...", false);
            try
            {
                CameraSnapshot result = await Task.Run(delegate { return SetCameraWithOptionalElevation(requested); });
                _cameraEnabled = result.Enabled;
                ApplyToggleButton(_cameraButton, _cameraEnabled, result.Name);
                UpdateMiniPrivacyIndicators();
                _privacyOsd.ShowCamera(_cameraEnabled);
                if (_cameraEnabled != previous) PrivacyTonePlayer.Play(_cameraEnabled);
                try
                {
                    UserPreferences.WriteCameraEnabled(_cameraEnabled);
                    _preferredCameraEnabled = _cameraEnabled;
                    SetStatus(_cameraEnabled
                        ? "Camera is ON and will stay ON after restart"
                        : "Camera is OFF and will stay OFF after restart", false);
                }
                catch (Exception preferenceError)
                {
                    SetStatus("Camera changed, but its restart preference was not saved: " + FriendlyError(preferenceError), true);
                }
            }
            catch (Exception ex)
            {
                SetStatus("Camera switch failed: " + FriendlyError(ex), true);
            }
            finally
            {
                _cameraStateVersion++;
                _cameraChanging = false;
            }
        }

        private async Task ToggleHotkeyModeAsync()
        {
            if (_hotkeyChanging || !_hotkeySupported) return;
            _hotkeyChanging = true;
            _hotkeyStateVersion++;
            bool requestedFunctionKeys = !_functionKeysPrimary;
            try
            {
                HotkeyModeSnapshot result = await Task.Run(delegate
                {
                    return SetHotkeyModeWithOptionalElevation(requestedFunctionKeys);
                });
                ApplyHotkeyMode(result);
                SetStatus(result.FunctionKeysPrimary ? "FN KEY" : "SPECIAL KEY", false);
            }
            catch (Exception ex)
            {
                SetStatus("F-key mode failed: " + FriendlyError(ex), true);
            }
            finally
            {
                _hotkeyStateVersion++;
                _hotkeyChanging = false;
            }
        }

        private void ApplyHotkeyMode(HotkeyModeSnapshot snapshot)
        {
            _hotkeySupported = snapshot.Supported;
            _functionKeysPrimary = snapshot.FunctionKeysPrimary;
            _hotkeyModeButton.Enabled = snapshot.Supported;
            if (!snapshot.Supported)
            {
                _hotkeyModeButton.Text = "UNAVAILABLE";
                _hotkeyModeButton.BackColor = Card;
                _hotkeyModeButton.ForeColor = TextSecondary;
                _hotkeyModeButton.FlatAppearance.BorderColor = CardLight;
                return;
            }

            if (snapshot.FunctionKeysPrimary)
            {
                _hotkeyModeButton.Text = "FN KEY";
                _hotkeyModeButton.BackColor = Color.FromArgb(84, 61, 140);
                _hotkeyModeButton.ForeColor = Color.White;
                _hotkeyModeButton.FlatAppearance.BorderColor = Color.FromArgb(181, 143, 255);
            }
            else
            {
                _hotkeyModeButton.Text = "SPECIAL KEY";
                _hotkeyModeButton.BackColor = Color.FromArgb(34, 79, 146);
                _hotkeyModeButton.ForeColor = Color.White;
                _hotkeyModeButton.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
            }
        }

        private string SetModeWithOptionalElevation(ChargeMode mode)
        {
            try { return _battery.SetMode(mode); }
            catch (Exception exception)
            {
                if (!PrivilegeBroker.RequiresElevation(exception)) throw;
                PrivilegeBroker.SetMode(mode);
                return _battery.Read().Mode;
            }
        }

        private CameraSnapshot SetCameraWithOptionalElevation(bool enabled)
        {
            try { return _camera.SetEnabled(enabled); }
            catch (Exception exception)
            {
                if (!PrivilegeBroker.RequiresElevation(exception)) throw;
                PrivilegeBroker.SetCamera(enabled);
                return _camera.Read();
            }
        }

        private HotkeyModeSnapshot SetHotkeyModeWithOptionalElevation(bool functionKeysPrimary)
        {
            try { return _hotkeys.SetFunctionKeysPrimary(functionKeysPrimary); }
            catch (Exception exception)
            {
                if (!PrivilegeBroker.RequiresElevation(exception)) throw;
                PrivilegeBroker.SetHotkeyMode(functionKeysPrimary);
                return _hotkeys.Read();
            }
        }

        private void HandleDedicatedMicrophoneKey()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try { BeginInvoke(new Action(ToggleMicrophone)); }
            catch (InvalidOperationException) { }
        }

        private void HandleDedicatedCameraKey()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(async delegate { await ToggleCameraAsync(); }));
            }
            catch (InvalidOperationException) { }
        }

        private void HandlePrivacyKeyFailure(Exception exception)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    SetStatus("Dedicated privacy keys unavailable: " + FriendlyError(exception), true);
                }));
            }
            catch (InvalidOperationException) { }
        }

        private void ApplyToggleButton(Button button, bool isOn, string detail)
        {
            string title = button == _microphoneButton ? "MICROPHONE" : "CAMERA";
            button.Text = title + "\r\n" + (isOn ? "ON" : "OFF");
            button.BackColor = isOn ? Color.FromArgb(34, 92, 72) : Color.FromArgb(91, 42, 52);
            button.ForeColor = isOn ? Green : Color.FromArgb(255, 170, 180);
            button.FlatAppearance.BorderColor = isOn ? Green : Red;
            button.Tag = detail;
        }

        private static void SelectModeButton(Button button, bool selected, Color selectedColor)
        {
            button.BackColor = selected ? selectedColor : Card;
            button.ForeColor = selected ? Color.White : TextSecondary;
            button.FlatAppearance.BorderColor = selected ? selectedColor : CardLight;
        }

        private static Color ModeColor(string mode)
        {
            if (string.Equals(mode, "Quick", StringComparison.OrdinalIgnoreCase)) return Cyan;
            if (string.Equals(mode, "Storage", StringComparison.OrdinalIgnoreCase)) return Orange;
            if (string.Equals(mode, "Normal", StringComparison.OrdinalIgnoreCase)) return Green;
            return TextPrimary;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Background);
        }

        private async void ShowWidget()
        {
            if (_revealingWidget || Visible) return;
            _revealingWidget = true;
            try
            {
                // Build the entire frame while transparent. Refresh paints this form and its
                // child controls synchronously, so increasing opacity exposes one complete
                // dark frame instead of an intermediate white or black surface.
                Opacity = 0;
                WindowState = FormWindowState.Normal;
                PositionAtBottomRight();
                Show();
                PerformLayout();
                Refresh();
                Opacity = 1;
                Activate();
                BringToFront();
            }
            finally
            {
                _revealingWidget = false;
            }
            await RefreshAllAsync(false);
        }

        private async void RefreshAfterDeviceChange()
        {
            if (_deviceRefreshPending) return;
            _deviceRefreshPending = true;
            await Task.Delay(900);
            _deviceRefreshPending = false;
            if (!IsDisposed && Visible) await RefreshAllAsync(false);
        }

        private async void RestoreAfterSystemResume()
        {
            // Windows can keep the mini form logically visible while discarding its
            // painted taskbar surface during sleep. Restore it immediately instead of
            // waiting for the low-power fallback refresh to trigger a repaint.
            _miniBar.RestoreAfterSystemResume();
            if (Visible) await RefreshAllAsync(false); else await RefreshBatteryOnlyAsync();
        }

        private async void RefreshPowerStatusImmediately()
        {
            if (_powerRefreshPending || IsDisposed) return;
            _powerRefreshPending = true;
            _powerRefreshPending = false;
            await RefreshBatteryOnlyAsync();
        }

        private void PositionAtBottomRight()
        {
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(work.Right - Width - 14, work.Bottom - Height - 14);
        }

        private void ExitApplication()
        {
            _allowExit = true;
            _timer.Stop();
            _privacyTimer.Stop();
            if (_privacyKeys != null) _privacyKeys.Dispose();
            _privacyOsd.Close();
            _miniBar.Close();
            Close();
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NativeWindowMessenger.WM_SHOW_WIDGET)
            {
                ShowWidget();
                return;
            }
            if (message.Msg == 0x0218 &&
                (message.WParam.ToInt32() == 6 || message.WParam.ToInt32() == 7 ||
                 message.WParam.ToInt32() == 18))
            {
                RestoreAfterSystemResume();
            }
            else if (message.Msg == 0x0218 && message.WParam.ToInt32() == 10)
            {
                // PBT_APMPOWERSTATUSCHANGE: refresh the gauge and AC-only mode icon
                // immediately instead of waiting for the fallback timer.
                RefreshPowerStatusImmediately();
            }
            if (message.Msg == 0x0219) RefreshAfterDeviceChange();
            base.WndProc(ref message);
        }

        private void UpdateMiniPrivacyIndicators()
        {
            _miniBar.UpdatePrivacyStatus(_microphoneOn, _cameraEnabled);
        }

        private async void SaveCompatibilityReport()
        {
            SetStatus("Creating a privacy-safe compatibility report...", false);
            try
            {
                string path = await Task.Run(delegate { return CompatibilityReport.WriteToDesktop(); });
                SetStatus("Compatibility report saved to your Desktop", false);
                MessageBox.Show("Compatibility report saved to:\r\n\r\n" + path +
                    "\r\n\r\nIt excludes serial numbers, device names, user names, and file paths.",
                    "Quick Control Battery Gauge", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                SetStatus("Compatibility report failed: " + FriendlyError(exception), true);
            }
        }

        private void ApplyRoundedWindowRegion()
        {
            IntPtr handle = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 20, 20);
            try
            {
                Region replacement = Region.FromHrgn(handle);
                Region previous = Region;
                Region = replacement;
                if (previous != null) previous.Dispose();
            }
            finally
            {
                DeleteObject(handle);
            }
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }

        private void SetStatus(string text, bool error)
        {
            _statusLabel.Text = text;
            _statusLabel.ForeColor = error ? Color.FromArgb(255, 151, 161) : TextSecondary;
        }

        private static string FriendlyError(Exception exception)
        {
            while (exception.InnerException != null) exception = exception.InnerException;
            return exception.Message.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string HumanMode(string mode)
        {
            if (string.Equals(mode, "Quick", StringComparison.OrdinalIgnoreCase)) return "Rapid";
            if (string.Equals(mode, "Storage", StringComparison.OrdinalIgnoreCase)) return "Conservation";
            if (string.Equals(mode, "Normal", StringComparison.OrdinalIgnoreCase)) return "Normal";
            return string.IsNullOrEmpty(mode) ? "Unknown" : mode;
        }

        private static Panel MakeCard(int left, int top, int width, int height)
        {
            Panel panel = new Panel { Left = left, Top = top, Width = width, Height = height, BackColor = Card };
            panel.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, width, height, 16, 16));
            return panel;
        }

        private static Label MakeSectionLabel(string text, int left, int top)
        {
            return new Label
            {
                AutoSize = true, Left = left, Top = top, Text = text, ForeColor = TextSecondary,
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold)
            };
        }

        private static Button MakeModeButton(string title, string subtitle, int left, int top)
        {
            Button button = new Button
            {
                Left = left, Top = top, Width = 128, Height = 66, Text = title + "\r\n" + subtitle,
                FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = TextSecondary,
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold), Cursor = Cursors.Hand, TabStop = false
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = CardLight;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(43, 57, 76);
            return button;
        }

        private static Button MakeToggleButton(string title, int left, int top, int width)
        {
            Button button = new Button
            {
                Left = left, Top = top, Width = width, Height = 74, Text = title + "\r\nReading...",
                FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = TextSecondary,
                Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), Cursor = Cursors.Hand, TabStop = false
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 61, 80);
            return button;
        }

        private static Button MakeHotkeyModeButton(int left, int top, int width)
        {
            Button button = new Button
            {
                Left = left, Top = top, Width = width, Height = 62,
                Text = "...",
                FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = TextSecondary,
                Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold),
                Cursor = Cursors.Hand, TabStop = false
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = CardLight;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 61, 80);
            return button;
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr objectHandle);

    }

    internal sealed class BatteryGauge : Control
    {
        private readonly Timer _animationTimer;
        private int _percentage;
        private bool _isCharging;
        private int _animationOffset;

        internal int Percentage
        {
            get { return _percentage; }
            set
            {
                int percentage = Math.Max(0, Math.Min(100, value));
                if (_percentage == percentage) return;
                _percentage = percentage;
                Invalidate();
            }
        }

        internal bool IsCharging
        {
            get { return _isCharging; }
            set
            {
                if (_isCharging == value) return;
                _isCharging = value;
                _animationOffset = 0;
                UpdateAnimationTimer();
                Invalidate();
            }
        }

        internal BatteryGauge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = CardColor;
            _animationTimer = new Timer { Interval = 60 };
            _animationTimer.Tick += delegate
            {
                _animationOffset = (_animationOffset + 4) % 32;
                Invalidate();
            };
            VisibleChanged += delegate { UpdateAnimationTimer(); };
            Disposed += delegate { _animationTimer.Dispose(); };
        }

        private void UpdateAnimationTimer()
        {
            if (_isCharging && Visible) _animationTimer.Start(); else _animationTimer.Stop();
        }

        private static Color CardColor { get { return Color.FromArgb(27, 36, 49); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            Rectangle body = new Rectangle(3, 5, Width - 18, Height - 10);
            Color outlineColor = Color.White;
            using (Pen outline = new Pen(outlineColor, 2.4f))
            {
                g.DrawRectangle(outline, body);
                int terminalLeft = body.Right + 1;
                int terminalTop = body.Top + body.Height / 3;
                int terminalBottom = body.Bottom - body.Height / 3;
                g.DrawLines(outline, new[]
                {
                    new Point(body.Right, terminalTop), new Point(Width - 5, terminalTop),
                    new Point(Width - 5, terminalBottom), new Point(body.Right, terminalBottom)
                });
            }

            int innerWidth = Math.Max(1, (int)Math.Round((body.Width - 7) * Math.Max(0, Math.Min(100, Percentage)) / 100.0));
            Rectangle fill = new Rectangle(body.Left + 3, body.Top + 3, innerWidth, body.Height - 5);
            Color fillColor = Percentage < 10 ? Color.FromArgb(224, 34, 55) :
                (Percentage < 20 ? Color.FromArgb(249, 115, 22) : Color.FromArgb(16, 151, 70));
            using (Brush brush = new SolidBrush(fillColor))
                g.FillRectangle(brush, fill);

            if (_isCharging && innerWidth > 7)
            {
                GraphicsState state = g.Save();
                g.SetClip(fill);
                using (Pen highlight = new Pen(Color.FromArgb(105, 255, 255, 255), 8f))
                {
                    for (int x = fill.Left - fill.Height + _animationOffset; x < fill.Right + fill.Height; x += 32)
                        g.DrawLine(highlight, x, fill.Bottom, x + fill.Height, fill.Top);
                }
                g.Restore(state);
            }

            string text = Percentage + "%";
            using (Font font = new Font("Segoe UI Semibold", 20f, FontStyle.Bold))
            using (Brush brush = new SolidBrush(Color.White))
            {
                SizeF size = g.MeasureString(text, font);
                g.DrawString(text, font, brush, body.Left + body.Width / 2f - size.Width / 2f,
                    body.Top + body.Height / 2f - size.Height / 2f);
            }
        }

    }

    internal sealed class BatteryMiniForm : Form
    {
        internal event Action ActivatedByUser;
        internal event Action ExitRequested;
        internal event Action CompatibilityReportRequested;
        private int _percentage;
        private string _mode = "Storage";
        private bool _modeIconVisible;
        private bool _microphoneOn;
        private bool _cameraOn;
        private IntPtr _taskbarOwner;
        private readonly Timer _taskbarTimer;
        private bool _showRequested;
        private float _uiScale = 1f;

        internal BatteryMiniForm()
        {
            ClientSize = new Size(72, 24);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Open controls", null, delegate { RaiseActivated(); });
            menu.Items.Add("Save compatibility report", null, delegate
            {
                Action handler = CompatibilityReportRequested;
                if (handler != null) handler();
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit Quick Control Battery Gauge", null, delegate
            {
                Action handler = ExitRequested;
                if (handler != null) handler();
            });
            ContextMenuStrip = menu;
            MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RaiseActivated();
            };
            // Windows can launch the startup task before Explorer has created the taskbar.
            // Check frequently so the bar appears as soon as the taskbar exists, with no
            // artificial startup delay. This also reattaches it after an Explorer restart.
            _taskbarTimer = new Timer { Interval = 100 };
            _taskbarTimer.Tick += delegate
            {
                _taskbarTimer.Interval = EnsureVisibleBesideSystemTray() ? 500 : 100;
            };
            _taskbarTimer.Start();
            FormClosed += delegate
            {
                _taskbarTimer.Stop();
                _taskbarTimer.Dispose();
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= 0x80;
                return parameters;
            }
        }

        internal void ShowMini()
        {
            _showRequested = true;
            Text = _modeIconVisible ? _percentage + "% - " + HumanMode(_mode) : _percentage + "%";
            _taskbarTimer.Interval = EnsureVisibleBesideSystemTray() ? 500 : 100;
            Invalidate();
        }

        internal void UpdateStatus(int percentage, string mode, bool pluggedIn, bool modeSupported)
        {
            _percentage = Math.Max(0, Math.Min(100, percentage));
            _mode = mode ?? string.Empty;
            _modeIconVisible = pluggedIn && modeSupported;
            UpdateClientSize();
            Text = _modeIconVisible ? _percentage + "% - " + HumanMode(_mode) : _percentage + "%";
            _taskbarTimer.Interval = EnsureVisibleBesideSystemTray() ? 500 : 100;
            Invalidate();
        }

        internal void UpdatePrivacyStatus(bool microphoneOn, bool cameraOn)
        {
            if (_microphoneOn == microphoneOn && _cameraOn == cameraOn) return;
            _microphoneOn = microphoneOn;
            _cameraOn = cameraOn;
            UpdateClientSize();
            _taskbarTimer.Interval = EnsureVisibleBesideSystemTray() ? 500 : 100;
            Invalidate();
        }

        private void UpdateClientSize()
        {
            int privacyWidth = (_microphoneOn ? 18 : 0) + (_cameraOn ? 18 : 0);
            if (privacyWidth > 0) privacyWidth += 4;
            int requestedWidth = privacyWidth + 54 + (_modeIconVisible ? 18 : 0);
            Size requestedSize = new Size(ScalePixel(requestedWidth), ScalePixel(24));
            if (ClientSize != requestedSize) ClientSize = requestedSize;
        }

        private int ScalePixel(int value)
        {
            return Math.Max(1, (int)Math.Round(value * _uiScale));
        }

        private void UpdateScaleForTaskbar(IntPtr taskbar)
        {
            uint dpi = 96;
            try
            {
                uint detected = GetDpiForWindow(taskbar);
                if (detected >= 96 && detected <= 384) dpi = detected;
            }
            catch (EntryPointNotFoundException)
            {
                // Windows versions without per-window DPI use the 100% baseline.
            }

            float requestedScale = dpi / 96f;
            if (Math.Abs(requestedScale - _uiScale) < 0.01f) return;
            _uiScale = requestedScale;
            UpdateClientSize();
            Invalidate();
        }

        internal void RestoreAfterSystemResume()
        {
            // The taskbar/DWM surface can be lost across sleep even while WinForms still
            // reports Visible=true. Rebind the owner, request a synchronous repaint, and
            // restart the fast taskbar probe in case Explorer is still resuming.
            _taskbarTimer.Stop();
            _taskbarTimer.Interval = 100;
            _taskbarOwner = IntPtr.Zero;
            EnsureVisibleBesideSystemTray();
            Invalidate(true);
            Update();
            _taskbarTimer.Start();
        }

        private bool EnsureVisibleBesideSystemTray()
        {
            if (!_showRequested) return false;
            if (IsForegroundWindowTrulyFullscreen())
            {
                if (Visible) Hide();
                return true;
            }
            if (!PositionBesideSystemTray()) return false;
            if (!Visible) Show();
            SetWindowPos(Handle, new IntPtr(-1), Left, Top, Width, Height, 0x0010);
            return true;
        }

        private bool IsForegroundWindowTrulyFullscreen()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == Handle) return false;

            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (foreground == taskbar) return false;
            if (IsDesktopShellWindow(foreground)) return false;

            RECT rectangle;
            if (!GetWindowRect(foreground, out rectangle)) return false;
            Rectangle screen = Screen.FromHandle(foreground).Bounds;
            const int tolerance = 2;
            return rectangle.Left <= screen.Left + tolerance &&
                rectangle.Top <= screen.Top + tolerance &&
                rectangle.Right >= screen.Right - tolerance &&
                rectangle.Bottom >= screen.Bottom - tolerance;
        }

        private static bool IsDesktopShellWindow(IntPtr window)
        {
            if (window == GetShellWindow() || window == GetDesktopWindow()) return true;

            System.Text.StringBuilder className = new System.Text.StringBuilder(64);
            if (GetClassName(window, className, className.Capacity) <= 0) return false;
            string value = className.ToString();
            return string.Equals(value, "Progman", StringComparison.Ordinal) ||
                string.Equals(value, "WorkerW", StringComparison.Ordinal);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Black);

            GraphicsState originalState = g.Save();
            int batteryLeft;
            try
            {
                g.ScaleTransform(_uiScale, _uiScale);
                batteryLeft = 0;
                if (_microphoneOn)
                {
                    DrawMicrophone(g, batteryLeft);
                    batteryLeft += 18;
                }
                if (_cameraOn)
                {
                    DrawCamera(g, batteryLeft);
                    batteryLeft += 18;
                }
                if (batteryLeft > 0) batteryLeft += 4;

                Rectangle battery = new Rectangle(batteryLeft + 1, 2, 48, 20);
                using (Pen outline = new Pen(Color.White, 1.4f)) g.DrawRectangle(outline, battery);
                using (Brush terminal = new SolidBrush(Color.White)) g.FillRectangle(terminal, batteryLeft + 50, 7, 3, 10);
                int fillWidth = Math.Max(1, (int)Math.Round(44 * _percentage / 100.0));
                Color fillColor = _percentage < 10 ? Color.FromArgb(235, 70, 85) :
                    (_percentage < 20 ? Color.FromArgb(249, 115, 22) : Color.FromArgb(0, 190, 92));
                using (Brush fill = new SolidBrush(fillColor))
                    g.FillRectangle(fill, batteryLeft + 3, 4, fillWidth, 16);

                if (_modeIconVisible)
                {
                    int modeLeft = batteryLeft + 54;
                    if (string.Equals(_mode, "Quick", StringComparison.OrdinalIgnoreCase)) DrawLightning(g, modeLeft);
                    else if (string.Equals(_mode, "Storage", StringComparison.OrdinalIgnoreCase)) DrawLeaf(g, modeLeft);
                    else DrawNormal(g, modeLeft);
                }
            }
            finally
            {
                g.Restore(originalState);
            }

            string value = _percentage + "%";
            using (Font font = new Font("Segoe UI Semibold", 13f * _uiScale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(g, value, font,
                    new Rectangle(ScalePixel(batteryLeft + 2), ScalePixel(3), ScalePixel(47), ScalePixel(18)), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private static void DrawMicrophone(Graphics g, int left)
        {
            using (Pen pen = new Pen(Color.White, 1.45f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, left + 6, 2, 6, 7, 180, 180);
                g.DrawLine(pen, left + 6, 5, left + 6, 9);
                g.DrawLine(pen, left + 12, 5, left + 12, 9);
                g.DrawArc(pen, left + 6, 6, 6, 7, 0, 180);
                g.DrawArc(pen, left + 4, 7, 10, 9, 0, 180);
                g.DrawLine(pen, left + 9, 16, left + 9, 20);
                g.DrawLine(pen, left + 6, 20, left + 12, 20);
            }
        }

        private static void DrawCamera(Graphics g, int left)
        {
            using (Pen pen = new Pen(Color.White, 1.45f))
            using (GraphicsPath body = RoundedCameraBody(left + 2, 7, 15, 11, 2f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, body);
                g.DrawLines(pen, new[]
                {
                    new PointF(left + 6f, 7f), new PointF(left + 7.5f, 4.5f),
                    new PointF(left + 12f, 4.5f), new PointF(left + 13.5f, 7f)
                });
                g.DrawEllipse(pen, left + 7, 9, 6, 6);
                using (Brush flash = new SolidBrush(Color.White))
                    g.FillEllipse(flash, left + 14.1f, 8.7f, 1.4f, 1.4f);
            }
        }

        private static GraphicsPath RoundedCameraBody(float left, float top, float width, float height, float radius)
        {
            float diameter = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(left, top, diameter, diameter, 180, 90);
            path.AddArc(left + width - diameter, top, diameter, diameter, 270, 90);
            path.AddArc(left + width - diameter, top + height - diameter, diameter, diameter, 0, 90);
            path.AddArc(left, top + height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawLightning(Graphics g, int left)
        {
            Point[] points =
            {
                new Point(left + 10, 2), new Point(left + 3, 13), new Point(left + 9, 13),
                new Point(left + 6, 22), new Point(left + 17, 10), new Point(left + 11, 10)
            };
            using (Brush brush = new SolidBrush(Color.White)) g.FillPolygon(brush, points);
        }

        private static void DrawLeaf(Graphics g, int left)
        {
            using (Brush brush = new SolidBrush(Color.White))
            using (Pen vein = new Pen(Color.Black, 1f))
            using (GraphicsPath leaf = new GraphicsPath())
            {
                leaf.AddBezier(new Point(left + 13, 2), new Point(left + 7, 7), new Point(left + 3, 12), new Point(left + 4, 17));
                leaf.AddBezier(new Point(left + 4, 17), new Point(left + 5, 20), new Point(left + 7, 20), new Point(left + 9, 19));
                leaf.AddBezier(new Point(left + 9, 19), new Point(left + 12, 15), new Point(left + 11, 8), new Point(left + 13, 2));
                leaf.CloseFigure();
                g.FillPath(brush, leaf);
                g.DrawLine(vein, left + 11, 8, left + 6, 18);
                using (Pen stem = new Pen(Color.White, 1.5f))
                    g.DrawLine(stem, left + 7, 18, left + 10, 22);
            }
        }

        private static void DrawNormal(Graphics g, int left)
        {
            using (Pen pen = new Pen(Color.White, 1.7f))
            {
                g.DrawRectangle(pen, left + 5, 7, 9, 9);
                g.DrawLine(pen, left + 7, 7, left + 7, 4);
                g.DrawLine(pen, left + 12, 7, left + 12, 4);
                g.DrawLine(pen, left + 9, 16, left + 9, 21);
            }
        }

        private bool PositionBesideSystemTray()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            RECT taskbarRect;
            if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out taskbarRect)) return false;
            UpdateScaleForTaskbar(taskbar);

            Rectangle screen = Screen.FromHandle(taskbar).Bounds;
            int y = taskbarRect.Top + Math.Max(0, (taskbarRect.Bottom - taskbarRect.Top - Height) / 2);
            int x;
            IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT trayRect;
            if (tray != IntPtr.Zero && GetWindowRect(tray, out trayRect)) x = trayRect.Left - Width - 7;
            else x = taskbarRect.Right - Width - 190;
            x = Math.Max(screen.Left, Math.Min(screen.Right - Width, x));
            y = Math.Max(screen.Top, Math.Min(screen.Bottom - Height, y));
            Location = new Point(x, y);
            KeepAboveTaskbar(taskbar, x, y);
            return true;
        }

        private void KeepAboveTaskbar(IntPtr taskbar, int x, int y)
        {
            if (taskbar != IntPtr.Zero && _taskbarOwner != taskbar)
            {
                SetWindowLongPtr(Handle, -8, taskbar);
                _taskbarOwner = taskbar;
            }
            SetWindowPos(Handle, new IntPtr(-1), x, y, Width, Height, 0x0050);
        }

        private void RaiseActivated()
        {
            Action handler = ActivatedByUser;
            if (handler != null) handler();
        }

        private static string HumanMode(string mode)
        {
            if (string.Equals(mode, "Quick", StringComparison.OrdinalIgnoreCase)) return "Rapid";
            if (string.Equals(mode, "Storage", StringComparison.OrdinalIgnoreCase)) return "Conservation";
            return "Normal";
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rectangle);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder className, int maximumCount);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr newValue);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    }
}
