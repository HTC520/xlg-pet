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
        private readonly Timer _dismissTimer;
        private Rectangle _validCenterBounds;
        private EmoteType _foodType = EmoteType.Hay;
        private int _scale = 3;
        private bool _following;
        private bool _dismissing;
        private float _foodScaleFactor = 1f;
        private Point _currentCenter;

        public event Action<Point, EmoteType> FoodPlaced;
        public event Action PlacementCancelled;
        // 预览跟随光标时通知宠物转头；残骸淡出结束时通知清理引用。
        public event Action<Point> PreviewMoved;
        public event Action FoodDismissed;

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

            _dismissTimer = new Timer();
            _dismissTimer.Interval = 300;
            _dismissTimer.Tick += OnDismissTick;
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
            _dismissing = false;
            _foodScaleFactor = 1f;
            IsPlaced = false;
            _dismissTimer.Stop();

            if (!Visible) Show();
            LayeredWindowHelper.SetClickThrough(Handle, false);
            if (ZOrderRefresh != null) ZOrderRefresh();

            UpdateToCursor();
            _followTimer.Start();
        }

        public void ClearFood()
        {
            _following = false;
            _dismissing = false;
            _dismissTimer.Stop();
            _foodScaleFactor = 1f;
            IsPlaced = false;
            _followTimer.Stop();
            if (Visible) Hide();
            if (ZOrderRefresh != null) ZOrderRefresh();
        }

        // 分层窗口的鼠标命中基于 alpha：alpha=0 的像素会穿透。辣椒/胡萝卜这类
        // 图片非透明区域只占 22%~32%，点在透明处就会「放置不了」。预览阶段铺一层
        // 肉眼不可见的最低 alpha 底色，让整个窗口都可点击；放置完成后再设为穿透。
        public const byte ClickHitAlpha = 8;

        // 每吃一口把桌面食物缩一档：100% → 75% → 50% → 25%。
        // 纯函数便于 --self-test 校验逐口进度。
        public static float ResolveFoodScale(int bitesEaten, int totalBites)
        {
            int total = Math.Max(1, totalBites);
            float remain = 1f - (float)Math.Max(0, Math.Min(bitesEaten, total)) / total;
            return Math.Max(0.25f, remain);
        }

        public void SetFoodProgress(int bitesEaten, int totalBites)
        {
            if (!IsPlaced || _dismissing) return;
            _foodScaleFactor = ResolveFoodScale(bitesEaten, totalBites);
            RenderFood();
        }

        // 参考项目：吃完后食物变「残骸」停留 300ms 再消失，而不是瞬间不见。
        public void BeginDismiss()
        {
            if (!IsPlaced || _dismissing) return;
            _following = false;
            _dismissing = true;
            _followTimer.Stop();
            RenderFood();
            _dismissTimer.Start();
        }

        private void OnDismissTick(object sender, EventArgs e)
        {
            _dismissTimer.Stop();
            _dismissing = false;
            ClearFood();
            if (FoodDismissed != null) FoodDismissed();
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
            if (PreviewMoved != null) PreviewMoved(_currentCenter);
        }

        private void RenderFood()
        {
            Bitmap src = PixelSprites.GetEmote(_foodType);
            // 窗口尺寸保持恒定，只缩放内部内容，逐口缩小时窗口不会跳动、也不会变得点不到。
            int w = src.Width * _scale + 8;
            int h = src.Height * _scale + 10;

            using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                // 跟随鼠标的预览阶段：整窗铺一层极低 alpha，透明区域也能接收点击，
                // 否则辣椒(22%)/胡萝卜(32%)这类细长素材大量透明像素会穿透鼠标。
                if (_following)
                {
                    using (SolidBrush hit = new SolidBrush(Color.FromArgb(ClickHitAlpha, 0, 0, 0)))
                    {
                        g.FillRectangle(hit, 0, 0, w, h);
                    }
                }
                else
                {
                    g.Clear(Color.Transparent);
                }
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // Soft shadow on ground
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(75, 25, 18, 10)))
                {
                    g.FillEllipse(shadow, 4, h - 8, w - 8, 6);
                }

                if (_dismissing)
                {
                    // 残骸：几粒碎屑，比整颗食物低一档透明度，停留 300ms 后随窗口一起消失。
                    using (SolidBrush crumb = new SolidBrush(Color.FromArgb(190, 176, 116, 54)))
                    {
                        g.FillRectangle(crumb, w / 2 - 10, h / 2 - 2, 5, 4);
                        g.FillRectangle(crumb, w / 2 + 3, h / 2 - 5, 4, 4);
                        g.FillRectangle(crumb, w / 2 - 2, h / 2 + 4, 4, 3);
                    }
                    using (SolidBrush crumb2 = new SolidBrush(Color.FromArgb(160, 214, 172, 92)))
                    {
                        g.FillRectangle(crumb2, w / 2 + 8, h / 2 + 2, 3, 3);
                        g.FillRectangle(crumb2, w / 2 - 7, h / 2 + 6, 3, 2);
                    }
                }
                else
                {
                    int cw = Math.Max(4, (int)Math.Round(src.Width * _scale * _foodScaleFactor));
                    int ch = Math.Max(4, (int)Math.Round(src.Height * _scale * _foodScaleFactor));
                    g.DrawImage(src, (w - cw) / 2, (h - ch) / 2, cw, ch);
                }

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
                _dismissTimer.Stop();
                _dismissTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
