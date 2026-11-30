using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    public class SpeechBubbleForm : Form
    {
        private readonly Timer _fadeTimer;
        private string _message = string.Empty;
        private int _lifeTicks;
        private byte _opacity = 255;
        private Point _anchorTopCenter;
        private Bitmap _cachedBitmap;

        public SpeechBubbleForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // 不再硬编码 TopMost：气泡必须跟随「窗口置顶」/「全屏游戏让位」的统一层级，
            // 否则关掉置顶后气泡仍会浮在全屏游戏上方。
            TopMost = false;

            _fadeTimer = new Timer();
            _fadeTimer.Interval = 50;
            _fadeTimer.Tick += OnFadeTick;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= LayeredWindowHelper.WS_EX_LAYERED
                            | LayeredWindowHelper.WS_EX_TOOLWINDOW
                            | LayeredWindowHelper.WS_EX_NOACTIVATE
                            | LayeredWindowHelper.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        // 气泡底边与锚点的垂直间距；按键气泡避让对白时复用同一套几何。
        public const int AnchorGap = 4;

        // 按键气泡沿用对白木框样式，只切换为更紧凑的尺寸。
        public bool Compact { get; set; }

        // 气泡窗口刚显示时，请 PetWindow 重新套用统一 Z 序（WinForms Show 会重置层级）。
        public Action ZOrderRefresh { get; set; }

        // 当前气泡像素高度（未渲染时为 0），供上层气泡计算堆叠位置。
        public int BubbleHeight
        {
            get { return _cachedBitmap == null ? 0 : _cachedBitmap.Height; }
        }

        public void ShowMessage(string text, Point anchorTopCenter, int durationMs = 3600)
        {
            if (string.IsNullOrEmpty(text)) return;

            _message = text;
            _anchorTopCenter = anchorTopCenter;
            _lifeTicks = Math.Max(20, durationMs / _fadeTimer.Interval);
            _opacity = 255;

            RebuildBubbleBitmap();
            if (!Visible)
            {
                Show();
            }
            if (ZOrderRefresh != null) ZOrderRefresh();
            RenderAtAnchor();
            _fadeTimer.Start();
        }

        public void UpdateAnchor(Point anchorTopCenter)
        {
            _anchorTopCenter = anchorTopCenter;
            if (Visible && _cachedBitmap != null)
            {
                RenderAtAnchor();
            }
        }

        private void OnFadeTick(object sender, EventArgs e)
        {
            _lifeTicks--;
            if (_lifeTicks <= 0)
            {
                _fadeTimer.Stop();
                Hide();
                return;
            }

            if (_lifeTicks < 10)
            {
                _opacity = (byte)(_lifeTicks * 25);
                RenderAtAnchor();
            }
        }

        private void RebuildBubbleBitmap()
        {
            if (_cachedBitmap != null)
            {
                _cachedBitmap.Dispose();
                _cachedBitmap = null;
            }
            _cachedBitmap = Compact ? RenderCompactBubble(_message) : RenderBubble(_message);
        }

        // 对白气泡：保持原有木框尺寸和字号。
        public static Bitmap RenderBubble(string message)
        {
            return RenderBubbleInternal(message, false);
        }

        // 按键气泡：同一套木框/配色，但缩小字号、留白和最小尺寸。
        public static Bitmap RenderCompactBubble(string message)
        {
            return RenderBubbleInternal(message, true);
        }

        private static Bitmap RenderBubbleInternal(string message, bool compact)
        {
            float fontSize = compact ? 8.25f : 9.5f;
            int maxTextWidth = compact ? 120 : 230;
            int padX = compact ? 7 : 14;
            int padY = compact ? 4 : 10;
            int tailH = compact ? 5 : 8;
            int minWidth = compact ? 40 : 90;
            int minBoxHeight = compact ? 22 : 36;
            int shadowOffset = compact ? 2 : 3;
            int innerInset = compact ? 3 : 4;
            int tailHalfWidth = compact ? 5 : 7;
            int tailInnerHalfWidth = compact ? 3 : 5;
            int tailInnerBaseOffset = compact ? 3 : 4;
            int tailInnerTipOffset = compact ? 3 : 4;

            using (Font font = new Font("Microsoft YaHei", fontSize, FontStyle.Bold))
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics gMeasure = Graphics.FromImage(tmp))
            {
                gMeasure.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                SizeF textSize = gMeasure.MeasureString(message, font, maxTextWidth);

                int w = Math.Max(minWidth, (int)Math.Ceiling(textSize.Width) + padX * 2);
                int h = Math.Max(minBoxHeight, (int)Math.Ceiling(textSize.Height) + padY * 2) + tailH;

                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                    int boxH = h - tailH;

                    // Soft drop shadow
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(65, 30, 15, 5)))
                    {
                        g.FillRectangle(shadow, shadowOffset, shadowOffset,
                            w - shadowOffset - 1, boxH - 1);
                    }

                    // Outer dark wood border
                    using (SolidBrush outerWood = new SolidBrush(ColorTranslator.FromHtml("#592A0E")))
                    {
                        g.FillRectangle(outerWood, 1, 0, w - 3, boxH);
                        g.FillRectangle(outerWood, 0, 1, w - 1, boxH - 2);
                    }

                    // Mid wood rim
                    using (SolidBrush midWood = new SolidBrush(ColorTranslator.FromHtml("#9E5524")))
                    {
                        g.FillRectangle(midWood, 2, 2, w - 5, boxH - 4);
                    }

                    // Inner warm parchment
                    using (SolidBrush parchment = new SolidBrush(ColorTranslator.FromHtml("#FCD89D")))
                    {
                        g.FillRectangle(parchment, innerInset, innerInset,
                            w - innerInset * 2 - 1, boxH - innerInset * 2);
                    }

                    // Inner light bevel
                    using (Pen highlight = new Pen(ColorTranslator.FromHtml("#FFEAC2"), 1))
                    {
                        g.DrawLine(highlight, innerInset, innerInset,
                            w - innerInset - 2, innerInset);
                        g.DrawLine(highlight, innerInset, innerInset,
                            innerInset, boxH - innerInset - 1);
                    }

                    // Speech pointer tail
                    int cx = w / 2;
                    using (SolidBrush outerWood = new SolidBrush(ColorTranslator.FromHtml("#592A0E")))
                    using (SolidBrush parchment = new SolidBrush(ColorTranslator.FromHtml("#FCD89D")))
                    {
                        Point[] outerTri =
                        {
                            new Point(cx - tailHalfWidth, boxH - 2),
                            new Point(cx + tailHalfWidth, boxH - 2),
                            new Point(cx, h - 1)
                        };
                        Point[] innerTri =
                        {
                            new Point(cx - tailInnerHalfWidth, boxH - tailInnerBaseOffset),
                            new Point(cx + tailInnerHalfWidth, boxH - tailInnerBaseOffset),
                            new Point(cx, h - tailInnerTipOffset)
                        };
                        g.FillPolygon(outerWood, outerTri);
                        g.FillPolygon(parchment, innerTri);
                    }

                    // Text
                    using (SolidBrush textBrush = new SolidBrush(ColorTranslator.FromHtml("#4A220A")))
                    {
                        RectangleF rect = new RectangleF(padX, padY,
                            w - padX * 2, boxH - padY * 2 + 2);
                        StringFormat sf = new StringFormat
                        {
                            Alignment = StringAlignment.Center,
                            LineAlignment = StringAlignment.Center
                        };
                        g.DrawString(message, font, textBrush, rect, sf);
                    }
                }

                return bmp;
            }
        }

        private void RenderAtAnchor()
        {
            if (_cachedBitmap == null || IsDisposed) return;

            Screen scr = Screen.FromPoint(_anchorTopCenter);
            int x = _anchorTopCenter.X - _cachedBitmap.Width / 2;
            int y = _anchorTopCenter.Y - _cachedBitmap.Height - AnchorGap;

            if (x < scr.WorkingArea.Left + 4) x = scr.WorkingArea.Left + 4;
            if (x + _cachedBitmap.Width > scr.WorkingArea.Right - 4)
                x = scr.WorkingArea.Right - _cachedBitmap.Width - 4;
            if (y < scr.WorkingArea.Top + 4) y = _anchorTopCenter.Y + 4;

            LayeredWindowHelper.ApplyBitmap(Handle, _cachedBitmap, x, y, _opacity);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fadeTimer.Stop();
                _fadeTimer.Dispose();
                if (_cachedBitmap != null) _cachedBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
