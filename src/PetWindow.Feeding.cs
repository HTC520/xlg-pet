using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    // 本文件只放「投喂 / 追食物 / 进食阶段机」相关的字段与方法。
    // 窗口、AI 主循环、菜单在 PetWindow.cs。两边是同一个 partial class。
    public partial class PetWindow
    {
        // ===== 投喂相关字段 =====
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
    }
}