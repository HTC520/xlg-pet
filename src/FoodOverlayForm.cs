using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    public class FoodOverlayForm : Form
    {
        private readonly Timer _followTimer;
        private Rectangle _validCenterBounds;
        private EmoteType _foodType = EmoteType.Hay;
        private int _scale = 3;
        private bool _following;
        private Point _currentCenter;

        public event Action<Point, EmoteType> FoodPlaced;
        public event Action PlacementCancelled;

        public bool IsPlaced { get; private set; }
        // 跟随鼠标的放置阶段：这是用户主动交互，必须能点，允许临时置顶。
        public bool IsPlacing { get { return _following; } }
        public EmoteType FoodType { get { return _foodType; } }
        public Point PlacedCenter { get { return _currentCenter; } }

        // 显示 / 放置结束后通知 PetWindow 重新套用统一 Z 序。
        public Action ZOrderRefresh { get; set; }

        public FoodOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // 层级由 PetWindow 统一决定；放置预览期间会临时置顶以保证可点击。
            TopMost = false;

            _followTimer = new Timer();
            _followTimer.Interval = 25;
            _followTimer.Tick += OnFollowTick;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= LayeredWindowHelper.WS_EX_LAYERED
                            | LayeredWindowHelper.WS_EX_TOOLWINDOW
                            | LayeredWindowHelper.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public void BeginPlacement(EmoteType food, int petScale, Rectangle validCenterBounds)
        {
            _foodType = food;
            // 预览用足够大的缩放，保证窗口有可点击面积；32×32 是素材规格，不是显示尺寸。
            _scale = Math.Max(3, petScale - 1);
            _validCenterBounds = validCenterBounds;
            _following = true;
            IsPlaced = false;

            if (!Visible) Show();
            LayeredWindowHelper.SetClickThrough(Handle, false);
            if (ZOrderRefresh != null) ZOrderRefresh();

            UpdateToCursor();
            _followTimer.Start();
        }

        public void ClearFood()
        {
            _following = false;
            IsPlaced = false;
            _followTimer.Stop();
            if (Visible) Hide();
            if (ZOrderRefresh != null) ZOrderRefresh();
        }

        private void OnFollowTick(object sender, EventArgs e)
        {
            if (_following)
            {
                UpdateToCursor();
            }
        }

        private void UpdateToCursor()
        {
            Point mouse = Control.MousePosition;
            int cx = Math.Max(_validCenterBounds.Left, Math.Min(_validCenterBounds.Right, mouse.X));
            int cy = Math.Max(_validCenterBounds.Top, Math.Min(_validCenterBounds.Bottom, mouse.Y));
            _currentCenter = new Point(cx, cy);
            RenderFood();
        }

        private void RenderFood()
        {
            Bitmap src = PixelSprites.GetEmote(_foodType);
            int w = src.Width * _scale + 8;
            int h = src.Height * _scale + 10;

            using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // Soft shadow on ground
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(75, 25, 18, 10)))
                {
                    g.FillEllipse(shadow, 4, h - 8, w - 8, 6);
                }

                g.DrawImage(src, 4, 2, src.Width * _scale, src.Height * _scale);
                LayeredWindowHelper.ApplyBitmap(Handle, canvas, _currentCenter.X - w / 2, _currentCenter.Y - h / 2,
                    (byte)(_following ? 220 : 255));
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_following) return;

            if (e.Button == MouseButtons.Left)
            {
                _following = false;
                IsPlaced = true;
                _followTimer.Stop();
                LayeredWindowHelper.SetClickThrough(Handle, true);
                RenderFood();
                if (FoodPlaced != null) FoodPlaced(_currentCenter, _foodType);
                if (ZOrderRefresh != null) ZOrderRefresh();
            }
            else if (e.Button == MouseButtons.Right)
            {
                ClearFood();
                if (PlacementCancelled != null) PlacementCancelled();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _followTimer.Stop();
                _followTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
