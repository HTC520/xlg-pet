using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    public class FloatingParticle
    {
        public EmoteType Emote;
        public string Text;
        public float OffsetX;
        public float OffsetY;
        public float VelY;
        public int Life;
        public int MaxLife;
    }

    public class PetWindow : Form
    {
        private enum AIState
        {
            Idle,
            Walk,
            Happy,
            Sleep,
            Drag,
            Fall,
            Eat,
            KeyboardDance,
            Flee,
            FeedApproach,
            Action
        }

        public PetConfig Config { get; private set; }
        public InputStats Stats { get; private set; }

        private readonly Timer _tickTimer;
        private readonly Timer _breakTimer;
        private readonly Timer _zOrderTimer;
        private readonly SpeechBubbleForm _bubble;
        private readonly SpeechBubbleForm _keyBubble; // 按键气泡：与对白共用同一套木框样式
        private readonly FoodOverlayForm _foodOverlay;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _appIcon;
        private readonly ContextMenuStrip _menu;
        private readonly InputMonitor _inputMonitor;
        private StatusCardForm _statusCard;
        private InputStatsForm _statsForm;
        private SettingsForm _settingsForm;
        private FurnaceForm _furnaceForm;
        private PetAction _forcedAction = PetAction.Idle;
        private int _actionFrame;
        private readonly Random _rng = new Random();
        private readonly List<FloatingParticle> _particles = new List<FloatingParticle>();

        private AIState _state = AIState.Idle;
        private int _stateTicksRemaining = 60;
        private int _animCounter;
        private int _danceTicksRemaining;
        private int _danceBeatFrame;
        private int _activeKeySlot;
        private int _statsSaveCounter;
        private bool _facingLeft;
        private float _posX;
        private float _posY;
        private float _velY;
        private float _walkDirX = 1f;
        private float _walkDirY;
        private float _fleeDirX = 1f;
        private float _fleeDirY;

        // 右键菜单打开期间暂停“按键字符气泡”：气泡 Show 的瞬间会抢走菜单的鼠标捕获，
        // 导致菜单项第一次点击丢失、需要点两次。
        private bool _menuOpen;

        // 全屏游戏让位状态：检测到前台无边框全屏窗口时，把本进程所有窗口排到它后面。
        private bool _fullscreenYield;
        private IntPtr _fullscreenHwnd;
        private int _zOrderHeartbeat;

        private bool _isMouseDown;
        private bool _didDrag;
        private bool _holdTriggered;
        private int _holdTicks;
        private float _rapidDragScore;
        private int _dizzyCooldown;
        private Point _mouseDownScreen;
        private Point _lastDragScreen;
        private Point _dragStartForm;

        private Point _foodTargetCenter;
        private EmoteType _pendingFoodType = EmoteType.Hay;
        private int _feedApproachTimeout;
        // L 形靠近时当前 tick 的实际位移，朝向必须跟着它走，不能用残留的漫步方向。
        private float _feedMoveX;
        private float _feedMoveY;
        // 追食物时锁定的阶段：0=先走 X 轴 / 1=先走 Y 轴。旧实现每 tick 重算
        // 「哪个轴更远」，两轴距离接近时会在 X/Y 之间反复横跳，方向帧每帧翻转 → 走路闪烁。
        private int _feedAxis;
        private float _feedBeakX;   // 嘴部偏移在进场时固定，避免接近目标时符号来回翻转
        private int _feedFacing;    // 本阶段稳定朝向，只在阶段切换时更新一次
        private bool _foodOnDesk;
        private bool _placedFoodActive;
        private bool _feedPreviewActive;
        private Point _previewFoodCenter;

        // 进食阶段机：一口 = 动物 4 帧啄食 800ms / 人物四段分镜 1600ms。
        private int _biteTotal;
        private int _bitesRemaining;
        private int _biteIndex;
        private int _eatTicksInBite;
        private bool _eatSequenceActive;
        private int _bitePointsPerBite;
        private int _bitePointsLast;

        private const int AnimalBiteTicks = 16; // 20FPS 下 4 帧 × 200ms
        private const int HumanBiteTicks = 32;  // 取出/举到嘴边/咀嚼/咽下 共 1600ms
        private const float FeedTolerance = 4f; // 参考项目的紧公差

        private const int CanvasPadX = 24;
        private const int CanvasPadTop = 44;
        private const int CanvasPadBottom = 10;

        // 托盘菜单使用的食物清单（含真实素材与原有特殊食物）。
        private static readonly KeyValuePair<EmoteType, string>[] FoodList =
        {
            new KeyValuePair<EmoteType, string>(EmoteType.Hay, "🌾 干草"),
            new KeyValuePair<EmoteType, string>(EmoteType.Parsnip, "🥕 防风草"),
            new KeyValuePair<EmoteType, string>(EmoteType.Carrot, "🥕 胡萝卜"),
            new KeyValuePair<EmoteType, string>(EmoteType.Strawberry, "🍓 草莓"),
            new KeyValuePair<EmoteType, string>(EmoteType.Broccoli, "🥦 西兰花"),
            new KeyValuePair<EmoteType, string>(EmoteType.Corn, "🌽 玉米"),
            new KeyValuePair<EmoteType, string>(EmoteType.HotPepper, "🌶️ 辣椒"),
            new KeyValuePair<EmoteType, string>(EmoteType.Starfruit, "⭐ 星之果实切片"),
            new KeyValuePair<EmoteType, string>(EmoteType.Wheat, "🌾 小麦"),
            new KeyValuePair<EmoteType, string>(EmoteType.GiantCauliflower, "🥬 巨型花椰菜"),
            new KeyValuePair<EmoteType, string>(EmoteType.GiantMelon, "🍈 巨型甜瓜"),
            new KeyValuePair<EmoteType, string>(EmoteType.GiantPowdermelon, "🍉 巨型粉红瓜"),
            new KeyValuePair<EmoteType, string>(EmoteType.GiantPumpkin, "🎃 巨型南瓜"),
            new KeyValuePair<EmoteType, string>(EmoteType.GiantQiFruit, "🔮 巨型齐果"),
            new KeyValuePair<EmoteType, string>(EmoteType.VoidMayo, "🖤 虚空蛋黄酱"),
            new KeyValuePair<EmoteType, string>(EmoteType.Stardrop, "★ 星之果实")
        };

        public PetWindow()
        {
            // 应用图标用杨桃；托盘小图标仍由 UpdateTrayIcon() 按当前宠物生成。
            _appIcon = LoadAppIcon();
            if (_appIcon != null) Icon = _appIcon;

            Config = PetConfig.Load();
            Stats = InputStats.Load();
            RetroAudio.Enabled = Config.SoundEnabled;
            PetVoice.Enabled = Config.AnimalVoiceEnabled;

            _inputMonitor = new InputMonitor();
            _inputMonitor.Install();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            _bubble = new SpeechBubbleForm();
            _keyBubble = new SpeechBubbleForm();
            _keyBubble.Compact = true;
            _foodOverlay = new FoodOverlayForm();
            _foodOverlay.FoodPlaced += OnFoodPlaced;
            _foodOverlay.PreviewMoved += OnFoodPreviewMoved;
            _foodOverlay.FoodDismissed += () => { _placedFoodActive = false; };
            _foodOverlay.PlacementCancelled += () =>
            {
                AbortEating();
                _placedFoodActive = false;
                ShowSpeech("取消放置食物啦~", 1800);
            };

            // 辅助窗口显示/放置结束时，重新套用统一 Z 序（WinForms Show 会重置层级）。
            _bubble.ZOrderRefresh = ApplyZOrderToAll;
            _keyBubble.ZOrderRefresh = ApplyZOrderToAll;
            _foodOverlay.ZOrderRefresh = ApplyZOrderToAll;

            _menu = BuildContextMenu();
            _trayIcon = new NotifyIcon
            {
                Visible = true,
                Text = "星露谷桌面宠物 - " + PixelSprites.GetPetDisplayName(Config.Pet),
                ContextMenuStrip = _menu
            };
            UpdateTrayIcon();
            // Windows 托盘菜单弹出时若本进程不在前台，第一次点击只会激活菜单窗口，
            // 需要点第二次才触发 Click。右键按下时先抢前台，保证首次点击就能命中。
            _trayIcon.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Right) ForceForegroundWindow(Handle);
            };
            _trayIcon.DoubleClick += (s, e) =>
            {
                if (!Visible)
                {
                    ToggleVisibility();
                }
                else
                {
                    OpenStatusCard();
                }
            };

            // Place pet on screen
            Screen scr = Screen.PrimaryScreen;
            int spritePx = 16 * Config.Scale;
            if (Config.LastX >= scr.WorkingArea.Left - CanvasPadX &&
                Config.LastX <= scr.WorkingArea.Right - spritePx &&
                Config.LastY >= scr.WorkingArea.Top - CanvasPadTop &&
                Config.LastY <= scr.WorkingArea.Bottom - spritePx)
            {
                _posX = Config.LastX;
                _posY = Config.LastY;
            }
            else
            {
                _posX = scr.WorkingArea.Right - GetWindowWidth() - 60;
                _posY = scr.WorkingArea.Bottom - GetFloorOffsetY();
            }

            _tickTimer = new Timer();
            _tickTimer.Interval = 50; // 20 FPS
            _tickTimer.Tick += OnTick;
            _tickTimer.Start();

            _breakTimer = new Timer();
            _breakTimer.Tick += OnBreakReminder;
            ConfigureBreakTimer();

            // 每 0.5 秒检查一次前台窗口是否是无边框全屏（例如 LOL 无边框模式）。
            _zOrderTimer = new Timer();
            _zOrderTimer.Interval = 500;
            _zOrderTimer.Tick += OnZOrderTick;
            _zOrderTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= LayeredWindowHelper.WS_EX_LAYERED | LayeredWindowHelper.WS_EX_TOOLWINDOW;
                // 不再在创建时写死 WS_EX_TOPMOST：句柄重建会把「不置顶/全屏让位」又变回置顶。
                // 所有窗口的层级统一由 ApplyZOrderToAll() 通过 SetWindowPos 设置。
                if (Config != null && Config.ClickThrough)
                {
                    cp.ExStyle |= LayeredWindowHelper.WS_EX_TRANSPARENT;
                }
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyZOrderToAll();
            LayeredWindowHelper.SetClickThrough(Handle, Config.ClickThrough);
            RenderFrame();
            ShowSpeech("你好呀！在星露谷的微风里一起工作吧~ ♪", 4000);
        }

        // 当前是否应当置顶：配置开启置顶 且 没有正在为全屏游戏让位。
        private bool EffectiveTopMost
        {
            get { return WindowZOrder.ShouldBeTopMost(Config.TopMost, _fullscreenYield); }
        }

        public bool IsYieldingToFullscreen { get { return _fullscreenYield; } }

        /// <summary>
        /// 把主窗口和所有辅助窗口（对白气泡、按键气泡、食物、日记/统计/设置/熔炉）
        /// 统一套用同一个层级。这是「窗口置顶」开关真正作用于全部窗口的唯一入口。
        /// </summary>
        public void ApplyZOrderToAll()
        {
            bool topMost = EffectiveTopMost;
            IntPtr behind = _fullscreenYield ? _fullscreenHwnd : IntPtr.Zero;

            if (IsHandleCreated) WindowZOrder.Apply(Handle, topMost, behind);
            ApplyZOrderTo(_bubble, topMost, behind);
            ApplyZOrderTo(_keyBubble, topMost, behind);

            // 跟随鼠标的放置预览属于用户主动交互，临时置顶保证能点到；
            // 一旦放下或取消（IsPlacing=false）立刻回到统一层级。
            if (_foodOverlay != null && !_foodOverlay.IsDisposed && _foodOverlay.IsHandleCreated)
            {
                bool placing = _foodOverlay.IsPlacing;
                WindowZOrder.Apply(_foodOverlay.Handle, placing || topMost,
                    placing ? IntPtr.Zero : behind);
                // 参考项目：进食期间食物留在桌面，但宠物本体必须盖在食物之上。
                if (_foodOverlay.IsPlaced && !placing && IsHandleCreated)
                {
                    WindowZOrder.PlaceAbove(Handle, _foodOverlay.Handle);
                }
            }

            ApplyZOrderTo(_statusCard, topMost, behind);
            ApplyZOrderTo(_statsForm, topMost, behind);
            ApplyZOrderTo(_settingsForm, topMost, behind);
            ApplyZOrderTo(_furnaceForm, topMost, behind);
        }

        private static void ApplyZOrderTo(Form form, bool topMost, IntPtr behind)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            WindowZOrder.Apply(form.Handle, topMost, behind);
        }

        // 前台出现盖满整块屏幕的窗口（无边框全屏游戏、全屏播放器等）时自动让位。
        private void OnZOrderTick(object sender, EventArgs e)
        {
            if (_menuOpen) return; // 菜单弹出期间保持当前层级，避免菜单层级抖动

            IntPtr fs = Config.AvoidFullscreen
                ? WindowZOrder.FindForegroundFullscreenWindow()
                : IntPtr.Zero;
            bool yield = WindowZOrder.ShouldYieldToFullscreen(
                Config.AvoidFullscreen, _menuOpen, fs != IntPtr.Zero);

            bool changed = (yield != _fullscreenYield) || (yield && fs != _fullscreenHwnd);
            _fullscreenYield = yield;
            _fullscreenHwnd = yield ? fs : IntPtr.Zero;
            if (!changed) return;

            if (yield)
            {
                // 打游戏时暂停按键字符气泡，避免任何视觉/输入干扰。
                _keyBubble.Hide();
                _keyTextDirty = false;
                _pendingKeyText = null;
            }
            ApplyZOrderToAll();
        }

        public string GetStateLabel()
        {
            if (_fullscreenYield) return "全屏游戏让位中（不打扰）";
            switch (_state)
            {
                case AIState.Walk: return Config.FreeRoam ? "在桌面自由漫步中" : "正在任务栏散步";
                case AIState.Happy: return "开心雀跃中！";
                case AIState.Sleep: return "打盹休息中 Zzz";
                case AIState.Drag: return "被提起来啦";
                case AIState.Fall: return "自由落体中！";
                case AIState.Eat: return "大口吃零食中~";
                case AIState.KeyboardDance: return "跟着按键冒出字符气泡！";
                case AIState.Flee: return "受惊逃跑中 🏃";
                case AIState.FeedApproach: return "冲向美味食物中！";
                case AIState.Action: return PetActions.GetLabel(Config.Pet, _forcedAction) + "中~";
                default: return "乖巧陪伴中";
            }
        }

        private int GetSpriteWidth() { return PixelSprites.GetFrameWidth(Config.Pet) * Config.Scale; }
        private int GetSpriteHeight() { return PixelSprites.GetFrameHeight(Config.Pet) * Config.Scale; }
        private int GetWindowWidth() { return GetSpriteWidth() + CanvasPadX * 2; }
        private int GetWindowHeight() { return GetSpriteHeight() + CanvasPadTop + CanvasPadBottom; }
        private int GetFloorOffsetY() { return CanvasPadTop + GetSpriteHeight(); }

        private Point GetPetCenter()
        {
            return new Point((int)_posX + GetWindowWidth() / 2, (int)_posY + CanvasPadTop + GetSpriteHeight() / 2);
        }

        // 0=下 1=右 2=上 3=左，供多方向精灵图选行。
        // 纯函数：完全由当前实际移动向量决定朝向，不读取任何历史状态。
        // 抽出来便于 --self-test 校验，避免追食物/逃跑时沿用上一次漫步的残留方向。
        public static int ResolveFacingDirection(float dx, float dy, bool freeRoam, bool facingLeft)
        {
            if (freeRoam && Math.Abs(dy) > Math.Abs(dx))
            {
                return dy > 0 ? 0 : 2;
            }
            if (Math.Abs(dx) < 0.0001f) return facingLeft ? 3 : 1;
            return dx < 0 ? 3 : 1;
        }

        // 参考项目的轴对齐导航：进场时先选一个主轴，走完（进入 4px 紧公差）才切到另一轴，
        // 整个过程中轴只切换一次。纯函数便于 --self-test 覆盖。
        // axis / nextAxis: 0=先走 X，1=先走 Y。返回 false 表示两轴都已到达。
        public static bool ResolveFeedStep(float dx, float dy, float speed, float tolerance,
            int axis, out int nextAxis, out float vx, out float vy)
        {
            vx = 0f;
            vy = 0f;
            nextAxis = axis;
            bool xDone = Math.Abs(dx) <= tolerance;
            bool yDone = Math.Abs(dy) <= tolerance;
            if (xDone && yDone) return false;

            if (axis == 0)
            {
                if (!xDone)
                {
                    vx = (dx > 0 ? 1f : -1f) * Math.Min(speed, Math.Abs(dx));
                    if (Math.Abs(dx) - Math.Abs(vx) <= tolerance) nextAxis = yDone ? 0 : 1;
                    return true;
                }
                nextAxis = 1; // X 阶段结束，只切换这一次
                if (yDone) return false;
                vy = (dy > 0 ? 1f : -1f) * Math.Min(speed, Math.Abs(dy));
                return true;
            }

            if (!yDone)
            {
                vy = (dy > 0 ? 1f : -1f) * Math.Min(speed, Math.Abs(dy));
                if (Math.Abs(dy) - Math.Abs(vy) <= tolerance) nextAxis = xDone ? 1 : 0;
                return true;
            }
            nextAxis = 0;
            if (xDone) return false;
            vx = (dx > 0 ? 1f : -1f) * Math.Min(speed, Math.Abs(dx));
            return true;
        }

        private int GetFacingDirection()
        {
            float dx;
            float dy;
            switch (_state)
            {
                case AIState.FeedApproach:
                    // 朝向在整个 X / Y 阶段内固定，只在阶段切换时变一次，绝不每 tick 翻转。
                    return _feedFacing;
                case AIState.Eat:
                    // 进食时面朝桌面食物；直接投喂则保持原来的朝向。
                    dx = _foodOnDesk ? (_foodTargetCenter.X - GetPetCenter().X) : 0f;
                    dy = 0f;
                    break;
                case AIState.Flee:
                    dx = _fleeDirX;
                    dy = Config.FreeRoam ? _fleeDirY : 0f;
                    break;
                case AIState.Walk:
                    dx = _walkDirX;
                    dy = Config.FreeRoam ? _walkDirY : 0f;
                    break;
                default:
                    return _facingLeft ? 3 : 1;
            }
            return ResolveFacingDirection(dx, dy, Config.FreeRoam, _facingLeft);
        }

        private void OnTick(object sender, EventArgs e)
        {
            _animCounter++;
            _statsSaveCounter++;
            if (_dizzyCooldown > 0) _dizzyCooldown--;
            _rapidDragScore *= 0.85f;

            // Long-press 2 seconds interaction: ellipsis -> flee
            if (_isMouseDown && !_didDrag && !_holdTriggered)
            {
                _holdTicks++;
                if (_holdTicks >= 36) // ~1.8s
                {
                    _holdTriggered = true;
                    _isMouseDown = false;
                    TriggerLongPressFlee();
                }
            }

            ProcessGlobalInput();
            UpdatePhysicsAndAI();
            ProcessBites();
            UpdateParticles();

            if (Visible)
            {
                RenderFrame();
            }

            if (_statsSaveCounter >= 600) // Auto-save every 30s if dirty
            {
                _statsSaveCounter = 0;
                Stats.Save();
            }

            // 每 1 秒兜底重排一次层级，覆盖 WinForms 自行调整窗口顺序的情况。
            if (++_zOrderHeartbeat >= 20)
            {
                _zOrderHeartbeat = 0;
                ApplyZOrderToAll();
            }

            // 同一 tick 内的多次按键合并为一个气泡，不重复弹出。
            if (_keyTextDirty)
            {
                _keyTextDirty = false;
                if (Config.KeyboardDanceEnabled && !_fullscreenYield)
                {
                    _keyBubble.ShowMessage(_pendingKeyText, GetKeyBubbleAnchor(), 1900);
                }
                _pendingKeyText = null;
            }

            if (_bubble.Visible)
            {
                _bubble.UpdateAnchor(GetSpeechAnchor());
                // 对白出现/消失或宠物移动时，按键气泡实时让位到对白上方。
                if (_keyBubble.Visible) _keyBubble.UpdateAnchor(GetKeyBubbleAnchor());
            }
            else if (_keyBubble.Visible)
            {
                _keyBubble.UpdateAnchor(GetKeyBubbleAnchor());
            }
        }

        private void TriggerLongPressFlee()
        {
            AbortEating();
            if (Config.Pet == PetType.Furnace)
            {
                ShowSpeech("炉子是很沉的，搬不动啦~ 试试右边的烧烦恼功能吧！", 2800);
                return;
            }

            Point mouse = Control.MousePosition;
            Point center = GetPetCenter();
            float dx = center.X - mouse.X;
            float dy = center.Y - mouse.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1f)
            {
                double ang = _rng.NextDouble() * Math.PI * 2.0;
                _fleeDirX = (float)Math.Cos(ang);
                _fleeDirY = Config.FreeRoam ? (float)Math.Sin(ang) : 0f;
            }
            else
            {
                _fleeDirX = dx / len;
                _fleeDirY = Config.FreeRoam ? (dy / len) : 0f;
            }

            _facingLeft = _fleeDirX < 0;
            _state = AIState.Flee;
            _stateTicksRemaining = 36;
            SpawnParticle(EmoteType.Ellipsis);
            RetroAudio.PlayChirp();
            ShowSpeech("……？！别一直按着我呀，溜了溜了！🏃", 2600);
        }

        private void ProcessGlobalInput()
        {
            int keys, lc, rc, mc, slot;
            string typedText;
            if (!_inputMonitor.ConsumePending(out keys, out lc, out rc, out mc, out slot, out typedText))
            {
                return;
            }

            Stats.RecordActivity(keys, lc, rc, mc);

            // 菜单打开时不弹气泡：顶层气泡会打断菜单的鼠标捕获，造成首次点击失效。
            if (_menuOpen) return;
            // 全屏游戏让位时不冒按键气泡，键鼠活动仍照常计入统计。
            if (_fullscreenYield) return;

            if (!Visible || !Config.KeyboardDanceEnabled) return;
            if (_state == AIState.Drag || _state == AIState.Fall || _state == AIState.Flee ||
                _state == AIState.FeedApproach || _state == AIState.Eat || _state == AIState.Action)
            {
                return;
            }

            _state = AIState.KeyboardDance;
            _danceTicksRemaining = 18;
            _danceBeatFrame ^= 1;
            _activeKeySlot = slot;

            // Show the actual typed characters in a bubble above the pet's head
            // instead of placing a pixel keyboard under its feet.
            if (keys > 0 && !string.IsNullOrEmpty(typedText))
            {
                SpawnTextBubble(typedText);
            }
            else if ((lc + rc + mc) > 0)
            {
                SpawnTextBubble(lc > 0 ? "L" : (rc > 0 ? "R" : "M"));
            }
        }

        private void UpdatePhysicsAndAI()
        {
            Screen scr = Screen.FromPoint(GetPetCenter());
            int minX = scr.WorkingArea.Left - CanvasPadX + 6;
            int maxX = scr.WorkingArea.Right - GetWindowWidth() + CanvasPadX - 6;
            int minY = scr.WorkingArea.Top - CanvasPadTop + 6;
            int floorY = scr.WorkingArea.Bottom - GetFloorOffsetY();
            int maxY = floorY;

            if (_state == AIState.Drag)
            {
                return;
            }

            // 进食阶段由 ProcessBites() 的分镜计时器独占，物理和自动状态切换全部暂停。
            if (_state == AIState.Eat)
            {
                return;
            }

            if (_state == AIState.FeedApproach)
            {
                _feedApproachTimeout--;
                Point petCenter = GetPetCenter();
                float rawDx = _foodTargetCenter.X - petCenter.X;
                float rawDy = _foodTargetCenter.Y - petCenter.Y;
                // 嘴部偏移在进场时就锁定：若每 tick 按 rawDx 的符号重算，
                // 接近食物时 dx 会在正负之间反复翻转，宠物会左右横跳。
                float dx = rawDx - _feedBeakX;
                float dy = rawDy - GetSpriteHeight() * 0.16f;
                float approachSpeed = Config.MoveSpeed * 1.35f;

                float vx, vy;
                int nextAxis;
                bool moving = ResolveFeedStep(dx, dy, approachSpeed, FeedTolerance,
                    _feedAxis, out nextAxis, out vx, out vy);
                if (moving)
                {
                    // 被工作区边缘夹住时不要再空转：直接当作已到位。
                    float newX = Clamp(_posX + vx, minX, maxX);
                    float newY = Clamp(_posY + vy, minY, maxY);
                    if (Math.Abs(newX - _posX) < 0.01f && Math.Abs(newY - _posY) < 0.01f)
                    {
                        moving = false;
                    }
                }
                if (!moving || _feedApproachTimeout <= 0)
                {
                    _feedMoveX = 0f;
                    _feedMoveY = 0f;
                    _feedPreviewActive = false;
                    // 参考项目关键差异：到位后食物保持显示，宠物对着食物吃。
                    CompleteFoodEat();
                    return;
                }

                // 先记录本 tick 的真实位移，RenderFrame 再据此选方向帧（不倒着走）。
                // 阶段方向稳定：同一阶段内 vx/vy 符号不变，只有 X→Y 切换时会变一次。
                _feedAxis = nextAxis;
                _feedFacing = ResolveFacingDirection(vx, vy, Config.FreeRoam, _facingLeft);
                _feedMoveX = vx;
                _feedMoveY = vy;
                _posX = Clamp(_posX + vx, minX, maxX);
                _posY = Clamp(_posY + vy, minY, maxY);
                if (Math.Abs(vx) > 0.0001f) _facingLeft = vx < 0;
                return;
            }

            if (_state == AIState.Flee)
            {
                _stateTicksRemaining--;
                float fleeSpeed = Config.MoveSpeed * 2.4f;
                _posX += _fleeDirX * fleeSpeed;
                if (Config.FreeRoam) _posY += _fleeDirY * fleeSpeed;

                if (_posX <= minX) { _posX = minX; _fleeDirX = Math.Abs(_fleeDirX); }
                else if (_posX >= maxX) { _posX = maxX; _fleeDirX = -Math.Abs(_fleeDirX); }

                if (Config.FreeRoam)
                {
                    if (_posY <= minY) { _posY = minY; _fleeDirY = Math.Abs(_fleeDirY); }
                    else if (_posY >= maxY) { _posY = maxY; _fleeDirY = -Math.Abs(_fleeDirY); }
                }
                else
                {
                    _posY = floorY;
                }

                _facingLeft = _fleeDirX < 0;

                if (_stateTicksRemaining <= 0)
                {
                    _state = AIState.Idle;
                    _stateTicksRemaining = 40;
                }
                return;
            }

            if (_state == AIState.KeyboardDance)
            {
                _danceTicksRemaining--;
                if (_danceTicksRemaining <= 0)
                {
                    _state = AIState.Idle;
                    _stateTicksRemaining = _rng.Next(45, 90);
                }
                return;
            }

            // Gravity applies only when FreeRoam is off (taskbar mode)
            if (!Config.FreeRoam && (_posY < floorY - 1 || _state == AIState.Fall))
            {
                _state = AIState.Fall;
                _velY += 1.6f;
                _posY += _velY;
                if (_posY >= floorY)
                {
                    _posY = floorY;
                    if (_velY > 8f)
                    {
                        _velY = -_velY * 0.28f;
                    }
                    else
                    {
                        _velY = 0;
                        _state = AIState.Happy;
                        _stateTicksRemaining = 18;
                        SpawnParticle(EmoteType.Sparkle);
                    }
                }
                return;
            }

            // Clamp inside screen bounds in FreeRoam
            _posX = Clamp(_posX, minX, maxX);
            _posY = Clamp(_posY, minY, maxY);

            _stateTicksRemaining--;

            if (_state == AIState.Action)
            {
                if (_forcedAction == PetAction.Dance || _forcedAction == PetAction.Lick)
                {
                    if (_animCounter % 5 == 0) _actionFrame ^= 1;
                }
                else if (_animCounter % 10 == 0)
                {
                    _actionFrame ^= 1;
                }
                if (_stateTicksRemaining <= 0) ChooseNextState();
                return;
            }

            if (_state == AIState.Walk)
            {
                float speed = Config.MoveSpeed * 0.75f;
                _posX += _walkDirX * speed;
                if (Config.FreeRoam)
                {
                    _posY += _walkDirY * speed;
                }

                if (_posX <= minX)
                {
                    _posX = minX;
                    _walkDirX = Math.Abs(_walkDirX);
                }
                else if (_posX >= maxX)
                {
                    _posX = maxX;
                    _walkDirX = -Math.Abs(_walkDirX);
                }

                if (Config.FreeRoam)
                {
                    if (_posY <= minY)
                    {
                        _posY = minY;
                        _walkDirY = Math.Abs(_walkDirY);
                    }
                    else if (_posY >= maxY)
                    {
                        _posY = maxY;
                        _walkDirY = -Math.Abs(_walkDirY);
                    }
                }

                if (Math.Abs(_walkDirX) > 0.05f)
                {
                    _facingLeft = _walkDirX < 0;
                }
            }

            if (_state == AIState.Sleep && _animCounter % 22 == 0)
            {
                SpawnParticle(EmoteType.Zzz);
            }

            if (_stateTicksRemaining <= 0)
            {
                if (_state == AIState.Eat)
                {
                    SpawnParticle(EmoteType.Smile);
                    SpawnParticle(EmoteType.Heart);
                }
                ChooseNextState();
            }
        }

        private PetAction StateToAction()
        {
            if (_state == AIState.Action) return _forcedAction;
            if (_state == AIState.Walk || _state == AIState.FeedApproach || _state == AIState.Flee) return PetAction.Walk;
            if (_state == AIState.Happy || _state == AIState.KeyboardDance) return PetAction.Happy;
            if (_state == AIState.Sleep) return PetAction.Sleep;
            if (_state == AIState.Eat) return PetAction.Eat;
            return PetAction.Idle;
        }

        private void ChooseNextState()
        {
            PetAction current = StateToAction();
            PetAction next = PetActions.PickNext(Config.Pet, current, _rng, Config.ActivityLevel, Config.AutoWalk);
            ApplyAction(next, false);
        }

        private void ApplyAction(PetAction action, bool manual)
        {
            AbortEating(); // 手动动作会打断未吃完的食物
            // 熔炉是安静的固定伙伴，只让炉火跳动。
            if (Config.Pet == PetType.Furnace)
            {
                _forcedAction = PetAction.Idle;
                _actionFrame = 0;
                _state = AIState.Action;
                _stateTicksRemaining = 100000;
                if (manual) ShowSpeech("炉火噼啪作响…把烦恼写下来烧掉吧~", 3200);
                return;
            }

            if (!PetActions.Supports(Config.Pet, action))
            {
                action = PetAction.Idle;
            }

            _forcedAction = action;
            _actionFrame = 0;
            _stateTicksRemaining = PetActions.GetDurationTicks(action, Config.ActivityLevel);

            if (action == PetAction.Walk)
            {
                _state = AIState.Walk;
                if (Config.FreeRoam)
                {
                    int dir = _rng.Next(4);
                    if (dir == 0) { _walkDirX = 1f; _walkDirY = 0f; }
                    else if (dir == 1) { _walkDirX = -1f; _walkDirY = 0f; }
                    else if (dir == 2) { _walkDirX = (_rng.Next(2) == 0 ? 0.5f : -0.5f); _walkDirY = 0.8f; }
                    else { _walkDirX = (_rng.Next(2) == 0 ? 0.5f : -0.5f); _walkDirY = -0.8f; }
                }
                else
                {
                    _walkDirX = _rng.Next(2) == 0 ? -1f : 1f;
                    _walkDirY = 0f;
                }
            }
            else if (action == PetAction.Sleep)
            {
                _state = AIState.Sleep;
            }
            else if (action == PetAction.Happy)
            {
                _state = AIState.Happy;
                SpawnParticle(EmoteType.Music);
            }
            else
            {
                // 「吃东西」菜单动作也走这里：只是普通 2 帧咀嚼，由常规状态计时器驱动。
                // 真正带食物、逐口结算的分镜只在投喂时启动（AIState.Eat + 阶段机）。
                _state = AIState.Action;
            }

            if (manual)
            {
                ShowSpeech(PetActions.GetSpeech(Config.Pet, action), 2800);
                if (action == PetAction.Dance || action == PetAction.Happy) SpawnParticle(EmoteType.Music);
                if (action == PetAction.Sleep) SpawnParticle(EmoteType.Zzz);
                PlayInteractionSound();
                if (_statusCard != null && _statusCard.Visible) _statusCard.RefreshCard();
            }
        }

        public void TriggerAction(PetAction action)
        {
            if (!Visible) ToggleVisibility();
            ApplyAction(action, true);
        }

        private static float Clamp(float val, float min, float max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private void UpdateParticles()
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                FloatingParticle p = _particles[i];
                p.OffsetY += p.VelY;
                p.Life--;
                if (p.Life <= 0)
                {
                    _particles.RemoveAt(i);
                }
            }
        }

        private void SpawnParticle(EmoteType emote)
        {
            _particles.Add(new FloatingParticle
            {
                Emote = emote,
                OffsetX = _rng.Next(-14, 15),
                OffsetY = 0,
                VelY = -1.2f,
                Life = 26,
                MaxLife = 26
            });
        }

        // 最后一个按键文本；连打时由 OnTick 合并到同一个窗口气泡，避免堆叠。
        private string _pendingKeyText;
        private bool _keyTextDirty;

        private void SpawnTextBubble(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _pendingKeyText = text;
            _keyTextDirty = true;
        }

        // 按键气泡锚点：与对白同款木框样式，但排在对白气泡的上方，绝不遮挡对白。
        private Point GetKeyBubbleAnchor()
        {
            Point anchor = GetSpeechAnchor();
            if (_bubble.Visible && _bubble.BubbleHeight > 0)
            {
                anchor.Y -= (_bubble.BubbleHeight + SpeechBubbleForm.AnchorGap + 4);
            }
            return anchor;
        }

        private void RenderFrame()
        {
            int w = GetWindowWidth();
            int h = GetWindowHeight();
            int spriteW = GetSpriteWidth();
            int spriteH = GetSpriteHeight();

            PetAnim anim = PetAnim.Idle;
            switch (_state)
            {
                case AIState.Action:
                    anim = PetActions.GetAnim(_forcedAction);
                    break;
                case AIState.Walk:
                case AIState.Flee:
                case AIState.FeedApproach:
                    anim = PetAnim.Walk;
                    break;
                case AIState.Happy:
                case AIState.KeyboardDance:
                    anim = PetAnim.Happy;
                    break;
                case AIState.Sleep:
                    anim = PetAnim.Sleep;
                    break;
                case AIState.Drag:
                case AIState.Fall:
                    anim = PetAnim.Drag;
                    break;
                case AIState.Eat:
                    anim = PetAnim.Eat;
                    break;
                default:
                    anim = PetAnim.Idle;
                    break;
            }

            // 原生素材每个方向有 4 帧迈步循环：走路/追食物/逃跑用完整 4 帧，
            // 其余动作仍是 2 帧。缩短到 3 tick/帧，4 帧一轮约 600ms，节奏接近原来。
            bool walking = _state == AIState.Walk || _state == AIState.FeedApproach ||
                           _state == AIState.Flee;
            int speedDiv = walking ? 3
                : ((_state == AIState.Drag || _state == AIState.Happy || _state == AIState.Eat) ? 5 : 10);
            int frameMask = walking ? 3 : 1;
            int frameIdx = _state == AIState.Action ? _actionFrame
                : (_state == AIState.KeyboardDance ? _danceBeatFrame : ((_animCounter / speedDiv) & frameMask));
            int eatDir = GetFacingDirection();
            Bitmap sprite;
            bool humanEatAction = _state == AIState.Action && _forcedAction == PetAction.Eat;
            if (PixelSprites.IsHuman(Config.Pet) && (_state == AIState.Eat || humanEatAction))
            {
                // 人物四段分镜：取出 → 举到嘴边 → 咀嚼 → 咽下。
                // 菜单里的「吃东西」动作也复用同一合成帧，避免出现举起空杯 / 相机却没有食物。
                int t = humanEatAction ? 8 : _eatTicksInBite;
                int phase = t < 6 ? 0 : (t < 12 ? 1 : (t < 28 ? 2 : 3));
                sprite = PixelSprites.GetHumanEatFrame(Config.Pet, _pendingFoodType, phase,
                    humanEatAction ? _actionFrame : (t / 4) & 1,
                    eatDir, humanEatAction ? 0 : _biteIndex,
                    humanEatAction ? 1 : _biteTotal);
            }
            else if (_state == AIState.Eat)
            {
                // 动物：4 帧啄食各 200ms，播完一轮即止（20FPS 下每 4 tick 一帧）。
                sprite = PixelSprites.GetPetEatFrame(Config.Pet, (_eatTicksInBite / 4) & 3, eatDir);
            }
            else
            {
                sprite = PixelSprites.GetPetFrame(Config.Pet, anim, frameIdx, eatDir);
            }

            using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // Soft shadow on ground when near floor
                if (_state != AIState.Drag && _state != AIState.Fall)
                {
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(65, 20, 15, 10)))
                    {
                        int sw = (int)(spriteW * 0.72f);
                        int sh = Math.Max(4, Config.Scale * 2);
                        int sx = (w - sw) / 2;
                        int sy = CanvasPadTop + spriteH - sh / 2 - 2;
                        g.FillEllipse(shadow, sx, sy, sw, sh);
                    }
                }

                // Small bounce while reacting to a key press; no keyboard prop under the pet.
                int petOffsetX = 0;
                int petOffsetY = 0;
                if (_state == AIState.KeyboardDance)
                {
                    petOffsetX = (_danceBeatFrame == 0 ? -1 : 1) * Math.Max(1, Config.Scale / 4);
                    petOffsetY = _danceBeatFrame == 0 ? -Math.Max(1, Config.Scale / 2) : 0;
                }

                // Draw crisp pixel sprite. Only program-drawn sprites need a horizontal
                // mirror for left-facing movement: the embedded sheets already contain
                // dedicated left/right rows, so mirroring them would face the wrong way.
                int drawX = CanvasPadX + petOffsetX;
                int drawY = CanvasPadTop + petOffsetY;
                Rectangle dest = new Rectangle(drawX, drawY, spriteW, spriteH);
                bool mirror = _facingLeft && !PixelSprites.HasDirectionalSprites(Config.Pet);
                if (mirror)
                {
                    g.DrawImage(sprite, new Rectangle(drawX + spriteW, drawY, -spriteW, spriteH));
                }
                else
                {
                    g.DrawImage(sprite, dest);
                }

                // Draw floating particles (hearts, notes, Zzz, treats, dizzy, ellipsis)
                foreach (FloatingParticle p in _particles)
                {
                    Bitmap emoteBmp = PixelSprites.GetEmote(p.Emote);
                    // 食物表情统一按 32×32 显示；其他表情保留原缩放。
                    bool foodEmote = PixelSprites.IsFeedFood(p.Emote);
                    int emoteScale = foodEmote ? 1 : Math.Max(2, Config.Scale - 1);
                    int ew = emoteBmp.Width * emoteScale;
                    int eh = emoteBmp.Height * emoteScale;
                    float px;
                    float py;
                    if (foodEmote)
                    {
                        // 食物放在宠物头部右侧：对白气泡是独立顶层窗口，会盖住正上方区域，
                        // 放在侧面既能看见又不会挡住宠物本体。
                        px = CanvasPadX + spriteW - 10;
                        py = CanvasPadTop + 2 + p.OffsetY * 0.25f;
                    }
                    else
                    {
                        px = (w - ew) / 2f + p.OffsetX;
                        py = CanvasPadTop - eh / 2f + p.OffsetY;
                    }
                    g.DrawImage(emoteBmp, px, py, ew, eh);
                }

                LayeredWindowHelper.ApplyBitmap(Handle, canvas, (int)_posX, (int)_posY, 255);
            }
        }

        private Point GetSpeechAnchor()
        {
            return new Point((int)_posX + GetWindowWidth() / 2, (int)_posY + CanvasPadTop - 6);
        }

        public void ShowSpeech(string text, int durationMs = 3400)
        {
            if (!Visible) return;
            _bubble.ShowMessage(text, GetSpeechAnchor(), durationMs);
        }

        // 两个音效开关彼此独立：关掉「复古交互音效」不应该把真实角色叫声也静音。
        // 真实叫声优先，没有对应素材或音频设备异常时才回退复古程序音。
        private void PlayInteractionSound()
        {
            PetVoice.Enabled = Config.AnimalVoiceEnabled;
            if (Config.AnimalVoiceEnabled && PetVoice.Play(Config.Pet, false)) return;
            if (Config.SoundEnabled) RetroAudio.PlayChirp();
        }

        private void PlayEatSound()
        {
            PetVoice.Enabled = Config.AnimalVoiceEnabled;
            if (Config.AnimalVoiceEnabled && PetVoice.Play(Config.Pet, true)) return;
            if (Config.SoundEnabled) RetroAudio.PlayEat();
        }

        public void SetAnimalVoiceEnabled(bool enabled)
        {
            Config.AnimalVoiceEnabled = enabled;
            PetVoice.Enabled = enabled;
            Config.Save();
        }

        public void TriggerPetting()
        {
            if (!Visible) ToggleVisibility();
            _state = AIState.Happy;
            _stateTicksRemaining = 30;
            Config.FriendshipPoints += 5;
            Config.Save();
            SpawnParticle(EmoteType.Heart);
            PlayInteractionSound();
            ShowSpeech(StardewData.GetRandomQuote(Config.Pet), 3400);
        }

        public void StartFoodPlacement(EmoteType food)
        {
            if (!Visible) ToggleVisibility();
            AbortEating();

            Screen scr = Screen.FromPoint(GetPetCenter());
            int halfW = GetSpriteWidth() / 2 + 6;
            int halfH = GetSpriteHeight() / 2 + 6;
            Rectangle validBounds = new Rectangle(
                scr.WorkingArea.Left + halfW,
                scr.WorkingArea.Top + halfH,
                Math.Max(20, scr.WorkingArea.Width - halfW * 2),
                Math.Max(20, scr.WorkingArea.Height - halfH * 2));

            _pendingFoodType = food;
            _feedPreviewActive = true;
            ShowSpeech("在桌面上左键点击放置食物，右键取消~", 2800);
            _foodOverlay.BeginPlacement(food, Config.Scale, validBounds);
        }

        // 参考项目：放置预览跟着光标走时，宠物先转头看向食物，并轻轻挪一小步。
        private void OnFoodPreviewMoved(Point center)
        {
            if (!_feedPreviewActive) return;
            _previewFoodCenter = center;
            float dx = center.X - GetPetCenter().X;
            // 预览跟随光标时用较宽的死区，光标在宠物身上左右晃动不会让朝向来回翻。
            if (Math.Abs(dx) > 24f) _facingLeft = dx < 0;

            if (_state == AIState.Idle && Math.Abs(dx) > 40f)
            {
                Screen scr = Screen.FromPoint(GetPetCenter());
                float step = Math.Max(-1.2f, Math.Min(1.2f, dx * 0.02f));
                _posX = Clamp(_posX + step,
                    scr.WorkingArea.Left - CanvasPadX + 6,
                    scr.WorkingArea.Right - GetWindowWidth() + CanvasPadX - 6);
            }
        }

        private void OnFoodPlaced(Point center, EmoteType food)
        {
            // 先结束"预览"状态再复位，避免 AbortEating 把刚放下的食物一起清掉。
            _feedPreviewActive = false;
            AbortEating();
            _foodTargetCenter = center;
            _pendingFoodType = food;
            _placedFoodActive = true;
            _feedPreviewActive = false;
            _state = AIState.FeedApproach;
            // L 形走位每 tick 只走一个轴，所需 tick ≈ 曼哈顿距离 / 速度；超时按距离给，
            // 固定 10 秒会让大屏上的远距离食物还没走到就开始「对着空气吃」。
            Point start = GetPetCenter();
            float rawDx = center.X - start.X;
            float rawDy = center.Y - start.Y;
            float manhattan = Math.Abs(rawDx) + Math.Abs(rawDy);
            float speed = Math.Max(1f, Config.MoveSpeed * 1.35f);
            _feedApproachTimeout = Math.Min(900, Math.Max(200, (int)Math.Ceiling(manhattan / speed) + 60));

            // 一次锁定：主轴、嘴部偏移、起始朝向。追食物全程不再逐 tick 重选轴，
            // 否则两轴距离接近时方向帧会每 tick 在左右/上下之间翻转 → 走路来回闪。
            _feedBeakX = (rawDx >= 0 ? 1f : -1f) * GetSpriteWidth() * 0.16f;
            float dx = rawDx - _feedBeakX;
            float dy = rawDy - GetSpriteHeight() * 0.16f;
            _feedAxis = Math.Abs(dx) >= Math.Abs(dy) ? 0 : 1;
            _feedFacing = ResolveFacingDirection(_feedAxis == 0 ? dx : 0f,
                _feedAxis == 1 ? dy : 0f, Config.FreeRoam, _facingLeft);
            _feedMoveX = 0f;
            _feedMoveY = 0f;
            ApplyZOrderToAll(); // 宠物本体必须盖在桌面食物之上
            ShowSpeech("发现好吃的了！冲鸭~ 🏃", 2200);
        }

        // 到达食物后不再 ClearFood()：食物留在桌面，宠物对着它吃。
        private void CompleteFoodEat()
        {
            BeginEating(_pendingFoodType, _placedFoodActive && _foodOverlay.IsPlaced);
        }

        public void FeedPet(EmoteType food)
        {
            if (!Visible) ToggleVisibility();
            AbortEating();
            BeginEating(food, false);
        }

        private int GetBiteDurationTicks()
        {
            return PixelSprites.IsHuman(Config.Pet) ? HumanBiteTicks : AnimalBiteTicks;
        }

        // 开始一次进食分镜。fromDesk=true 时桌面食物全程保留并逐口缩小。
        private void BeginEating(EmoteType food, bool fromDesk)
        {
            // 熔炉不吃东西：投入食物 → 炉火跳动 → 化作一缕烟，食物按残骸流程淡出。
            if (Config.Pet == PetType.Furnace)
            {
                RetroAudio.PlayEat();
                SpawnParticle(EmoteType.Sparkle);
                SpawnParticle(EmoteType.Smile);
                ShowSpeech("丢进炉子里啦…噼啪！化作一缕烟~ 🔥", 3200);
                if (fromDesk) _foodOverlay.BeginDismiss();
                _foodOnDesk = false;
                _state = AIState.Happy;
                _stateTicksRemaining = 26;
                return;
            }

            _pendingFoodType = food;
            _foodOnDesk = fromDesk;
            _state = AIState.Eat;
            _eatSequenceActive = true;
            _biteTotal = StardewData.GetBiteCount(food);
            _bitesRemaining = _biteTotal;
            _biteIndex = 0;
            _eatTicksInBite = 0;
            _stateTicksRemaining = _biteTotal * GetBiteDurationTicks() + 26;

            int totalPoints = StardewData.GetFoodPoints(Config.Pet, food);
            _bitePointsPerBite = totalPoints / _biteTotal;
            _bitePointsLast = totalPoints - _bitePointsPerBite * (_biteTotal - 1);

            if (_biteTotal > 1)
            {
                ShowSpeech("哇！好大的食物，我分 " + _biteTotal + " 口慢慢吃~", 3000);
            }
            // 统一层级：进食期间食物可见，但宠物盖在它上面。
            ApplyZOrderToAll();
        }

        // 一口 = 动物 4 帧啄食（800ms）/ 人物四段分镜（1600ms）。
        // 每口结束结算好感度、说一句台词、让桌面食物缩一档。
        private void ProcessBites()
        {
            if (!_eatSequenceActive || _state != AIState.Eat) return;

            int duration = GetBiteDurationTicks();
            _eatTicksInBite++;
            if (_stateTicksRemaining > 0) _stateTicksRemaining--;
            if (_eatTicksInBite < duration) return;

            _eatTicksInBite = 0;
            int bite = _biteIndex + 1;
            int pts = (bite >= _biteTotal) ? _bitePointsLast : _bitePointsPerBite;
            Config.FriendshipPoints += pts;
            Config.Save();

            // 人物用「手中食物」表现，不再额外飘一个食物表情，避免重复。
            if (!PixelSprites.IsHuman(Config.Pet)) SpawnParticle(_pendingFoodType);
            PlayEatSound();
            ShowSpeech(StardewData.GetBiteReaction(Config.Pet, _pendingFoodType, bite, _biteTotal),
                _biteTotal > 1 ? 2600 : 4000);

            if (_foodOnDesk && _foodOverlay != null && _foodOverlay.IsPlaced)
            {
                _foodOverlay.SetFoodProgress(bite, _biteTotal);
            }

            if (_statusCard != null && _statusCard.Visible)
            {
                _statusCard.RefreshCard();
            }

            _biteIndex++;
            _bitesRemaining = _biteTotal - _biteIndex;
            if (_bitesRemaining > 0) return;

            SpawnParticle(EmoteType.Smile);
            SpawnParticle(EmoteType.Heart);
            FinishEating();
        }

        // 参考项目收尾顺序：先恢复 AI 状态，再播「食物→残骸 300ms→消失」，笑脸并行。
        private void FinishEating()
        {
            _eatSequenceActive = false;
            _bitesRemaining = 0;
            _eatTicksInBite = 0;
            _state = AIState.Happy;
            _stateTicksRemaining = 26;

            if (_foodOnDesk && _foodOverlay != null && _foodOverlay.IsPlaced)
            {
                _foodOverlay.BeginDismiss();
            }
            _foodOnDesk = false;
        }

        // 拖拽、切换角色、手动动作、取消放置等都会打断进食；必须把阶段机与桌面食物一起复位，
        // 否则 AIState.Eat 会让物理循环直接 return，宠物会永久卡住。
        private void AbortEating()
        {
            bool interrupted = _eatSequenceActive || _feedPreviewActive ||
                _state == AIState.Eat || _state == AIState.FeedApproach;
            _eatSequenceActive = false;
            _bitesRemaining = 0;
            _biteIndex = 0;
            _eatTicksInBite = 0;
            _foodOnDesk = false;
            _feedPreviewActive = false;
            _feedMoveX = 0f;
            _feedMoveY = 0f;

            if (!interrupted) return;
            if (_foodOverlay != null && _foodOverlay.IsPlaced) _foodOverlay.ClearFood();
            _placedFoodActive = false;
            if (_state == AIState.Eat || _state == AIState.FeedApproach)
            {
                _state = AIState.Idle;
                _stateTicksRemaining = 40;
            }
        }

        public void ShowDailyFortune()
        {
            if (!Visible) ToggleVisibility();
            RetroAudio.PlayFortune();
            SpawnParticle(EmoteType.Sparkle);
            ShowSpeech(StardewData.GetDailyFortune(), 5200);
        }

        public void SwitchPet(PetType pet)
        {
            AbortEating();
            Config.Pet = pet;
            Config.Save();
            UpdateTrayIcon();
            _trayIcon.Text = "星露谷桌面宠物 - " + PixelSprites.GetPetDisplayName(Config.Pet);
            _actionFrame = 0;
            if (pet == PetType.Furnace)
            {
                _forcedAction = PetAction.Idle;
                _state = AIState.Action;
                _stateTicksRemaining = 100000;
                ShowSpeech("切换成熔炉啦！把烦恼丢进来烧掉吧~ 🔥", 3600);
                OpenFurnaceForm();
            }
            else
            {
                _state = AIState.Happy;
                _stateTicksRemaining = 26;
                ShowSpeech("切换成 " + PixelSprites.GetPetDisplayName(pet) + " 啦！", 3000);
            }
            SpawnParticle(EmoteType.Sparkle);
            PlayInteractionSound();
            if (_statusCard != null && _statusCard.Visible)
            {
                _statusCard.RefreshCard();
            }
        }

        public void CycleNextPet()
        {
            PetType[] all = (PetType[])Enum.GetValues(typeof(PetType));
            int idx = Array.IndexOf(all, Config.Pet);
            SwitchPet(all[(idx + 1) % all.Length]);
        }

        public void ApplyScale(int newScale)
        {
            Config.Scale = Math.Max(2, Math.Min(5, newScale));
            Config.Save();
            if (!Config.FreeRoam)
            {
                Screen scr = Screen.FromPoint(GetPetCenter());
                _posY = scr.WorkingArea.Bottom - GetFloorOffsetY();
            }
            if (Visible) RenderFrame();
        }

        public void SetFreeRoam(bool freeRoam)
        {
            Config.FreeRoam = freeRoam;
            Config.Save();
            if (!freeRoam)
            {
                _state = AIState.Fall;
                _velY = 0;
            }
        }

        public void SetTopMostEnabled(bool topMost)
        {
            Config.TopMost = topMost;
            Config.Save();
            // 主窗口 + 全部气泡/食物/面板一起切换，不能只改主窗口。
            ApplyZOrderToAll();
            // Re-apply click-through to guarantee Z-order changes never drop WS_EX_TRANSPARENT
            LayeredWindowHelper.SetClickThrough(Handle, Config.ClickThrough);
        }

        public void SetAvoidFullscreenEnabled(bool avoid)
        {
            Config.AvoidFullscreen = avoid;
            Config.Save();
            if (!avoid)
            {
                _fullscreenYield = false;
                _fullscreenHwnd = IntPtr.Zero;
            }
            ApplyZOrderToAll();
        }

        public void SetClickThroughEnabled(bool clickThrough)
        {
            Config.ClickThrough = clickThrough;
            Config.Save();
            LayeredWindowHelper.SetClickThrough(Handle, Config.ClickThrough);
            if (clickThrough)
            {
                ShowSpeech("已开启鼠标穿透！可右键右下角托盘图标取消~", 3400);
            }
            else
            {
                ShowSpeech("已恢复鼠标点击互动！", 2400);
            }
        }

        public void ToggleVisibility()
        {
            if (Visible)
            {
                _bubble.Hide();
                _keyBubble.Hide();
                AbortEating();
                _foodOverlay.ClearFood();
                _placedFoodActive = false;
                Hide();
            }
            else
            {
                Show();
                ApplyZOrderToAll();
                LayeredWindowHelper.SetClickThrough(Handle, Config.ClickThrough);
                RenderFrame();
            }
        }

        private void OpenStatusCard()
        {
            if (_statusCard == null || _statusCard.IsDisposed)
            {
                _statusCard = new StatusCardForm(this);
            }
            else
            {
                _statusCard.RefreshCard();
            }
            _statusCard.Show();
            _statusCard.Activate();
            ApplyZOrderToAll();
        }

        public void OpenFurnaceForm()
        {
            if (_furnaceForm == null || _furnaceForm.IsDisposed)
            {
                _furnaceForm = new FurnaceForm();
            }
            _furnaceForm.Show();
            _furnaceForm.Activate();
            ApplyZOrderToAll();
        }

        public void OpenStatsForm()
        {
            if (_statsForm == null || _statsForm.IsDisposed)
            {
                _statsForm = new InputStatsForm(Stats);
            }
            else
            {
                _statsForm.RefreshData();
            }
            _statsForm.Show();
            _statsForm.Activate();
            ApplyZOrderToAll();
        }

        public void OpenSettingsForm()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(this);
            }
            else
            {
                _settingsForm.RefreshSettings();
            }
            _settingsForm.Show();
            _settingsForm.Activate();
            ApplyZOrderToAll();
        }

        private void ConfigureBreakTimer()
        {
            _breakTimer.Stop();
            if (Config.BreakReminderMinutes > 0)
            {
                _breakTimer.Interval = Config.BreakReminderMinutes * 60 * 1000;
                _breakTimer.Start();
            }
        }

        private void OnBreakReminder(object sender, EventArgs e)
        {
            if (!Visible) return;
            RetroAudio.PlayFortune();
            SpawnParticle(EmoteType.Stardrop);
            _state = AIState.Happy;
            _stateTicksRemaining = 40;
            ShowSpeech("⚡ 体力快耗尽啦！起身喝口水、远眺休息一下吧~", 6000);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _isMouseDown = true;
                _didDrag = false;
                _holdTriggered = false;
                _holdTicks = 0;
                _rapidDragScore = 0;
                _mouseDownScreen = Control.MousePosition;
                _lastDragScreen = _mouseDownScreen;
                _dragStartForm = new Point((int)_posX, (int)_posY);
            }
            else if (e.Button == MouseButtons.Right)
            {
                // 和托盘路径一样先抢前台，避免首次点击只激活窗口。
                ForceForegroundWindow(Handle);
                // 刷新统一交给 menu.Opening，避免同一菜单被刷新两次。
                _menu.Show(Control.MousePosition);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_isMouseDown) return;

            Point cur = Control.MousePosition;
            int dx = cur.X - _mouseDownScreen.X;
            int dy = cur.Y - _mouseDownScreen.Y;
            if (!_didDrag && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
            {
                _didDrag = true;
                _state = AIState.Drag;
                _velY = 0;
                AbortEating();
            }

            if (_didDrag)
            {
                float stepDist = (float)Math.Sqrt(
                    Math.Pow(cur.X - _lastDragScreen.X, 2) +
                    Math.Pow(cur.Y - _lastDragScreen.Y, 2));
                _lastDragScreen = cur;
                _rapidDragScore += stepDist;

                if (_rapidDragScore > 260f && _dizzyCooldown <= 0)
                {
                    _dizzyCooldown = 36;
                    _rapidDragScore = 0;
                    SpawnParticle(EmoteType.Dizzy);
                    RetroAudio.PlayChirp();
                    ShowSpeech("呜哇…转得头好晕，要变成一团乱麻了 😵", 2800);
                }

                _posX = _dragStartForm.X + dx;
                _posY = _dragStartForm.Y + dy;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _isMouseDown)
            {
                _isMouseDown = false;
                if (_didDrag)
                {
                    _state = Config.FreeRoam ? AIState.Idle : AIState.Fall;
                    _stateTicksRemaining = 35;
                    _velY = 0;
                    Config.LastX = (int)_posX;
                    Config.LastY = (int)_posY;
                    Config.Save();
                }
                else if (!_holdTriggered)
                {
                    TriggerPetting();
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left)
            {
                if (Config.Pet == PetType.Furnace) OpenFurnaceForm();
                else OpenStatusCard();
            }
        }

        private ToolStripMenuItem _miTopMost;
        private ToolStripMenuItem _miAvoidFullscreen;
        private ToolStripMenuItem _miClickThrough;
        private ToolStripMenuItem _miAutoWalk;
        private ToolStripMenuItem _miFreeRoam;
        private ToolStripMenuItem _miSound;
        private ToolStripMenuItem _miVoice;
        private ToolStripMenuItem _miKeyboardDance;
        private ToolStripMenuItem _miToggleVisible;
        private ToolStripMenuItem _actionMenu;
        private readonly Dictionary<PetType, ToolStripMenuItem> _petMenuItems = new Dictionary<PetType, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> _scaleMenuItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> _breakMenuItems = new Dictionary<int, ToolStripMenuItem>();
        // 动作子菜单固定创建一次，打开菜单时只改 Visible/Checked，避免 Clear+Add 导致首次点击丢失。
        private readonly Dictionary<PetAction, ToolStripMenuItem> _actionMenuItems = new Dictionary<PetAction, ToolStripMenuItem>();
        private ToolStripMenuItem _actionRandomItem;
        private ToolStripSeparator _actionSeparator;

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip
            {
                Renderer = new StardewMenuRenderer(),
                Font = new Font("Microsoft YaHei", 9f)
            };

            _miToggleVisible = new ToolStripMenuItem("👁️ 显示 / 隐藏宠物", null, (s, e) => ToggleVisibility());
            menu.Items.Add(_miToggleVisible);
            menu.Items.Add("💕 抚摸互动", null, (s, e) => TriggerPetting());
            menu.Items.Add("🔥 打开熔炉 · 烧掉烦恼", null, (s, e) =>
            {
                if (Config.Pet != PetType.Furnace) SwitchPet(PetType.Furnace);
                else OpenFurnaceForm();
            });

            ToolStripMenuItem placeFeedMenu = new ToolStripMenuItem("🌿 放食物到桌面喂食");
            ToolStripMenuItem feedMenu = new ToolStripMenuItem("🍓 直接投喂零食");
            foreach (KeyValuePair<EmoteType, string> kv in FoodList)
            {
                EmoteType captured = kv.Key;
                string label = "放置" + kv.Value + "（跑去吃）";
                placeFeedMenu.DropDownItems.Add(label, null, (s, e) => StartFoodPlacement(captured));
                string directLabel = kv.Value + " (+" + StardewData.GetFoodPoints(Config.Pet, captured) + ")";
                feedMenu.DropDownItems.Add(directLabel, null, (s, e) => FeedPet(captured));
            }
            menu.Items.Add(placeFeedMenu);
            menu.Items.Add(feedMenu);

            menu.Items.Add("🔮 查看今日占卜", null, (s, e) => ShowDailyFortune());
            menu.Items.Add("📖 打开宠物日记", null, (s, e) => OpenStatusCard());
            menu.Items.Add("📊 查看键鼠统计", null, (s, e) => OpenStatsForm());
            menu.Items.Add("⚙ 详细设置...", null, (s, e) => OpenSettingsForm());
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem switchMenu = new ToolStripMenuItem("🐾 切换星露谷伙伴");
            foreach (PetType pt in Enum.GetValues(typeof(PetType)))
            {
                PetType captured = pt;
                ToolStripMenuItem item = new ToolStripMenuItem(PixelSprites.GetPetDisplayName(pt), null, (s, e) => SwitchPet(captured));
                _petMenuItems[pt] = item;
                switchMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(switchMenu);

            _actionMenu = new ToolStripMenuItem("🎬 切换动作");
            foreach (PetAction action in Enum.GetValues(typeof(PetAction)))
            {
                PetAction captured = action;
                ToolStripMenuItem item = new ToolStripMenuItem(PetActions.GetLabel(Config.Pet, action), null,
                    (s, e) => TriggerAction(captured));
                _actionMenuItems[action] = item;
                _actionMenu.DropDownItems.Add(item);
            }
            _actionSeparator = new ToolStripSeparator();
            _actionMenu.DropDownItems.Add(_actionSeparator);
            _actionRandomItem = new ToolStripMenuItem("🎲 随机来一个动作", null,
                (s, e) => TriggerAction(PetActions.PickDoubleClickAction(Config.Pet, _rng)));
            _actionMenu.DropDownItems.Add(_actionRandomItem);
            menu.Items.Add(_actionMenu);

            ToolStripMenuItem scaleMenu = new ToolStripMenuItem("📏 宠物大小");
            foreach (int sc in new[] { 2, 3, 4, 5 })
            {
                int captured = sc;
                ToolStripMenuItem item = new ToolStripMenuItem(string.Format("{0}x ({1}px)", sc, sc * 16), null, (s, e) => ApplyScale(captured));
                _scaleMenuItems[sc] = item;
                scaleMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(scaleMenu);

            _miFreeRoam = new ToolStripMenuItem("🕊️ 桌面全屏自由漫步", null, (s, e) => SetFreeRoam(!Config.FreeRoam));
            menu.Items.Add(_miFreeRoam);

            _miAutoWalk = new ToolStripMenuItem("🚶 自动随机走动", null, (s, e) =>
            {
                Config.AutoWalk = !Config.AutoWalk;
                Config.Save();
                if (!Config.AutoWalk) _state = AIState.Idle;
            });
            menu.Items.Add(_miAutoWalk);

            _miTopMost = new ToolStripMenuItem("📌 窗口置顶", null, (s, e) => SetTopMostEnabled(!Config.TopMost));
            menu.Items.Add(_miTopMost);

            _miAvoidFullscreen = new ToolStripMenuItem("🎮 全屏游戏时自动让位", null,
                (s, e) => SetAvoidFullscreenEnabled(!Config.AvoidFullscreen));
            menu.Items.Add(_miAvoidFullscreen);

            _miClickThrough = new ToolStripMenuItem("👻 鼠标穿透", null, (s, e) => SetClickThroughEnabled(!Config.ClickThrough));
            menu.Items.Add(_miClickThrough);

            _miKeyboardDance = new ToolStripMenuItem("💬 按键字符气泡", null, (s, e) =>
            {
                Config.KeyboardDanceEnabled = !Config.KeyboardDanceEnabled;
                Config.Save();
                if (!Config.KeyboardDanceEnabled && _state == AIState.KeyboardDance)
                {
                    _state = AIState.Idle;
                }
            });
            menu.Items.Add(_miKeyboardDance);

            _miSound = new ToolStripMenuItem("🔊 复古音效", null, (s, e) =>
            {
                Config.SoundEnabled = !Config.SoundEnabled;
                RetroAudio.Enabled = Config.SoundEnabled;
                Config.Save();
            });
            menu.Items.Add(_miSound);

            _miVoice = new ToolStripMenuItem("🐾 真实角色叫声", null,
                (s, e) => SetAnimalVoiceEnabled(!Config.AnimalVoiceEnabled));
            menu.Items.Add(_miVoice);

            ToolStripMenuItem miVoiceTest = new ToolStripMenuItem("▶ 试听当前伙伴叫声", null, (s, e) =>
            {
                // 试听是临时动作：不改配置、不强行打开复古音开关，播完立刻恢复原状态。
                PetVoice.Enabled = true;
                bool ok = PetVoice.TestPlay(Config.Pet);
                PetVoice.Enabled = Config.AnimalVoiceEnabled;
                if (!ok)
                {
                    if (Config.SoundEnabled) RetroAudio.PlayChirp();
                    ShowSpeech("这个伙伴还没有专属叫声，先听个复古音吧~", 2400);
                }
            });
            menu.Items.Add(miVoiceTest);

            ToolStripMenuItem breakMenu = new ToolStripMenuItem("⏰ 休息喝水提醒");
            foreach (int mins in new[] { 0, 25, 45, 60 })
            {
                int captured = mins;
                string label = mins == 0 ? "关闭提醒" : string.Format("每 {0} 分钟提醒", mins);
                ToolStripMenuItem item = new ToolStripMenuItem(label, null, (s, e) =>
                {
                    Config.BreakReminderMinutes = captured;
                    Config.Save();
                    ConfigureBreakTimer();
                });
                _breakMenuItems[mins] = item;
                breakMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(breakMenu);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("❌ 退出宠物", null, (s, e) => ExitApp());

            menu.Opening += (s, e) =>
            {
                _menuOpen = true;
                RefreshMenuChecks();
            };
            menu.Closed += (s, e) => { _menuOpen = false; };
            return menu;
        }

        private void RefreshMenuChecks()
        {
            _miToggleVisible.Text = Visible ? "👁️ 隐藏宠物" : "👁️ 显示宠物";
            _miTopMost.Checked = Config.TopMost;
            _miAvoidFullscreen.Checked = Config.AvoidFullscreen;
            _miClickThrough.Checked = Config.ClickThrough;
            _miFreeRoam.Checked = Config.FreeRoam;
            _miAutoWalk.Checked = Config.AutoWalk;
            _miSound.Checked = Config.SoundEnabled;
            _miVoice.Checked = Config.AnimalVoiceEnabled;
            _miKeyboardDance.Checked = Config.KeyboardDanceEnabled;

            foreach (var kv in _petMenuItems) kv.Value.Checked = (kv.Key == Config.Pet);
            foreach (var kv in _scaleMenuItems) kv.Value.Checked = (kv.Key == Config.Scale);
            foreach (var kv in _breakMenuItems) kv.Value.Checked = (kv.Key == Config.BreakReminderMinutes);

            if (_actionMenu != null)
            {
                // 只切换显隐与勾选，不再销毁/重建子项，保证菜单句柄稳定、首次点击即可命中。
                PetAction current = StateToAction();
                bool randomVisible = Config.Pet != PetType.Furnace;
                foreach (KeyValuePair<PetAction, ToolStripMenuItem> kv in _actionMenuItems)
                {
                    kv.Value.Visible = PetActions.Supports(Config.Pet, kv.Key);
                    kv.Value.Checked = kv.Key == current;
                    // 菜单项是静态的，切换伙伴后在这里更新角色专属动作名（如海莉的"拍照"）。
                    kv.Value.Text = PetActions.GetLabel(Config.Pet, kv.Key);
                }
                if (_actionSeparator != null) _actionSeparator.Visible = randomVisible;
                if (_actionRandomItem != null) _actionRandomItem.Visible = randomVisible;
            }
        }

        // 主程序图标：从嵌入的杨桃 ICO 加载，与托盘图标逻辑完全分开。
        private static Icon LoadAppIcon()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Starfruit.ico"))
            {
                return stream == null ? null : new Icon(stream);
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const byte VK_MENU = 0x12;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        // 托盘/工具窗口弹出菜单时本进程常常不在前台，Windows 会把第一次点击
        // 当作"激活窗口"消耗掉，导致菜单项要点两次。这里强制把本窗口带到前台，
        // 必要时用一次 ALT 抬键绕过 Windows 的前台锁定限制。
        private static void ForceForegroundWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            if (SetForegroundWindow(hWnd)) return;
            keybd_event(VK_MENU, 0, 0, UIntPtr.Zero);
            keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            SetForegroundWindow(hWnd);
        }

        private void UpdateTrayIcon()
        {
            Bitmap raw = PixelSprites.GetPetFrame(Config.Pet, PetAnim.Idle, 0);
            using (Bitmap iconBmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(iconBmp))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                float fit = Math.Min(32f / raw.Width, 32f / raw.Height);
                int dw = Math.Max(1, (int)(raw.Width * fit));
                int dh = Math.Max(1, (int)(raw.Height * fit));
                g.DrawImage(raw, (32 - dw) / 2, (32 - dh) / 2, dw, dh);

                IntPtr hIcon = iconBmp.GetHicon();
                try
                {
                    using (Icon tmpIcon = Icon.FromHandle(hIcon))
                    {
                        _trayIcon.Icon = (Icon)tmpIcon.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private void ExitApp()
        {
            Config.LastX = (int)_posX;
            Config.LastY = (int)_posY;
            Config.Save();
            Stats.Save(true);
            _trayIcon.Visible = false;
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tickTimer.Stop();
                _tickTimer.Dispose();
                _breakTimer.Stop();
                _breakTimer.Dispose();
                _zOrderTimer.Stop();
                _zOrderTimer.Dispose();
                _inputMonitor.Dispose();
                _bubble.Dispose();
                _keyBubble.Dispose();
                _foodOverlay.Dispose();
                if (_statusCard != null) _statusCard.Dispose();
                if (_statsForm != null) _statsForm.Dispose();
                if (_settingsForm != null) _settingsForm.Dispose();
                if (_furnaceForm != null) _furnaceForm.Dispose();
                _trayIcon.Dispose();
                if (_appIcon != null) _appIcon.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
