using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HonorMagicBookRemapper
{
    internal static class Program
    {
        private static Mutex singleInstance;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0)
            {
                if (args.Length == 2 && args[0] == "--apply-battery")
                {
                    try
                    {
                        BatteryChargeController.ApplyMode(args[1]);
                        return 0;
                    }
                    catch
                    {
                        return 3;
                    }
                }
                if (args.Length == 2 && args[0] == "--apply-keyboard-backlight")
                {
                    try
                    {
                        KeyboardBacklightController.ApplyLevel(args[1]);
                        return 0;
                    }
                    catch
                    {
                        return 3;
                    }
                }
                if (args.Length == 2 && args[0] == "--read-hardware")
                {
                    try
                    {
                        HardwareDiagnostics.WriteElevatedSnapshot(args[1]);
                        return 0;
                    }
                    catch
                    {
                        return 3;
                    }
                }
                if (args.Length == 2 && args[0] == "--watch-oem-events")
                {
                    try
                    {
                        OemEventProbe.Watch(args[1]);
                        return 0;
                    }
                    catch
                    {
                        return 3;
                    }
                }
                if (args.Length == 1 && args[0] == "--show-settings")
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (SettingsForm form = new SettingsForm(AppSettings.Load(), SystemIcons.Application))
                        return form.ShowDialog() == DialogResult.OK ? 0 : 1;
                }
                return 2;
            }

            bool createdNew;
            singleInstance = new Mutex(true, "HonorMagicBookRemapper.SingleInstance", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("HONOR MagicBook Remapper is already running.", "HONOR Remapper");
                return 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Application.Run(new TrayContext());
            GC.KeepAlive(singleInstance);
            return 0;
        }
    }

    internal sealed class AppSettings
    {
        internal string HonorKeyAction = "TaskManager";
        internal string NotificationKeyAction = "Clipboard";
        internal string PrintKeyAction = "ScreenSnip";
        internal string LeftEdgeAction = "Brightness";
        internal string RightEdgeAction = "Volume";
        internal string HonorKeyCustom = "Ctrl+Alt+K";
        internal string NotificationKeyCustom = "Ctrl+Alt+L";
        internal string PrintKeyCustom = "Ctrl+Alt+P";
        internal string HonorKeyProgram = "";
        internal string NotificationKeyProgram = "";
        internal string PrintKeyProgram = "";
        internal string BatteryMode = "Unchanged";
        internal string HapticIntensity = "Unchanged";
        internal string KeyboardBacklight = "Unchanged";

        private readonly string path;

        private AppSettings(string settingsPath)
        {
            path = settingsPath;
        }

        internal static AppSettings Load()
        {
            string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
            AppSettings settings = new AppSettings(settingsPath);
            if (!File.Exists(settingsPath))
            {
                settings.Save();
                return settings;
            }

            try
            {
                foreach (string rawLine in File.ReadAllLines(settingsPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();
                    if (key == "HonorKey") settings.HonorKeyAction = value;
                    else if (key == "NotificationKey") settings.NotificationKeyAction = value;
                    else if (key == "PrintKey") settings.PrintKeyAction = value;
                    else if (key == "LeftEdge") settings.LeftEdgeAction = value;
                    else if (key == "RightEdge") settings.RightEdgeAction = value;
                    else if (key == "HonorKeyCustom") settings.HonorKeyCustom = value;
                    else if (key == "NotificationKeyCustom") settings.NotificationKeyCustom = value;
                    else if (key == "PrintKeyCustom") settings.PrintKeyCustom = value;
                    else if (key == "HonorKeyProgram") settings.HonorKeyProgram = value;
                    else if (key == "NotificationKeyProgram") settings.NotificationKeyProgram = value;
                    else if (key == "PrintKeyProgram") settings.PrintKeyProgram = value;
                    else if (key == "BatteryMode") settings.BatteryMode = value;
                    else if (key == "HapticIntensity") settings.HapticIntensity = value;
                    else if (key == "KeyboardBacklight") settings.KeyboardBacklight = value;
                }
            }
            catch { }

            return settings;
        }

        internal void Save()
        {
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "# HONOR MagicBook Remapper portable settings",
                    "HonorKey=" + HonorKeyAction,
                    "NotificationKey=" + NotificationKeyAction,
                    "PrintKey=" + PrintKeyAction,
                    "LeftEdge=" + LeftEdgeAction,
                    "RightEdge=" + RightEdgeAction,
                    "HonorKeyCustom=" + HonorKeyCustom,
                    "NotificationKeyCustom=" + NotificationKeyCustom,
                    "PrintKeyCustom=" + PrintKeyCustom,
                    "HonorKeyProgram=" + HonorKeyProgram,
                    "NotificationKeyProgram=" + NotificationKeyProgram,
                    "PrintKeyProgram=" + PrintKeyProgram,
                    "BatteryMode=" + BatteryMode,
                    "HapticIntensity=" + HapticIntensity,
                    "KeyboardBacklight=" + KeyboardBacklight
                });
            }
            catch (Exception exception)
            {
                MessageBox.Show(exception.Message, "Could not save settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal sealed class Choice
    {
        internal readonly string Key;
        private readonly string label;

        internal Choice(string key, string displayLabel)
        {
            Key = key;
            label = displayLabel;
        }

        public override string ToString()
        {
            return label;
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly AppSettings settings;
        private readonly ComboBox honorKey;
        private readonly ComboBox notificationKey;
        private readonly ComboBox printKey;
        private readonly ComboBox leftEdge;
        private readonly ComboBox rightEdge;
        private readonly ComboBox batteryMode;
        private readonly ComboBox hapticIntensity;
        private readonly ComboBox keyboardBacklight;
        private readonly Label deviceControlStatus;
        private readonly Label diagnosticsStatus;
        private readonly Button applyBattery;
        private readonly Button applyHaptic;
        private readonly Button applyKeyboardBacklight;
        private readonly Button refreshDiagnostics;
        private readonly Button honorConfigure;
        private readonly Button notificationConfigure;
        private readonly Button printConfigure;
        private string honorCustom;
        private string notificationCustom;
        private string printCustom;
        private string honorProgram;
        private string notificationProgram;
        private string printProgram;

        internal SettingsForm(AppSettings currentSettings, Icon icon)
        {
            settings = currentSettings;
            honorCustom = settings.HonorKeyCustom;
            notificationCustom = settings.NotificationKeyCustom;
            printCustom = settings.PrintKeyCustom;
            honorProgram = settings.HonorKeyProgram;
            notificationProgram = settings.NotificationKeyProgram;
            printProgram = settings.PrintKeyProgram;
            Text = "HONOR Remapper Settings";
            Icon = icon;
            ClientSize = new Size(650, 594);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;

            Label heading = new Label();
            heading.Text = "Hardware keys";
            heading.Font = new Font(Font, FontStyle.Bold);
            heading.SetBounds(18, 14, 610, 24);
            Controls.Add(heading);

            Choice[] keyChoices = CreateKeyChoices();
            honorKey = AddChoiceRow("Fn+F10 / 0x28A", 45, keyChoices, settings.HonorKeyAction);
            notificationKey = AddChoiceRow("Fn+F11 / 0x28B", 80, keyChoices, settings.NotificationKeyAction);
            printKey = AddChoiceRow("Fn+F12 / 0x28E", 115, keyChoices, settings.PrintKeyAction);
            honorConfigure = AddConfigureButton(45, ConfigureHonor);
            notificationConfigure = AddConfigureButton(80, ConfigureNotification);
            printConfigure = AddConfigureButton(115, ConfigurePrint);
            honorKey.SelectedIndexChanged += delegate { UpdateConfigureButtons(); };
            notificationKey.SelectedIndexChanged += delegate { UpdateConfigureButtons(); };
            printKey.SelectedIndexChanged += delegate { UpdateConfigureButtons(); };
            UpdateConfigureButtons();

            Label touchHeading = new Label();
            touchHeading.Text = "Touchpad edge sliders (TOPS0102 COL05)";
            touchHeading.Font = new Font(Font, FontStyle.Bold);
            touchHeading.SetBounds(18, 160, 610, 24);
            Controls.Add(touchHeading);

            Choice[] sliderChoices = CreateSliderChoices();
            leftEdge = AddChoiceRow("Left edge", 192, sliderChoices, settings.LeftEdgeAction);
            rightEdge = AddChoiceRow("Right edge", 227, sliderChoices, settings.RightEdgeAction);

            Label deviceHeading = new Label();
            deviceHeading.Text = "Device controls (HONOR firmware and touchpad HID)";
            deviceHeading.Font = new Font(Font, FontStyle.Bold);
            deviceHeading.SetBounds(18, 267, 610, 24);
            Controls.Add(deviceHeading);

            batteryMode = AddChoiceRow("Battery charge limit", 299, CreateBatteryChoices(), settings.BatteryMode);
            applyBattery = AddApplyButton(299, ApplyBatteryMode);
            applyBattery.Text = "Apply";

            hapticIntensity = AddChoiceRow("Touchpad vibration", 334, CreateHapticChoices(), settings.HapticIntensity);
            applyHaptic = AddApplyButton(334, ApplyHapticIntensity);
            applyHaptic.Text = "Apply";

            keyboardBacklight = AddChoiceRow("Keyboard backlight", 369,
                CreateKeyboardBacklightChoices(), settings.KeyboardBacklight);
            applyKeyboardBacklight = AddApplyButton(369, ApplyKeyboardBacklight);
            applyKeyboardBacklight.Text = "Apply";

            batteryMode.SelectedIndexChanged += delegate { UpdateDeviceControlButtons(); };
            hapticIntensity.SelectedIndexChanged += delegate { UpdateDeviceControlButtons(); };
            keyboardBacklight.SelectedIndexChanged += delegate { UpdateDeviceControlButtons(); };
            UpdateDeviceControlButtons();

            deviceControlStatus = new Label();
            deviceControlStatus.Text = "Reading current hardware state requires administrator approval.";
            deviceControlStatus.AutoEllipsis = true;
            deviceControlStatus.SetBounds(18, 405, 610, 28);
            Controls.Add(deviceControlStatus);

            Label diagnosticsHeading = new Label();
            diagnosticsHeading.Text = "Hardware diagnostics (read only, refreshed on demand)";
            diagnosticsHeading.Font = new Font(Font, FontStyle.Bold);
            diagnosticsHeading.SetBounds(18, 438, 420, 24);
            Controls.Add(diagnosticsHeading);

            refreshDiagnostics = new Button();
            refreshDiagnostics.Text = "Refresh";
            refreshDiagnostics.SetBounds(515, 434, 113, 29);
            refreshDiagnostics.Click += delegate { BeginHardwareRefresh(); };
            Controls.Add(refreshDiagnostics);

            diagnosticsStatus = new Label();
            diagnosticsStatus.Text = "Battery, keyboard backlight, temperatures and fans: not read yet.";
            diagnosticsStatus.AutoEllipsis = true;
            diagnosticsStatus.SetBounds(18, 469, 610, 72);
            Controls.Add(diagnosticsStatus);

            Button save = new Button();
            save.Text = "Save";
            save.SetBounds(454, 552, 82, 30);
            save.Click += SaveClicked;
            Controls.Add(save);
            AcceptButton = save;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.SetBounds(546, 552, 82, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;

            Shown += delegate { BeginHardwareRefresh(); };
        }

        private ComboBox AddChoiceRow(string labelText, int y, Choice[] choices, string selectedKey)
        {
            Label label = new Label();
            label.Text = labelText;
            label.SetBounds(18, y + 4, 180, 24);
            Controls.Add(label);

            ComboBox combo = new ComboBox();
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.SetBounds(205, y, 300, 27);
            combo.Items.AddRange(choices);
            SelectChoice(combo, selectedKey);
            Controls.Add(combo);
            return combo;
        }

        private Button AddConfigureButton(int y, EventHandler handler)
        {
            Button button = new Button();
            button.Text = "Configure...";
            button.SetBounds(515, y - 1, 113, 29);
            button.Click += handler;
            Controls.Add(button);
            return button;
        }

        private Button AddApplyButton(int y, EventHandler handler)
        {
            Button button = new Button();
            button.SetBounds(515, y - 1, 113, 29);
            button.Click += handler;
            Controls.Add(button);
            return button;
        }

        private void ApplyBatteryMode(object sender, EventArgs eventArgs)
        {
            string mode = SelectedKey(batteryMode);
            if (mode == "Unknown")
            {
                SetDeviceControlStatus("Choose a battery mode first.", true);
                return;
            }

            try
            {
                SetDeviceControlStatus(BatteryChargeController.ApplyModeWithElevation(mode), false);
                settings.BatteryMode = mode;
                settings.Save();
            }
            catch (Exception exception)
            {
                SetDeviceControlStatus("Battery limit failed: " + exception.Message, true);
            }
        }

        private void ApplyHapticIntensity(object sender, EventArgs eventArgs)
        {
            string intensity = SelectedKey(hapticIntensity);
            if (intensity == "Unknown")
            {
                SetDeviceControlStatus("Choose a vibration level first.", true);
                return;
            }

            try
            {
                SetDeviceControlStatus(TouchpadControl.ApplyHapticIntensity(intensity), false);
                settings.HapticIntensity = intensity;
                settings.Save();
            }
            catch (Exception exception)
            {
                SetDeviceControlStatus("Touchpad vibration failed: " + exception.Message, true);
            }
        }

        private void ApplyKeyboardBacklight(object sender, EventArgs eventArgs)
        {
            string level = SelectedKey(keyboardBacklight);
            if (level == "Unchanged")
            {
                SetDeviceControlStatus("Choose a keyboard backlight level first.", true);
                return;
            }

            try
            {
                SetDeviceControlStatus(KeyboardBacklightController.ApplyLevelWithElevation(level), false);
                settings.KeyboardBacklight = level;
                settings.Save();
            }
            catch (Exception exception)
            {
                SetDeviceControlStatus("Keyboard backlight failed: " + exception.Message, true);
            }
        }

        private void UpdateDeviceControlButtons()
        {
            if (applyBattery != null) applyBattery.Enabled = SelectedKey(batteryMode) != "Unknown";
            if (applyHaptic != null) applyHaptic.Enabled = SelectedKey(hapticIntensity) != "Unknown";
            if (applyKeyboardBacklight != null)
                applyKeyboardBacklight.Enabled = SelectedKey(keyboardBacklight) != "Unchanged";
        }

        private void BeginHardwareRefresh()
        {
            if (refreshDiagnostics == null || !refreshDiagnostics.Enabled) return;
            refreshDiagnostics.Enabled = false;
            diagnosticsStatus.ForeColor = SystemColors.ControlText;
            diagnosticsStatus.Text = "Reading HONOR firmware sensors... Approve the Windows UAC prompt.";

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    HardwareSnapshot snapshot = HardwareDiagnostics.ReadWithElevation();
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        refreshDiagnostics.Enabled = true;
                        ShowHardwareSnapshot(snapshot);
                    });
                }
                catch (Exception exception)
                {
                    if (IsDisposed) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        refreshDiagnostics.Enabled = true;
                        diagnosticsStatus.ForeColor = Color.Firebrick;
                        diagnosticsStatus.Text = "Hardware read failed: " + exception.Message;
                    });
                }
            });
        }

        private void ShowHardwareSnapshot(HardwareSnapshot snapshot)
        {
            if (snapshot.BatteryMode != "Unknown") SelectChoice(batteryMode, snapshot.BatteryMode);
            diagnosticsStatus.ForeColor = snapshot.HasUsefulData ? SystemColors.ControlText : Color.Firebrick;
            diagnosticsStatus.Text = snapshot.ToDisplayText();
            UpdateDeviceControlButtons();
        }

        private void SetDeviceControlStatus(string message, bool error)
        {
            deviceControlStatus.ForeColor = error ? Color.Firebrick : SystemColors.ControlText;
            deviceControlStatus.Text = message;
        }

        private void UpdateConfigureButtons()
        {
            honorConfigure.Enabled = NeedsConfiguration(honorKey);
            notificationConfigure.Enabled = NeedsConfiguration(notificationKey);
            printConfigure.Enabled = NeedsConfiguration(printKey);
        }

        private static bool NeedsConfiguration(ComboBox combo)
        {
            string action = SelectedKey(combo);
            return action == "CustomHotkey" || action == "LaunchProgram";
        }

        private void ConfigureHonor(object sender, EventArgs eventArgs)
        {
            ConfigureBinding(honorKey, ref honorCustom, ref honorProgram);
        }

        private void ConfigureNotification(object sender, EventArgs eventArgs)
        {
            ConfigureBinding(notificationKey, ref notificationCustom, ref notificationProgram);
        }

        private void ConfigurePrint(object sender, EventArgs eventArgs)
        {
            ConfigureBinding(printKey, ref printCustom, ref printProgram);
        }

        private void ConfigureBinding(ComboBox combo, ref string customHotkey, ref string programPath)
        {
            string action = SelectedKey(combo);
            if (action == "CustomHotkey")
            {
                using (HotkeyDialog dialog = new HotkeyDialog(customHotkey, Icon))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK) customHotkey = dialog.Hotkey;
                }
            }
            else if (action == "LaunchProgram")
            {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Title = "Choose a program or shortcut";
                    dialog.Filter = "Programs and shortcuts|*.exe;*.com;*.bat;*.cmd;*.lnk|All files|*.*";
                    dialog.CheckFileExists = true;
                    if (File.Exists(programPath)) dialog.FileName = programPath;
                    if (dialog.ShowDialog(this) == DialogResult.OK) programPath = dialog.FileName;
                }
            }
        }

        private static void SelectChoice(ComboBox combo, string key)
        {
            for (int index = 0; index < combo.Items.Count; index++)
            {
                Choice choice = (Choice)combo.Items[index];
                if (choice.Key == key)
                {
                    combo.SelectedIndex = index;
                    return;
                }
            }
            combo.SelectedIndex = 0;
        }

        private static string SelectedKey(ComboBox combo)
        {
            Choice choice = combo.SelectedItem as Choice;
            return choice == null ? "Disabled" : choice.Key;
        }

        private void SaveClicked(object sender, EventArgs eventArgs)
        {
            settings.HonorKeyAction = SelectedKey(honorKey);
            settings.NotificationKeyAction = SelectedKey(notificationKey);
            settings.PrintKeyAction = SelectedKey(printKey);
            settings.LeftEdgeAction = SelectedKey(leftEdge);
            settings.RightEdgeAction = SelectedKey(rightEdge);
            settings.HonorKeyCustom = honorCustom;
            settings.NotificationKeyCustom = notificationCustom;
            settings.PrintKeyCustom = printCustom;
            settings.HonorKeyProgram = honorProgram;
            settings.NotificationKeyProgram = notificationProgram;
            settings.PrintKeyProgram = printProgram;
            if (SelectedKey(batteryMode) != "Unknown")
                settings.BatteryMode = SelectedKey(batteryMode);
            if (SelectedKey(hapticIntensity) != "Unknown")
                settings.HapticIntensity = SelectedKey(hapticIntensity);
            settings.KeyboardBacklight = SelectedKey(keyboardBacklight);
            settings.Save();
            DialogResult = DialogResult.OK;
            Close();
        }

        private static Choice[] CreateKeyChoices()
        {
            return new[]
            {
                new Choice("TaskManager", "Task Manager (Ctrl+Shift+Esc)"),
                new Choice("Clipboard", "Clipboard history (Win+V)"),
                new Choice("ScreenSnip", "Screen snip (Win+Shift+S)"),
                new Choice("CustomHotkey", "Custom key combination"),
                new Choice("LaunchProgram", "Launch a program"),
                new Choice("F10", "Standard F10"),
                new Choice("F11", "Standard F11"),
                new Choice("F12", "Standard F12"),
                new Choice("Disabled", "Disabled")
            };
        }

        private static Choice[] CreateSliderChoices()
        {
            return new[]
            {
                new Choice("Brightness", "Display brightness"),
                new Choice("Volume", "System volume"),
                new Choice("Scroll", "Vertical scroll"),
                new Choice("Zoom", "Zoom (Ctrl + / Ctrl -)"),
                new Choice("Page", "Page Up / Page Down"),
                new Choice("Disabled", "Disabled")
            };
        }

        private static Choice[] CreateBatteryChoices()
        {
            return new[]
            {
                new Choice("Unknown", "Reading current firmware setting..."),
                new Choice("Home", "Home: charge between 40% and 70%"),
                new Choice("Office", "Office: charge between 70% and 90%"),
                new Choice("Travel", "Travel: charge between 95% and 100%"),
                new Choice("Disabled", "Disabled: normal charging to 100%")
            };
        }

        private static Choice[] CreateHapticChoices()
        {
            return new[]
            {
                new Choice("Unknown", "Current level unavailable"),
                new Choice("Low", "Low vibration"),
                new Choice("Middle", "Medium vibration"),
                new Choice("High", "High vibration")
            };
        }

        private static Choice[] CreateKeyboardBacklightChoices()
        {
            return new[]
            {
                new Choice("Unchanged", "Not managed at application startup"),
                new Choice("Off", "Off"),
                new Choice("Low", "Low backlight"),
                new Choice("High", "High backlight")
            };
        }
    }

    internal sealed class HotkeyDialog : Form
    {
        private readonly CheckBox control;
        private readonly CheckBox alt;
        private readonly CheckBox shift;
        private readonly CheckBox windows;
        private readonly ComboBox key;

        internal string Hotkey { get; private set; }

        internal HotkeyDialog(string current, Icon icon)
        {
            Text = "Custom key combination";
            Icon = icon;
            ClientSize = new Size(390, 190);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;

            Label hint = new Label();
            hint.Text = "Choose modifiers and one main key:";
            hint.SetBounds(18, 16, 350, 24);
            Controls.Add(hint);

            control = AddModifier("Ctrl", 18);
            alt = AddModifier("Alt", 90);
            shift = AddModifier("Shift", 157);
            windows = AddModifier("Win", 235);

            key = new ComboBox();
            key.DropDownStyle = ComboBoxStyle.DropDownList;
            key.SetBounds(18, 92, 350, 27);
            key.Items.AddRange(CreateKeyNames().ToArray());
            Controls.Add(key);

            ParseCurrent(current);

            Button ok = new Button();
            ok.Text = "OK";
            ok.SetBounds(202, 140, 78, 30);
            ok.Click += SaveClicked;
            Controls.Add(ok);
            AcceptButton = ok;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.SetBounds(290, 140, 78, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
        }

        private CheckBox AddModifier(string text, int x)
        {
            CheckBox box = new CheckBox();
            box.Text = text;
            box.SetBounds(x, 52, 68, 25);
            Controls.Add(box);
            return box;
        }

        private void ParseCurrent(string current)
        {
            string selected = "K";
            foreach (string raw in (current ?? "").Split('+'))
            {
                string token = raw.Trim();
                if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) control.Checked = true;
                else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) alt.Checked = true;
                else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift.Checked = true;
                else if (token.Equals("Win", StringComparison.OrdinalIgnoreCase)) windows.Checked = true;
                else if (token.Length > 0) selected = token;
            }
            int index = key.Items.IndexOf(selected);
            key.SelectedIndex = index >= 0 ? index : 0;
        }

        private void SaveClicked(object sender, EventArgs eventArgs)
        {
            if (key.SelectedItem == null) return;
            List<string> parts = new List<string>();
            if (control.Checked) parts.Add("Ctrl");
            if (alt.Checked) parts.Add("Alt");
            if (shift.Checked) parts.Add("Shift");
            if (windows.Checked) parts.Add("Win");
            parts.Add(key.SelectedItem.ToString());
            Hotkey = string.Join("+", parts.ToArray());
            DialogResult = DialogResult.OK;
            Close();
        }

        private static List<string> CreateKeyNames()
        {
            List<string> names = new List<string>();
            for (char letter = 'A'; letter <= 'Z'; letter++) names.Add(letter.ToString());
            for (char digit = '0'; digit <= '9'; digit++) names.Add(digit.ToString());
            for (int number = 1; number <= 24; number++) names.Add("F" + number.ToString(CultureInfo.InvariantCulture));
            names.AddRange(new[]
            {
                "Enter", "Escape", "Tab", "Space", "Backspace", "Delete", "Insert",
                "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down",
                "VolumeUp", "VolumeDown", "VolumeMute", "MediaPlayPause", "MediaNext", "MediaPrevious"
            });
            return names;
        }
    }

    internal static class ActionExecutor
    {
        private const byte VkControl = 0x11;
        private const byte VkShift = 0x10;
        private const byte VkEscape = 0x1B;
        private const byte VkLWin = 0x5B;
        private const byte VkV = 0x56;
        private const byte VkS = 0x53;
        private const byte VkF10 = 0x79;
        private const byte VkF11 = 0x7A;
        private const byte VkF12 = 0x7B;
        private const byte VkVolumeDown = 0xAE;
        private const byte VkVolumeUp = 0xAF;
        private const byte VkPrior = 0x21;
        private const byte VkNext = 0x22;
        private const byte VkOemPlus = 0xBB;
        private const byte VkOemMinus = 0xBD;
        private const uint KeyEventKeyUp = 0x0002;
        private const uint MouseEventWheel = 0x0800;
        private static readonly object BrightnessLock = new object();
        private static byte cachedBrightness;
        private static byte[] cachedLevels;
        private static ManagementObject cachedBrightnessMethod;
        private static DateTime brightnessCacheTime = DateTime.MinValue;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

        internal static void ExecuteKeyAction(string action, string customHotkey, string programPath)
        {
            if (action == "TaskManager") SendChord(VkControl, VkShift, VkEscape);
            else if (action == "Clipboard") SendChord(VkLWin, VkV);
            else if (action == "ScreenSnip") SendChord(VkLWin, VkShift, VkS);
            else if (action == "CustomHotkey") SendCustomHotkey(customHotkey);
            else if (action == "LaunchProgram") LaunchProgram(programPath);
            else if (action == "F10") SendChord(VkF10);
            else if (action == "F11") SendChord(VkF11);
            else if (action == "F12") SendChord(VkF12);
        }

        internal static int ExecuteSliderAction(string action, bool up)
        {
            if (action == "Brightness") return AdjustBrightness(up);
            else if (action == "Volume") SendChord(up ? VkVolumeUp : VkVolumeDown);
            else if (action == "Scroll") mouse_event(MouseEventWheel, 0, 0, unchecked((uint)(up ? 120 : -120)), UIntPtr.Zero);
            else if (action == "Zoom") SendChord(VkControl, up ? VkOemPlus : VkOemMinus);
            else if (action == "Page") SendChord(up ? VkPrior : VkNext);
            return -1;
        }

        private static void LaunchProgram(string programPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(programPath) || !File.Exists(programPath)) return;
                ProcessStartInfo info = new ProcessStartInfo(programPath);
                info.UseShellExecute = true;
                string directory = Path.GetDirectoryName(programPath);
                if (!string.IsNullOrEmpty(directory)) info.WorkingDirectory = directory;
                Process.Start(info);
            }
            catch { }
        }

        private static void SendCustomHotkey(string hotkey)
        {
            List<byte> modifiers = new List<byte>();
            byte mainKey = 0;
            foreach (string raw in (hotkey ?? "").Split('+'))
            {
                string token = raw.Trim();
                if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) modifiers.Add(VkControl);
                else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers.Add(0x12);
                else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers.Add(VkShift);
                else if (token.Equals("Win", StringComparison.OrdinalIgnoreCase)) modifiers.Add(VkLWin);
                else TryGetVirtualKey(token, out mainKey);
            }
            if (mainKey == 0) return;
            modifiers.Add(mainKey);
            SendChord(modifiers.ToArray());
        }

        private static bool TryGetVirtualKey(string token, out byte key)
        {
            key = 0;
            if (string.IsNullOrEmpty(token)) return false;
            string upper = token.ToUpperInvariant();
            if (upper.Length == 1 && ((upper[0] >= 'A' && upper[0] <= 'Z') || (upper[0] >= '0' && upper[0] <= '9')))
            {
                key = (byte)upper[0];
                return true;
            }
            if (upper.StartsWith("F", StringComparison.Ordinal))
            {
                int functionNumber;
                if (int.TryParse(upper.Substring(1), out functionNumber) && functionNumber >= 1 && functionNumber <= 24)
                {
                    key = (byte)(0x70 + functionNumber - 1);
                    return true;
                }
            }

            Dictionary<string, byte> named = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
            {
                { "Enter", 0x0D }, { "Escape", 0x1B }, { "Tab", 0x09 }, { "Space", 0x20 },
                { "Backspace", 0x08 }, { "Delete", 0x2E }, { "Insert", 0x2D },
                { "Home", 0x24 }, { "End", 0x23 }, { "PageUp", 0x21 }, { "PageDown", 0x22 },
                { "Left", 0x25 }, { "Up", 0x26 }, { "Right", 0x27 }, { "Down", 0x28 },
                { "VolumeMute", 0xAD }, { "VolumeDown", 0xAE }, { "VolumeUp", 0xAF },
                { "MediaNext", 0xB0 }, { "MediaPrevious", 0xB1 }, { "MediaPlayPause", 0xB3 }
            };
            return named.TryGetValue(token, out key);
        }

        private static void SendChord(params byte[] keys)
        {
            foreach (byte key in keys)
            {
                keybd_event(key, (byte)MapVirtualKey(key, 0), 0, UIntPtr.Zero);
            }
            for (int index = keys.Length - 1; index >= 0; index--)
            {
                byte key = keys[index];
                keybd_event(key, (byte)MapVirtualKey(key, 0), KeyEventKeyUp, UIntPtr.Zero);
            }
        }

        private static int AdjustBrightness(bool up)
        {
            lock (BrightnessLock)
            {
                try
                {
                    if (cachedLevels == null || cachedBrightnessMethod == null ||
                        (DateTime.UtcNow - brightnessCacheTime).TotalSeconds > 5)
                    {
                        RefreshBrightnessCache();
                    }
                    if (cachedLevels == null || cachedBrightnessMethod == null) return -1;

                    int desired = Math.Max(0, Math.Min(100, cachedBrightness + (up ? 10 : -10)));
                    byte target = cachedBrightness;
                    if (up)
                    {
                        target = cachedLevels[cachedLevels.Length - 1];
                        foreach (byte level in cachedLevels)
                        {
                            if (level >= desired) { target = level; break; }
                        }
                    }
                    else
                    {
                        target = cachedLevels[0];
                        for (int index = cachedLevels.Length - 1; index >= 0; index--)
                        {
                            if (cachedLevels[index] <= desired) { target = cachedLevels[index]; break; }
                        }
                    }

                    using (ManagementBaseObject input = cachedBrightnessMethod.GetMethodParameters("WmiSetBrightness"))
                    {
                        input["Timeout"] = (uint)0;
                        input["Brightness"] = target;
                        cachedBrightnessMethod.InvokeMethod("WmiSetBrightness", input, null);
                    }
                    cachedBrightness = target;
                    return target;
                }
                catch { return -1; }
            }
        }

        private static void RefreshBrightnessCache()
        {
            cachedLevels = null;
            if (cachedBrightnessMethod != null)
            {
                cachedBrightnessMethod.Dispose();
            }
            cachedBrightnessMethod = null;
            using (ManagementObjectSearcher reader = new ManagementObjectSearcher(
                "root\\wmi", "SELECT CurrentBrightness, Level FROM WmiMonitorBrightness WHERE Active=TRUE"))
            {
                foreach (ManagementObject item in reader.Get())
                {
                    cachedBrightness = Convert.ToByte(item["CurrentBrightness"], CultureInfo.InvariantCulture);
                    cachedLevels = (byte[])item["Level"];
                    Array.Sort(cachedLevels);
                    break;
                }
            }
            using (ManagementObjectSearcher writer = new ManagementObjectSearcher(
                "root\\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
            {
                foreach (ManagementObject method in writer.Get())
                {
                    cachedBrightnessMethod = method;
                    break;
                }
            }
            brightnessCacheTime = DateTime.UtcNow;
        }

        internal static void Shutdown()
        {
            lock (BrightnessLock)
            {
                cachedLevels = null;
                if (cachedBrightnessMethod != null)
                {
                    cachedBrightnessMethod.Dispose();
                    cachedBrightnessMethod = null;
                }
            }
        }
    }

    internal sealed class OemWmiCommandException : InvalidOperationException
    {
        internal readonly int ErrorCode;

        internal OemWmiCommandException(int errorCode)
            : base("HONOR firmware rejected the command (code " +
                errorCode.ToString(CultureInfo.InvariantCulture) + ").")
        {
            ErrorCode = errorCode;
        }
    }

    internal static class OemEventProbe
    {
        internal static void Watch(string path)
        {
            if (!IsAllowedOutputPath(path)) throw new InvalidOperationException("Invalid event output path.");
            List<string> events = new List<string>();
            object gate = new object();
            ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();
            using (ManagementEventWatcher watcher = new ManagementEventWatcher(
                scope, new WqlEventQuery("SELECT * FROM OemWMIEvent")))
            {
                watcher.EventArrived += delegate(object sender, EventArrivedEventArgs eventArgs)
                {
                    object value = eventArgs.NewEvent.Properties["Force"].Value;
                    if (value == null) return;
                    uint force = Convert.ToUInt32(value, CultureInfo.InvariantCulture) & 0xFFFF;
                    lock (gate)
                    {
                        events.Add(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                            " 0x" + force.ToString("X", CultureInfo.InvariantCulture));
                    }
                };
                watcher.Start();
                Thread.Sleep(30000);
                watcher.Stop();
            }
            lock (gate) File.WriteAllLines(path, events.ToArray());
        }

        private static bool IsAllowedOutputPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(full);
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            string name = Path.GetFileName(full);
            return string.Equals(directory, temp, StringComparison.OrdinalIgnoreCase) &&
                name.StartsWith("HonorMagicBookRemapper-", StringComparison.Ordinal) &&
                name.EndsWith(".events", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class OemWmiController
    {
        private const string TargetInstance = @"ACPI\PNP0C14\HWMI_0";

        internal static byte[] Call(ulong command)
        {
            VerifySupportedModel();
            byte[] input = new byte[64];
            byte[] commandBytes = BitConverter.GetBytes(command);
            Array.Copy(commandBytes, input, commandBytes.Length);

            ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();
            bool found = false;
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                scope, new ObjectQuery("SELECT * FROM OemWMIMethod")))
            using (ManagementObjectCollection objects = searcher.Get())
            {
                foreach (ManagementObject target in objects)
                {
                    using (target)
                    {
                        string instanceName = Convert.ToString(target["InstanceName"], CultureInfo.InvariantCulture);
                        if (!string.Equals(instanceName, TargetInstance, StringComparison.OrdinalIgnoreCase)) continue;
                        found = true;
                        using (ManagementBaseObject parameters = target.GetMethodParameters("OemWMIfun"))
                        {
                            parameters["u8Input"] = input;
                            using (ManagementBaseObject result = target.InvokeMethod("OemWMIfun", parameters, null))
                            {
                                byte[] output = result == null ? null : result["u8Output"] as byte[];
                                if (output == null || output.Length == 0)
                                    throw new InvalidOperationException("HONOR firmware returned no response.");
                                if (output[0] != 0) throw new OemWmiCommandException(output[0]);
                                return output;
                            }
                        }
                    }
                }
            }
            if (!found) throw new InvalidOperationException("HONOR OemWMIMethod instance was not found.");
            throw new InvalidOperationException("HONOR firmware command did not complete.");
        }

        private static void VerifySupportedModel()
        {
            ManagementScope scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT Manufacturer, Model, SystemSKUNumber FROM Win32_ComputerSystem")))
            using (ManagementObjectCollection objects = searcher.Get())
            {
                foreach (ManagementObject item in objects)
                {
                    using (item)
                    {
                        string manufacturer = Convert.ToString(item["Manufacturer"], CultureInfo.InvariantCulture);
                        string model = Convert.ToString(item["Model"], CultureInfo.InvariantCulture);
                        string sku = Convert.ToString(item["SystemSKUNumber"], CultureInfo.InvariantCulture);
                        if (string.Equals(manufacturer, "HONOR", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(model, "MRB-XXX", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(sku, "C233", StringComparison.OrdinalIgnoreCase)) return;
                        throw new InvalidOperationException("Unsupported computer: expected HONOR MRB-XXX / C233.");
                    }
                }
            }
            throw new InvalidOperationException("Could not identify this computer model.");
        }

        internal static bool IsAccessDenied(Exception exception)
        {
            for (Exception current = exception; current != null; current = current.InnerException)
            {
                ManagementException management = current as ManagementException;
                if (management != null && management.ErrorCode == ManagementStatus.AccessDenied) return true;
                if (current is UnauthorizedAccessException) return true;
                COMException com = current as COMException;
                if (com != null && com.ErrorCode == unchecked((int)0x80041003)) return true;
            }
            return false;
        }
    }

    internal sealed class HardwareSnapshot
    {
        internal string BatteryMode = "Unknown";
        internal int? ChargeStart;
        internal int? ChargeEnd;
        internal string KeyboardBacklight = "Unknown";
        internal int? CpuTemperature;
        internal int? BatteryTemperature;
        internal int? Fan1Rpm;
        internal int? Fan2Rpm;
        internal string Errors = "";

        internal bool HasUsefulData
        {
            get
            {
                return ChargeStart.HasValue || CpuTemperature.HasValue || BatteryTemperature.HasValue ||
                    Fan1Rpm.HasValue || Fan2Rpm.HasValue || KeyboardBacklight != "Unknown";
            }
        }

        internal string ToDisplayText()
        {
            string battery = ChargeStart.HasValue && ChargeEnd.HasValue
                ? ChargeStart.Value.ToString(CultureInfo.InvariantCulture) + "-" +
                    ChargeEnd.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : "unavailable";
            string temperatures = "CPU " + FormatTemperature(CpuTemperature) +
                "; battery " + FormatTemperature(BatteryTemperature);
            string fans = "fan 1 " + FormatRpm(Fan1Rpm) + "; fan 2 " + FormatRpm(Fan2Rpm);
            string text = "Battery: " + battery + "; keyboard: " + KeyboardBacklight + Environment.NewLine +
                "Temperatures: " + temperatures + Environment.NewLine + "Fans: " + fans + Environment.NewLine +
                "Performance mode: supported by the C233 OEM package; control requires its EC driver.";
            if (!string.IsNullOrEmpty(Errors)) text += "  (Some reads were unavailable.)";
            return text;
        }

        private static string FormatTemperature(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) + " °C" : "?";
        }

        private static string FormatRpm(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) + " RPM" : "?";
        }

        internal void Save(string path)
        {
            File.WriteAllLines(path, new[]
            {
                "BatteryMode=" + BatteryMode,
                "ChargeStart=" + NullableText(ChargeStart),
                "ChargeEnd=" + NullableText(ChargeEnd),
                "KeyboardBacklight=" + KeyboardBacklight,
                "CpuTemperature=" + NullableText(CpuTemperature),
                "BatteryTemperature=" + NullableText(BatteryTemperature),
                "Fan1Rpm=" + NullableText(Fan1Rpm),
                "Fan2Rpm=" + NullableText(Fan2Rpm),
                "Errors=" + (Errors ?? "").Replace('\r', ' ').Replace('\n', ' ')
            });
        }

        internal static HardwareSnapshot Load(string path)
        {
            HardwareSnapshot snapshot = new HardwareSnapshot();
            foreach (string line in File.ReadAllLines(path))
            {
                int separator = line.IndexOf('=');
                if (separator < 0) continue;
                string key = line.Substring(0, separator);
                string value = line.Substring(separator + 1);
                int parsed;
                if (key == "BatteryMode") snapshot.BatteryMode = value;
                else if (key == "ChargeStart" && int.TryParse(value, out parsed)) snapshot.ChargeStart = parsed;
                else if (key == "ChargeEnd" && int.TryParse(value, out parsed)) snapshot.ChargeEnd = parsed;
                else if (key == "KeyboardBacklight") snapshot.KeyboardBacklight = value;
                else if (key == "CpuTemperature" && int.TryParse(value, out parsed)) snapshot.CpuTemperature = parsed;
                else if (key == "BatteryTemperature" && int.TryParse(value, out parsed)) snapshot.BatteryTemperature = parsed;
                else if (key == "Fan1Rpm" && int.TryParse(value, out parsed)) snapshot.Fan1Rpm = parsed;
                else if (key == "Fan2Rpm" && int.TryParse(value, out parsed)) snapshot.Fan2Rpm = parsed;
                else if (key == "Errors") snapshot.Errors = value;
            }
            return snapshot;
        }

        private static string NullableText(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";
        }
    }

    internal static class HardwareDiagnostics
    {
        internal static HardwareSnapshot ReadWithElevation()
        {
            try
            {
                return Read();
            }
            catch (Exception exception)
            {
                if (!OemWmiController.IsAccessDenied(exception)) throw;
            }

            string path = Path.Combine(Path.GetTempPath(), "HonorMagicBookRemapper-" +
                Guid.NewGuid().ToString("N") + ".diag");
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = Application.ExecutablePath;
                startInfo.Arguments = "--read-hardware \"" + path + "\"";
                startInfo.UseShellExecute = true;
                startInfo.Verb = "runas";
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null) throw new InvalidOperationException("Could not start elevated diagnostics.");
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException("Elevated diagnostics failed (exit code " +
                            process.ExitCode.ToString(CultureInfo.InvariantCulture) + ").");
                }
                if (!File.Exists(path)) throw new InvalidOperationException("Diagnostics returned no result file.");
                return HardwareSnapshot.Load(path);
            }
            catch (Win32Exception exception)
            {
                if (exception.NativeErrorCode == 1223)
                    throw new InvalidOperationException("Administrator approval was cancelled.");
                throw;
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        internal static void WriteElevatedSnapshot(string path)
        {
            if (!IsAllowedOutputPath(path))
                throw new InvalidOperationException("Invalid diagnostics output path.");
            Read().Save(path);
        }

        private static bool IsAllowedOutputPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(full);
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            string name = Path.GetFileName(full);
            if (!string.Equals(directory, temp, StringComparison.OrdinalIgnoreCase) ||
                !name.StartsWith("HonorMagicBookRemapper-", StringComparison.Ordinal) ||
                !name.EndsWith(".diag", StringComparison.OrdinalIgnoreCase)) return false;
            string token = name.Substring("HonorMagicBookRemapper-".Length,
                name.Length - "HonorMagicBookRemapper-".Length - ".diag".Length);
            Guid parsed;
            return Guid.TryParseExact(token, "N", out parsed);
        }

        private static HardwareSnapshot Read()
        {
            HardwareSnapshot snapshot = new HardwareSnapshot();
            List<string> errors = new List<string>();
            TryReadBattery(snapshot, errors);
            TryReadKeyboard(snapshot, errors);
            TryReadFan(snapshot, errors, 0);
            TryReadFan(snapshot, errors, 1);
            TryReadTemperature(snapshot, errors, 0x00);
            TryReadTemperature(snapshot, errors, 0x0E);
            snapshot.Errors = string.Join("; ", errors.ToArray());
            return snapshot;
        }

        private static void TryReadBattery(HardwareSnapshot snapshot, List<string> errors)
        {
            try
            {
                byte[] output = OemWmiController.Call(0x00001103UL);
                if (output.Length < 3) throw new InvalidOperationException("short response");
                snapshot.ChargeStart = output[1];
                snapshot.ChargeEnd = output[2];
                if (output[1] == 40 && output[2] == 70) snapshot.BatteryMode = "Home";
                else if (output[1] == 70 && output[2] == 90) snapshot.BatteryMode = "Office";
                else if (output[1] == 95 && output[2] == 100) snapshot.BatteryMode = "Travel";
                else if (output[1] == 0 && output[2] == 100) snapshot.BatteryMode = "Disabled";
            }
            catch (Exception exception)
            {
                if (OemWmiController.IsAccessDenied(exception)) throw;
                errors.Add("battery: " + exception.Message);
            }
        }

        private static void TryReadKeyboard(HardwareSnapshot snapshot, List<string> errors)
        {
            try
            {
                byte[] output = OemWmiController.Call(0x00001306UL);
                if (output.Length < 2) throw new InvalidOperationException("short response");
                if (output[1] == 0x02) snapshot.KeyboardBacklight = "Off";
                else if (output[1] == 0x03) snapshot.KeyboardBacklight = "Low";
                else if (output[1] == 0x04) snapshot.KeyboardBacklight = "High";
                else snapshot.KeyboardBacklight = "Mode 0x" + output[1].ToString("X2", CultureInfo.InvariantCulture);
            }
            catch (Exception exception)
            {
                if (OemWmiController.IsAccessDenied(exception)) throw;
                errors.Add("keyboard: " + exception.Message);
            }
        }

        private static void TryReadFan(HardwareSnapshot snapshot, List<string> errors, byte index)
        {
            try
            {
                byte[] output = OemWmiController.Call(0x00000802UL | ((ulong)index << 16));
                if (output.Length < 3) throw new InvalidOperationException("short response");
                int rpm = output[1] | (output[2] << 8);
                if (index == 0) snapshot.Fan1Rpm = rpm;
                else snapshot.Fan2Rpm = rpm;
            }
            catch (Exception exception)
            {
                if (OemWmiController.IsAccessDenied(exception)) throw;
                errors.Add("fan " + (index + 1) + ": " + exception.Message);
            }
        }

        private static void TryReadTemperature(HardwareSnapshot snapshot, List<string> errors, byte zone)
        {
            try
            {
                byte[] output = OemWmiController.Call(0x00000202UL | ((ulong)zone << 16));
                if (output.Length < 3) throw new InvalidOperationException("short response");
                if (zone == 0) snapshot.CpuTemperature = output[2];
                else snapshot.BatteryTemperature = output[2];
            }
            catch (Exception exception)
            {
                if (OemWmiController.IsAccessDenied(exception)) throw;
                errors.Add("temperature 0x" + zone.ToString("X2", CultureInfo.InvariantCulture) +
                    ": " + exception.Message);
            }
        }
    }

    internal static class KeyboardBacklightController
    {
        internal static string ApplyLevelWithElevation(string level)
        {
            try
            {
                ApplyLevel(level);
                return DescribeLevel(level);
            }
            catch (Exception exception)
            {
                if (!OemWmiController.IsAccessDenied(exception)) throw;
            }

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = Application.ExecutablePath;
            startInfo.Arguments = "--apply-keyboard-backlight " + level;
            startInfo.UseShellExecute = true;
            startInfo.Verb = "runas";
            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null) throw new InvalidOperationException("Could not start the elevated keyboard command.");
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException("Elevated keyboard command failed (exit code " +
                            process.ExitCode.ToString(CultureInfo.InvariantCulture) + ").");
                }
            }
            catch (Win32Exception exception)
            {
                if (exception.NativeErrorCode == 1223)
                    throw new InvalidOperationException("Administrator approval was cancelled.");
                throw;
            }
            return DescribeLevel(level);
        }

        internal static void ApplyLevel(string level)
        {
            byte mode;
            int brightness;
            if (level == "Off") { mode = 0x02; brightness = 0; }
            else if (level == "Low") { mode = 0x03; brightness = 50; }
            else if (level == "High") { mode = 0x04; brightness = 100; }
            else throw new ArgumentException("Unknown keyboard backlight level.", "level");

            try
            {
                OemWmiController.Call(0x00001406UL | ((ulong)mode << 16));
            }
            catch (OemWmiCommandException exception)
            {
                if (exception.ErrorCode != 1) throw;
                OemWmiController.Call(0x00001406UL | (0x10UL << 16));
                Thread.Sleep(10);
                OemWmiController.Call(0x00001506UL | ((ulong)brightness << 16));
            }

            byte[] state = OemWmiController.Call(0x00001306UL);
            if (state.Length < 2) throw new InvalidOperationException("Keyboard state verification returned a short response.");
            if (state[1] != mode && state[1] != 0x10)
                throw new InvalidOperationException("Keyboard state verification failed (firmware mode 0x" +
                    state[1].ToString("X2", CultureInfo.InvariantCulture) + ").");
        }

        private static string DescribeLevel(string level)
        {
            return "Keyboard backlight set to " + level.ToLowerInvariant() +
                "; this saved level will be restored when the application starts.";
        }
    }

    internal static class BatteryChargeController
    {
        internal static string ApplyModeWithElevation(string mode)
        {
            try
            {
                return ApplyMode(mode);
            }
            catch (Exception exception)
            {
                if (!IsAccessDenied(exception)) throw;
            }

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = Application.ExecutablePath;
            startInfo.Arguments = "--apply-battery " + mode;
            startInfo.UseShellExecute = true;
            startInfo.Verb = "runas";
            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null) throw new InvalidOperationException("Could not start the elevated battery command.");
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException("Elevated battery command failed (exit code " +
                            process.ExitCode.ToString(CultureInfo.InvariantCulture) + ").");
                }
            }
            catch (Win32Exception exception)
            {
                if (exception.NativeErrorCode == 1223)
                    throw new InvalidOperationException("Administrator approval was cancelled.");
                throw;
            }
            return DescribeMode(mode);
        }

        internal static string ApplyMode(string mode)
        {
            byte start;
            byte end;
            if (mode == "Home") { start = 40; end = 70; }
            else if (mode == "Office") { start = 70; end = 90; }
            else if (mode == "Travel") { start = 95; end = 100; }
            else if (mode == "Disabled") { start = 0; end = 100; }
            else throw new ArgumentException("Unknown battery mode.", "mode");

            ulong command = 0x00001003UL | ((ulong)start << 16) | ((ulong)end << 24);
            OemWmiController.Call(command);
            byte[] state = OemWmiController.Call(0x00001103UL);
            if (state.Length < 3 || state[1] != start || state[2] != end)
                throw new InvalidOperationException("Battery threshold verification failed.");
            return DescribeMode(mode);
        }

        private static string DescribeMode(string mode)
        {
            if (mode == "Home") return "Home mode applied (40-70%).";
            if (mode == "Office") return "Office mode applied (70-90%).";
            if (mode == "Travel") return "Travel mode applied (95-100%).";
            if (mode == "Disabled") return "Battery charge limit disabled (0-100%).";
            throw new ArgumentException("Unknown battery mode.", "mode");
        }

        private static bool IsAccessDenied(Exception exception) { return OemWmiController.IsAccessDenied(exception); }
    }

    internal static class TouchpadControl
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint FileShareRead = 0x00000001;
        private const uint FileShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct HidpCaps
        {
            internal ushort Usage;
            internal ushort UsagePage;
            internal ushort InputReportByteLength;
            internal ushort OutputReportByteLength;
            internal ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            internal ushort[] Reserved;
            internal ushort NumberLinkCollectionNodes;
            internal ushort NumberInputButtonCaps;
            internal ushort NumberInputValueCaps;
            internal ushort NumberInputDataIndices;
            internal ushort NumberOutputButtonCaps;
            internal ushort NumberOutputValueCaps;
            internal ushort NumberOutputDataIndices;
            internal ushort NumberFeatureButtonCaps;
            internal ushort NumberFeatureValueCaps;
            internal ushort NumberFeatureDataIndices;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
            uint creationDisposition, uint flags, IntPtr templateFile);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetPreparsedData(IntPtr device, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, ref HidpCaps capabilities);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr file, byte[] buffer, uint bytesToWrite, out uint bytesWritten, IntPtr overlapped);

        internal static string ApplyHapticIntensity(string intensity)
        {
            byte level;
            if (intensity == "Low") level = 0;
            else if (intensity == "Middle") level = 1;
            else if (intensity == "High") level = 2;
            else throw new ArgumentException("Unknown vibration level.", "intensity");

            string path = TouchpadReader.FindTouchpadPath();
            if (path == null) throw new InvalidOperationException("TOPS0102 COL05 was not found.");
            IntPtr handle = CreateFile(path, GenericWrite,
                FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle == InvalidHandleValue)
                throw new InvalidOperationException("Could not open touchpad HID (Win32 " +
                    Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture) + ").");

            try
            {
                int reportLength = GetOutputReportLength(handle);
                if (reportLength < 3 || reportLength > 4096)
                    throw new InvalidOperationException("Unexpected HID output report length: " + reportLength + ".");

                byte[] report = new byte[reportLength];
                report[0] = 0x0E;
                report[1] = 0x02;
                report[2] = level;
                uint bytesWritten;
                if (!WriteFile(handle, report, (uint)report.Length, out bytesWritten, IntPtr.Zero))
                    throw new InvalidOperationException("Touchpad HID write failed (Win32 " +
                        Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture) + ").");
                if (bytesWritten != report.Length)
                    throw new InvalidOperationException("Incomplete touchpad HID write: " + bytesWritten +
                        " of " + report.Length + " bytes.");
            }
            finally
            {
                CloseHandle(handle);
            }

            return "Touchpad vibration set to " + intensity.ToLowerInvariant() + ".";
        }

        private static int GetOutputReportLength(IntPtr handle)
        {
            IntPtr preparsedData;
            if (!HidD_GetPreparsedData(handle, out preparsedData))
                throw new InvalidOperationException("Could not read the HID descriptor.");
            try
            {
                HidpCaps capabilities = new HidpCaps();
                capabilities.Reserved = new ushort[17];
                int status = HidP_GetCaps(preparsedData, ref capabilities);
                if (status < 0) throw new InvalidOperationException("HidP_GetCaps failed.");
                return capabilities.OutputReportByteLength;
            }
            finally
            {
                HidD_FreePreparsedData(preparsedData);
            }
        }
    }

    internal sealed class TouchpadReader
    {
        private const uint DigcfPresent = 0x00000002;
        private const uint DigcfDeviceInterface = 0x00000010;
        private const uint GenericRead = 0x80000000;
        private const uint FileShareRead = 0x00000001;
        private const uint FileShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        private volatile bool stopping;
        private Thread thread;

        internal event Action<byte[]> Report;
        internal event Action<string> StateChanged;

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInterfaceData
        {
            internal int Size;
            internal Guid InterfaceClassGuid;
            internal int Flags;
            internal UIntPtr Reserved;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(
            ref Guid classGuid, IntPtr enumerator, IntPtr parentWindow, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid,
            uint memberIndex, ref DeviceInterfaceData interfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr deviceInfoSet, ref DeviceInterfaceData interfaceData,
            IntPtr detailData, uint detailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
            uint creationDisposition, uint flags, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            IntPtr file, byte[] buffer, uint bytesToRead, out uint bytesRead, IntPtr overlapped);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        internal void Start()
        {
            thread = new Thread(ReaderLoop);
            thread.IsBackground = true;
            thread.Name = "TOPS0102 COL05 reader";
            thread.Start();
        }

        internal void Stop()
        {
            stopping = true;
        }

        private void ReaderLoop()
        {
            while (!stopping)
            {
                string path = FindTouchpadPath();
                if (path == null)
                {
                    RaiseState("Touchpad COL05 not found; retrying");
                    SleepWithStop(3000);
                    continue;
                }

                IntPtr handle = CreateFile(path, GenericRead, FileShareRead | FileShareWrite,
                    IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (handle == InvalidHandleValue)
                {
                    RaiseState("Touchpad COL05 open failed; retrying");
                    SleepWithStop(3000);
                    continue;
                }

                RaiseState("Touchpad COL05 connected");
                try
                {
                    while (!stopping)
                    {
                        byte[] buffer = new byte[9];
                        uint bytesRead;
                        if (!ReadFile(handle, buffer, (uint)buffer.Length, out bytesRead, IntPtr.Zero))
                        {
                            break;
                        }
                        if (bytesRead == 0) continue;
                        if (bytesRead != buffer.Length) Array.Resize(ref buffer, (int)bytesRead);
                        Action<byte[]> handler = Report;
                        if (handler != null) handler(buffer);
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }

        private void SleepWithStop(int milliseconds)
        {
            int elapsed = 0;
            while (!stopping && elapsed < milliseconds)
            {
                Thread.Sleep(100);
                elapsed += 100;
            }
        }

        private void RaiseState(string state)
        {
            Action<string> handler = StateChanged;
            if (handler != null) handler(state);
        }

        internal static string FindTouchpadPath()
        {
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr infoSet = SetupDiGetClassDevs(
                ref hidGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
            if (infoSet == InvalidHandleValue) return null;

            try
            {
                for (uint index = 0; ; index++)
                {
                    DeviceInterfaceData interfaceData = new DeviceInterfaceData();
                    interfaceData.Size = Marshal.SizeOf(typeof(DeviceInterfaceData));
                    if (!SetupDiEnumDeviceInterfaces(
                        infoSet, IntPtr.Zero, ref hidGuid, index, ref interfaceData))
                    {
                        break;
                    }

                    uint requiredSize;
                    SetupDiGetDeviceInterfaceDetail(
                        infoSet, ref interfaceData, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize == 0) continue;

                    IntPtr detail = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(
                            infoSet, ref interfaceData, detail, requiredSize, out requiredSize, IntPtr.Zero))
                        {
                            continue;
                        }

                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (path != null && path.IndexOf("tops0102&col05", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return path;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(infoSet);
            }
            return null;
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private const uint HonorYoyo = 0x28A;
        private const uint NotificationCenter = 0x28B;
        private const uint PrintScreen = 0x28E;

        private readonly NotifyIcon trayIcon;
        private readonly ToolStripMenuItem enabledItem;
        private readonly ToolStripMenuItem statusItem;
        private readonly SynchronizationContext uiContext;
        private readonly AppSettings settings;
        private readonly TouchpadReader touchpad;
        private readonly Icon customIcon;
        private readonly string logPath;
        private readonly object logLock = new object();
        private ManagementEventWatcher watcher;
        private volatile bool enabled = true;
        private bool disposed;
        private int lastLeftActionTick;
        private int lastRightActionTick;
        private byte lastLoggedGesture;
        private byte lastLoggedDirection;

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr iconHandle);

        internal TrayContext()
        {
            uiContext = SynchronizationContext.Current;
            settings = AppSettings.Load();
            logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HonorMagicBookRemapper.log");
            RotateLog();
            Log("Application start");

            customIcon = CreateIcon();
            enabledItem = new ToolStripMenuItem("Enabled");
            enabledItem.Checked = true;
            enabledItem.CheckOnClick = true;
            enabledItem.Click += delegate
            {
                enabled = enabledItem.Checked;
                UpdateStatus(enabled ? "Listening" : "Paused");
            };

            statusItem = new ToolStripMenuItem("Starting...");
            statusItem.Enabled = false;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(enabledItem);
            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings...");
            settingsItem.Click += delegate { ShowSettings(); };
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(CreateReadOnlyItem("Fn+F10 -> " + settings.HonorKeyAction));
            menu.Items.Add(CreateReadOnlyItem("Fn+F11 -> " + settings.NotificationKeyAction));
            menu.Items.Add(CreateReadOnlyItem("Fn+F12 -> " + settings.PrintKeyAction));
            menu.Items.Add(CreateReadOnlyItem("Left edge -> " + settings.LeftEdgeAction));
            menu.Items.Add(CreateReadOnlyItem("Right edge -> " + settings.RightEdgeAction));
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitThread(); };
            menu.Items.Add(exitItem);

            trayIcon = new NotifyIcon();
            trayIcon.Icon = customIcon;
            trayIcon.Text = "HONOR Remapper: starting";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = true;

            StartWmiWatcher();
            touchpad = new TouchpadReader();
            touchpad.StateChanged += OnTouchpadState;
            touchpad.Report += OnTouchpadReport;
            touchpad.Start();
            RestoreKeyboardBacklightAtStartup();
        }

        private void RestoreKeyboardBacklightAtStartup()
        {
            if (settings.KeyboardBacklight == "Unchanged") return;
            string level = settings.KeyboardBacklight;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string result = KeyboardBacklightController.ApplyLevelWithElevation(level);
                    Log("Startup restore: " + result);
                    PostStatus("Keyboard backlight restored: " + level);
                }
                catch (Exception exception)
                {
                    Log("Keyboard backlight startup restore failed: " + exception.Message);
                    PostStatus("Keyboard restore failed");
                }
            });
        }

        private static ToolStripMenuItem CreateReadOnlyItem(string text)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Enabled = false;
            return item;
        }

        private void ShowSettings()
        {
            using (SettingsForm form = new SettingsForm(settings, customIcon))
            {
                if (form.ShowDialog() == DialogResult.OK)
                {
                    Log("Settings saved: keys=" + settings.HonorKeyAction + "," +
                        settings.NotificationKeyAction + "," + settings.PrintKeyAction +
                        " edges=" + settings.LeftEdgeAction + "," + settings.RightEdgeAction);
                    trayIcon.ShowBalloonTip(1800, "HONOR Remapper", "Settings saved.", ToolTipIcon.Info);
                }
            }
        }

        private void StartWmiWatcher()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                watcher = new ManagementEventWatcher(scope, new WqlEventQuery("SELECT * FROM OemWMIEvent"));
                watcher.EventArrived += OnHardwareEvent;
                watcher.Start();
                UpdateStatus("WMI listening; touchpad connecting");
                Log("OemWMIEvent listener connected");
            }
            catch (Exception exception)
            {
                UpdateStatus("WMI error");
                Log("WMI error: " + exception.Message);
                trayIcon.ShowBalloonTip(5000, "HONOR Remapper WMI error", exception.Message, ToolTipIcon.Error);
            }
        }

        private void OnHardwareEvent(object sender, EventArrivedEventArgs eventArgs)
        {
            uint force;
            try
            {
                force = Convert.ToUInt32(eventArgs.NewEvent.Properties["Force"].Value, CultureInfo.InvariantCulture);
            }
            catch { return; }

            string action = null;
            string customHotkey = null;
            string programPath = null;
            string label = null;
            if (force == HonorYoyo)
            {
                action = settings.HonorKeyAction;
                customHotkey = settings.HonorKeyCustom;
                programPath = settings.HonorKeyProgram;
                label = "0x28A";
            }
            else if (force == NotificationCenter)
            {
                action = settings.NotificationKeyAction;
                customHotkey = settings.NotificationKeyCustom;
                programPath = settings.NotificationKeyProgram;
                label = "0x28B";
            }
            else if (force == PrintScreen)
            {
                action = settings.PrintKeyAction;
                customHotkey = settings.PrintKeyCustom;
                programPath = settings.PrintKeyProgram;
                label = "0x28E";
            }
            if (action == null) return;

            Log("WMI " + label + " -> " + action + (enabled ? "" : " (paused)"));
            if (enabled) ActionExecutor.ExecuteKeyAction(action, customHotkey, programPath);
            PostStatus(label + " -> " + action);
        }

        private void OnTouchpadState(string state)
        {
            Log(state);
            PostStatus(state);
        }

        private void OnTouchpadReport(byte[] report)
        {
            if (report.Length < 3 || report[0] != 0x0E)
            {
                return;
            }

            byte gesture = report[1];
            byte direction = report[2];
            bool up = direction == 0x01;
            if (direction != 0x01 && direction != 0x02)
            {
                return;
            }

            string action = null;
            string edge = null;
            if (gesture == 0x03) { action = settings.LeftEdgeAction; edge = "Left edge"; }
            else if (gesture == 0x04) { action = settings.RightEdgeAction; edge = "Right edge"; }
            if (action == null)
            {
                return;
            }

            int now = Environment.TickCount;
            int lastTick = gesture == 0x03 ? lastLeftActionTick : lastRightActionTick;
            if (unchecked(now - lastTick) < 70) return;
            if (gesture == 0x03) lastLeftActionTick = now;
            else lastRightActionTick = now;

            if (gesture != lastLoggedGesture || direction != lastLoggedDirection)
            {
                lastLoggedGesture = gesture;
                lastLoggedDirection = direction;
                Log(edge + " " + (up ? "up" : "down") + " -> " + action + (enabled ? "" : " (paused)"));
                PostStatus(edge + " " + (up ? "up" : "down") + " -> " + action);
            }
            if (enabled) ActionExecutor.ExecuteSliderAction(action, up);
        }

        private void PostStatus(string status)
        {
            if (uiContext != null) uiContext.Post(delegate { UpdateStatus(status); }, null);
        }

        private void UpdateStatus(string status)
        {
            if (disposed) return;
            statusItem.Text = "Status: " + status;
            string tooltip = "HONOR Remapper: " + status;
            trayIcon.Text = tooltip.Length <= 63 ? tooltip : tooltip.Substring(0, 63);
        }

        private void RotateLog()
        {
            try
            {
                FileInfo info = new FileInfo(logPath);
                if (info.Exists && info.Length > 1024 * 1024)
                {
                    string oldPath = logPath + ".old";
                    if (File.Exists(oldPath)) File.Delete(oldPath);
                    File.Move(logPath, oldPath);
                }
            }
            catch { }
        }

        private void Log(string message)
        {
            lock (logLock)
            {
                try
                {
                    File.AppendAllText(logPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                        " " + message + Environment.NewLine);
                }
                catch { }
            }
        }

        private static Icon CreateIcon()
        {
            using (Bitmap bitmap = new Bitmap(32, 32))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                using (Brush background = new SolidBrush(Color.FromArgb(38, 166, 91)))
                    graphics.FillEllipse(background, 0, 0, 31, 31);
                using (Brush foreground = new SolidBrush(Color.White))
                using (Font font = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat format = new StringFormat())
                {
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    graphics.DrawString("H", font, foreground, new RectangleF(0, -1, 31, 32), format);
                }

                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        protected override void ExitThreadCore()
        {
            if (disposed) { base.ExitThreadCore(); return; }
            disposed = true;
            Log("Application exit");
            touchpad.Stop();
            if (watcher != null)
            {
                try { watcher.Stop(); } catch { }
                watcher.Dispose();
                watcher = null;
            }
            ActionExecutor.Shutdown();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            customIcon.Dispose();
            base.ExitThreadCore();
        }
    }
}
