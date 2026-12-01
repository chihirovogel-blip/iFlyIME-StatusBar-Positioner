using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace IFlyImePositioner
{
    public sealed class MainForm : Form
    {
        private readonly string _dataDir;
        private MonitorInfo _monitor;

        private Label _lblDataDir;
        private Label _lblScreenInfo;
        private Label _lblCurrentPos;
        private Label _lblProcessStatus;
        private ScreenPreviewPanel _previewPanel;
        private NumericUpDown _numX;
        private NumericUpDown _numY;
        private CheckBox _chkAutoRestart;
        private Label _lblStatus;
        private Button _btnRestoreBackup;
        private bool _updatingInputs;

        private sealed class ScreenPreviewPanel : Panel
        {
            public ScreenPreviewPanel()
            {
                DoubleBuffered = true;
            }
        }

        public MainForm(string dataDir)
        {
            _dataDir = string.IsNullOrEmpty(dataDir) ? KvConfigStore.GetDefaultDataDir() : dataDir;
            _monitor = Win32Helper.GetPrimaryMonitorInfo();

            InitializeUi();
            RefreshState();
        }

        private void InitializeUi()
        {
            Text = "讯飞输入法悬浮状态栏默认位置设置工具";
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(580, 650);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(247, 249, 252);

            GroupBox grpInfo = new GroupBox();
            grpInfo.Text = "当前环境与配置状态";
            grpInfo.Location = new Point(14, 12);
            grpInfo.Size = new Size(552, 134);
            Controls.Add(grpInfo);

            _lblDataDir = new Label();
            _lblDataDir.Location = new Point(12, 24);
            _lblDataDir.Size = new Size(442, 20);
            _lblDataDir.AutoEllipsis = true;
            grpInfo.Controls.Add(_lblDataDir);

            Button btnOpenDir = new Button();
            btnOpenDir.Text = "打开目录";
            btnOpenDir.Location = new Point(460, 20);
            btnOpenDir.Size = new Size(80, 25);
            btnOpenDir.Click += delegate
            {
                OpenDataDir();
            };
            grpInfo.Controls.Add(btnOpenDir);

            _lblScreenInfo = new Label();
            _lblScreenInfo.Location = new Point(12, 50);
            _lblScreenInfo.Size = new Size(528, 20);
            grpInfo.Controls.Add(_lblScreenInfo);

            _lblCurrentPos = new Label();
            _lblCurrentPos.Location = new Point(12, 76);
            _lblCurrentPos.Size = new Size(528, 20);
            grpInfo.Controls.Add(_lblCurrentPos);

            _lblProcessStatus = new Label();
            _lblProcessStatus.Location = new Point(12, 102);
            _lblProcessStatus.Size = new Size(528, 20);
            grpInfo.Controls.Add(_lblProcessStatus);

            GroupBox grpPreview = new GroupBox();
            grpPreview.Text = "屏幕位置预览（可直接在框内点击或拖拽蓝条）";
            grpPreview.Location = new Point(14, 154);
            grpPreview.Size = new Size(552, 200);
            Controls.Add(grpPreview);

            _previewPanel = new ScreenPreviewPanel();
            _previewPanel.Location = new Point(14, 22);
            _previewPanel.Size = new Size(524, 166);
            _previewPanel.BackColor = Color.FromArgb(232, 237, 245);
            _previewPanel.Cursor = Cursors.Hand;
            _previewPanel.Paint += PreviewPanel_Paint;
            _previewPanel.MouseDown += PreviewPanel_MouseInteract;
            _previewPanel.MouseMove += PreviewPanel_MouseMove;
            grpPreview.Controls.Add(_previewPanel);

            GroupBox grpCoords = new GroupBox();
            grpCoords.Text = "目标默认坐标 (物理像素左上角)";
            grpCoords.Location = new Point(14, 362);
            grpCoords.Size = new Size(552, 166);
            Controls.Add(grpCoords);

            Label lblX = new Label();
            lblX.Text = "X (Windows_Left):";
            lblX.Location = new Point(14, 30);
            lblX.Size = new Size(125, 22);
            grpCoords.Controls.Add(lblX);

            _numX = new NumericUpDown();
            _numX.Location = new Point(140, 27);
            _numX.Size = new Size(88, 24);
            _numX.Minimum = 0;
            _numX.Maximum = 20000;
            _numX.ValueChanged += OnCoordInputChanged;
            grpCoords.Controls.Add(_numX);

            Label lblY = new Label();
            lblY.Text = "Y (Windows_Top):";
            lblY.Location = new Point(242, 30);
            lblY.Size = new Size(120, 22);
            grpCoords.Controls.Add(lblY);

            _numY = new NumericUpDown();
            _numY.Location = new Point(365, 27);
            _numY.Size = new Size(88, 24);
            _numY.Minimum = 0;
            _numY.Maximum = 20000;
            _numY.ValueChanged += OnCoordInputChanged;
            grpCoords.Controls.Add(_numY);

            Button btnRefresh = new Button();
            btnRefresh.Text = "刷新";
            btnRefresh.Location = new Point(464, 26);
            btnRefresh.Size = new Size(74, 26);
            btnRefresh.Click += delegate
            {
                RefreshState();
                SetStatus("已刷新当前配置与屏幕信息。", false);
            };
            grpCoords.Controls.Add(btnRefresh);

            Button btnCapture = new Button();
            btnCapture.Text = "捕获当前屏幕状态栏位置";
            btnCapture.Location = new Point(14, 64);
            btnCapture.Size = new Size(256, 30);
            btnCapture.Click += delegate
            {
                CaptureLiveStatusBar();
            };
            grpCoords.Controls.Add(btnCapture);

            Button btnDragOverlay = new Button();
            btnDragOverlay.Text = "打开屏幕拖拽定位框";
            btnDragOverlay.Location = new Point(282, 64);
            btnDragOverlay.Size = new Size(256, 30);
            btnDragOverlay.Click += delegate
            {
                OpenDragOverlay();
            };
            grpCoords.Controls.Add(btnDragOverlay);

            Label lblPreset = new Label();
            lblPreset.Text = "常用预设:";
            lblPreset.Location = new Point(14, 108);
            lblPreset.Size = new Size(68, 22);
            grpCoords.Controls.Add(lblPreset);

            AddPresetButton(grpCoords, "左下角", 86, 104, 72, delegate { ApplyPreset("bottom-left"); });
            AddPresetButton(grpCoords, "底部居中", 162, 104, 78, delegate { ApplyPreset("bottom-center"); });
            AddPresetButton(grpCoords, "右下避让", 244, 104, 78, delegate { ApplyPreset("bottom-right-offset"); });
            AddPresetButton(grpCoords, "右下角", 326, 104, 68, delegate { ApplyPreset("bottom-right"); });
            AddPresetButton(grpCoords, "左上角", 398, 104, 68, delegate { ApplyPreset("top-left"); });
            AddPresetButton(grpCoords, "右上角", 470, 104, 68, delegate { ApplyPreset("top-right"); });

            Label lblHint = new Label();
            lblHint.Text = "提示：状态栏仅在切出中文输入法时显示；右下避让会在右下角基础上左移约 140px。";
            lblHint.ForeColor = Color.FromArgb(95, 105, 120);
            lblHint.Location = new Point(14, 138);
            lblHint.Size = new Size(526, 20);
            grpCoords.Controls.Add(lblHint);

            _chkAutoRestart = new CheckBox();
            _chkAutoRestart.Text = "保存或还原后自动重启讯飞输入法 (iFlyInput.exe) 立即生效";
            _chkAutoRestart.Checked = true;
            _chkAutoRestart.Location = new Point(16, 536);
            _chkAutoRestart.Size = new Size(548, 22);
            Controls.Add(_chkAutoRestart);

            Button btnSave = new Button();
            btnSave.Text = "保存为默认位置";
            btnSave.Location = new Point(14, 566);
            btnSave.Size = new Size(156, 36);
            btnSave.BackColor = Color.FromArgb(26, 115, 232);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            btnSave.Click += delegate
            {
                SavePosition();
            };
            Controls.Add(btnSave);

            Button btnReset = new Button();
            btnReset.Text = "恢复内置默认";
            btnReset.Location = new Point(180, 566);
            btnReset.Size = new Size(122, 36);
            btnReset.Click += delegate
            {
                ResetPosition();
            };
            Controls.Add(btnReset);

            _btnRestoreBackup = new Button();
            _btnRestoreBackup.Text = "从备份还原";
            _btnRestoreBackup.Location = new Point(312, 566);
            _btnRestoreBackup.Size = new Size(118, 36);
            _btnRestoreBackup.Click += delegate
            {
                RestoreBackup();
            };
            Controls.Add(_btnRestoreBackup);

            Button btnRestartOnly = new Button();
            btnRestartOnly.Text = "仅重启输入法";
            btnRestartOnly.Location = new Point(440, 566);
            btnRestartOnly.Size = new Size(126, 36);
            btnRestartOnly.Click += delegate
            {
                RestartOnly();
            };
            Controls.Add(btnRestartOnly);

            _lblStatus = new Label();
            _lblStatus.Location = new Point(14, 612);
            _lblStatus.Size = new Size(552, 28);
            _lblStatus.ForeColor = Color.FromArgb(40, 50, 65);
            _lblStatus.Text = "就绪。修改前将自动保留 .bak_pos 原始备份。";
            Controls.Add(_lblStatus);
        }

        private void AddPresetButton(Control parent, string text, int x, int y, int w, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Location = new Point(x, y);
            btn.Size = new Size(w, 26);
            btn.Click += onClick;
            parent.Controls.Add(btn);
        }

        private void RefreshState()
        {
            _monitor = Win32Helper.GetPrimaryMonitorInfo();
            _lblDataDir.Text = "配置目录：" + _dataDir;
            _lblScreenInfo.Text = string.Format(
                "主屏幕：{0}x{1} | 工作区：{2}x{3} (起点 {4},{5}) | 缩放：{6:0}% | 状态栏约 {7}x{8}",
                _monitor.Bounds.Width, _monitor.Bounds.Height,
                _monitor.WorkingArea.Width, _monitor.WorkingArea.Height,
                _monitor.WorkingArea.Left, _monitor.WorkingArea.Top,
                _monitor.Scale * 100.0,
                _monitor.EstimatedBarWidth, _monitor.EstimatedBarHeight);

            bool running = Win32Helper.IsIFlyInputRunning();
            string exePath = Win32Helper.FindIFlyInputExe(_dataDir);
            _lblProcessStatus.Text = string.Format(
                "输入法进程：{0} | 程序路径：{1}",
                running ? "运行中 (iFlyInput.exe)" : "未检测到运行",
                string.IsNullOrEmpty(exePath) ? "未自动定位到" : exePath);

            try
            {
                PositionConfig cfg = KvConfigStore.Read(_dataDir);
                _btnRestoreBackup.Enabled = cfg.BackupExists;

                if (!cfg.FilesExist)
                {
                    _lblCurrentPos.Text = "当前配置：未找到 config.kv，请先启动一次讯飞输入法。";
                    _lblCurrentPos.ForeColor = Color.Firebrick;
                    SetCoords(
                        Math.Max(0, _monitor.WorkingArea.Right - _monitor.EstimatedBarWidth - 20),
                        Math.Max(0, _monitor.WorkingArea.Bottom - _monitor.EstimatedBarHeight - 20));
                    return;
                }

                if (cfg.HasLeft && cfg.HasTop)
                {
                    _lblCurrentPos.Text = string.Format(
                        "当前默认坐标：X={0}, Y={1} (CRC32=0x{2:X8}, 备份：{3})",
                        cfg.Left, cfg.Top, cfg.Crc32, cfg.BackupExists ? "已存在" : "暂无");
                    _lblCurrentPos.ForeColor = Color.FromArgb(20, 100, 45);
                    SetCoords(cfg.Left, cfg.Top);
                }
                else
                {
                    _lblCurrentPos.Text = string.Format(
                        "当前默认坐标：未自定义（系统默认右下角 | CRC32=0x{0:X8} | 备份：{1}）",
                        cfg.Crc32, cfg.BackupExists ? "已存在" : "暂无");
                    _lblCurrentPos.ForeColor = Color.FromArgb(55, 65, 80);
                    SetCoords(
                        Math.Max(0, _monitor.WorkingArea.Right - _monitor.EstimatedBarWidth - 20),
                        Math.Max(0, _monitor.WorkingArea.Bottom - _monitor.EstimatedBarHeight - 20));
                }
            }
            catch (Exception ex)
            {
                _lblCurrentPos.Text = "配置读取失败：" + ex.Message;
                _lblCurrentPos.ForeColor = Color.Firebrick;
            }
        }

        private void SetCoords(int x, int y)
        {
            _updatingInputs = true;
            try
            {
                _numX.Value = Math.Max(_numX.Minimum, Math.Min(_numX.Maximum, x));
                _numY.Value = Math.Max(_numY.Minimum, Math.Min(_numY.Maximum, y));
            }
            finally
            {
                _updatingInputs = false;
            }
            _previewPanel.Invalidate();
        }

        private void OnCoordInputChanged(object sender, EventArgs e)
        {
            if (!_updatingInputs)
            {
                _previewPanel.Invalidate();
            }
        }

        private void ApplyPreset(string name)
        {
            Rectangle wa = _monitor.WorkingArea;
            int bw = _monitor.EstimatedBarWidth;
            int bh = _monitor.EstimatedBarHeight;
            int marginX = (int)Math.Round(16.0 * _monitor.Scale);
            int marginY = (int)Math.Round(16.0 * _monitor.Scale);

            int x = wa.Left + marginX;
            int y = wa.Top + marginY;

            if (name == "bottom-left")
            {
                x = wa.Left + marginX;
                y = wa.Bottom - bh - marginY;
            }
            else if (name == "bottom-center")
            {
                x = wa.Left + (wa.Width - bw) / 2;
                y = wa.Bottom - bh - marginY;
            }
            else if (name == "bottom-right-offset")
            {
                x = wa.Right - bw - (int)Math.Round(140.0 * _monitor.Scale);
                y = wa.Bottom - bh - marginY;
            }
            else if (name == "bottom-right")
            {
                x = wa.Right - bw - marginX;
                y = wa.Bottom - bh - marginY;
            }
            else if (name == "top-left")
            {
                x = wa.Left + marginX;
                y = wa.Top + marginY;
            }
            else if (name == "top-right")
            {
                x = wa.Right - bw - marginX;
                y = wa.Top + marginY;
            }

            SetCoords(Math.Max(wa.Left, x), Math.Max(wa.Top, y));
            SetStatus(string.Format("已预览预设坐标 ({0}, {1})，点击“保存为默认位置”生效。", (int)_numX.Value, (int)_numY.Value), false);
        }

        private void CaptureLiveStatusBar()
        {
            Rectangle rect;
            string detail;
            if (Win32Helper.TryCaptureLiveStatusBar(out rect, out detail))
            {
                SetCoords(rect.Left, rect.Top);
                SetStatus(string.Format("已捕获当前状态栏：X={0}, Y={1} ({2}x{3}, {4})", rect.Left, rect.Top, rect.Width, rect.Height, detail), false);
            }
            else
            {
                SetStatus(detail, true);
            }
        }

        private void OpenDragOverlay()
        {
            using (DragOverlayForm overlay = new DragOverlayForm(_monitor, (int)_numX.Value, (int)_numY.Value))
            {
                if (overlay.ShowDialog(this) == DialogResult.OK)
                {
                    SetCoords(overlay.SelectedX, overlay.SelectedY);
                    SetStatus(string.Format("已选定位置 ({0}, {1})，点击“保存为默认位置”写入配置。", overlay.SelectedX, overlay.SelectedY), false);
                }
            }
        }

        private void SavePosition()
        {
            int x = (int)_numX.Value;
            int y = (int)_numY.Value;

            try
            {
                PositionConfig cfg = KvConfigStore.SetPosition(_dataDir, x, y);
                string shmMsg;
                SharedMemoryConfig.TrySyncPosition(x, y, out shmMsg);

                string restartMsg = string.Empty;
                if (_chkAutoRestart.Checked)
                {
                    Win32Helper.RestartIFlyInput(_dataDir, out restartMsg);
                }

                RefreshState();
                SetStatus(string.Format("保存成功：X={0}, Y={1} (CRC=0x{2:X8})。{3} {4}", x, y, cfg.Crc32, shmMsg, restartMsg), false);
            }
            catch (Exception ex)
            {
                SetStatus("保存失败：" + ex.Message, true);
            }
        }

        private void ResetPosition()
        {
            try
            {
                PositionConfig cfg = KvConfigStore.ResetToDefault(_dataDir);
                string shmMsg;
                SharedMemoryConfig.TrySyncPosition(null, null, out shmMsg);

                string restartMsg = string.Empty;
                if (_chkAutoRestart.Checked)
                {
                    Win32Helper.RestartIFlyInput(_dataDir, out restartMsg);
                }

                RefreshState();
                SetStatus(string.Format("已恢复为讯飞输入法内置默认位置 (CRC=0x{0:X8})。{1} {2}", cfg.Crc32, shmMsg, restartMsg), false);
            }
            catch (Exception ex)
            {
                SetStatus("恢复默认失败：" + ex.Message, true);
            }
        }

        private void RestoreBackup()
        {
            try
            {
                PositionConfig cfg = KvConfigStore.RestoreBackup(_dataDir);
                string shmMsg;
                SharedMemoryConfig.TrySyncFromEntries(cfg.Entries, out shmMsg);

                string restartMsg = string.Empty;
                if (_chkAutoRestart.Checked)
                {
                    Win32Helper.RestartIFlyInput(_dataDir, out restartMsg);
                }

                RefreshState();
                SetStatus(string.Format("已从备份还原配置 (CRC=0x{0:X8})。{1} {2}", cfg.Crc32, shmMsg, restartMsg), false);
            }
            catch (Exception ex)
            {
                SetStatus("从备份还原失败：" + ex.Message, true);
            }
        }

        private void RestartOnly()
        {
            string msg;
            bool ok = Win32Helper.RestartIFlyInput(_dataDir, out msg);
            RefreshState();
            SetStatus(msg, !ok);
        }

        private void OpenDataDir()
        {
            try
            {
                if (Directory.Exists(_dataDir))
                {
                    Process.Start("explorer.exe", _dataDir);
                }
                else
                {
                    SetStatus("目录不存在：" + _dataDir, true);
                }
            }
            catch (Exception ex)
            {
                SetStatus("无法打开目录：" + ex.Message, true);
            }
        }

        private void SetStatus(string text, bool isError)
        {
            _lblStatus.Text = text;
            _lblStatus.ForeColor = isError ? Color.Firebrick : Color.FromArgb(25, 95, 50);
        }

        private Rectangle GetPreviewScreenRect()
        {
            Rectangle b = _monitor.Bounds;
            double pad = 10.0;
            double availW = _previewPanel.Width - pad * 2;
            double availH = _previewPanel.Height - pad * 2;
            double scale = Math.Min(availW / Math.Max(1, b.Width), availH / Math.Max(1, b.Height));
            int w = (int)Math.Round(b.Width * scale);
            int h = (int)Math.Round(b.Height * scale);
            int x = (_previewPanel.Width - w) / 2;
            int y = (_previewPanel.Height - h) / 2;
            return new Rectangle(x, y, w, h);
        }

        private void PreviewPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle scr = GetPreviewScreenRect();
            Rectangle bounds = _monitor.Bounds;
            Rectangle wa = _monitor.WorkingArea;
            double sx = (double)scr.Width / Math.Max(1, bounds.Width);
            double sy = (double)scr.Height / Math.Max(1, bounds.Height);

            using (SolidBrush screenBg = new SolidBrush(Color.FromArgb(252, 253, 255)))
            {
                g.FillRectangle(screenBg, scr);
            }
            using (Pen screenBorder = new Pen(Color.FromArgb(165, 178, 198), 1.5f))
            {
                g.DrawRectangle(screenBorder, scr);
            }

            // Draw taskbar region (bounds minus working area)
            if (wa.Bottom < bounds.Bottom)
            {
                int tbTop = scr.Top + (int)Math.Round((wa.Bottom - bounds.Top) * sy);
                Rectangle tbRect = new Rectangle(scr.Left + 1, tbTop, scr.Width - 2, scr.Bottom - tbTop - 1);
                using (SolidBrush tbBrush = new SolidBrush(Color.FromArgb(44, 52, 66)))
                {
                    g.FillRectangle(tbBrush, tbRect);
                }
            }

            int barX = scr.Left + (int)Math.Round(((int)_numX.Value - bounds.Left) * sx);
            int barY = scr.Top + (int)Math.Round(((int)_numY.Value - bounds.Top) * sy);
            int barW = Math.Max(18, (int)Math.Round(_monitor.EstimatedBarWidth * sx));
            int barH = Math.Max(6, (int)Math.Round(_monitor.EstimatedBarHeight * sy));

            barX = Math.Max(scr.Left + 1, Math.Min(barX, scr.Right - barW - 1));
            barY = Math.Max(scr.Top + 1, Math.Min(barY, scr.Bottom - barH - 1));

            Rectangle pill = new Rectangle(barX, barY, barW, barH);
            using (SolidBrush pillFill = new SolidBrush(Color.FromArgb(26, 115, 232)))
            {
                g.FillRectangle(pillFill, pill);
            }
            using (Pen pillBorder = new Pen(Color.FromArgb(15, 75, 165), 1.2f))
            {
                g.DrawRectangle(pillBorder, pill);
            }
        }

        private void PreviewPanel_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                PreviewPanel_MouseInteract(sender, e);
            }
        }

        private void PreviewPanel_MouseInteract(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            Rectangle scr = GetPreviewScreenRect();
            Rectangle bounds = _monitor.Bounds;
            Rectangle wa = _monitor.WorkingArea;
            double sx = (double)scr.Width / Math.Max(1, bounds.Width);
            double sy = (double)scr.Height / Math.Max(1, bounds.Height);

            int barW = _monitor.EstimatedBarWidth;
            int barH = _monitor.EstimatedBarHeight;

            int rawX = bounds.Left + (int)Math.Round((e.X - scr.Left) / sx) - barW / 2;
            int rawY = bounds.Top + (int)Math.Round((e.Y - scr.Top) / sy) - barH / 2;

            int maxX = Math.Max(wa.Left, wa.Right - barW);
            int maxY = Math.Max(wa.Top, wa.Bottom - barH);
            int clampedX = Math.Max(wa.Left, Math.Min(rawX, maxX));
            int clampedY = Math.Max(wa.Top, Math.Min(rawY, maxY));

            SetCoords(clampedX, clampedY);
        }
    }
}
