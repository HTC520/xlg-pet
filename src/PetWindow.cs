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
using Microsoft.Win32;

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

    public partial class PetWindow : Form
    {
        // internal 而非 private：自检需要遍历全部状态，证明按键反应不会改动它们。
        internal enum AIState
        {
            Idle,
            Walk,
            Happy,
            Sleep,
            Drag,
            Fall,
            Eat,
            Flee,
            FeedApproach,
            Action
        }

        public PetConfig Config { get; private set; }
        public InputStats Stats { get; private set; }

        private readonly Timer _tickTimer;
        private readonly Timer _breakTimer;
        private readonly Timer _periodicVoiceTimer;
        private readonly Timer _zOrderTimer;
        // MIDI 演奏：解析好的曲子 + 播放游标。Mode 0=普通弹琴/1=自动播放/2=跟随按键。
        private MidiPlayer.Song _midiSong;         // 挑出的主旋律（钢琴降级方案 / 跟弹音序）
        private MidiPlayer.FullSong _midiFull;     // 完整事件（GM 合成器方案：所有轨/音色/力度）
        private MidiFallbackSpeaker.Chord[] _fallbackChords; // 降级和弦组（保留全音符/力度/音高）
        private byte[] _fallbackAutoWav;           // 降级自动播放：整曲预混 WAV
        private int _fallbackWavInstrument = -1;   // 预混 WAV 对应的乐器，切乐器时重混
        private int _fallbackRenderVersion;        // 每次换曲/换乐器递增，丢弃后台过期的渲染结果
        private bool _fallbackRenderBusy;          // 后台整曲渲染进行中，避免重复排队
        private MidiSynth _synth;                  // 系统 GM 合成器；打不开时为 null，走和弦降级
        private bool _synthTried;                  // 避免每次 tick 都尝试打开设备
        private int _midiFullIndex;                // 自动播放的全事件游标
        private readonly List<int[]> _pendingNoteOffs = new List<int[]>(); // 跟弹待释放音符 {channel,pitch,offTick}
        private int _midiIndex;       // 下一个要播放的音符下标
        private int _midiAutoElapsed; // 自动播放已累计的毫秒
        private ToolStripMenuItem _miMidiStatus;
        private readonly Dictionary<int, ToolStripMenuItem> _midiModeMenuItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> _instrumentMenuItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly SpeechBubbleForm _bubble;
        // 按键提示已改为画在主画布上的浮动文字粒子：无木框、上飘、淡出，和睡觉的 Zzz 同一套表现。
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


        private const int CanvasPadX = 24;
        private const int CanvasPadTop = 44;
        private const int CanvasPadBottom = 10;


        private string _startupMidiPath;           // 双击 .mid 启动时传入的路径（OnShown 后导入演奏）
        private long _lastMidiRequestStamp;        // 信箱文件时间戳，避免同一请求重复处理
        private ToolStripMenuItem _miMidiAssoc;    // 托盘「关联 .mid 文件」菜单项

        public PetWindow(string startupMidiPath = null)
        {
            _startupMidiPath = startupMidiPath;
            // 应用图标用杨桃；托盘小图标仍由 UpdateTrayIcon() 按当前宠物生成。
            _appIcon = LoadAppIcon();
            if (_appIcon != null) Icon = _appIcon;

            Config = PetConfig.Load();
            Stats = InputStats.Load();
            RetroAudio.Enabled = Config.SoundEnabled;
            PetVoice.Enabled = Config.AnimalVoiceEnabled;
            SoundEngine.Volume = Config.Volume;
            // 恢复上次选的弹琴音色（0=钢琴 / 1=长笛）。
            MusicKeys.SetInstrument(Config.MusicInstrument);

            // 重启后自动加载上次导入的 MIDI 曲子（只读解析，不自动播放；模式沿用配置）。
            LoadRememberedMidi();

            _inputMonitor = new InputMonitor();
            _inputMonitor.Install();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            _bubble = new SpeechBubbleForm();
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

            // Place pet on screen：上次位置按「它所在的那块屏」校验。
            // 旧实现只认主屏，宠物上次在副屏保存的位置一启动就会被重置回主屏。
            Screen scr = Screen.FromPoint(new Point(Config.LastX, Config.LastY));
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

            // 定时自发声：在设定基准分钟 ±2 内随机（预设 15/25/45，也可自定义 5~240）。
            _periodicVoiceTimer = new Timer();
            _periodicVoiceTimer.Tick += OnPeriodicVoice;
            ConfigurePeriodicVoiceTimer();

            // 每 0.5 秒检查一次前台窗口是否是无边框全屏（例如 LOL 无边框模式）。
            _zOrderTimer = new Timer();
            _zOrderTimer.Interval = 500;
            _zOrderTimer.Tick += OnZOrderTick;
            _zOrderTimer.Start();

            // 分辨率变化 / 睡眠唤醒：这两个事件来自系统线程，必须切回 UI 线程再动窗口。
            _displayHandler = delegate(object s, EventArgs e) { RunOnUi(EnsureVisibleOnScreen); };
            _powerHandler = delegate(object s, PowerModeChangedEventArgs e)
            {
                if (e.Mode == PowerModes.Resume)
                {
                    RunOnUi(delegate
                    {
                        // 睡眠期间前台/层级可能已变，重排一次并强制重绘。
                        ApplyZOrderToAll();
                        _forceRender = true;
                    });
                }
            };
            SystemEvents.DisplaySettingsChanged += _displayHandler;
            SystemEvents.PowerModeChanged += _powerHandler;
        }

        private readonly EventHandler _displayHandler;
        private readonly PowerModeChangedEventHandler _powerHandler;

        private void RunOnUi(Action action)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(action);
            }
            catch (Exception ex)
            {
                ErrorLog.Report("UiThread", ex);
            }
        }

        // 解析率/显示器热插拔后，宠物可能落在已经不存在的区域。
        private void EnsureVisibleOnScreen()
        {
            Rectangle[] workAreas = new Rectangle[Screen.AllScreens.Length];
            for (int i = 0; i < workAreas.Length; i++)
            {
                workAreas[i] = Screen.AllScreens[i].WorkingArea;
            }
            Rectangle window = new Rectangle((int)_posX + CanvasPadX, (int)_posY + CanvasPadTop,
                GetSpriteWidth(), GetSpriteHeight());
            Rectangle bounds = ResolveVisibleBounds(window, workAreas);
            if (bounds.IsEmpty) return;
            Point fixedPos = ClampIntoWorkArea((int)_posX, (int)_posY,
                new Size(GetWindowWidth(), GetWindowHeight()), bounds, CanvasPadX, CanvasPadTop, CanvasPadBottom);
            _posX = fixedPos.X;
            _posY = fixedPos.Y;
            _forceRender = true;
            if (Visible) RenderFrame();
        }

        /// <summary>
        /// 宠物窗口与哪块屏重叠面积最大，就归那块屏；完全不重叠时取中心最近的屏。
        /// 没有任何屏幕信息时返回 Rectangle.Empty。纯函数，供自检覆盖。
        /// </summary>
        public static Rectangle ResolveVisibleBounds(Rectangle window, Rectangle[] workAreas)
        {
            if (workAreas == null || workAreas.Length == 0) return Rectangle.Empty;
            Rectangle best = workAreas[0];
            long bestOverlap = -1;
            long bestDistance = long.MaxValue;
            int cx = window.Left + window.Width / 2;
            int cy = window.Top + window.Height / 2;
            foreach (Rectangle wa in workAreas)
            {
                // 手动算重叠面积：Rectangle.Intersect 在不相交时返回 Empty，但这里不依赖其符号约定。
                int ox = Math.Max(0, Math.Min(window.Right, wa.Right) - Math.Max(window.Left, wa.Left));
                int oy = Math.Max(0, Math.Min(window.Bottom, wa.Bottom) - Math.Max(window.Top, wa.Top));
                long overlap = (long)ox * oy;
                int wx = wa.Left + wa.Width / 2;
                int wy = wa.Top + wa.Height / 2;
                long dist = (long)(cx - wx) * (cx - wx) + (long)(cy - wy) * (cy - wy);
                if (overlap > bestOverlap || (overlap == bestOverlap && dist < bestDistance))
                {
                    best = wa;
                    bestOverlap = overlap;
                    bestDistance = dist;
                }
            }
            return best;
        }

        /// <summary>
        /// 把窗口左上角夹进工作区（与 UpdatePhysicsAndAI 的边界一致）。纯函数，供自检覆盖。
        /// </summary>
        public static Point ClampIntoWorkArea(int x, int y, Size window, Rectangle work,
            int padX, int padTop, int padBottom)
        {
            int minX = work.Left - padX + 6;
            int maxX = work.Right - window.Width + padX - 6;
            int minY = work.Top - padTop + 6;
            int maxY = work.Bottom - (window.Height - padBottom);
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;
            return new Point(Math.Max(minX, Math.Min(maxX, x)), Math.Max(minY, Math.Min(maxY, y)));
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
            if (!string.IsNullOrEmpty(_startupMidiPath))
            {
                // 双击 .mid 启动：导入并按配置里设定的模式演奏；成功时覆盖默认问候语。
                string path = _startupMidiPath;
                _startupMidiPath = null;
                try
                {
                    ImportMidiDataAndPlay(File.ReadAllBytes(path), "双击打开的曲子");
                    return;
                }
                catch (Exception ex)
                {
                    ErrorLog.Report("StartupMidiOpen", ex);
                }
            }
            ShowSpeech("你好呀！在星露谷的微风里一起工作吧~ ♪", 4000);
        }

        // 当前是否应当置顶：配置开启置顶 且 没有正在为全屏游戏让位。
        private bool EffectiveTopMost
        {
            get { return WindowZOrder.ShouldBeTopMost(Config.TopMost, _fullscreenYield); }
        }

        public bool IsYieldingToFullscreen { get { return _fullscreenYield; } }

        /// <summary>
        /// 把主窗口和所有辅助窗口（对白气泡、食物、日记/统计/设置/熔炉）
        /// 统一套用同一个层级。这是「窗口置顶」开关真正作用于全部窗口的唯一入口。
        /// </summary>
        public void ApplyZOrderToAll()
        {
            bool topMost = EffectiveTopMost;
            IntPtr behind = _fullscreenYield ? _fullscreenHwnd : IntPtr.Zero;

            if (IsHandleCreated) WindowZOrder.Apply(Handle, topMost, behind);
            ApplyZOrderTo(_bubble, topMost, behind);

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
                // 打游戏时暂停按键字符提示，避免任何视觉/输入干扰。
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
            // 定时器回调里的异常不能把整个进程带走；记录后下一 tick 继续。
            try
            {
                TickCore();
            }
            catch (Exception ex)
            {
                ErrorLog.Report("Tick", ex);
            }
        }

        private void TickCore()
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
            FlushPendingNoteOffs();
            PollMidiOpenRequest();
            UpdateMidiAutoPlay();
            UpdatePhysicsAndAI();
            ProcessBites();
            UpdateParticles();

            // 空闲时位置、帧、表情都没变：跳过重绘与 UpdateLayeredWindow。
            // 站立帧约每 500ms 才换一帧，旧实现不管有没有变化都每 50ms 重画一遍。
            if (Visible && IsFrameDirty())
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

            // 同一 tick 内的多次按键合并为一个飘出文字，不重复弹出。
            if (_keyTextDirty)
            {
                _keyTextDirty = false;
                if (Config.KeyboardDanceEnabled && !_fullscreenYield)
                {
                    SpawnTextParticle(_pendingKeyText);
                }
                _pendingKeyText = null;
            }

            if (_bubble.Visible)
            {
                _bubble.UpdateAnchor(GetSpeechAnchor());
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

        /// <summary>
        /// 按键反应的纯逻辑：只决定「要不要冒气泡、冒什么字」，绝不动宠物当前状态。
        /// 返回的 AIState 永远等于传入的 current —— 自检会遍历所有状态与开关组合
        /// 断言这一点，防止以后又把走路/开心/进食打断成按键跳舞。
        /// 菜单打开、全屏让位、隐藏、关闭开关，以及拖拽/下落/逃跑/追食物/进食/动作
        /// 期间不冒气泡（这些动作需要专注），但状态同样保持不变。
        /// </summary>
        internal static AIState ApplyKeyReaction(
            AIState current, bool menuOpen, bool fullscreenYield, bool visible, bool enabled,
            int keys, int lc, int rc, int mc, string typedText, out string bubbleText)
        {
            bubbleText = null;
            if (menuOpen || fullscreenYield || !visible || !enabled) return current;
            if (current == AIState.Drag || current == AIState.Fall || current == AIState.Flee ||
                current == AIState.FeedApproach || current == AIState.Eat || current == AIState.Action)
            {
                return current;
            }

            // Show the actual typed characters in a bubble above the pet's head.
            if (keys > 0 && !string.IsNullOrEmpty(typedText))
            {
                bubbleText = typedText;
            }
            else if ((lc + rc + mc) > 0)
            {
                bubbleText = lc > 0 ? "L" : (rc > 0 ? "R" : "M");
            }
            return current;
        }

        private void ProcessGlobalInput()
        {
            // 键盘弹琴 / MIDI 跟弹：无论其它输入是否存在都排空字母队列。全屏/隐藏/菜单打开时静音并丢弃，
            // 只在真正演奏时才加载音频，避免干扰游戏或泄露密码框内容（入队前已过滤）。
            char musicLetter;
            bool canPlay = Visible && !_fullscreenYield && !_menuOpen;
            bool followMode = Config.MidiMode == 2 && _midiSong != null;
            bool pianoMode = Config.MidiMode == 0 && Config.MusicKeyboardEnabled;
            while (_inputMonitor.TryDequeueMusicKey(out musicLetter))
            {
                if (!canPlay) continue;
                if (followMode) AdvanceMidiByKey();       // 跟弹：任意字母键推进一个音符
                else if (pianoMode) MusicKeys.PlayLetter(musicLetter); // 普通弹琴：字母→音高
            }

            int keys, lc, rc, mc, slot;
            string typedText;
            if (!_inputMonitor.ConsumePending(out keys, out lc, out rc, out mc, out slot, out typedText))
            {
                return;
            }

            Stats.RecordActivity(keys, lc, rc, mc);

            string bubbleText;
            _state = ApplyKeyReaction(_state, _menuOpen, _fullscreenYield, Visible,
                Config.KeyboardDanceEnabled, keys, lc, rc, mc, typedText, out bubbleText);
            if (!string.IsNullOrEmpty(bubbleText))
            {
                SpawnTextBubble(bubbleText);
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
            if (_state == AIState.Happy) return PetAction.Happy;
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

        // 最后一个按键文本；连打时由 OnTick 合并到同一个飘出文字，避免堆叠。
        private string _pendingKeyText;
        private bool _keyTextDirty;

        private void SpawnTextBubble(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _pendingKeyText = text;
            _keyTextDirty = true;
        }

        // 按键提示：和睡觉的 Zzz 一样画在主画布上的浮动粒子——无木框，
        // 从头顶飘出、上浮、淡出消失。连打时只保留最新一个，不堆叠遮挡宠物。
        private static readonly Font KeyTextFont = new Font("Microsoft YaHei", 12f, FontStyle.Bold);

        private void SpawnTextParticle(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                if (!string.IsNullOrEmpty(_particles[i].Text)) _particles.RemoveAt(i);
            }
            _particles.Add(new FloatingParticle
            {
                Text = text,
                OffsetX = _rng.Next(-6, 7),
                OffsetY = 0,
                VelY = -0.85f,
                Life = 52,
                MaxLife = 52
            });
        }

        // 无边框浮动文字：深色描边 + 浅色字（像素 RPG 描边风），尾段淡出。
        private void DrawFloatingText(Graphics g, FloatingParticle p, int canvasWidth)
        {
            string text = p.Text;
            if (string.IsNullOrEmpty(text)) return;

            int maxW = canvasWidth - 12;
            while (text.Length > 1 && g.MeasureString(text, KeyTextFont).Width > maxW)
            {
                text = text.Substring(0, text.Length - 1);
            }

            float ratio = p.MaxLife > 0 ? p.Life / (float)p.MaxLife : 0f;
            int a = (int)(255 * Math.Min(1f, ratio * 1.6f));
            if (a <= 0) return;

            SizeF m = g.MeasureString(text, KeyTextFont);
            float px = (canvasWidth - m.Width) / 2f + p.OffsetX;
            float py = CanvasPadTop - m.Height - 2f + p.OffsetY;

            using (SolidBrush outline = new SolidBrush(Color.FromArgb(a, 58, 30, 10)))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(a, 255, 238, 182)))
            {
                g.DrawString(text, KeyTextFont, outline, px - 1, py);
                g.DrawString(text, KeyTextFont, outline, px + 1, py);
                g.DrawString(text, KeyTextFont, outline, px, py - 1);
                g.DrawString(text, KeyTextFont, outline, px, py + 1);
                g.DrawString(text, KeyTextFont, fill, px, py);
            }
        }

        // ---- 空闲脏检查：上一帧用到的「决定画面」的全部输入 ----
        private Bitmap _lastRenderSprite;
        private int _lastRenderX = int.MinValue;
        private int _lastRenderY = int.MinValue;
        private int _lastRenderOffX = int.MinValue;
        private int _lastRenderOffY = int.MinValue;
        private bool _lastRenderShadow;
        private bool _forceRender = true;

        /// <summary>取本 tick 应显示的精灵帧（不做任何绘制）。纯读取，供脏检查复用。</summary>
        private Bitmap ResolveFrameSprite(out int petOffsetX, out int petOffsetY, out bool shadow)
        {
            PetAnim anim;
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
            int frameIdx = _state == AIState.Action ? _actionFrame : ((_animCounter / speedDiv) & frameMask);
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

            // 按键只冒气泡，不再让宠物跳动：偏移恒为 0，保持漫步/开心等原有姿态。
            petOffsetX = 0;
            petOffsetY = 0;
            shadow = _state != AIState.Drag && _state != AIState.Fall;
            return sprite;
        }

        // 这些输入都没变且没有飘浮表情时，画面与上一帧逐像素相同。
        private bool IsFrameDirty()
        {
            if (_forceRender) return true;
            if (_particles.Count > 0) return true;
            int offX, offY;
            bool shadow;
            Bitmap sprite = ResolveFrameSprite(out offX, out offY, out shadow);
            return sprite != _lastRenderSprite || (int)_posX != _lastRenderX || (int)_posY != _lastRenderY ||
                   offX != _lastRenderOffX || offY != _lastRenderOffY || shadow != _lastRenderShadow;
        }

        private void MarkRendered(Bitmap sprite, int offX, int offY, bool shadow)
        {
            _lastRenderSprite = sprite;
            _lastRenderX = (int)_posX;
            _lastRenderY = (int)_posY;
            _lastRenderOffX = offX;
            _lastRenderOffY = offY;
            _lastRenderShadow = shadow;
            _forceRender = false;
        }

        private void RenderFrame()
        {
            int w = GetWindowWidth();
            int h = GetWindowHeight();
            int spriteW = GetSpriteWidth();
            int spriteH = GetSpriteHeight();

            int petOffsetX, petOffsetY;
            bool shadow;
            Bitmap sprite = ResolveFrameSprite(out petOffsetX, out petOffsetY, out shadow);
            MarkRendered(sprite, petOffsetX, petOffsetY, shadow);

            using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // Soft shadow on ground when near floor
                if (shadow)
                {
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(65, 20, 15, 10)))
                    {
                        int sw = (int)(spriteW * 0.72f);
                        int sh = Math.Max(4, Config.Scale * 2);
                        int sx = (w - sw) / 2;
                        int sy = CanvasPadTop + spriteH - sh / 2 - 2;
                        g.FillEllipse(shadowBrush, sx, sy, sw, sh);
                    }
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

                // Draw floating particles (hearts, notes, Zzz, treats, dizzy, ellipsis, key text)
                foreach (FloatingParticle p in _particles)
                {
                    if (!string.IsNullOrEmpty(p.Text))
                    {
                        DrawFloatingText(g, p, w);
                        continue;
                    }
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

        /// <summary>关闭弹琴时丢弃还没播放的按键，避免关掉后仍补响一串音符。</summary>
        public void ClearMusicQueue()
        {
            _inputMonitor.ClearMusicKeys();
        }

        // MIDI 曲子固定存放在应用数据目录的 midi 子目录；配置里只记文件名。
        internal static string GetMidiDir()
        {
            string dir = Path.Combine(PetConfig.GetAppDataDir(), "midi");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        // 单实例信箱：第二个进程（双击 .mid 触发）把曲子放到这里，运行中的实例轮询取走。
        private static string MidiRequestPath { get { return Path.Combine(GetMidiDir(), "open-request.mid"); } }

        /// <summary>第二个进程投递双击打开的曲子：原子落盘，避免与读取竞争。</summary>
        internal static void DropMidiOpenRequest(string sourcePath)
        {
            byte[] data = File.ReadAllBytes(sourcePath);
            string target = MidiRequestPath;
            string temp = target + ".tmp";
            File.WriteAllBytes(temp, data);
            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
        }

        /// <summary>运行中的实例轮询信箱：发现新请求就导入并按设定方式演奏。</summary>
        private void PollMidiOpenRequest()
        {
            string path = null;
            try
            {
                path = MidiRequestPath;
                if (!File.Exists(path)) return;
                long stamp = File.GetLastWriteTimeUtc(path).Ticks;
                if (stamp == _lastMidiRequestStamp) return;
                byte[] data = File.ReadAllBytes(path);
                _lastMidiRequestStamp = stamp;
                try { File.Delete(path); } catch { }
                ImportMidiDataAndPlay(data, "双击打开的曲子");
            }
            catch (Exception ex)
            {
                ErrorLog.Report("MidiOpenRequestPoll", ex);
                // 读失败时把时间戳复位，下一 tick 重试（文件可能正被写入）。
                _lastMidiRequestStamp = 0;
            }
        }

        /// <summary>重启后加载记住的曲子；解析失败时静默丢弃（不影响启动）。</summary>
        private void LoadRememberedMidi()
        {
            if (string.IsNullOrEmpty(Config.MidiFile)) return;
            try
            {
                string path = Path.Combine(GetMidiDir(), Config.MidiFile);
                if (!File.Exists(path)) { ResetRememberedMidi(); return; }
                string error;
                byte[] data = File.ReadAllBytes(path);
                MidiPlayer.Song song = MidiPlayer.Parse(data, out error);
                if (song == null) { ResetRememberedMidi(); return; }
                _midiSong = song;
                // 完整事件解析失败不影响降级方案：合成器用不了时仍有钢琴跟弹。
                string fullError;
                _midiFull = MidiPlayer.ParseFull(data, out fullError);
                RebuildFallback();
                _midiIndex = 0;
                _midiFullIndex = 0;
                _midiAutoElapsed = 0;
                EnsureSynth();
            }
            catch
            {
                ResetRememberedMidi();
            }
        }

        /// <summary>记住的曲子不见了/坏了：清掉文件名和模式，避免残留 mode=2 让普通弹琴也静音。</summary>
        private void ResetRememberedMidi()
        {
            Config.MidiFile = string.Empty;
            Config.MidiMode = 0;
            _midiSong = null;
            _midiFull = null;
            StopMidiPlayback();
            _fallbackRenderVersion++;
            _fallbackChords = null;
            _fallbackAutoWav = null;
            _fallbackWavInstrument = -1;
            _midiIndex = 0;
            _midiFullIndex = 0;
            _midiAutoElapsed = 0;
            Config.Save();
        }

        /// <summary>托盘菜单「导入 MIDI 文件」：选文件 → 校验 → 复制到应用数据目录 → 记住并加载。</summary>
        public void ImportMidi()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "导入 MIDI 曲子";
            dlg.Filter = "MIDI 文件 (*.mid;*.midi)|*.mid;*.midi|所有文件 (*.*)|*.*";
            dlg.CheckFileExists = true;
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                byte[] data = File.ReadAllBytes(dlg.FileName);
                string error;
                if (!ImportMidiData(data, out error))
                {
                    MessageBox.Show(this, "无法导入：「" + error + "」", "MIDI 导入失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ShowSpeech(Config.MidiMode == 0 ? "🎼 已导入曲子，可在菜单选演奏方式~" :
                           "🎼 已导入曲子，继续上次的演奏方式~", 2600);
            }
            catch (Exception ex)
            {
                ErrorLog.Report("ImportMidi", ex);
                MessageBox.Show(this, "读取文件失败：" + ex.Message, "MIDI 导入失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// 导入曲子数据并记住（菜单导入 / 双击打开共用）。只加载与重置游标，不改演奏模式。
        /// </summary>
        private bool ImportMidiData(byte[] data, out string error)
        {
            error = null;
            MidiPlayer.Song song = MidiPlayer.Parse(data, out error);
            if (song == null) return false;
            string fullError;
            MidiPlayer.FullSong full = MidiPlayer.ParseFull(data, out fullError);
            // 用固定安全文件名存储，避免原文件名里的特殊字符/路径问题。
            string storedName = "song.mid";
            File.WriteAllBytes(Path.Combine(GetMidiDir(), storedName), data);
            Config.MidiFile = storedName;
            _midiSong = song;
            _midiFull = full;
            RebuildFallback(); // 停掉旧曲所有发声通道并重置游标/和弦缓存
            _midiIndex = 0;
            _midiFullIndex = 0;
            _midiAutoElapsed = 0;
            EnsureSynth();
            // 沿用上次选的演奏模式，不强制切成跟弹；只重置播放游标从头开始。
            Config.Save();
            RefreshMenuChecks();
            return true;
        }

        /// <summary>双击 .mid 打开：导入曲子并立刻按配置里设定的演奏方式开始（不改模式）。</summary>
        private void ImportMidiDataAndPlay(byte[] data, string label)
        {
            string error;
            if (!ImportMidiData(data, out error))
            {
                ShowSpeech("打不开这首曲子：" + error, 2600);
                return;
            }
            // 自动播放要求宠物可见；隐藏状态下先唤醒，否则导入了也没声音。
            if (Config.MidiMode == 1 && !Visible) ToggleVisibility();
            switch (Config.MidiMode)
            {
                case 1:
                    ShowSpeech("♪ " + label + "，自动播放开始~", 2600);
                    break;
                case 2:
                    ShowSpeech("♪ " + label + "，敲字母键开始跟弹~", 2600);
                    break;
                default:
                    ShowSpeech("♪ " + label + "，可在菜单选演奏方式~", 2600);
                    break;
            }
        }

        // 文件关联只写 HKCU，不需要管理员权限；两个扩展名都指向同一个 ProgID。
        private const string MidiProgId = "StardewPet.MidiFile";

        /// <summary>查询 .mid 是否已关联到本程序（注册表默认打开方式）。</summary>
        internal static bool IsMidiAssociated()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.mid"))
                {
                    if (key == null) return false;
                    object v = key.GetValue(null);
                    return v != null && string.Equals(v.ToString(), MidiProgId, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        /// <summary>一键关联 / 取消关联 .mid 和 .midi 的双击打开方式。</summary>
        private void ToggleMidiFileAssociation()
        {
            bool turnOn = !IsMidiAssociated();
            try
            {
                string exe = Application.ExecutablePath;
                string command = Program.BuildMidiOpenCommand(exe);
                if (turnOn)
                {
                    using (RegistryKey prog = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + MidiProgId))
                    {
                        prog.SetValue(null, "MIDI 音乐文件（星露谷桌宠）");
                        using (RegistryKey cmd = prog.CreateSubKey(@"shell\open\command"))
                            cmd.SetValue(null, command);
                    }
                    foreach (string ext in new[] { ".mid", ".midi" })
                    {
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext))
                            k.SetValue(null, MidiProgId);
                    }
                    ShowSpeech("🔗 已关联！双击 .mid 就能叫我演奏啦~", 2800);
                }
                else
                {
                    foreach (string ext in new[] { ".mid", ".midi" })
                    {
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext, true))
                        {
                            if (k == null) continue;
                            object v = k.GetValue(null);
                            if (v != null && string.Equals(v.ToString(), MidiProgId, StringComparison.OrdinalIgnoreCase))
                                k.DeleteValue(null);
                        }
                    }
                    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + MidiProgId, false);
                    ShowSpeech("🔗 已取消 .mid 文件关联~", 2400);
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Report("MidiAssociation", ex);
                ShowSpeech("关联文件失败，详见错误日志~", 2600);
            }
            _miMidiAssoc.Checked = IsMidiAssociated();
        }

        /// <summary>切换弹琴音色：0=钢琴，1=长笛。立即生效并写入配置，下次启动沿用。</summary>
        public void SetMusicInstrument(int instrument)
        {
            if (instrument != MusicKeys.InstrumentPiano && instrument != MusicKeys.InstrumentFlute) return;
            if (Config.MusicInstrument == instrument && MusicKeys.Instrument == instrument) return;
            Config.MusicInstrument = instrument;
            MusicKeys.SetInstrument(instrument);
            MidiFallbackSpeaker.Reset();
            // 降级演奏用新乐器重混：停掉旧循环并作废缓存/在途渲染，下次 tick 重新生成。
            StopMidiPlayback();
            _fallbackRenderVersion++;
            _fallbackAutoWav = null;
            _fallbackWavInstrument = -1;
            Config.Save();
            RefreshMenuChecks();
            ShowSpeech(instrument == MusicKeys.InstrumentFlute ? "🎵 换成长笛音色啦~" : "🎹 换成钢琴音色啦~", 1800);
        }

        /// <summary>设置 MIDI 模式：0=普通弹琴，1=自动播放，2=跟随按键。曲子为空时只允许 0。</summary>
        public void SetMidiMode(int mode)
        {
            if (mode < 0 || mode > 2) mode = 0;
            if (mode != 0 && _midiSong == null)
            {
                mode = 0;
                ShowSpeech("先导入一首曲子吧~", 2200);
            }
            Config.MidiMode = mode;
            _midiIndex = 0;
            _midiFullIndex = 0;
            _midiAutoElapsed = 0;
            StopMidiPlayback(); // 离开自动播放/跟弹时停掉所有在发声的通道
            Config.Save();
            RefreshMenuChecks();
        }

        /// <summary>
        /// 为降级演奏预解析和弦组：把完整事件里的所有音符按起音时刻编组，备用。
        /// 系统合成器打不开时，跟弹按「一次按键放一组和弦」，自动播放则整曲混音循环。
        /// </summary>
        private void RebuildFallback()
        {
            // 换曲子时旧曲可能还在循环/跟弹：必须立刻停掉，否则 SoundEngine 的 loop key
            // 仍是 "midi_fallback_auto"，新曲渲染好后 UpdateMidiAutoPlay 会误以为已在播放，
            // 导致新曲一直接不上，用户感觉「导入后切不过去」。
            StopMidiPlayback();
            _fallbackRenderVersion++;
            _fallbackChords = null;
            _fallbackAutoWav = null;
            _fallbackWavInstrument = -1;
            if (_midiFull == null) return;
            try
            {
                MidiFallbackSpeaker.Voice[] voices = MidiFallbackSpeaker.BuildVoices(_midiFull);
                _fallbackChords = MidiFallbackSpeaker.BuildChords(voices, _midiFull.TicksPerQuarter);
            }
            catch (Exception ex)
            {
                ErrorLog.Report("MidiFallback", ex);
            }
        }

        /// <summary>停掉所有正在发声的 MIDI 播放通道（自动循环/跟弹和弦/GM 合成器/待释放音符）。</summary>
        private void StopMidiPlayback()
        {
            SoundEngine.StopLoop();
            SoundEngine.StopTransient();
            if (_synth != null) _synth.AllNotesOff();
            _pendingNoteOffs.Clear();
            if (_inputMonitor != null) _inputMonitor.ClearMusicKeys();
        }

        /// <summary>
        /// 惰性打开系统 GM 合成器：只在第一次真正有曲子时尝试，且只尝试一次。
        /// 沙箱/远程会话里 midiOutOpen 会失败，此时保持 null 走和弦降级，不影响其它功能。
        /// </summary>
        private void EnsureSynth()
        {
            if (_synthTried) return;
            _synthTried = true;
            string reason;
            MidiSynth synth = MidiSynth.TryOpen(out reason);
            if (synth == null)
            {
                ErrorLog.Report("MidiSynth", new Exception(reason));
                return;
            }
            _synth = synth;
        }

        private bool UseSynth { get { return _synth != null && _synth.Available && _midiFull != null; } }

        /// <summary>把一个完整事件发给 GM 合成器（note-on/off、音色、控制器、弯音）。</summary>
        private void SendFullEvent(MidiPlayer.FullEvent ev)
        {
            if (_synth == null) return;
            switch (ev.Kind)
            {
                case 0: _synth.NoteOn(ev.Channel, ev.Data1, ev.Data2); break;
                case 1: _synth.NoteOff(ev.Channel, ev.Data1); break;
                case 2: _synth.ProgramChange(ev.Channel, ev.Data1); break;
                case 3: _synth.ControlChange(ev.Channel, ev.Data1, ev.Data2); break;
                case 4: _synth.SendPitchBend(ev.Channel, ev.Data1, ev.Data2); break;
            }
        }

        /// <summary>跟弹时按原始 MIDI 音高/力度/音色发一个音符，并按真实时长排入释放队列。</summary>
        private void PlayFollowNoteWithSynth(MidiPlayer.Note note)
        {
            if (_synth == null) return;
            _synth.ProgramChange(note.Channel, _midiFull.Programs[note.Channel]);
            _synth.NoteOn(note.Channel, note.MidiPitch, note.Velocity);
            int startMs = MidiPlayer.TicksToMs(_midiSong, note.Tick);
            int durMs = MidiPlayer.TicksToMs(_midiSong, note.Tick + note.DurationTicks) - startMs;
            if (durMs < 60) durMs = 60;
            _pendingNoteOffs.Add(new int[] { note.Channel, note.MidiPitch,
                Environment.TickCount + durMs });
        }

        /// <summary>到点释放跟弹音符（真实音长，避免合成器上音符一直挂着）。</summary>
        private void FlushPendingNoteOffs()
        {
            if (_synth == null || _pendingNoteOffs.Count == 0) return;
            int now = Environment.TickCount;
            for (int i = _pendingNoteOffs.Count - 1; i >= 0; i--)
            {
                int[] p = _pendingNoteOffs[i];
                if (now >= p[2])
                {
                    _synth.NoteOff(p[0], p[1]);
                    _pendingNoteOffs.RemoveAt(i);
                }
            }
        }

        /// <summary>自动播放推进：由 20FPS 的 OnTick 驱动，按 tempo 到点就发下一个事件。</summary>
        private void UpdateMidiAutoPlay()
        {
            if (Config.MidiMode != 1 || _midiSong == null) return;
            if (!Visible || _fullscreenYield || _menuOpen)
            {
                // 预混循环是独立的 SoundPlayer，不受 tick 暂停约束，需显式停掉。
                SoundEngine.StopLoop();
                return; // 全屏/隐藏/菜单时暂停，不累计时间
            }

            if (UseSynth)
            {
                _synth.SyncVolume(SoundEngine.Volume);
                _midiAutoElapsed += _tickTimer.Interval;
                var fullStub = new MidiPlayer.Song {
                    TicksPerQuarter = _midiFull.TicksPerQuarter,
                    TempoUsPerQuarter = _midiFull.Tempos[0].TempoUsPerQuarter,
                    Tempos = _midiFull.Tempos
                };
                while (_midiFullIndex < _midiFull.Events.Length &&
                       _midiAutoElapsed >= MidiPlayer.TicksToMs(fullStub, _midiFull.Events[_midiFullIndex].Tick))
                {
                    SendFullEvent(_midiFull.Events[_midiFullIndex]);
                    _midiFullIndex++;
                }
                if (_midiFullIndex >= _midiFull.Events.Length)
                {
                    // 播完从头循环，保持用户选的自动播放模式不变（不再强制切回普通弹琴）。
                    _synth.AllNotesOff();
                    _midiFullIndex = 0;
                    _midiAutoElapsed = 0;
                }
                return;
            }

            // 降级：整曲预混成一条 PCM（全音符/和弦/力度/真实音长），循环播放。
            // 渲染放到后台线程：长曲子（如 158 秒 / 2450 音符）同步生成约 700 万采样点会
            // 卡住 UI 一两秒，导致刚导入后托盘菜单点不动、模式切换没反应。这里只发起
            // 渲染请求，UI 每帧零成本；渲染完成后由 StartFallbackRender 回写缓存。
            if (_midiFull == null) return;
            if (_fallbackAutoWav == null || _fallbackWavInstrument != MusicKeys.Instrument)
            {
                StartFallbackRender();
                return;
            }
            if (!SoundEngine.IsLooping || SoundEngine.LoopKey != "midi_fallback_auto")
            {
                SoundEngine.PlayLoop(_fallbackAutoWav, "midi_fallback_auto");
            }
        }

        /// <summary>
        /// 后台渲染整曲 WAV。版本号保证换曲/换乐器后旧任务的结果被丢弃，
        /// 渲染全程不占用 UI 线程；完成后用 BeginInvoke 回写缓存，下一 tick 自动开始播放。
        /// </summary>
        private void StartFallbackRender()
        {
            if (_fallbackRenderBusy || _midiFull == null) return;
            _fallbackRenderBusy = true;
            int version = _fallbackRenderVersion;
            MidiPlayer.FullSong song = _midiFull;
            int instrument = MusicKeys.Instrument;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] wav = null;
                try
                {
                    wav = MidiFallbackSpeaker.RenderWholeSong(song, instrument);
                }
                catch (Exception ex)
                {
                    ErrorLog.Report("MidiFallbackRender", ex);
                }
                // 回到 UI 线程回写，避免跨线程访问 WinForms 控件/字段。
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _fallbackRenderBusy = false;
                        if (version != _fallbackRenderVersion || wav == null) return; // 过期结果丢弃
                        _fallbackAutoWav = wav;
                        _fallbackWavInstrument = instrument;
                    });
                }
                catch
                {
                    // 窗口正在关闭：忽略渲染结果即可。
                    _fallbackRenderBusy = false;
                }
            });
        }

        /// <summary>跟随按键推进：每个字母键放出曲子的下一个音符（键盘动作即是演奏动作）。</summary>
        private void AdvanceMidiByKey()
        {
            if (_midiSong == null) return;
            // 跟弹时优先走完整音符编组：一次按键放出该时刻的一整组和弦，
            // 保留原曲音高/力度/音长，而不是旧版折叠成 25 键的单个音符。
            if (!UseSynth && _fallbackChords != null && _fallbackChords.Length > 0)
            {
                if (_midiIndex >= _fallbackChords.Length) _midiIndex = 0;
                MidiFallbackSpeaker.Chord chord = _fallbackChords[_midiIndex];
                byte[] wav = MidiFallbackSpeaker.RenderChord(_midiFull, chord, MusicKeys.Instrument);
                if (wav != null) SoundEngine.PlayTransient(wav, "midi_fallback_chord");
                _midiIndex++;
                if (_midiIndex >= _fallbackChords.Length)
                {
                    SpawnParticle(EmoteType.Music);
                    _midiIndex = 0;
                }
                return;
            }
            if (_midiIndex >= _midiSong.Notes.Length) return;
            MidiPlayer.Note note = _midiSong.Notes[_midiIndex];
            if (UseSynth)
            {
                _synth.SyncVolume(SoundEngine.Volume);
                PlayFollowNoteWithSynth(note);
            }
            else
            {
                MusicKeys.PlayPitch(note.Pitch); // 极端降级：和弦组解析失败时的钢琴单音
            }
            _midiIndex++;
            if (_midiIndex >= _midiSong.Notes.Length)
            {
                SpawnParticle(EmoteType.Music);
                _midiIndex = 0;
            }
        }

        // 定时自发声开关：只负责定时器启停，不改宠物状态、不动其它音效开关。
        public void SetPeriodicVoiceEnabled(bool enabled)
        {
            Config.PeriodicVoiceEnabled = enabled;
            Config.Save();
            ConfigurePeriodicVoiceTimer();
        }

        // 自发声间隔的合法范围：5~240 分钟。预设 15/25/45，也允许在设置里手动输入。
        internal static int ClampPeriodicVoiceMinutes(int minutes)
        {
            return Math.Max(5, Math.Min(240, minutes));
        }

        public void SetPeriodicVoiceMinutes(int minutes)
        {
            Config.PeriodicVoiceMinutes = ClampPeriodicVoiceMinutes(minutes);
            Config.Save();
            ConfigurePeriodicVoiceTimer();
        }

        // 托盘菜单的「自定义间隔」输入窗。用 NumericUpDown 限制在 5~240，避免非法值写进配置。
        private bool PromptCustomVoiceMinutes(out int minutes)
        {
            minutes = Config.PeriodicVoiceMinutes;
            using (Form dlg = new Form())
            {
                dlg.Text = "自定义自发声间隔";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ClientSize = new Size(330, 96);

                Label lbl = new Label
                {
                    Text = "间隔（5~240 分钟）：",
                    Location = new Point(18, 24),
                    Size = new Size(150, 24),
                    Font = new Font("Microsoft YaHei", 9f),
                    BackColor = Color.Transparent
                };
                NumericUpDown nud = new NumericUpDown
                {
                    Minimum = 5,
                    Maximum = 240,
                    Value = ClampPeriodicVoiceMinutes(Config.PeriodicVoiceMinutes),
                    Location = new Point(168, 21),
                    Size = new Size(70, 26)
                };
                Button ok = new Button
                {
                    Text = "确定",
                    DialogResult = DialogResult.OK,
                    Location = new Point(250, 20),
                    Size = new Size(66, 28)
                };
                Button cancel = new Button
                {
                    Text = "取消",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(250, 54),
                    Size = new Size(66, 28)
                };
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                dlg.Controls.Add(lbl);
                dlg.Controls.Add(nud);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);

                if (dlg.ShowDialog() != DialogResult.OK) return false;
                minutes = (int)nud.Value;
                return true;
            }
        }

        /// <summary>
        /// 设置统一音量（0~100）。只改配置与播放器，不出声——设置窗口的滑块拖动时每格都会调用，
        /// 由调用方决定何时试听。
        /// </summary>
        public void SetVolume(int volume)
        {
            int v = Math.Max(0, Math.Min(100, volume));
            Config.Volume = v;
            SoundEngine.Volume = v;
            Config.Save();
        }

        // 试听是临时动作：不改开关、不强行打开复古音，播完立刻恢复原状态。
        private void PlayVoicePreview()
        {
            PetVoice.Enabled = true;
            bool ok = PetVoice.TestPlay(Config.Pet);
            PetVoice.Enabled = Config.AnimalVoiceEnabled;
            if (!ok)
            {
                if (Config.SoundEnabled) RetroAudio.PlayChirp();
                ShowSpeech("这个伙伴还没有专属叫声，先听个复古音吧~", 2400);
            }
        }

        private void OpenErrorLog()
        {
            if (!ErrorLog.HasEntries)
            {
                ShowSpeech("目前没有任何错误记录，一切正常~ 🌿", 2400);
                return;
            }
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + ErrorLog.LogPath + "\"");
            }
            catch (Exception ex)
            {
                ErrorLog.Report("OpenErrorLog", ex);
            }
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
                _particles.Clear();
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

        // 下次自发声的间隔（分钟）：在设定的基准分钟 ±2 内随机，且始终落在 5~240 之间。
        // 纯函数供自检覆盖「预设 15/25/45 + 自定义值」和「±2 抖动」两条约束。
        internal static int NextPeriodicVoiceMinutes(int baseMinutes, int seed)
        {
            int center = ClampPeriodicVoiceMinutes(baseMinutes);
            int jitter = new Random(seed).Next(-2, 3);
            return ClampPeriodicVoiceMinutes(center + jitter);
        }

        private void ConfigurePeriodicVoiceTimer()
        {
            _periodicVoiceTimer.Stop();
            if (!Config.PeriodicVoiceEnabled) return;
            int minutes = NextPeriodicVoiceMinutes(Config.PeriodicVoiceMinutes, Environment.TickCount);
            _periodicVoiceTimer.Interval = minutes * 60 * 1000;
            _periodicVoiceTimer.Start();
        }

        private void OnPeriodicVoice(object sender, EventArgs e)
        {
            // 重新排下一次，间隔在设定基准 ±2 分钟内抖动。
            ConfigurePeriodicVoiceTimer();
            if (!Visible || _fullscreenYield || _menuOpen) return;

            // 用自己的声音：有专属素材才叫，没有（兔子/熔炉）就安静，不用复古音冒充。
            bool wasEnabled = PetVoice.Enabled;
            PetVoice.Enabled = true;
            bool ok = PetVoice.Play(Config.Pet, false);
            PetVoice.Enabled = wasEnabled;
            if (!ok) return; // 没有自有素材 / 音频异常：保持安静，不打扰。

            SpawnParticle(EmoteType.Music);
            ShowSpeech("♪ 在无人的角落，轻轻哼起了歌~", 3000);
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
        private ToolStripMenuItem _miPeriodicVoice;
        private ToolStripMenuItem _miMusicKeyboard;
        private ToolStripMenuItem _miPeriodicVoiceCustom;
        private ToolStripMenuItem _miToggleVisible;
        private readonly Dictionary<int, ToolStripMenuItem> _volumeMenuItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> _periodicVoiceMenuItems = new Dictionary<int, ToolStripMenuItem>();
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
            menu.Items.Add("📝 查看错误日志", null, (s, e) => OpenErrorLog());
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
                // 关闭开关只停飘字，不改状态：宠物保持当前动作继续。
                if (!Config.KeyboardDanceEnabled)
                {
                    for (int i = _particles.Count - 1; i >= 0; i--)
                        if (!string.IsNullOrEmpty(_particles[i].Text)) _particles.RemoveAt(i);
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
                PlayVoicePreview();
            });
            menu.Items.Add(miVoiceTest);

            ToolStripMenuItem miMusic = new ToolStripMenuItem("🎹 键盘弹琴（A~Z 奏出 25 个音高，M 回到 0）", null, (s, e) =>
            {
                Config.MusicKeyboardEnabled = !Config.MusicKeyboardEnabled;
                Config.Save();
                if (!Config.MusicKeyboardEnabled) _inputMonitor.ClearMusicKeys();
            });
            menu.Items.Add(miMusic);
            _miMusicKeyboard = miMusic;

            // 弹琴音色：钢琴 / 长笛，记住上次选择。
            ToolStripMenuItem instrumentMenu = new ToolStripMenuItem("🎵 弹琴音色");
            foreach (int inst in new[] { MusicKeys.InstrumentPiano, MusicKeys.InstrumentFlute })
            {
                int captured = inst;
                ToolStripMenuItem mi = new ToolStripMenuItem(
                    inst == MusicKeys.InstrumentPiano ? "🎹 钢琴（真实钢琴采样）" : "🎵 长笛",
                    null, (s, e) => SetMusicInstrument(captured));
                _instrumentMenuItems[inst] = mi;
                instrumentMenu.DropDownItems.Add(mi);
            }
            menu.Items.Add(instrumentMenu);

            // MIDI 演奏：导入曲子 → 自动播放 / 跟随按键（假装是自己在演奏）。
            ToolStripMenuItem midiMenu = new ToolStripMenuItem("🎼 MIDI 演奏");
            midiMenu.DropDownItems.Add("📂 导入 MIDI 文件…", null, (s, e) => ImportMidi());
            midiMenu.DropDownItems.Add(new ToolStripSeparator());
            foreach (int mode in new[] { 0, 1, 2 })
            {
                int captured = mode;
                string label = mode == 0 ? "🎹 普通键盘弹琴" :
                               mode == 1 ? "▶ 自动播放曲子" : "🎤 跟随按键演奏（假装你在弹）";
                ToolStripMenuItem mi = new ToolStripMenuItem(label, null, (s, e) => SetMidiMode(captured));
                _midiModeMenuItems[mode] = mi;
                midiMenu.DropDownItems.Add(mi);
            }
            _miMidiStatus = new ToolStripMenuItem("（未导入曲子）") { Enabled = false };
            midiMenu.DropDownItems.Add(new ToolStripSeparator());
            midiMenu.DropDownItems.Add(_miMidiStatus);
            midiMenu.DropDownItems.Add(new ToolStripSeparator());
            _miMidiAssoc = new ToolStripMenuItem("🔗 双击 .mid 用桌宠打开（关联文件）", null,
                (s, e) => ToggleMidiFileAssociation());
            midiMenu.DropDownItems.Add(_miMidiAssoc);
            menu.Items.Add(midiMenu);

            _miPeriodicVoice = new ToolStripMenuItem("🎵 定时自发声（用自己的声音）", null, (s, e) =>
            {
                SetPeriodicVoiceEnabled(!Config.PeriodicVoiceEnabled);
            });
            menu.Items.Add(_miPeriodicVoice);

            ToolStripMenuItem periodicVoiceMenu = new ToolStripMenuItem("🕐 自发声间隔");
            foreach (int mins in new[] { 15, 25, 45 })
            {
                int captured = mins;
                ToolStripMenuItem item = new ToolStripMenuItem(
                    string.Format("约每 {0} 分钟 (±2)", mins), null, (s, e) =>
                    {
                        SetPeriodicVoiceMinutes(captured);
                    });
                _periodicVoiceMenuItems[mins] = item;
                periodicVoiceMenu.DropDownItems.Add(item);
            }
            _miPeriodicVoiceCustom = new ToolStripMenuItem("✎ 自定义…（5~240 分钟）", null, (s, e) =>
            {
                int custom;
                if (PromptCustomVoiceMinutes(out custom)) SetPeriodicVoiceMinutes(custom);
            });
            periodicVoiceMenu.DropDownItems.Add(_miPeriodicVoiceCustom);
            menu.Items.Add(periodicVoiceMenu);

            // 音量：SoundPlayer 没有音量接口，由 SoundEngine 在加载时按比例缩放 PCM 实现。
            ToolStripMenuItem volumeMenu = new ToolStripMenuItem("🔊 音量");
            foreach (int vol in new[] { 0, 25, 50, 75, 100 })
            {
                int captured = vol;
                ToolStripMenuItem item = new ToolStripMenuItem(
                    vol == 0 ? "静音" : string.Format("{0}%", vol), null, (s, e) =>
                    {
                        SetVolume(captured);
                        PlayVoicePreview(); // 菜单选档是离散操作，立即听一下新音量
                    });
                _volumeMenuItems[vol] = item;
                volumeMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(volumeMenu);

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
            _miPeriodicVoice.Checked = Config.PeriodicVoiceEnabled;
            _miMusicKeyboard.Checked = Config.MusicKeyboardEnabled;
            foreach (var kv in _instrumentMenuItems) kv.Value.Checked = (kv.Key == MusicKeys.Instrument);
            foreach (var kv in _midiModeMenuItems) kv.Value.Checked = (kv.Key == Config.MidiMode);
            if (_miMidiAssoc != null) _miMidiAssoc.Checked = IsMidiAssociated();
            if (_miMidiStatus != null)
            {
                _miMidiStatus.Text = _midiSong == null ? "（未导入曲子）" :
                    string.Format("已导入：{0} 个音符，约 {1} 秒（{2}）",
                        UseSynth ? (_midiFull != null ? _midiFull.NoteCount : _midiSong.Notes.Length) : _midiSong.Notes.Length,
                        _midiSong.DurationMs / 1000,
                        UseSynth ? "GM 原音色" :
                        (_fallbackChords != null && _fallbackChords.Length > 0 ? "和弦音色" :
                         (MusicKeys.Instrument == MusicKeys.InstrumentFlute ? "长笛音色" : "钢琴音色")));
            }
            bool presetMatched = false;
            foreach (var kv in _periodicVoiceMenuItems)
            {
                kv.Value.Checked = (kv.Key == Config.PeriodicVoiceMinutes);
                if (kv.Value.Checked) presetMatched = true;
            }
            if (_miPeriodicVoiceCustom != null)
            {
                _miPeriodicVoiceCustom.Checked = !presetMatched;
                _miPeriodicVoiceCustom.Text = presetMatched
                    ? "✎ 自定义…（5~240 分钟）"
                    : string.Format("✎ 自定义…（当前 {0} 分钟）", Config.PeriodicVoiceMinutes);
            }
            foreach (var kv in _volumeMenuItems) kv.Value.Checked = (kv.Key == Config.Volume);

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
                _periodicVoiceTimer.Stop();
                _periodicVoiceTimer.Dispose();
                _zOrderTimer.Stop();
                _zOrderTimer.Dispose();
                StopMidiPlayback();
                _fallbackRenderVersion++; // 作废在途的后台渲染，避免退出后回写
                if (_synth != null) { _synth.Dispose(); _synth = null; }
                _inputMonitor.Dispose();
                _bubble.Dispose();
                _foodOverlay.Dispose();
                if (_statusCard != null) _statusCard.Dispose();
                if (_statsForm != null) _statsForm.Dispose();
                if (_settingsForm != null) _settingsForm.Dispose();
                if (_furnaceForm != null) _furnaceForm.Dispose();
                _trayIcon.Dispose();
                if (_appIcon != null) _appIcon.Dispose();
                _menu.Dispose();
            }
            SystemEvents.DisplaySettingsChanged -= _displayHandler;
            SystemEvents.PowerModeChanged -= _powerHandler;
            base.Dispose(disposing);
        }
    }
}
