using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace StardewDesktopPet
{
    // 仅保留 assets/ 中提供真实素材的角色（熔炉也算，有 furnace.png）。
    public enum PetType
    {
        BlueChicken,
        WhiteChicken,
        GoldenChicken,
        VoidChicken,
        Duck,
        Rabbit,
        Goat,
        Sheep,
        WhiteCow,
        Ostrich,
        FarmCat,
        FarmDog,
        Sebastian,
        Emily,
        Abigail,
        Haley,
        Penny,
        Furnace
    }

    public enum PetAnim
    {
        Idle,
        Walk,
        Happy,
        Sleep,
        Drag,
        Eat,
        Lick,
        LieDown,
        Dance,
        Sit,
        LookUp,
        Coffee
    }

    public enum EmoteType
    {
        Heart,
        Stardrop,
        Music,
        Zzz,
        Parsnip,
        Strawberry,
        VoidMayo,
        Sparkle,
        Hay,
        Ellipsis,
        Dizzy,
        Smile,
        // 用户提供的真实食物素材（assets/food）
        Broccoli,
        Carrot,
        Corn,
        HotPepper,
        Starfruit,
        Wheat,
        GiantCauliflower,
        GiantMelon,
        GiantPowdermelon,
        GiantPumpkin,
        GiantQiFruit
    }

    public static class PixelSprites
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        private static readonly Dictionary<string, Bitmap> SheetCache = new Dictionary<string, Bitmap>();

        public static string GetPetDisplayName(PetType pet)
        {
            switch (pet)
            {
                case PetType.BlueChicken: return "谢恩的蓝鸡";
                case PetType.WhiteChicken: return "鹈鹕镇白鸡";
                case PetType.GoldenChicken: return "黄金鸡";
                case PetType.VoidChicken: return "虚空鸡";
                case PetType.Duck: return "农场鸭子";
                case PetType.Rabbit: return "农场兔子";
                case PetType.Goat: return "农场山羊";
                case PetType.Sheep: return "农场绵羊";
                case PetType.WhiteCow: return "农场白牛";
                case PetType.Ostrich: return "农场鸵鸟";
                case PetType.FarmCat: return "农场猫猫";
                case PetType.FarmDog: return "农场小狗";
                case PetType.Sebastian: return "塞巴斯蒂安";
                case PetType.Emily: return "艾米丽";
                case PetType.Abigail: return "阿比盖尔";
                case PetType.Haley: return "海莉";
                case PetType.Penny: return "潘妮";
                case PetType.Furnace: return "熔炉 · 烧掉烦恼";
                default: return "农场白鸡";
            }
        }

        public static int GetFrameWidth(PetType pet)
        {
            // 猫狗、大型农场动物（山羊/绵羊/牛/鸵鸟）素材是 32×32/帧；其余是 16 宽。
            return pet == PetType.FarmCat || pet == PetType.FarmDog || IsBigFarmAnimal(pet) ? 32 : 16;
        }

        public static int GetFrameHeight(PetType pet)
        {
            // 猫狗、大型农场动物、人物、熔炉是 32 高；小鸡/鸭/兔是 16 高。
            return pet == PetType.FarmCat || pet == PetType.FarmDog || IsBigFarmAnimal(pet) ||
                   IsHuman(pet) || pet == PetType.Furnace ? 32 : 16;
        }

        // 人物共用 16×32 精灵表和同一组动作，双击特色动作再单独区分。
        public static bool IsHuman(PetType pet)
        {
            return pet == PetType.Sebastian || pet == PetType.Emily ||
                   pet == PetType.Abigail || pet == PetType.Haley || pet == PetType.Penny;
        }

        // 8 列动物（山羊/绵羊/牛/鸵鸟）：每方向 2 帧，一行一个方向。
        private static bool IsBigFarmAnimal(PetType pet)
        {
            return pet == PetType.Goat || pet == PetType.Sheep ||
                   pet == PetType.WhiteCow || pet == PetType.Ostrich;
        }

        // 4 列小鸡/鸭/兔：行0-3 四方向，行4+ 站立/进食等。
        private static bool IsSmallFarmAnimal(PetType pet)
        {
            return pet == PetType.WhiteChicken || pet == PetType.BlueChicken ||
                   pet == PetType.GoldenChicken || pet == PetType.VoidChicken ||
                   pet == PetType.Duck || pet == PetType.Rabbit;
        }

        private static bool SupportsAnim(PetType pet, PetAnim anim)
        {
            if (pet == PetType.Furnace) return anim == PetAnim.Idle || anim == PetAnim.Happy || anim == PetAnim.Sleep;
            if (pet == PetType.FarmCat || pet == PetType.FarmDog) return true;
            if (IsHuman(pet))
            {
                // 人物现在有独立的进食动作：不再回退到「喝咖啡 / 拍照」帧。
                return anim == PetAnim.Idle || anim == PetAnim.Walk || anim == PetAnim.Happy ||
                       anim == PetAnim.Dance || anim == PetAnim.Sit || anim == PetAnim.LookUp ||
                       anim == PetAnim.Coffee || anim == PetAnim.Sleep || anim == PetAnim.Eat;
            }
            return anim == PetAnim.Idle || anim == PetAnim.Walk || anim == PetAnim.Happy ||
                   anim == PetAnim.Sleep || anim == PetAnim.Drag || anim == PetAnim.Eat;
        }

        private static PetAnim FallbackAnim(PetType pet, PetAnim anim)
        {
            if (pet == PetType.Furnace) return PetAnim.Idle;
            if (IsHuman(pet))
            {
                if (anim == PetAnim.LieDown || anim == PetAnim.Drag) return PetAnim.Sit;
                if (anim == PetAnim.Lick) return PetAnim.Coffee;
                return PetAnim.Idle;
            }
            if (anim == PetAnim.Lick || anim == PetAnim.Sit) return PetAnim.Idle;
            if (anim == PetAnim.LieDown) return PetAnim.Sleep;
            if (anim == PetAnim.Dance) return PetAnim.Happy;
            if (anim == PetAnim.LookUp || anim == PetAnim.Coffee) return PetAnim.Idle;
            return PetAnim.Idle;
        }

        private static Bitmap GetSheet(string resourceName)
        {
            Bitmap sheet;
            if (SheetCache.TryGetValue(resourceName, out sheet))
            {
                return sheet;
            }

            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                SheetCache[resourceName] = null;
                return null;
            }

            using (stream)
            {
                sheet = new Bitmap(stream);
            }
            SheetCache[resourceName] = sheet;
            return sheet;
        }

        private static Bitmap CropFrame(string resourceName, int frameW, int frameH, int col, int row)
        {
            Bitmap sheet = GetSheet(resourceName);
            if (sheet == null) return null;
            if (col < 0 || row < 0 || (col + 1) * frameW > sheet.Width || (row + 1) * frameH > sheet.Height)
            {
                return null;
            }

            Bitmap frame = new Bitmap(frameW, frameH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(frame))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(sheet, new Rectangle(0, 0, frameW, frameH),
                    new Rectangle(col * frameW, row * frameH, frameW, frameH), GraphicsUnit.Pixel);
            }
            return frame;
        }

        // 返回该角色使用的嵌入素材名（无素材返回 null，回退到程序化像素图）。
        private static string GetAssetName(PetType pet)
        {
            switch (pet)
            {
                case PetType.WhiteChicken: return "white_chicken.png";
                case PetType.BlueChicken: return "Blue Chicken.png";
                case PetType.GoldenChicken: return "Golden Chicken.png";
                case PetType.VoidChicken: return "Void Chicken.png";
                case PetType.Duck: return "Duck.png";
                case PetType.Rabbit: return "Rabbit.png";
                case PetType.Goat: return "Goat.png";
                case PetType.Sheep: return "Sheep.png";
                case PetType.WhiteCow: return "White Cow.png";
                case PetType.Ostrich: return "Ostrich.png";
                case PetType.FarmCat: return "cat2.png";
                case PetType.FarmDog: return "dog3.png";
                case PetType.Sebastian: return "Sebastian.png";
                case PetType.Emily: return "Emily.png";
                case PetType.Abigail: return "Abigail.png";
                case PetType.Haley: return "Haley.png";
                case PetType.Penny: return "Penny.png";
                case PetType.Furnace: return "furnace.png";
                default: return null;
            }
        }

        // 使用用户提供的真实精灵图；返回 false 时回退到程序化像素图。
        private static bool TryGetAssetFrame(PetType pet, PetAnim anim, int frame, int direction, out Bitmap result, int eatFrame = -1)
        {
            result = null;
            string resource = GetAssetName(pet);
            if (resource == null) return false;

            int fw = GetFrameWidth(pet);
            int fh = GetFrameHeight(pet);
            int row;
            int col = frame;

            if (pet == PetType.Furnace)
            {
                row = 0;
                col = frame & 1;
            }
            else if (IsSmallFarmAnimal(pet))
            {
                // 4列×7/14行：行0-3 走路(下/右/上/左)，行4-5 站立，行6 进食；鸭子行更多。
                if (anim == PetAnim.Eat)
                {
                    // 参考项目的小鸡进食：R6 四帧各播一次（200ms/帧），不是两帧来回切。
                    row = 6;
                    col = eatFrame >= 0 ? GetEatColumn(pet, eatFrame) : (frame & 1);
                }
                else if (anim == PetAnim.Sleep)
                {
                    row = 5;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Happy)
                {
                    row = 4;
                    col = 2 + (frame & 1);
                }
                else if (anim == PetAnim.Walk)
                {
                    row = DirectionRow(direction);
                    col = frame & 3;
                }
                else
                {
                    // 站立：面朝前用行4，面朝后/侧用行5，列随朝向。
                    row = (direction == 2) ? 5 : 4;
                    col = (direction == 1 || direction == 3) ? 2 + (frame & 1) : (frame & 1);
                }
            }
            else if (IsBigFarmAnimal(pet))
            {
                // 32×32 帧，4列×5行：行0=下/行1=左/行2=右/行3=上，列0-3 为动画帧；行4 站立。
                if (anim == PetAnim.Sleep || anim == PetAnim.LieDown)
                {
                    row = 4;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Happy || anim == PetAnim.Eat)
                {
                    row = 4;
                    col = (anim == PetAnim.Eat && eatFrame >= 0)
                        ? GetEatColumn(pet, eatFrame) : 2 + (frame & 1);
                }
                else if (anim == PetAnim.Walk)
                {
                    row = BigAnimalRow(direction);
                    col = frame & 3;
                }
                else
                {
                    row = BigAnimalRow(direction);
                    col = 2 + (frame & 1);
                }
            }
            else if (pet == PetType.FarmCat || pet == PetType.FarmDog)
            {
                // 猫 32×32 4列×8行；狗 4列×9行。行0-3 走路，后续动作行。
                bool dog = pet == PetType.FarmDog;
                if (anim == PetAnim.Lick || anim == PetAnim.Eat)
                {
                    row = 5;
                    col = (anim == PetAnim.Eat && eatFrame >= 0)
                        ? GetEatColumn(pet, eatFrame) : (frame & 1);
                }
                else if (anim == PetAnim.LieDown)
                {
                    row = 6;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Sleep)
                {
                    row = dog ? 7 : 7;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Happy || anim == PetAnim.Dance)
                {
                    row = 4;
                    col = 2 + (frame & 1);
                }
                else if (anim == PetAnim.LookUp)
                {
                    row = 2;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Walk)
                {
                    row = DirectionRow(direction);
                    col = frame & 3;
                }
                else
                {
                    row = 4;
                    col = frame & 1;
                }
            }
            else if (IsHuman(pet))
            {
                // 人物 16×32 4列×N行：行0-3 走路(下/左/右/上)，行4+ 丰富动作。
                // 海莉表 R8-C3 是空白帧，原先跳舞取 R8-C2/C3 会一帧有画面一帧空白 → 闪烁。
                // 她真正的左右摇摆跳舞帧在 R7-C0/C1（过去被当成"坐下"），坐下改用 R9 白裙两帧。
                bool haley = pet == PetType.Haley;
                if (anim == PetAnim.Walk)
                {
                    row = DirectionRow(direction);
                    col = frame & 3;
                }
                else if (anim == PetAnim.Dance)
                {
                    row = haley ? 7 : 8;
                    col = haley ? (frame & 1) : 2 + (frame & 1);
                }
                else if (anim == PetAnim.Happy)
                {
                    row = 4;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Eat)
                {
                    // 人物统一用「站立」那一帧做进食基底（R0-C0），不再各用一张持物动作帧；
                    // 食物由 GetHumanEatFrame 叠画，绝不复用喝咖啡 / 拍照 / 举杯帧。
                    row = GetHumanEatRow(pet);
                    col = 0;
                }
                else if (anim == PetAnim.Coffee || anim == PetAnim.Lick)
                {
                    row = 6;
                    col = frame & 1;
                }
                else if (anim == PetAnim.LookUp)
                {
                    row = 3;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Sleep)
                {
                    row = 9;
                    col = frame & 1;
                }
                else if (anim == PetAnim.Sit)
                {
                    row = haley ? 9 : 7;
                    col = frame & 1;
                }
                else
                {
                    row = 0;
                    col = 0;
                }
            }
            else
            {
                return false;
            }

            result = CropFrame(resource, fw, fh, col, row);
            if (result == null) return false;
            // 大动物表只有「朝右」侧面帧；朝左时翻转这张帧，
            // 不能用 RenderFrame 的 _facingLeft 镜像（原生素材统一禁用）。
            if (NeedsLeftMirror(pet, direction))
            {
                result.RotateFlip(RotateFlipType.RotateNoneFlipX);
            }
            return true;
        }

        private static int DirectionRow(int direction)
        {
            if (direction == 1) return 1;
            if (direction == 2) return 2;
            if (direction == 3) return 3;
            return 0;
        }

        // 大型农场动物（山羊/绵羊/白牛/鸵鸟）32×32 表的实测布局：
        //   行0 = 正面朝下、行1 = 侧面朝右、行2 = 背面朝上、
        //   行3 = 特殊动作（混合朝向，不能当走路帧）、行4 = 站立/进食。
        // 旧映射把「右」指到行2（正面大脸站姿）、「左」指到行1（朝右侧面），
        // 于是水平走路时宠物一直横着平移一张正面站姿 —— 就是「走路姿势不对」。
        // 素材没有「侧面朝左」行，朝左时复用行1 再水平镜像（见 NeedsLeftMirror）。
        public static int BigAnimalRow(int direction)
        {
            if (direction == 1) return 1; // 右 -> 侧面朝右
            if (direction == 2) return 2; // 上 -> 背面
            if (direction == 3) return 1; // 左 -> 侧面帧 + 镜像
            return 0;                     // 下 -> 正面
        }

        /// <summary>大型农场动物缺左向帧，需在取帧后水平翻转；其余角色有独立方向行。</summary>
        public static bool NeedsLeftMirror(PetType pet, int direction)
        {
            return IsBigFarmAnimal(pet) && direction == 3;
        }

        // 这些角色使用参考仓库的原生精灵图，自带四个方向的帧。
        // 绘制时不能再按 _facingLeft 做水平镜像，否则朝左的帧会被翻回朝右，看起来像倒着走。
        public static bool HasDirectionalSprites(PetType pet)
        {
            // 所有使用原生四方向精灵图的角色都不需要额外水平镜像。
            return GetAssetName(pet) != null;
        }

        public static bool HasEmbeddedSprites()
        {
            string[] names =
            {
                "white_chicken.png", "Blue Chicken.png", "Golden Chicken.png", "Void Chicken.png",
                "Duck.png", "Rabbit.png", "Goat.png", "Sheep.png", "White Cow.png", "Ostrich.png",
                "cat2.png", "dog3.png", "Sebastian.png", "Emily.png", "Abigail.png", "Haley.png",
                "Penny.png", "furnace.png",
                "Broccoli.png", "Carrot.png", "Corn.png", "Hot_Pepper.png", "Parsnip.png",
                "Starfruit.png", "Strawberry.png", "Wheat.png",
                "Giant_Cauliflower.png", "Giant_Melon.png", "Giant_Powdermelon.png",
                "Giant_Pumpkin.png", "Giant_Qi_Fruit.png"
            };
            for (int i = 0; i < names.Length; i++)
            {
                if (GetSheet(names[i]) == null) return false;
            }
            return true;
        }

        /// <summary>原生素材每方向 4 帧迈步循环；程序化像素图只有 2 帧。</summary>
        public static int GetWalkFrameCount(PetType pet)
        {
            return GetAssetName(pet) != null ? 4 : 2;
        }

        public static Bitmap GetPetFrame(PetType pet, PetAnim anim, int frameIndex, int direction = 0)
        {
            if (!SupportsAnim(pet, anim)) anim = FallbackAnim(pet, anim);

            // 原生素材每个方向是一组 4 帧行走循环（列0~3）。过去统一 &1 只播前两帧，
            // 于是宠物一直在「站立 -> 抬半步」之间抖动，看不出完整迈步。
            int frameCount = anim == PetAnim.Walk ? GetWalkFrameCount(pet) : 2;
            int frame = frameIndex % frameCount;
            string key = string.Format("{0}_{1}_{2}_{3}", pet, anim, frame, direction);
            Bitmap bmp;
            if (Cache.TryGetValue(key, out bmp))
            {
                return bmp;
            }

            Bitmap assetFrame;
            if (TryGetAssetFrame(pet, anim, frame, direction, out assetFrame))
            {
                Cache[key] = assetFrame;
                return assetFrame;
            }

            string[] grid;
            Dictionary<char, Color> palette;

            switch (pet)
            {
                case PetType.BlueChicken:
                    palette = CreateChickenPalette("#60A3EB", "#3874BA", "#9BCEFF");
                    grid = GetChickenGrid(anim, frame);
                    break;
                case PetType.WhiteChicken:
                    palette = CreateChickenPalette("#FFF9EE", "#D9CEB8", "#FFFFFF");
                    grid = GetChickenGrid(anim, frame);
                    break;
                case PetType.FarmCat:
                    palette = CreateCatPalette();
                    grid = GetCatGrid(anim, frame);
                    break;
                case PetType.Sebastian:
                    palette = CreateHumanPalette("#4A3B32", "#2E241F", "#F1C7A4", "#D9A984", "#6C7F9E", "#48596F", "#2E3440", "#20262F", "#C9873F");
                    grid = GetHumanoidGrid(anim, frame);
                    break;
                case PetType.Emily:
                    palette = CreateHumanPalette("#E8B34A", "#B67C26", "#F5CFB0", "#DCAE8B", "#A3385A", "#742744", "#3E6FB0", "#2A4A82", "#F06FA8");
                    grid = GetHumanoidGrid(anim, frame);
                    break;
                case PetType.Abigail:
                    palette = CreateHumanPalette("#7B4FD1", "#523492", "#F3C7A6", "#D7A07D", "#4F7A45", "#33582C", "#3B3346", "#282231", "#F2D25A");
                    grid = GetHumanoidGrid(anim, frame);
                    break;
                case PetType.Furnace:
                    palette = CreateFurnacePalette();
                    grid = GetFurnaceGrid(anim, frame);
                    break;
                default:
                    palette = CreateChickenPalette("#FFF9EE", "#D9CEB8", "#FFFFFF");
                    grid = GetChickenGrid(anim, frame);
                    break;
            }

            bmp = RenderGrid(grid, palette, GetFrameWidth(pet), GetFrameHeight(pet));
            Cache[key] = bmp;
            return bmp;
        }

        // 参考项目的 R6 是完整的 4 帧啄食循环（200ms/帧，播完一轮即止）。
        // 不同动物素材的进食帧位置不同，这里统一给出 4 帧对应的列序列。
        public static int GetEatColumn(PetType pet, int eatFrame)
        {
            int i = eatFrame & 3;
            if (pet == PetType.Duck)
            {
                // 鸭子的 R6：C0/C1 抬头，C2/C3 低头入水 → 抬头/低头交替成啄食。
                int[] duck = { 0, 2, 1, 3 };
                return duck[i];
            }
            if (IsBigFarmAnimal(pet) || pet == PetType.FarmDog) return 2 + (i & 1);
            if (pet == PetType.FarmCat || IsSmallFarmAnimal(pet)) return i;
            return i & 1;
        }

        // 人物进食统一使用站立帧所在的行（R0），5 位角色完全一致，
        // 不再按角色挑「手靠近脸 / 胸前持物」的不同动作行。
        public static int GetHumanEatRow(PetType pet)
        {
            return 0;
        }

        // 动物进食：4 帧一次过的独立入口，不复用常规 2 帧循环。
        public static Bitmap GetPetEatFrame(PetType pet, int eatFrame, int direction)
        {
            int col = GetEatColumn(pet, eatFrame);
            string key = string.Format("eat4_{0}_{1}_{2}", pet, col, direction);
            Bitmap bmp;
            if (Cache.TryGetValue(key, out bmp)) return bmp;

            Bitmap asset;
            if (TryGetAssetFrame(pet, PetAnim.Eat, 0, direction, out asset, eatFrame))
            {
                Cache[key] = asset;
                return asset;
            }
            bmp = GetPetFrame(pet, PetAnim.Eat, col & 1, direction);
            Cache[key] = bmp;
            return bmp;
        }

        // 食物表情是 32×32 画布（普通作物内容只占中间 16px）。
        // 取非透明包围盒后再缩到手中尺寸，否则直接缩整张画布会让食物只剩几个像素。
        public static Bitmap GetFoodThumbnail(EmoteType food, int size)
        {
            int s = Math.Max(3, size);
            string key = "foodthumb_" + food + "_" + s;
            Bitmap cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            Bitmap src = GetEmote(food);
            int minX = src.Width, minY = src.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < src.Height; y++)
            {
                for (int x = 0; x < src.Width; x++)
                {
                    if (src.GetPixel(x, y).A <= 8) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < minX)
            {
                minX = 0; minY = 0; maxX = src.Width - 1; maxY = src.Height - 1;
            }

            int cw = maxX - minX + 1;
            int ch = maxY - minY + 1;
            int dw = Math.Max(3, Math.Min(s, (int)Math.Round(s * (double)cw / Math.Max(cw, ch))));
            int dh = Math.Max(3, Math.Min(s, (int)Math.Round(s * (double)ch / Math.Max(cw, ch))));
            Bitmap thumb = new Bitmap(dw, dh, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(thumb))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(src, new Rectangle(0, 0, dw, dh),
                    new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
            }
            Cache[key] = thumb;
            return thumb;
        }

        // 人物「站立品尝」：5 位角色统一站立帧 + 手中食物 + 点头 + 咀嚼像素。
        // phase: 0 取出 / 1 举到嘴边 / 2 咀嚼 / 3 咽下；食物随口数逐档缩小。
        public static Bitmap GetHumanEatFrame(PetType pet, EmoteType food, int phase,
            int frame, int direction, int biteIndex, int totalBites)
        {
            int total = Math.Max(1, totalBites);
            int step = Math.Max(0, Math.Min(biteIndex, total - 1));
            string key = string.Format("humaneat_{0}_{1}_{2}_{3}_{4}_{5}_{6}",
                pet, food, phase, frame & 1, direction, step, total);
            Bitmap cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            // 5 位人物统一使用同一张站立帧：动画只靠点头 bob、食物上移 / 缩小 / 消失体现。
            Bitmap baseFrame = GetPetFrame(pet, PetAnim.Idle, 0, direction);
            int w = baseFrame.Width;
            int h = baseFrame.Height;
            Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;

                int bob = (phase == 2 && (frame & 1) == 1) ? 1 : 0;
                g.DrawImage(baseFrame, new Rectangle(0, bob, w, h),
                    new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);

                // 先前海莉的持物基底帧带青色杯子/相机，需要擦除；改用站立帧后已无持物。
                float remain = 1f - (float)step / total; // 100% → 75% → 50% → 25%
                // 站立帧的脸在 y≈7~13：食物最大 6px 且停在胸口/下巴，
                // 既看得出「举起来吃」，又不会糊住整张脸。
                int size = Math.Max(3, (int)Math.Round(6 * remain));
                if (phase == 2) size = Math.Max(3, size - 1); // 咀嚼时小一档
                int fy;
                switch (phase)
                {
                    case 0: fy = 19; break; // 取出：手中 / 胸前
                    case 1: fy = 13; break; // 举到嘴边（下巴附近）
                    case 2: fy = 14; break; // 咀嚼
                    default: fy = 14; break;
                }
                if (phase != 3) // 咽下：食物已经吃完，不再画
                {
                    Bitmap foodBmp = GetFoodThumbnail(food, size);
                    int fx = (w - foodBmp.Width) / 2;
                    g.DrawImage(foodBmp, fx, fy + bob + (size - foodBmp.Height) / 2,
                        foodBmp.Width, foodBmp.Height);
                }

                if (phase == 2)
                {
                    using (SolidBrush chew = new SolidBrush(Color.FromArgb(210, 74, 46, 34)))
                    {
                        g.FillRectangle(chew, 7, 10 + bob, 2, 1);
                    }
                }
            }

            // 面朝左时整体水平翻转，让手中食物落在靠近食物的那一侧。
            if (direction == 3) canvas.RotateFlip(RotateFlipType.RotateNoneFlipX);
            Cache[key] = canvas;
            return canvas;
        }

        // 食物素材所在的嵌入资源名（无对应素材返回 null）。
        private static string GetFoodAssetName(EmoteType emote)
        {
            switch (emote)
            {
                case EmoteType.Parsnip: return "Parsnip.png";
                case EmoteType.Strawberry: return "Strawberry.png";
                case EmoteType.Broccoli: return "Broccoli.png";
                case EmoteType.Carrot: return "Carrot.png";
                case EmoteType.Corn: return "Corn.png";
                case EmoteType.HotPepper: return "Hot_Pepper.png";
                case EmoteType.Starfruit: return "Starfruit.png";
                case EmoteType.Wheat: return "Wheat.png";
                case EmoteType.GiantCauliflower: return "Giant_Cauliflower.png";
                case EmoteType.GiantMelon: return "Giant_Melon.png";
                case EmoteType.GiantPowdermelon: return "Giant_Powdermelon.png";
                case EmoteType.GiantPumpkin: return "Giant_Pumpkin.png";
                case EmoteType.GiantQiFruit: return "Giant_Qi_Fruit.png";
                default: return null;
            }
        }

        public static bool IsFoodEmote(EmoteType emote)
        {
            return GetFoodAssetName(emote) != null;
        }

        // 托盘里所有可投喂的食物（含程序绘制的干草 / 虚空蛋黄酱 / 星之果实）。
        public static bool IsFeedFood(EmoteType emote)
        {
            return IsFoodEmote(emote) || emote == EmoteType.Hay ||
                   emote == EmoteType.VoidMayo || emote == EmoteType.Stardrop;
        }

        private static Bitmap LoadFoodBitmap(EmoteType emote)
        {
            string name = GetFoodAssetName(emote);
            if (name == null) return null;
            Bitmap sheet = GetSheet(name);
            if (sheet == null) return null;

            // 统一输出 32×32 画布，方便桌面预览与头顶表情共用同一套尺寸。
            // 画布内仍区分大小：巨型作物撑满 32px，普通作物只占 16px 居中。
            // 原始素材：普通 48×48，巨型 96×116~122；等比缩放保持像素清晰。
            bool giant = name.StartsWith("Giant_", StringComparison.Ordinal);
            int contentW = giant ? 32 : 16;
            int contentH = Math.Max(1, (int)Math.Round(sheet.Height * (double)contentW / sheet.Width));
            if (contentH > 32)
            {
                contentH = 32;
                contentW = Math.Max(1, (int)Math.Round(sheet.Width * 32.0 / sheet.Height));
            }
            Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(sheet, new Rectangle((32 - contentW) / 2, (32 - contentH) / 2, contentW, contentH),
                    new Rectangle(0, 0, sheet.Width, sheet.Height), GraphicsUnit.Pixel);
            }
            return bmp;
        }

        public static Bitmap GetEmote(EmoteType emote)
        {
            string key = "emote_" + emote;
            Bitmap bmp;
            if (Cache.TryGetValue(key, out bmp))
            {
                return bmp;
            }

            // 用户提供的真实食物素材优先。
            Bitmap food = LoadFoodBitmap(emote);
            if (food != null)
            {
                Cache[key] = food;
                return food;
            }

            string[] grid;
            Dictionary<char, Color> palette = new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#2B1B17") },
                { 'R', ColorTranslator.FromHtml("#F04444") },
                { 'r', ColorTranslator.FromHtml("#B82532") },
                { 'W', ColorTranslator.FromHtml("#FFFFFF") },
                { 'P', ColorTranslator.FromHtml("#A64CE6") },
                { 'p', ColorTranslator.FromHtml("#6E28A8") },
                { 'G', ColorTranslator.FromHtml("#5CC445") },
                { 'g', ColorTranslator.FromHtml("#3A8C29") },
                { 'Y', ColorTranslator.FromHtml("#FFD84D") },
                { 'y', ColorTranslator.FromHtml("#D99B26") },
                { 'B', ColorTranslator.FromHtml("#4B9CF5") },
                { 'C', ColorTranslator.FromHtml("#F5DFB0") },
                { 'c', ColorTranslator.FromHtml("#CCA86E") },
                { 'K', ColorTranslator.FromHtml("#2B2638") },
                { 'k', ColorTranslator.FromHtml("#4B4361") }
            };

            switch (emote)
            {
                case EmoteType.Heart:
                    grid = new[]
                    {
                        "............",
                        "..OOO..OOO..",
                        ".ORWROORWRO.",
                        ".ORRRORRRRO.",
                        ".ORRRRRRRrO.",
                        "..ORRRRRrO..",
                        "...ORRRrO...",
                        "....ORrO....",
                        ".....OO.....",
                        "............"
                    };
                    break;
                case EmoteType.Stardrop:
                    grid = new[]
                    {
                        ".....OO.....",
                        "....OGGO....",
                        "...OGggGO...",
                        "..OOOPPOOO..",
                        ".OPWWPPPPpO.",
                        "OPWPPPPPPPpO",
                        "OPPPPPPPPPpO",
                        ".OPPPPPPPpO.",
                        "..OPPPPPpO..",
                        "...OOPPOO...",
                        ".....OO....."
                    };
                    break;
                case EmoteType.Strawberry:
                    grid = new[]
                    {
                        "....OOOO....",
                        "...OGggGO...",
                        "..OOGggGOO..",
                        ".ORRWYRRRrO.",
                        ".ORRRRRWRrO.",
                        ".ORYRRRRYrO.",
                        "..ORRRWRrO..",
                        "...ORRYrO...",
                        "....ORrO....",
                        ".....OO....."
                    };
                    break;
                case EmoteType.Parsnip:
                    grid = new[]
                    {
                        "...O..O..O..",
                        "..OGOOGOGO..",
                        "...OGggGO...",
                        "....OOOO....",
                        "...OCWWcO...",
                        "...OCCCcO...",
                        "....OCCcO...",
                        "....OCcO....",
                        ".....OcO....",
                        ".....OO....."
                    };
                    break;
                case EmoteType.VoidMayo:
                    grid = new[]
                    {
                        "...OOOOOO...",
                        "..ORRRRRRO..",
                        "...OOOOOO...",
                        "..OKkKKKKO..",
                        ".OKWKKKKKKO.",
                        ".OKKRRRRKKO.",
                        ".OKKKKKKKKO.",
                        ".OKKKKKKKKO.",
                        "..OOOOOOOO.."
                    };
                    break;
                case EmoteType.Music:
                    grid = new[]
                    {
                        ".....OOOOO..",
                        "....OBBBBB..",
                        "....OB...O..",
                        "....OB...O..",
                        "..OOOB..OO..",
                        ".OBBBOBBBBO.",
                        ".OBBBOBBBBO.",
                        "..OOO..OOO.."
                    };
                    break;
                case EmoteType.Zzz:
                    grid = new[]
                    {
                        "......OOOO..",
                        ".......OBO..",
                        "......OBO...",
                        "..OOOOOOO...",
                        "...OBO......",
                        "..OBO.......",
                        "..OOOO......"
                    };
                    break;
                case EmoteType.Hay:
                    grid = new[]
                    {
                        "....OOOO....",
                        "..OOYYYYOO..",
                        ".OYYyYYyYYO.",
                        "OYYyYYYYyYYO",
                        "OYYyYyyYyYYO",
                        "OYyYYYYYYyYO",
                        ".OyyyyyyyyO.",
                        "..OOOOOOOO.."
                    };
                    break;
                case EmoteType.Ellipsis:
                    grid = new[]
                    {
                        "..OOOOOOOO..",
                        ".OWWWWWWWWO.",
                        ".OWKWWKWWKO.",
                        ".OWWWWWWWWO.",
                        "..OOOOOOOO..",
                        "....OOO.....",
                        "....OO......"
                    };
                    break;
                case EmoteType.Dizzy:
                    grid = new[]
                    {
                        "..OOOOOO....",
                        ".OYYYYYYOO..",
                        "OYYOOYYYYYO.",
                        "OYOYYOYYOYO.",
                        "OYYOOYYYYYO.",
                        ".OYYYYYYYO..",
                        "...OOOOOO..."
                    };
                    break;
                case EmoteType.Smile:
                    grid = new[]
                    {
                        "..OOOOOOOO..",
                        ".OYYYYYYYYO.",
                        ".OYKYYYYKYO.",
                        ".OYRYYYYRYO.",
                        ".OYYKYYKYYO.",
                        ".OYYYKKYYYO.",
                        "..OOOOOOOO.."
                    };
                    break;
                default: // Sparkle
                    grid = new[]
                    {
                        "....OO....",
                        "....YY....",
                        "..O.YY.O..",
                        "..YYYYYY..",
                        "OOYYYYYYOO",
                        "..YYYYYY..",
                        "..O.YY.O..",
                        "....YY....",
                        "....OO...."
                    };
                    break;
            }

            bmp = RenderGrid(grid, palette);
            // 程序绘制的食物也统一到 32×32 画布，与其他食物保持一致的可点击尺寸。
            if (IsFeedFood(emote) && (bmp.Width != 32 || bmp.Height != 32))
            {
                Bitmap padded = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(padded))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    int drawW = Math.Min(32, bmp.Width);
                    int drawH = Math.Min(32, bmp.Height);
                    g.DrawImage(bmp, (32 - drawW) / 2, (32 - drawH) / 2, drawW, drawH);
                }
                bmp.Dispose();
                bmp = padded;
            }
            Cache[key] = bmp;
            return bmp;
        }

        public static Bitmap GetKeyboardProp(int activeSlot)
        {
            int slot = ((activeSlot % 3) + 3) % 3;
            string key = "prop_keyboard_" + slot;
            Bitmap bmp;
            if (Cache.TryGetValue(key, out bmp))
            {
                return bmp;
            }

            Dictionary<char, Color> palette = new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#3A1E0D") }, // Dark wood outline
                { 'W', ColorTranslator.FromHtml("#9E5B28") }, // Wood frame
                { 'w', ColorTranslator.FromHtml("#733D16") }, // Wood shade
                { 'K', ColorTranslator.FromHtml("#FFF3D6") }, // Cream keycap
                { 'k', ColorTranslator.FromHtml("#DEC79B") }, // Keycap shadow
                { 'A', ColorTranslator.FromHtml("#6CE055") }, // Lit active keycap
                { 'a', ColorTranslator.FromHtml("#3CA829") }  // Active keycap shade
            };

            // 20x7 crisp retro wooden mechanical keyboard
            string rowKeysTop = slot == 0
                ? "OWAAKWKKWKKWKKWKKWKO"
                : (slot == 1 ? "OWKKWKKWAAKWKKWKKWKO" : "OWKKWKKWKKWKKWAAKWKO");
            string rowKeysBot = slot == 0
                ? "OwaakKKKKKKKKKKKKkkO"
                : (slot == 1 ? "OwkkkKKaakKKKKKKKkkO" : "OwkkkKKKKKKKKKaakkkO");

            string[] grid = new[]
            {
                ".OOOOOOOOOOOOOOOOOO.",
                "OWWWWWWWWWWWWWWWWWWO",
                rowKeysTop,
                rowKeysBot,
                "OWWKKKKKKKKKKKKKKWWO",
                "OwwwwwwwwwwwwwwwwwwO",
                ".OOOOOOOOOOOOOOOOOO."
            };

            bmp = RenderGrid(grid, palette);
            Cache[key] = bmp;
            return bmp;
        }

        private static Dictionary<char, Color> CreateJunimoPalette(string main, string shade, string highlight)
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#2B1B17") }, // Dark outline
                { 'M', ColorTranslator.FromHtml(main) },      // Body main
                { 'S', ColorTranslator.FromHtml(shade) },     // Body shade
                { 'H', ColorTranslator.FromHtml(highlight) }, // Body highlight
                { 'L', ColorTranslator.FromHtml("#58B83C") }, // Leaf green
                { 'l', ColorTranslator.FromHtml("#397D26") }, // Stem/leaf dark
                { 'E', ColorTranslator.FromHtml("#2B1B17") }, // Eye
                { 'C', ColorTranslator.FromHtml("#FF9CA8") }  // Blush cheek
            };
        }

        private static Dictionary<char, Color> CreateChickenPalette(string main, string shade, string highlight)
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#2B1B17") }, // Outline
                { 'M', ColorTranslator.FromHtml(main) },      // Body
                { 'S', ColorTranslator.FromHtml(shade) },     // Wing/shadow
                { 'H', ColorTranslator.FromHtml(highlight) }, // Highlight
                { 'R', ColorTranslator.FromHtml("#E64040") }, // Red comb/wattle
                { 'B', ColorTranslator.FromHtml("#F59E2D") }, // Orange beak/feet
                { 'E', ColorTranslator.FromHtml("#231715") }, // Eye
                { 'C', ColorTranslator.FromHtml("#FF9AA8") }  // Cheek
            };
        }

        private static Dictionary<char, Color> CreateSlimePalette()
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#1D3D22") },
                { 'M', ColorTranslator.FromHtml("#55CF5E") },
                { 'S', ColorTranslator.FromHtml("#349940") },
                { 'H', ColorTranslator.FromHtml("#A6FF9E") },
                { 'W', ColorTranslator.FromHtml("#FFFFFF") },
                { 'E', ColorTranslator.FromHtml("#1A211B") },
                { 'C', ColorTranslator.FromHtml("#FF8CA3") }
            };
        }

        private static Dictionary<char, Color> CreateKrobusPalette()
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#110F17") },
                { 'M', ColorTranslator.FromHtml("#292536") },
                { 'S', ColorTranslator.FromHtml("#1B1826") },
                { 'H', ColorTranslator.FromHtml("#443E59") },
                { 'W', ColorTranslator.FromHtml("#F5F2FF") },
                { 'E', ColorTranslator.FromHtml("#FFFFFF") }
            };
        }

        private static string[] GetJunimoGrid(PetAnim anim, int frame)
        {
            if (anim == PetAnim.Happy)
            {
                if (frame == 0)
                {
                    return new[]
                    {
                        ".......OO.......",
                        "......OlLO......",
                        ".......OlO......",
                        "....OOOOOOOO....",
                        ".OOOHMMMMMMMO...",
                        "OMOMHHMMMMMMMSO.",
                        ".OOMMMMMMMMMMMSO",
                        "..OMEMMMMMMEMSO.",
                        "..OCMMMMMMMMCSO.",
                        "..OMMMMMMMMMMSO.",
                        "...OSSSSSSSSSO..",
                        "....OOOOOOOOO...",
                        "....OO....OO....",
                        "....OO....OO....",
                        "................",
                        "................"
                    };
                }
                return new[]
                {
                    "......OlLO......",
                    ".......OlO......",
                    "....OOOOOOOO....",
                    ".OOOHMMMMMMMOOO.",
                    "OMOMHHMMMMMMMSMO",
                    ".OOMMMMMMMMMMMSO",
                    "..OMEMMMMMMEMSO.",
                    "..OCMMMMMMMMCSO.",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "....OOOOOOOOO...",
                    "...OO......OO...",
                    "...OO......OO...",
                    "................",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Sleep)
            {
                return new[]
                {
                    "................",
                    "................",
                    ".......OO.......",
                    "......OlLO......",
                    ".......OlO......",
                    "....OOOOOOOO....",
                    "...OHMMMMMMMO...",
                    "..OMHHMMMMMMMSO.",
                    "..OMMMMMMMMMMMSO",
                    ".OOMEEEMMMMEEMSO",
                    ".OMMMMMMMMMMMMSO",
                    ".OOCMMMMMMMMCSO.",
                    "..OSSSSSSSSSSSO.",
                    "...OOOOOOOOOOO..",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Drag)
            {
                if (frame == 0)
                {
                    return new[]
                    {
                        ".......OO.......",
                        "......OlLO......",
                        ".......OlO......",
                        "....OOOOOOOO....",
                        "...OHMMMMMMMO...",
                        ".OOMHHMMMMMMMSO.",
                        "OMMMMMMMMMMMMMOO",
                        ".OOMEMMMMMMEMSO.",
                        "..OCMMMMMMMMCSO.",
                        "..OMMMMMMMMMMSO.",
                        "...OSSSSSSSSSO..",
                        "....OOOOOOOOO...",
                        "...OO.......OO..",
                        "..OO.........OO.",
                        "................",
                        "................"
                    };
                }
                return new[]
                {
                    ".......OO.......",
                    "......OlLO......",
                    ".......OlO......",
                    "....OOOOOOOO....",
                    "...OHMMMMMMMO...",
                    ".OOMHHMMMMMMMSO.",
                    "OMMMMMMMMMMMMMOO",
                    ".OOMEMMMMMMEMSO.",
                    "..OCMMMMMMMMCSO.",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "....OOOOOOOOO...",
                    "....OO.....OO...",
                    ".....OO...OO....",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Walk)
            {
                if (frame == 0)
                {
                    return new[]
                    {
                        "................",
                        ".......OO.......",
                        "......OlLO......",
                        ".......OlO......",
                        "....OOOOOOOO....",
                        "...OHMMMMMMMO...",
                        "..OMHHMMMMMMMSO.",
                        ".OOMMMMMMMMMMMSO",
                        "OMOMEMMMMMMEMSMO",
                        ".OOCMMMMMMMMCSO.",
                        "..OMMMMMMMMMMSO.",
                        "...OSSSSSSSSSO..",
                        "....OOOOOOOOO...",
                        "...OO......OO...",
                        "...OO...........",
                        "................"
                    };
                }
                return new[]
                {
                    "................",
                    ".......OO.......",
                    "......OlLO......",
                    ".......OlO......",
                    "....OOOOOOOO....",
                    "...OHMMMMMMMO...",
                    "..OMHHMMMMMMMSO.",
                    ".OOMMMMMMMMMMMSO",
                    "OMOMEMMMMMMEMSMO",
                    ".OOCMMMMMMMMCSO.",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "....OOOOOOOOO...",
                    "....OO......OO..",
                    "............OO..",
                    "................"
                };
            }

            // Idle / Eat
            if (frame == 0)
            {
                return new[]
                {
                    "................",
                    ".......OO.......",
                    "......OlLO......",
                    ".......OlO......",
                    "....OOOOOOOO....",
                    "...OHMMMMMMMO...",
                    "..OMHHMMMMMMMSO.",
                    ".OOMMMMMMMMMMMSO",
                    "OMOMEMMMMMMEMSMO",
                    ".OOCMMMMMMMMCSO.",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "....OOOOOOOOO...",
                    "....OO....OO....",
                    "....OO....OO....",
                    "................"
                };
            }
            return new[]
            {
                "................",
                "................",
                ".......OO.......",
                "......OlLO......",
                ".......OlO......",
                "....OOOOOOOO....",
                "...OHMMMMMMMO...",
                "..OMHHMMMMMMMSO.",
                ".OOMMMMMMMMMMMSO",
                "OMOMEMMMMMMEMSMO",
                ".OOCMMMMMMMMCSO.",
                "..OMMMMMMMMMMSO.",
                "...OSSSSSSSSSO..",
                "....OOOOOOOOO...",
                "....OO....OO....",
                "................"
            };
        }

        private static string[] GetChickenGrid(PetAnim anim, int frame)
        {
            if (anim == PetAnim.Sleep)
            {
                return new[]
                {
                    "................",
                    "................",
                    "................",
                    ".....OOO........",
                    "....ORRRO.......",
                    "....OOOOOO......",
                    "...OHMMMMMO.....",
                    "..OMEMMMMMMO....",
                    ".OBOMCMMMSSMO...",
                    "..OOMMMMMSSSMO..",
                    "..OMMMMMMSSSMO..",
                    "...OSSSSSSSSO...",
                    "....OOOOOOOO....",
                    "................",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Eat)
            {
                if (frame == 0)
                {
                    return new[]
                    {
                        "................",
                        "......OOO.......",
                        ".....ORRRO......",
                        ".....OOOOOO.....",
                        "....OHMMMMMO....",
                        "...OMEMMMMMMO...",
                        "..OBOMCMMMMMOO..",
                        "...OOMMMSSSMMMO.",
                        "....OMMMSSSMMMO.",
                        "....OMMMSSSMMO..",
                        ".....OSSSSSSO...",
                        "......OOOOOO....",
                        "......OB..OB....",
                        ".....OBB..OBB...",
                        "................",
                        "................"
                    };
                }
                return new[]
                {
                    "................",
                    "................",
                    ".....OOO........",
                    "....ORRRO.......",
                    "....OOOOOO......",
                    "...OHMMMMMO.....",
                    "..OMEMMMMMMO....",
                    ".OBOMCMMMMMOO...",
                    "..OOMMMSSSMMMO..",
                    "...OMMMSSSMMMO..",
                    "....OSSSSSSO....",
                    ".....OOOOOO.....",
                    ".....OB..OB.....",
                    "....OBB..OBB....",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Walk || anim == PetAnim.Drag || anim == PetAnim.Happy)
            {
                if (frame == 0)
                {
                    return new[]
                    {
                        ".....OOO........",
                        "....ORRRO.......",
                        "....OOOOOO......",
                        "...OHMMMMMO.....",
                        "..OMEMMMMMMO....",
                        ".OBOMCMMMMMOO...",
                        "..OOMMMSSSMMMO..",
                        "...OMMMSSSMMMO..",
                        "...OMMMSSSMMO...",
                        "....OSSSSSSO....",
                        ".....OOOOOO.....",
                        ".....OB..OB.....",
                        "....OBB.........",
                        "................",
                        "................",
                        "................"
                    };
                }
                return new[]
                {
                    "................",
                    ".....OOO........",
                    "....ORRRO.......",
                    "....OOOOOO......",
                    "...OHMMMMMO.....",
                    "..OMEMMMMMMO....",
                    ".OBOMCMMMMMOO...",
                    "..OOMMMSSSMMMO..",
                    "...OMMMSSSMMMO..",
                    "...OMMMSSSMMO...",
                    "....OSSSSSSO....",
                    ".....OOOOOO.....",
                    ".....OB..OB.....",
                    ".........OBB....",
                    "................",
                    "................"
                };
            }

            // Idle
            if (frame == 0)
            {
                return new[]
                {
                    ".....OOO........",
                    "....ORRRO.......",
                    "....OOOOOO......",
                    "...OHMMMMMO.....",
                    "..OMEMMMMMMO....",
                    ".OBOMCMMMMMOO...",
                    "..OOMMMSSSMMMO..",
                    "...OMMMSSSMMMO..",
                    "...OMMMSSSMMO...",
                    "....OSSSSSSO....",
                    ".....OOOOOO.....",
                    ".....OB..OB.....",
                    "....OBB..OBB....",
                    "................",
                    "................",
                    "................"
                };
            }
            return new[]
            {
                "................",
                ".....OOO........",
                "....ORRRO.......",
                "....OOOOOO......",
                "...OHMMMMMO.....",
                "..OMMMMEBMMO....",
                ".OBOMCMMMMMOO...",
                "..OOMMMSSSMMMO..",
                "...OMMMSSSMMMO..",
                "...OMMMSSSMMO...",
                "....OSSSSSSO....",
                ".....OOOOOO.....",
                ".....OB..OB.....",
                "....OBB..OBB....",
                "................",
                "................"
            };
        }

        private static string[] GetSlimeGrid(PetAnim anim, int frame)
        {
            if (anim == PetAnim.Happy || (anim == PetAnim.Walk && frame == 0))
            {
                return new[]
                {
                    "......OO........",
                    ".....OHO........",
                    "......OO........",
                    "....OOOOOO......",
                    "...OHWMMMMO.....",
                    "..OHMMMMMMMSO...",
                    "..OMEMMMMEMSO...",
                    "..OCMMMMMMCSO...",
                    "..OMMMMMMMMSO...",
                    "...OSSSSSSSO....",
                    "....OOOOOOO.....",
                    "................",
                    "................",
                    "................",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Sleep || frame == 1)
            {
                return new[]
                {
                    "................",
                    "................",
                    "......OO........",
                    ".....OHO........",
                    "......OO........",
                    "...OOOOOOOO.....",
                    "..OHWMMMMMMO....",
                    ".OHMMMMMMMMMSO..",
                    ".OMEEEMMMEEMSO..",
                    ".OCMMMMMMMMCSO..",
                    ".OMMMMMMMMMMSO..",
                    "..OSSSSSSSSSO...",
                    "...OOOOOOOOO....",
                    "................",
                    "................",
                    "................"
                };
            }

            return new[]
            {
                "................",
                "......OO........",
                ".....OHO........",
                "......OO........",
                "....OOOOOO......",
                "...OHWMMMMO.....",
                "..OHMMMMMMMSO...",
                "..OMEMMMMEMSO...",
                "..OCMMMMMMCSO...",
                "..OMMMMMMMMSO...",
                "..OSSSSSSSSSO...",
                "...OOOOOOOOO....",
                "................",
                "................",
                "................",
                "................"
            };
        }

        private static string[] GetKrobusGrid(PetAnim anim, int frame)
        {
            if (anim == PetAnim.Happy)
            {
                return new[]
                {
                    ".....OOOOOO.....",
                    "...OOHMMMMHOO...",
                    "..OMMMMMMMMMMO..",
                    "..OMMMMEEMMMMO..",
                    ".OOMMEEMMMMEEMOO",
                    "OMMMMMMMMMMMMMMO",
                    ".OOMMMWWWWMMMSO.",
                    "..OMMMMMMMMMMSO.",
                    "..OMMMMMMMMMMSO.",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "...OOSOOOOOSOO..",
                    "................",
                    "................",
                    "................",
                    "................"
                };
            }

            if (anim == PetAnim.Sleep)
            {
                return new[]
                {
                    "................",
                    "................",
                    ".....OOOOOO.....",
                    "...OOHMMMMHOO...",
                    "..OMMMMMMMMMMO..",
                    "..OMMMMMMMMMMO..",
                    "..OMMWWMMMWWMO..",
                    "..OMMMMMMMMMMO..",
                    "..OMMMWWWWMMMO..",
                    "..OMMMMMMMMMMO..",
                    "...OSSSSSSSSO...",
                    "....OOOOOOOO....",
                    "................",
                    "................",
                    "................",
                    "................"
                };
            }

            if (frame == 0)
            {
                return new[]
                {
                    "................",
                    ".....OOOOOO.....",
                    "...OOHMMMMHOO...",
                    "..OMMMMMMMMMMO..",
                    "..OMMEEMMMMEEMO.",
                    "..OMMEEMMMMEEMO.",
                    "..OMMMMMMMMMMSO.",
                    "..OMMMWWWWMMMSO.",
                    ".OOMMMMMMMMMMSOO",
                    "OMMMMMMMMMMMMMMO",
                    "..OMMMMMMMMMMSO.",
                    "...OSSSSSSSSSO..",
                    "...OOSOOOOOSOO..",
                    "................",
                    "................",
                    "................"
                };
            }

            return new[]
            {
                "................",
                "................",
                ".....OOOOOO.....",
                "...OOHMMMMHOO...",
                "..OMMMMMMMMMMO..",
                "..OMMEEMMMMEEMO.",
                "..OMMEEMMMMEEMO.",
                "..OMMMMMMMMMMSO.",
                "..OMMMWWWWMMMSO.",
                ".OOMMMMMMMMMMSOO",
                "OMMMMMMMMMMMMMMO",
                "..OMMMMMMMMMMSO.",
                "...OSSSSSSSSSO..",
                "...OOSOOOOOSOO..",
                "................",
                "................"
            };
        }

        private static string PadRow(string row, int width)
        {
            if (row == null) return new string('.', width);
            if (row.Length == width) return row;
            if (row.Length > width) return row.Substring(0, width);
            return row + new string('.', width - row.Length);
        }

        private static string[] NormalizeGrid(string[] grid, int width, int height)
        {
            string[] result = new string[height];
            for (int y = 0; y < height; y++)
            {
                result[y] = y < grid.Length ? PadRow(grid[y], width) : new string('.', width);
            }
            return result;
        }

        private static string[] CombineRows(params string[][] groups)
        {
            List<string> rows = new List<string>();
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] == null) continue;
                rows.AddRange(groups[i]);
            }
            return rows.ToArray();
        }

        private static Dictionary<char, Color> CreateCatPalette()
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#3A2417") },
                { 'F', ColorTranslator.FromHtml("#E8A054") },
                { 'f', ColorTranslator.FromHtml("#B96E2F") },
                { 'H', ColorTranslator.FromHtml("#FFD9A0") },
                { 'W', ColorTranslator.FromHtml("#FFF3DE") },
                { 'E', ColorTranslator.FromHtml("#2A1B12") },
                { 'C', ColorTranslator.FromHtml("#F28B8B") },
                { 'N', ColorTranslator.FromHtml("#D95F73") },
                { 'T', ColorTranslator.FromHtml("#8A4F22") },
                { 'U', ColorTranslator.FromHtml("#8C5A32") }
            };
        }

        private static Dictionary<char, Color> CreateHumanPalette(
            string hair, string hairShade, string skin, string skinShade,
            string clothes, string clothesShade, string pants, string pantsShade, string accent)
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#2B1B17") },
                { 'H', ColorTranslator.FromHtml(hair) },
                { 'h', ColorTranslator.FromHtml(hairShade) },
                { 'S', ColorTranslator.FromHtml(skin) },
                { 's', ColorTranslator.FromHtml(skinShade) },
                { 'E', ColorTranslator.FromHtml("#2B1B17") },
                { 'C', ColorTranslator.FromHtml(clothes) },
                { 'c', ColorTranslator.FromHtml(clothesShade) },
                { 'P', ColorTranslator.FromHtml(pants) },
                { 'p', ColorTranslator.FromHtml(pantsShade) },
                { 'B', ColorTranslator.FromHtml("#4A3529") },
                { 'W', ColorTranslator.FromHtml("#FFFFFF") },
                { 'A', ColorTranslator.FromHtml(accent) },
                { 'U', ColorTranslator.FromHtml("#8C5A32") }
            };
        }

        private static Dictionary<char, Color> CreateFurnacePalette()
        {
            return new Dictionary<char, Color>
            {
                { 'O', ColorTranslator.FromHtml("#231A17") },
                { 'G', ColorTranslator.FromHtml("#8C8C8C") },
                { 'g', ColorTranslator.FromHtml("#5C5C5C") },
                { 'L', ColorTranslator.FromHtml("#BDBDBD") },
                { 'D', ColorTranslator.FromHtml("#1A1210") },
                { 'F', ColorTranslator.FromHtml("#F27A22") },
                { 'f', ColorTranslator.FromHtml("#C34A12") },
                { 'Y', ColorTranslator.FromHtml("#FFD24A") },
                { 'W', ColorTranslator.FromHtml("#FFF6C8") }
            };
        }

        private static string[] GetCatGrid(PetAnim anim, int frame)
        {
            string[] head =
            {
                "..OO......OO..",
                ".OFHO....OHFO.",
                ".OFFOOOOOOFFO.",
                "OFFFHHHHHHFFFO",
                "OFEFFFWWFFFEFO",
                "OFFFWWWNWWFFFO",
                ".OFFFWWWWFFFO.",
                "..OFFFFFFFFO..",
                ".OTFFFFFFFFTO."
            };

            string[] standLegs = frame == 0
                ? new[] { "..OFFFFFFFFO..", "..OFO....OFO..", "..OOO....OOO.." }
                : new[] { "..OFFFFFFFFO..", "...OFO..OFO...", "...OOO..OOO..." };

            if (anim == PetAnim.Sleep || anim == PetAnim.LieDown)
            {
                string[] flat =
                {
                    "..............",
                    "..............",
                    "..............",
                    "......OO......",
                    ".....OFHO.....",
                    "...OOOFFOOOO..",
                    "..OFFEWWFFFO..",
                    "..OFFFWWWFFFO.",
                    ".OOFFFFFFFFOO.",
                    "OTFFFFFFFFFFTO",
                    ".Oggggggggggo.".Replace('g', 'f'),
                    "..OOOOOOOOOO.."
                };
                return flat;
            }

            if (anim == PetAnim.Sit)
            {
                string[] sit =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFEFFFWWFFFEFO",
                    "OFFFWWWNWWFFFO",
                    ".OFFFWWWWFFFO.",
                    "..OFFFFFFFFO..",
                    ".OTFFFFFFFFTO.",
                    "..OFFFFFFFFO..",
                    "..OFFFFFFFFO..",
                    "...OFFFFFFFO..",
                    "...OOO..OOO..."
                };
                return sit;
            }

            if (anim == PetAnim.Lick || anim == PetAnim.Eat)
            {
                string[] lick =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFFFEFFEFFFO..",
                    ".OFFWWWWWFFO..",
                    "..OFWWCNWFFO..",
                    "..OFFFFFFFFO..",
                    ".OTFFFFFFFFTO.",
                    "..OFFFFFFFFO..",
                    "..OFO....OFO..",
                    "..OOO....OOO.."
                };
                return lick;
            }

            if (anim == PetAnim.Coffee)
            {
                string[] coffee =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFEFFFWWFFFEO.",
                    "OFFFWWWNWWFFFO",
                    ".OFFFWWWWFFFO.",
                    "..OFFFFFFFFO..",
                    ".OTFFFFFFFFTO.",
                    "..OFFFFFFFFO..",
                    "..OFO..UUUOFO.",
                    "..OOO..UUUOOO."
                };
                return coffee;
            }

            if (anim == PetAnim.LookUp)
            {
                string[] look =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFEEFFFWWFFEEO",
                    "OFFFWWWNWWFFFO",
                    ".OFFFWWWWFFFO.",
                    "..OFFFFFFFFO..",
                    ".OTFFFFFFFFTO.",
                    "..OFFFFFFFFO..",
                    "..OFO....OFO..",
                    "..OOO....OOO.."
                };
                return look;
            }

            if (anim == PetAnim.Happy || (anim == PetAnim.Dance && frame == 1))
            {
                string[] jump =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFEFFFWWFFFEFO",
                    "OFFFWWWNWWFFFO",
                    ".OFFFWWWWFFFO.",
                    "..OFFFFFFFFO..",
                    ".OTFFFFFFFFTO.",
                    "..OFFFFFFFFO..",
                    "..OFO....OFO..",
                    "..OOO....OOO.."
                };
                return jump;
            }

            if (anim == PetAnim.Drag)
            {
                string[] drag =
                {
                    "..OO......OO..",
                    ".OFHO....OHFO.",
                    ".OFFOOOOOOFFO.",
                    "OFFFHHHHHHFFFO",
                    "OFEFFFWWFFFEFO",
                    "OFFFWWWNWWFFFO",
                    ".OFFFWWWWFFFO.",
                    ".OFFFFFFFFFFO.",
                    "OF..FFFFFFFFOF",
                    "O....FFFFFF..O"
                };
                return drag;
            }

            return CombineRows(head, standLegs);
        }

        private static string[] GetHumanoidGrid(PetAnim anim, int frame)
        {
            string[] blank = { "................" };
            string[] head =
            {
                ".....OHHHHH.....",
                "....OHHHHHHO....",
                "...OHHHHHHHHO...",
                "...OHHHHHHHHO...",
                "...OHSSEESSEO...",
                "...OHSSSSSSHO...",
                "...OHSCSSCSHO...",
                "....OSSSSSO.....",
                ".....OOOOO......"
            };

            string[] torso =
            {
                "....OCCCCCCCO...",
                "...OCCCCCCCCAO..",
                "...OCCCCCCCAAO..",
                "...OCCCCCAAAAO..",
                "...OCCCCCCCCCO..",
                "....OCCCCCCCO...",
                "....OPPPPPPO...."
            };

            string[] legsIdle =
            {
                "....OPPPPPPO....",
                "....OPPPPPPO....",
                "....OP.PP.PO....",
                "....OB....BO....",
                "....OB....BO...."
            };

            string[] legsWalk = frame == 0
                ? new[]
                {
                    "....OPPPPO......",
                    "...OPPPPPPO.....",
                    "...OP....PO.....",
                    "..OB......BO....",
                    "..OB......BO...."
                }
                : new[]
                {
                    "......OPPPPO....",
                    ".....OPPPPPPO...",
                    ".....PO....OP...",
                    "....BO......OB..",
                    "....BO......OB.."
                };

            string[] legsSit =
            {
                "....OPPPPPPO....",
                "....OPPPPPPO....",
                "....OPP..PPO....",
                "....OBO..OBO....",
                ".....O....O....."
            };

            string[] legsDance = frame == 0
                ? new[]
                {
                    "....OPPPPPPO....",
                    "...OPPPPPPO.....",
                    "..OP......PO....",
                    "..OB......BO....",
                    "....OB....BO...."
                }
                : new[]
                {
                    "....OPPPPPPO....",
                    ".....OPPPPPPO...",
                    "....PO......OP..",
                    "....BO......OB..",
                    "..OB......BO...."
                };

            string[] result;
            switch (anim)
            {
                case PetAnim.Walk:
                    result = CombineRows(blank, blank, head, torso, legsWalk);
                    break;
                case PetAnim.Dance:
                    result = CombineRows(blank, blank, head, torso, legsDance);
                    break;
                case PetAnim.Sit:
                case PetAnim.Sleep:
                    result = CombineRows(blank, blank, blank, head, torso, legsSit);
                    break;
                case PetAnim.Coffee:
                    string[] cup =
                    {
                        "....OPPPPPPO....",
                        "....OPPPPPPO....",
                        "....OP.PP.PO....",
                        "....OB....BO....",
                        "....OB....BO...."
                    };
                    string[] withCup = CombineRows(blank, blank, head, torso, cup);
                    // 在右侧画一只咖啡杯
                    for (int i = 0; i < withCup.Length; i++)
                    {
                        if (i >= 19 && i <= 21)
                        {
                            char[] chars = PadRow(withCup[i], 16).ToCharArray();
                            chars[12] = 'U';
                            chars[13] = 'U';
                            withCup[i] = new string(chars);
                        }
                    }
                    result = withCup;
                    break;
                case PetAnim.LookUp:
                    string[] look = (string[])head.Clone();
                    look[2] = "...OHEEHHHHHO...";
                    look[3] = "...OHEEHHHHHO...";
                    result = CombineRows(blank, blank, look, torso, legsIdle);
                    break;
                case PetAnim.Drag:
                    result = CombineRows(blank, head, torso, legsDance);
                    break;
                default:
                    string[] happyHead = (string[])head.Clone();
                    happyHead[5] = "...OHSSEESSEHO...";
                    result = CombineRows(blank, blank, happyHead, torso, legsIdle);
                    break;
            }
            return result;
        }

        private static string[] GetFurnaceGrid(PetAnim anim, int frame)
        {
            char[,] g = new char[32, 32];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    g[y, x] = '.';
                }
            }

            // 石砌炉身
            for (int y = 3; y <= 29; y++)
            {
                for (int x = 4; x <= 27; x++)
                {
                    char c = 'G';
                    if (y == 3 || y == 29 || x == 4 || x == 27) c = 'O';
                    else if (y == 4) c = 'L';
                    else if (y % 5 == 4) c = 'g';
                    else if ((x + (y / 5) * 3) % 9 == 4) c = 'g';
                    g[y, x] = c;
                }
            }

            // 拱形炉膛
            for (int y = 12; y <= 29; y++)
            {
                int half = y < 18 ? 3 + (y - 12) : 8;
                for (int x = 16 - half; x <= 15 + half; x++)
                {
                    bool edge = (x == 16 - half || x == 15 + half || y == 12);
                    g[y, x] = edge ? (char)'O' : (char)'D';
                }
            }

            // 跳动的火焰
            int flameFrame = ((anim == PetAnim.Happy || anim == PetAnim.Sleep) ? frame + 2 : frame) & 3;
            int flameHeight = 9 + flameFrame;
            for (int step = 0; step < flameHeight; step++)
            {
                int y = 28 - step;
                int w = Math.Max(1, step / 2);
                int sway = ((step + flameFrame) % 3) - 1;
                for (int dx = -w; dx <= w; dx++)
                {
                    int x = 15 + dx + sway;
                    if (x < 9 || x > 22) continue;
                    if (g[y, x] != 'D') continue;
                    g[y, x] = step < 3 ? 'W' : (step < 6 ? 'Y' : (dx == 0 ? 'Y' : 'F'));
                }
            }

            string[] grid = new string[32];
            for (int y = 0; y < 32; y++)
            {
                char[] row = new char[32];
                for (int x = 0; x < 32; x++)
                {
                    row[x] = g[y, x];
                }
                grid[y] = new string(row);
            }
            return grid;
        }

        private static Bitmap RenderGrid(string[] grid, Dictionary<char, Color> palette)
        {
            return RenderGrid(grid, palette, 0, 0);
        }

        private static Bitmap RenderGrid(string[] grid, Dictionary<char, Color> palette, int width, int height)
        {
            if (width <= 0)
            {
                width = 0;
                for (int y = 0; y < grid.Length; y++)
                {
                    if (grid[y].Length > width) width = grid[y].Length;
                }
            }
            if (height <= 0) height = grid.Length;

            string[] rows = NormalizeGrid(grid, width, height);
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            for (int y = 0; y < height; y++)
            {
                string row = rows[y];
                for (int x = 0; x < width; x++)
                {
                    char ch = row[x];
                    Color c;
                    if (ch != '.' && palette.TryGetValue(ch, out c))
                    {
                        bmp.SetPixel(x, y, c);
                    }
                    else
                    {
                        bmp.SetPixel(x, y, Color.Transparent);
                    }
                }
            }
            return bmp;
        }
    }
}
