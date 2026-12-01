using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IFlyImePositioner
{
    /// <summary>
    /// Frameless topmost pill window matching the physical size of iFlyIME's status bar,
    /// accompanied by a compact floating action bar for easy mouse or keyboard confirmation.
    /// </summary>
    public sealed class DragOverlayForm : Form
    {
        private readonly MonitorInfo _monitor;
        private readonly Form _helperBar;
        private readonly Label _helperLabel;
        private bool _dragging;
        private Point _dragStartScreen;
        private Point _formStartPos;

        public int SelectedX { get; private set; }
        public int SelectedY { get; private set; }

        public DragOverlayForm(MonitorInfo monitor, int initialX, int initialY)
        {
            _monitor = monitor;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Opacity = 0.94;
            BackColor = Color.FromArgb(245, 250, 255);
            Cursor = Cursors.SizeAll;

            int barW = _monitor.EstimatedBarWidth;
            int barH = _monitor.EstimatedBarHeight;
            Size = new Size(barW, barH);

            Point clamped = ClampToWorkingArea(initialX, initialY);
            Location = clamped;
            SelectedX = clamped.X;
            SelectedY = clamped.Y;

            _helperBar = new Form();
            _helperBar.FormBorderStyle = FormBorderStyle.None;
            _helperBar.StartPosition = FormStartPosition.Manual;
            _helperBar.ShowInTaskbar = false;
            _helperBar.TopMost = true;
            _helperBar.BackColor = Color.FromArgb(32, 36, 44);
            _helperBar.ForeColor = Color.White;
            _helperBar.Font = new Font("Microsoft YaHei UI", 8.5f);
            _helperBar.Size = new Size(340, 32);

            _helperLabel = new Label();
            _helperLabel.AutoSize = false;
            _helperLabel.Location = new Point(8, 0);
            _helperLabel.Size = new Size(216, 32);
            _helperLabel.TextAlign = ContentAlignment.MiddleLeft;
            _helperBar.Controls.Add(_helperLabel);

            Button btnOk = new Button();
            btnOk.Text = "确认";
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.BackColor = Color.FromArgb(26, 115, 232);
            btnOk.ForeColor = Color.White;
            btnOk.Location = new Point(228, 4);
            btnOk.Size = new Size(50, 24);
            btnOk.Cursor = Cursors.Hand;
            btnOk.Click += delegate
            {
                ConfirmAndClose();
            };
            _helperBar.Controls.Add(btnOk);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.BackColor = Color.FromArgb(72, 78, 90);
            btnCancel.ForeColor = Color.White;
            btnCancel.Location = new Point(282, 4);
            btnCancel.Size = new Size(50, 24);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += delegate
            {
                CancelAndClose();
            };
            _helperBar.Controls.Add(btnCancel);

            UpdateHelperBar();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _helperBar.Show(this);
            UpdateHelperBar();
            Activate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_helperBar != null && !_helperBar.IsDisposed)
            {
                _helperBar.Close();
                _helperBar.Dispose();
            }
            base.OnFormClosed(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStartScreen = Cursor.Position;
                _formStartPos = Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point cur = Cursor.Position;
                int nx = _formStartPos.X + (cur.X - _dragStartScreen.X);
                int ny = _formStartPos.Y + (cur.Y - _dragStartScreen.Y);
                MoveTo(nx, ny);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            ConfirmAndClose();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = e.Shift ? 10 : 1;
            if (e.KeyCode == Keys.Enter)
            {
                ConfirmAndClose();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                CancelAndClose();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Left)
            {
                MoveTo(Location.X - step, Location.Y);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                MoveTo(Location.X + step, Location.Y);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                MoveTo(Location.X, Location.Y - step);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                MoveTo(Location.X, Location.Y + step);
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(242, 248, 255)))
            {
                g.FillRectangle(bg, r);
            }
            using (Pen border = new Pen(Color.FromArgb(26, 115, 232), 2f))
            {
                g.DrawRectangle(border, r);
            }

            string label = string.Format("讯飞状态栏 ({0}, {1})", Location.X, Location.Y);
            using (Font f = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
            using (SolidBrush fg = new SolidBrush(Color.FromArgb(20, 75, 160)))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(label, f, fg, new RectangleF(0, 0, Width, Height), sf);
            }
        }

        private void MoveTo(int x, int y)
        {
            Point clamped = ClampToWorkingArea(x, y);
            Location = clamped;
            SelectedX = clamped.X;
            SelectedY = clamped.Y;
            Invalidate();
            UpdateHelperBar();
        }

        private Point ClampToWorkingArea(int x, int y)
        {
            Rectangle wa = _monitor.WorkingArea;
            int maxX = Math.Max(wa.Left, wa.Right - Width);
            int maxY = Math.Max(wa.Top, wa.Bottom - Height);
            int cx = Math.Max(wa.Left, Math.Min(x, maxX));
            int cy = Math.Max(wa.Top, Math.Min(y, maxY));
            return new Point(cx, cy);
        }

        private void UpdateHelperBar()
        {
            if (_helperBar == null || _helperBar.IsDisposed)
            {
                return;
            }

            _helperLabel.Text = string.Format("X={0}, Y={1} | 方向键微调 | Enter确认", Location.X, Location.Y);

            Rectangle wa = _monitor.WorkingArea;
            int hx = Location.X + Width - _helperBar.Width;
            if (hx < wa.Left + 4)
            {
                hx = wa.Left + 4;
            }
            if (hx + _helperBar.Width > wa.Right - 4)
            {
                hx = wa.Right - _helperBar.Width - 4;
            }

            int hy = Location.Y - _helperBar.Height - 6;
            if (hy < wa.Top + 4)
            {
                hy = Location.Y + Height + 6;
            }
            _helperBar.Location = new Point(hx, hy);
        }

        private void ConfirmAndClose()
        {
            SelectedX = Location.X;
            SelectedY = Location.Y;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void CancelAndClose()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
