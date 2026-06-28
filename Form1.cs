using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Gma.System.MouseKeyHook;

namespace ClickerUI
{
    public partial class Form1 : Form
    {
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, IntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        [DllImport("user32.dll")]
        public static extern int PostMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, IntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
        private const uint KEYEVENTF_KEYDOWN = 0x0000;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HT_CAPTION = 0x2;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public MOUSEKEYBDHARDWAREINPUT Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct MOUSEKEYBDHARDWAREINPUT
        {
            [FieldOffset(0)]
            public MOUSEINPUT Mouse;
            [FieldOffset(0)]
            public KEYBDINPUT Keyboard;
            [FieldOffset(0)]
            public HARDWAREINPUT Hardware;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        private const int INPUT_MOUSE = 0;
        private const int INPUT_KEYBOARD = 1;

        struct MouseAction
        {
            public string Type;
            public Point Position;
            public string Comment;
            public byte KeyCode;
        }

        private List<MouseAction> macroList = new List<MouseAction>();
        private IKeyboardMouseEvents? _globalHook;
        private bool isRecording = false;
        private bool isPlaying = false;
        private bool isActive = true;
        private DateTime lastClickTime = DateTime.MinValue;
        private Point lastClickPos;

        private Keys pendingModifierKey = Keys.None;
        private DateTime modifierDownTime = DateTime.MinValue;
        private bool modifierDown = false;
        private bool keyUsedWithMouse = false;

        private Thread? playThread = null;
        private int currentLoop = 0;
        private bool isLoopForever = false;

        private IntPtr targetWindowHandle = IntPtr.Zero;
        private string targetWindowTitle = "";
        private bool isTargetMode = false;
        private int clickMethod = 1;

        // Controls
        private Label lblStatus = null!;
        private ListView listActions = null!;
        private NumericUpDown numLoops = null!;
        private NumericUpDown numDelayMultiplier = null!;
        private CheckBox chkLoopForever = null!;
        private CheckBox chkActive = null!;
        private CheckBox chkRecordKeys = null!;
        private CheckBox chkTargetMode = null!;
        private ComboBox cmbClickMethod = null!;
        private Button btnSelectTarget = null!;
        private Button btnRecord = null!;
        private Button btnPlay = null!;
        private Button btnStop = null!;
        private Button btnClear = null!;
        private Label lblCoords = null!;
        private Label lblTargetApp = null!;

        private Color normalBackColor = Color.FromArgb(24, 24, 24);
        private Color hoverBackColor = Color.FromArgb(40, 40, 45);

        public Form1()
        {
            InitUI();
            SetupHooks();

            this.MouseEnter += (s, e) => { this.BackColor = hoverBackColor; };
            this.MouseLeave += (s, e) => { this.BackColor = normalBackColor; };
        }

        // ===== SEND INPUT HELPER =====
        private void SendMouseClick(int x, int y, bool isLeft, bool isDouble)
        {
            int screenWidth = Screen.PrimaryScreen.Bounds.Width;
            int screenHeight = Screen.PrimaryScreen.Bounds.Height;
            int absX = (x * 65535) / screenWidth;
            int absY = (y * 65535) / screenHeight;

            INPUT[] moveInput = new INPUT[1];
            moveInput[0] = new INPUT
            {
                type = INPUT_MOUSE,
                Data = new MOUSEKEYBDHARDWAREINPUT
                {
                    Mouse = new MOUSEINPUT
                    {
                        dx = absX,
                        dy = absY,
                        mouseData = 0,
                        dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
            SendInput(1, moveInput, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(10);

            uint downFlag = isLeft ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_RIGHTDOWN;
            uint upFlag = isLeft ? MOUSEEVENTF_LEFTUP : MOUSEEVENTF_RIGHTUP;

            INPUT[] downInput = new INPUT[1];
            downInput[0] = new INPUT
            {
                type = INPUT_MOUSE,
                Data = new MOUSEKEYBDHARDWAREINPUT
                {
                    Mouse = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = 0,
                        dwFlags = downFlag,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
            SendInput(1, downInput, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(50);

            if (isDouble)
            {
                INPUT[] upInput = new INPUT[1];
                upInput[0] = new INPUT
                {
                    type = INPUT_MOUSE,
                    Data = new MOUSEKEYBDHARDWAREINPUT
                    {
                        Mouse = new MOUSEINPUT
                        {
                            dx = 0,
                            dy = 0,
                            mouseData = 0,
                            dwFlags = upFlag,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };
                SendInput(1, upInput, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(50);
                SendInput(1, downInput, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(50);
            }

            INPUT[] upInputFinal = new INPUT[1];
            upInputFinal[0] = new INPUT
            {
                type = INPUT_MOUSE,
                Data = new MOUSEKEYBDHARDWAREINPUT
                {
                    Mouse = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = 0,
                        dwFlags = upFlag,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
            SendInput(1, upInputFinal, Marshal.SizeOf(typeof(INPUT)));
        }

        private void SendKeyPress(byte keyCode)
        {
            INPUT[] inputs = new INPUT[2];

            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                Data = new MOUSEKEYBDHARDWAREINPUT
                {
                    Keyboard = new KEYBDINPUT
                    {
                        wVk = keyCode,
                        wScan = 0,
                        dwFlags = 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            inputs[1] = new INPUT
            {
                type = INPUT_KEYBOARD,
                Data = new MOUSEKEYBDHARDWAREINPUT
                {
                    Keyboard = new KEYBDINPUT
                    {
                        wVk = keyCode,
                        wScan = 0,
                        dwFlags = KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        // ===== UI =====
        private void InitUI()
        {
            this.Text = "Macro Recorder";
            this.Size = new Size(950, 620);
            this.MinimumSize = new Size(850, 520);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = normalBackColor;
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 10);
            this.TopMost = true;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;

            // ── Title Bar ─────────────────────────────────────────
            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 40,
                BackColor = Color.FromArgb(35, 35, 35)
            };
            titleBar.MouseDown += TitleBar_MouseDown;

            var lblTitle = new Label
            {
                Text = "  🖱  MACRO RECORDER",
                ForeColor = Color.FromArgb(220, 60, 60),
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(12, 8)
            };
            lblTitle.MouseDown += TitleBar_MouseDown;

            var btnClose = new Button
            {
                Text = "✕",
                ForeColor = Color.FromArgb(200, 60, 60),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(30, 30),
                Location = new Point(this.Width - 40, 5),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => Environment.Exit(0);

            var btnMin = new Button
            {
                Text = "─",
                ForeColor = Color.FromArgb(150, 150, 150),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(30, 30),
                Location = new Point(this.Width - 80, 5),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnMin.FlatAppearance.BorderSize = 0;
            btnMin.Click += (s, e) => this.WindowState = FormWindowState.Minimized;

            titleBar.Controls.AddRange(new Control[] { lblTitle, btnClose, btnMin });
            this.Controls.Add(titleBar);

            // ── Toolbar ───────────────────────────────────────────
            var toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(30, 30, 30),
                Padding = new Padding(10, 8, 10, 8)
            };

            btnRecord = new Button
            {
                Text = "⏺  Record",
                ForeColor = Color.FromArgb(200, 60, 60),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(120, 40),
                BackColor = Color.FromArgb(45, 45, 45),
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnRecord.FlatAppearance.BorderColor = Color.FromArgb(200, 60, 60);
            btnRecord.FlatAppearance.BorderSize = 2;
            btnRecord.Click += (s, e) => ToggleRecording();

            btnPlay = new Button
            {
                Text = "▶  Play",
                ForeColor = Color.FromArgb(60, 180, 80),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(120, 40),
                BackColor = Color.FromArgb(45, 45, 45),
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPlay.FlatAppearance.BorderColor = Color.FromArgb(60, 180, 80);
            btnPlay.FlatAppearance.BorderSize = 2;
            btnPlay.Click += (s, e) => PlayMacro();

            btnStop = new Button
            {
                Text = "⏹  Stop",
                ForeColor = Color.FromArgb(200, 140, 40),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(120, 40),
                BackColor = Color.FromArgb(45, 45, 45),
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Enabled = false
            };
            btnStop.FlatAppearance.BorderColor = Color.FromArgb(200, 140, 40);
            btnStop.FlatAppearance.BorderSize = 2;
            btnStop.Click += (s, e) => StopPlay();

            btnClear = new Button
            {
                Text = "🗑  Clear",
                ForeColor = Color.FromArgb(150, 150, 150),
                FlatStyle = FlatStyle.Flat,
                Size = new Size(120, 40),
                BackColor = Color.FromArgb(45, 45, 45),
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnClear.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            btnClear.FlatAppearance.BorderSize = 2;
            btnClear.Click += (s, e) => ClearMacro();

            var lblRecKeys = new Label
            {
                Text = "Ghi phím:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Font = new Font("Segoe UI", 10),
                Location = new Point(540, 10)
            };
            chkRecordKeys = new CheckBox
            {
                Checked = true,
                Size = new Size(20, 20),
                Location = new Point(620, 8),
                BackColor = Color.Transparent
            };

            lblCoords = new Label
            {
                Text = "X:0 Y:0",
                ForeColor = Color.FromArgb(100, 100, 100),
                Font = new Font("Consolas", 10),
                AutoSize = true,
                Location = new Point(670, 10)
            };
            var coordTimer = new System.Windows.Forms.Timer { Interval = 100 };
            coordTimer.Tick += (s, e) =>
            {
                var p = Cursor.Position;
                lblCoords.Text = $"X:{p.X} Y:{p.Y}";
            };
            coordTimer.Start();

            int xPos = 10;
            btnRecord.Location = new Point(xPos, 10);
            xPos += 130;
            btnPlay.Location = new Point(xPos, 10);
            xPos += 130;
            btnStop.Location = new Point(xPos, 10);
            xPos += 130;
            btnClear.Location = new Point(xPos, 10);

            toolbar.Controls.AddRange(new Control[]
                { btnRecord, btnPlay, btnStop, btnClear, lblRecKeys, chkRecordKeys, lblCoords });
            this.Controls.Add(toolbar);

            // ── Legend ────────────────────────────────────────────
            var legend = new Panel
            {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = Color.FromArgb(30, 30, 30),
                Padding = new Padding(10, 0, 10, 0)
            };

            var legendItems = new (string text, Color color, int x)[]
            {
                ("● Left Click", Color.FromArgb(100, 200, 100), 10),
                ("● Right Click", Color.FromArgb(200, 100, 100), 130),
                ("● Double Click", Color.FromArgb(100, 150, 255), 260),
                ("● Key Press", Color.FromArgb(255, 200, 80), 400),
                ("● Key + Mouse", Color.FromArgb(220, 150, 255), 530)
            };

            foreach (var item in legendItems)
            {
                legend.Controls.Add(new Label
                {
                    Text = item.text,
                    ForeColor = item.color,
                    Font = new Font("Segoe UI", 9, FontStyle.Bold),
                    AutoSize = true,
                    Location = new Point(item.x, 4)
                });
            }
            this.Controls.Add(legend);

            // ── ListView ──────────────────────────────────────────
            listActions = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = Color.FromArgb(28, 28, 28),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 10),
                OwnerDraw = true,
                Scrollable = true, // Bật scroll
                HeaderStyle = ColumnHeaderStyle.Clickable
            };
            listActions.Columns.Add("#", 50);
            listActions.Columns.Add("Action", 200);
            listActions.Columns.Add("X", 80);
            listActions.Columns.Add("Y", 80);
            listActions.Columns.Add("Comment", 400);

            listActions.DrawColumnHeader += (s, e) =>
            {
                e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(50, 50, 50)), e.Bounds);
                using var font = new Font("Segoe UI", 10, FontStyle.Bold);
                e.Graphics.DrawString(e.Header.Text, font,
                    new SolidBrush(Color.FromArgb(200, 60, 60)),
                    e.Bounds.X + 5, e.Bounds.Y + 5);
            };
            listActions.DrawItem += (s, e) =>
            {
                var bg = e.Item.Selected
                    ? Color.FromArgb(60, 60, 90)
                    : e.ItemIndex % 2 == 0
                        ? Color.FromArgb(28, 28, 28)
                        : Color.FromArgb(35, 35, 35);
                e.Graphics.FillRectangle(new SolidBrush(bg), e.Bounds);
                
                // Vẽ border dưới
                using var pen = new Pen(Color.FromArgb(45, 45, 45));
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            };
            listActions.DrawSubItem += (s, e) =>
            {
                Color fg = e.ColumnIndex == 1
                    ? ActionColor(e.Item.SubItems[1].Text)
                    : Color.FromArgb(200, 200, 200);
                
                // Căn chỉnh theo cột
                int[] colWidths = { 50, 200, 80, 80, 400 };
                int xPos = 5;
                for (int i = 0; i < e.ColumnIndex; i++)
                {
                    xPos += colWidths[i] + 5;
                }

                e.Graphics.DrawString(e.SubItem.Text,
                    listActions.Font, new SolidBrush(fg),
                    new Rectangle(xPos, e.Bounds.Y, colWidths[e.ColumnIndex], e.Bounds.Height),
                    new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center });
            };

            // Đảm bảo scroll hoạt động
            listActions.Scrollable = true;
            
            this.Controls.Add(listActions);

            // ── Status Bar ────────────────────────────────────────
            var statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 65,
                BackColor = Color.FromArgb(30, 30, 30),
                Padding = new Padding(12, 5, 12, 5)
            };

            lblStatus = new Label
            {
                Text = "Sẵn sàng  —  F2: Record  |  F3: Play  |  F4: Stop",
                ForeColor = Color.FromArgb(180, 180, 180),
                AutoSize = false,
                Size = new Size(350, 55),
                Location = new Point(12, 5),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10)
            };

            // Target Mode
            var lblTarget = new Label
            {
                Text = "Target:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(380, 8),
                Font = new Font("Segoe UI", 10)
            };

            chkTargetMode = new CheckBox
            {
                Checked = false,
                Size = new Size(20, 20),
                Location = new Point(440, 6),
                BackColor = Color.Transparent
            };
            chkTargetMode.CheckedChanged += (s, e) =>
            {
                isTargetMode = chkTargetMode.Checked;
                if (isTargetMode && targetWindowHandle == IntPtr.Zero)
                {
                    MessageBox.Show("Vui lòng chọn target window trước!", "Thông báo",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    chkTargetMode.Checked = false;
                    isTargetMode = false;
                }
                UpdateStatus(isTargetMode ? "🎯 Target Mode ON" : "Sẵn sàng  —  F2: Record  |  F3: Play  |  F4: Stop");
            };

            btnSelectTarget = new Button
            {
                Text = "🎯 Select",
                Size = new Size(80, 28),
                Location = new Point(470, 4),
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.FromArgb(100, 200, 255),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSelectTarget.FlatAppearance.BorderColor = Color.FromArgb(100, 200, 255);
            btnSelectTarget.FlatAppearance.BorderSize = 1;
            btnSelectTarget.Click += (s, e) => SelectTargetWindow();

            lblTargetApp = new Label
            {
                Text = "None",
                ForeColor = Color.FromArgb(100, 100, 100),
                AutoSize = true,
                Font = new Font("Consolas", 9),
                Location = new Point(380, 38)
            };

            // Click Method
            var lblMethod = new Label
            {
                Text = "Method:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(580, 8),
                Font = new Font("Segoe UI", 10)
            };
            cmbClickMethod = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Size = new Size(120, 28),
                Location = new Point(650, 4),
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9),
                FlatStyle = FlatStyle.Flat
            };
            cmbClickMethod.Items.AddRange(new object[] { "Normal", "SendInput", "PostMessage" });
            cmbClickMethod.SelectedIndex = 1;
            cmbClickMethod.SelectedIndexChanged += (s, e) =>
            {
                clickMethod = cmbClickMethod.SelectedIndex;
            };

            // Speed
            var lblDelay = new Label
            {
                Text = "Speed:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(580, 38),
                Font = new Font("Segoe UI", 10)
            };
            numDelayMultiplier = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 100,
                Value = 1,
                Size = new Size(60, 26),
                Location = new Point(635, 34),
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10)
            };
            var lblDelayUnit = new Label
            {
                Text = "x",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(700, 38),
                Font = new Font("Segoe UI", 10)
            };

            // Loop
            var lblLoop = new Label
            {
                Text = "Loop:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(740, 8),
                Font = new Font("Segoe UI", 10)
            };
            numLoops = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 9999,
                Value = 1,
                Size = new Size(60, 26),
                Location = new Point(790, 4),
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10)
            };

            chkLoopForever = new CheckBox
            {
                Text = "Forever",
                ForeColor = Color.FromArgb(150, 150, 150),
                Size = new Size(80, 24),
                Location = new Point(740, 34),
                BackColor = Color.Transparent,
                Checked = false,
                Font = new Font("Segoe UI", 10)
            };
            chkLoopForever.CheckedChanged += (s, e) =>
            {
                isLoopForever = chkLoopForever.Checked;
                numLoops.Enabled = !isLoopForever;
            };

            var lblAct = new Label
            {
                Text = "Active:",
                ForeColor = Color.FromArgb(150, 150, 150),
                AutoSize = true,
                Location = new Point(860, 8),
                Font = new Font("Segoe UI", 10)
            };
            chkActive = new CheckBox
            {
                Checked = true,
                Size = new Size(20, 20),
                Location = new Point(915, 6),
                BackColor = Color.Transparent
            };
            chkActive.CheckedChanged += (s, e) =>
            {
                isActive = chkActive.Checked;
                if (!isActive)
                {
                    if (isRecording) ToggleRecording();
                    if (isPlaying) StopPlay();
                    UpdateStatus("⏸ Inactive");
                }
                else UpdateStatus("Sẵn sàng  —  F2: Record  |  F3: Play  |  F4: Stop");
            };

            statusBar.Controls.AddRange(new Control[]
            {
                lblStatus,
                lblTarget, chkTargetMode, btnSelectTarget, lblTargetApp,
                lblMethod, cmbClickMethod,
                lblDelay, numDelayMultiplier, lblDelayUnit,
                lblLoop, numLoops, chkLoopForever,
                lblAct, chkActive
            });
            this.Controls.Add(statusBar);
        }

        private void SetupHooks()
        {
            try
            {
                _globalHook = Hook.GlobalEvents();
                _globalHook.KeyDown += GlobalHook_KeyDown;
                _globalHook.KeyUp += GlobalHook_KeyUp;
                _globalHook.MouseDownExt += GlobalHook_MouseDownExt;
                _globalHook.MouseDoubleClick += GlobalHook_MouseDoubleClick;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi setup hook: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ===== TARGET WINDOW SELECTION =====
        private void SelectTargetWindow()
        {
            if (isPlaying)
            {
                MessageBox.Show("Vui lòng dừng macro trước khi chọn target!", "Thông báo",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            this.WindowState = FormWindowState.Minimized;
            Thread.Sleep(500);

            IntPtr hwnd = GetForegroundWindow();
            var sb = new System.Text.StringBuilder(256);
            GetWindowText(hwnd, sb, 256);
            string title = sb.ToString().Trim();

            if (hwnd != IntPtr.Zero && !string.IsNullOrEmpty(title) && hwnd != this.Handle)
            {
                targetWindowHandle = hwnd;
                targetWindowTitle = title;
                if (title.Length > 30) title = title.Substring(0, 27) + "...";
                lblTargetApp.Text = "✓ " + title;
                lblTargetApp.ForeColor = Color.FromArgb(100, 200, 100);
                UpdateStatus("🎯 Target selected: " + title);
                chkTargetMode.Checked = true;
                isTargetMode = true;
                cmbClickMethod.SelectedIndex = 1;
            }
            else
            {
                MessageBox.Show("Không thể chọn target! Click vào window muốn target.", "Thông báo",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                lblTargetApp.Text = "None";
                lblTargetApp.ForeColor = Color.FromArgb(100, 100, 100);
            }

            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.TopMost = true;
        }

        private void TitleBar_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private Color ActionColor(string type)
        {
            if (type == "Left Click") return Color.FromArgb(100, 200, 100);
            if (type == "Right Click") return Color.FromArgb(200, 100, 100);
            if (type == "Double Click") return Color.FromArgb(100, 150, 255);
            if (type.Contains("+")) return Color.FromArgb(220, 150, 255);
            return Color.FromArgb(255, 200, 80);
        }

        // ===== HOOKS =====
        private void GlobalHook_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F2 && isActive) { ToggleRecording(); e.Handled = true; return; }
            if (e.KeyCode == Keys.F3 && isActive) { PlayMacro(); e.Handled = true; return; }
            if (e.KeyCode == Keys.F4) { StopPlay(); e.Handled = true; return; }

            if (!isRecording || !isActive || !chkRecordKeys.Checked) return;
            if (this.Focused) return;

            if (IsModifierKey(e.KeyCode))
            {
                if (!modifierDown)
                {
                    modifierDown = true;
                    pendingModifierKey = e.KeyCode;
                    modifierDownTime = DateTime.Now;
                    keyUsedWithMouse = false;
                }
            }
        }

        private void GlobalHook_KeyUp(object sender, KeyEventArgs e)
        {
            if (!isRecording || !isActive || !chkRecordKeys.Checked) return;
            if (this.Focused) return;
            if (e.KeyCode == Keys.F2 || e.KeyCode == Keys.F3 || e.KeyCode == Keys.F4) return;

            if (IsModifierKey(e.KeyCode))
            {
                if (modifierDown && pendingModifierKey == e.KeyCode)
                {
                    if (!keyUsedWithMouse)
                    {
                        macroList.Add(new MouseAction
                        {
                            Type = $"Key: {e.KeyCode}",
                            Position = Cursor.Position,
                            Comment = "",
                            KeyCode = (byte)e.KeyCode
                        });
                    }
                    modifierDown = false;
                    pendingModifierKey = Keys.None;
                    keyUsedWithMouse = false;
                    this.Invoke((MethodInvoker)delegate { RefreshList(); });
                    UpdateStatus($"🔴 Recording...  {macroList.Count} actions");
                }
            }
        }

        private void GlobalHook_MouseDownExt(object sender, MouseEventExtArgs e)
        {
            if (!isRecording || !isActive) return;
            if (this.Bounds.Contains(e.Location)) return;

            var now = DateTime.Now;
            bool hasModifier = modifierDown && pendingModifierKey != Keys.None
                               && (now - modifierDownTime).TotalMilliseconds < 1000;

            if (hasModifier) keyUsedWithMouse = true;

            bool isDoubleClick = e.Button == MouseButtons.Left
                && (now - lastClickTime).TotalMilliseconds < 500
                && Math.Abs(e.Location.X - lastClickPos.X) < 5
                && Math.Abs(e.Location.Y - lastClickPos.Y) < 5;

            if (isDoubleClick)
            {
                if (macroList.Count > 0 && macroList[macroList.Count - 1].Type.Contains("Left Click"))
                    macroList.RemoveAt(macroList.Count - 1);

                string type = hasModifier ? $"Key: {pendingModifierKey} + Double Click" : "Double Click";
                macroList.Add(new MouseAction
                {
                    Type = type,
                    Position = e.Location,
                    Comment = "",
                    KeyCode = hasModifier ? (byte)pendingModifierKey : (byte)0
                });
            }
            else
            {
                string baseType = e.Button == MouseButtons.Right ? "Right Click" : "Left Click";
                string type = hasModifier ? $"Key: {pendingModifierKey} + {baseType}" : baseType;
                macroList.Add(new MouseAction
                {
                    Type = type,
                    Position = e.Location,
                    Comment = "",
                    KeyCode = hasModifier ? (byte)pendingModifierKey : (byte)0
                });
            }

            if (e.Button == MouseButtons.Left)
            {
                lastClickTime = now;
                lastClickPos = e.Location;
            }

            this.Invoke((MethodInvoker)delegate { RefreshList(); });
            UpdateStatus($"🔴 Recording...  {macroList.Count} actions");
        }

        private void GlobalHook_MouseDoubleClick(object sender, MouseEventArgs e) { }

        private bool IsModifierKey(Keys key)
        {
            return key == Keys.ShiftKey || key == Keys.ControlKey ||
                   key == Keys.Alt || key == Keys.LShiftKey ||
                   key == Keys.RShiftKey || key == Keys.LControlKey ||
                   key == Keys.RControlKey || key == Keys.LMenu || key == Keys.RMenu;
        }

        // ===== SIMULATE =====
        private void SimulateAction(MouseAction a)
        {
            bool isCombo = a.Type.Contains("+");
            byte modKey = a.KeyCode;

            if (isTargetMode && targetWindowHandle != IntPtr.Zero && IsWindow(targetWindowHandle))
            {
                if (isCombo && modKey != 0)
                {
                    if (clickMethod == 2)
                        PostMessage(targetWindowHandle, WM_KEYDOWN, (int)modKey, 0);
                    else
                        SendKeyPress(modKey);
                    Thread.Sleep(10);
                }

                switch (clickMethod)
                {
                    case 0:
                        SetCursorPos(a.Position.X, a.Position.Y);
                        Thread.Sleep(10);
                        if (a.Type.Contains("Double Click"))
                        {
                            mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                            mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                            Thread.Sleep(50);
                            mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                            mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                        }
                        else if (a.Type.Contains("Left Click"))
                        {
                            mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                            mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                        }
                        else if (a.Type.Contains("Right Click"))
                        {
                            mouse_event(MOUSEEVENTF_RIGHTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                            mouse_event(MOUSEEVENTF_RIGHTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                        }
                        break;

                    case 1:
                        if (a.Type.Contains("Double Click"))
                            SendMouseClick(a.Position.X, a.Position.Y, true, true);
                        else if (a.Type.Contains("Left Click"))
                            SendMouseClick(a.Position.X, a.Position.Y, true, false);
                        else if (a.Type.Contains("Right Click"))
                            SendMouseClick(a.Position.X, a.Position.Y, false, false);
                        break;

                    case 2:
                        int lParam = (a.Position.Y << 16) | (a.Position.X & 0xFFFF);
                        if (a.Type.Contains("Double Click"))
                        {
                            PostMessage(targetWindowHandle, WM_LBUTTONDOWN, 0, lParam);
                            Thread.Sleep(50);
                            PostMessage(targetWindowHandle, WM_LBUTTONUP, 0, lParam);
                            Thread.Sleep(50);
                            PostMessage(targetWindowHandle, WM_LBUTTONDBLCLK, 0, lParam);
                            Thread.Sleep(50);
                            PostMessage(targetWindowHandle, WM_LBUTTONUP, 0, lParam);
                        }
                        else if (a.Type.Contains("Left Click"))
                        {
                            PostMessage(targetWindowHandle, WM_LBUTTONDOWN, 0, lParam);
                            Thread.Sleep(50);
                            PostMessage(targetWindowHandle, WM_LBUTTONUP, 0, lParam);
                        }
                        else if (a.Type.Contains("Right Click"))
                        {
                            PostMessage(targetWindowHandle, WM_RBUTTONDOWN, 0, lParam);
                            Thread.Sleep(50);
                            PostMessage(targetWindowHandle, WM_RBUTTONUP, 0, lParam);
                        }
                        break;
                }

                if (isCombo && modKey != 0)
                {
                    Thread.Sleep(10);
                    if (clickMethod == 2)
                        PostMessage(targetWindowHandle, WM_KEYUP, (int)modKey, 0);
                }
            }
            else
            {
                if (isCombo && modKey != 0)
                {
                    keybd_event(modKey, 0, KEYEVENTF_KEYDOWN, IntPtr.Zero);
                    Thread.Sleep(10);
                }

                SetCursorPos(a.Position.X, a.Position.Y);
                Thread.Sleep(10);

                if (a.Type.Contains("Double Click"))
                {
                    mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                }
                else if (a.Type.Contains("Left Click"))
                {
                    mouse_event(MOUSEEVENTF_LEFTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                }
                else if (a.Type.Contains("Right Click"))
                {
                    mouse_event(MOUSEEVENTF_RIGHTDOWN, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                    mouse_event(MOUSEEVENTF_RIGHTUP, a.Position.X, a.Position.Y, 0, IntPtr.Zero);
                }
                else if (a.Type.StartsWith("Key:") && !isCombo)
                {
                    keybd_event(modKey, 0, KEYEVENTF_KEYDOWN, IntPtr.Zero);
                    Thread.Sleep(20);
                    keybd_event(modKey, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
                }

                if (isCombo && modKey != 0)
                {
                    Thread.Sleep(10);
                    keybd_event(modKey, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
                }
            }
        }

        // ===== LOGIC =====
        private void ToggleRecording()
        {
            isRecording = !isRecording;
            if (isRecording)
            {
                macroList.Clear();
                listActions.Items.Clear();
                lastClickTime = DateTime.MinValue;
                modifierDown = false;
                pendingModifierKey = Keys.None;
                keyUsedWithMouse = false;
                btnRecord.Text = "⏹  Stop Rec";
                btnRecord.ForeColor = Color.FromArgb(255, 100, 100);
                btnPlay.Enabled = false;
                btnStop.Enabled = false;
                UpdateStatus("🔴 Đang ghi...  Click bất kỳ đâu để record");
            }
            else
            {
                btnRecord.Text = "⏺  Record";
                btnRecord.ForeColor = Color.FromArgb(200, 60, 60);
                btnPlay.Enabled = true;
                UpdateStatus($"✅ Đã lưu {macroList.Count} actions  —  F3 để Play");
            }
        }

        private void PlayMacro()
        {
            if (isRecording || macroList.Count == 0 || isPlaying) return;

            if (isTargetMode && (targetWindowHandle == IntPtr.Zero || !IsWindow(targetWindowHandle)))
            {
                MessageBox.Show("Target window không tồn tại! Vui lòng chọn lại.", "Lỗi",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                chkTargetMode.Checked = false;
                isTargetMode = false;
                return;
            }

            int loops = (int)numLoops.Value;
            int speedMultiplier = (int)numDelayMultiplier.Value;

            isPlaying = true;
            btnStop.Enabled = true;
            btnPlay.Enabled = false;
            currentLoop = 0;

            string modeText = isTargetMode ? "🎯 " + targetWindowTitle : "Normal";
            string methodText = cmbClickMethod.SelectedItem?.ToString() ?? "SendInput";
            UpdateStatus($"▶️ Starting... Mode: {modeText} | Method: {methodText}");

            playThread = new Thread(() =>
            {
                int loopCount = 1;
                while (isPlaying && (isLoopForever || loopCount <= loops))
                {
                    if (!isPlaying) break;
                    currentLoop = loopCount;

                    string modeDisplay = isTargetMode ? "🎯 " + targetWindowTitle : "";
                    if (isLoopForever)
                        UpdateStatus($"▶️ Loop {loopCount} (Forever) {modeDisplay}");
                    else
                        UpdateStatus($"▶️ Loop {loopCount}/{loops} {modeDisplay}");

                    int baseDelay = 50;
                    int actionDelay = baseDelay * speedMultiplier;

                    foreach (var action in macroList)
                    {
                        if (!isPlaying) break;
                        if (actionDelay > 0)
                            Thread.Sleep(actionDelay);
                        SimulateAction(action);
                    }

                    if (isLoopForever || loopCount < loops)
                    {
                        int loopDelay = 100 * speedMultiplier;
                        Thread.Sleep(loopDelay);
                    }

                    loopCount++;
                }

                isPlaying = false;
                this.Invoke((MethodInvoker)delegate
                {
                    btnStop.Enabled = false;
                    btnPlay.Enabled = true;
                    if (currentLoop > 0)
                    {
                        if (isLoopForever)
                            UpdateStatus($"⏹ Stopped after {currentLoop} loops");
                        else
                            UpdateStatus($"✅ Completed {currentLoop} loop");
                    }
                    else
                        UpdateStatus("⏹ Stopped");
                });
            });
            playThread.IsBackground = true;
            playThread.Start();
        }

        private void StopPlay()
        {
            isPlaying = false;
            this.Invoke((MethodInvoker)delegate
            {
                btnStop.Enabled = false;
                btnPlay.Enabled = true;
                UpdateStatus("⏹ Stopped");
            });
        }

        private void ClearMacro()
        {
            if (isRecording || isPlaying) return;
            macroList.Clear();
            listActions.Items.Clear();
            UpdateStatus("🗑 Cleared all actions");
        }

        private void RefreshList()
        {
            listActions.Items.Clear();
            for (int i = 0; i < macroList.Count; i++)
            {
                var a = macroList[i];
                bool isKey = a.Type.StartsWith("Key:") && !a.Type.Contains("+");
                var item = new ListViewItem((i + 1).ToString());
                item.SubItems.Add(a.Type);
                item.SubItems.Add(isKey ? "-" : a.Position.X.ToString());
                item.SubItems.Add(isKey ? "-" : a.Position.Y.ToString());
                item.SubItems.Add(a.Comment);
                listActions.Items.Add(item);
            }
            if (listActions.Items.Count > 0)
                listActions.EnsureVisible(listActions.Items.Count - 1);
        }

        private void UpdateStatus(string text)
        {
            if (lblStatus.InvokeRequired)
                lblStatus.Invoke((MethodInvoker)delegate { lblStatus.Text = text; });
            else
                lblStatus.Text = text;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                isPlaying = false;
                if (_globalHook != null)
                {
                    _globalHook.KeyDown -= GlobalHook_KeyDown;
                    _globalHook.KeyUp -= GlobalHook_KeyUp;
                    _globalHook.MouseDownExt -= GlobalHook_MouseDownExt;
                    _globalHook.MouseDoubleClick -= GlobalHook_MouseDoubleClick;
                    _globalHook.Dispose();
                }
            }
            catch { }
            base.OnFormClosing(e);
            Environment.Exit(0);
        }
    }
}