using System;

namespace StardewDesktopPet
{
    public static class StardewData
    {
        private static readonly Random Rng = new Random();

        private static readonly string[] ChickenLines = new[]
        {
            "咯咯哒~ ♪",
            "今天的鸡蛋是金星品质吗？",
            "咕咕…想吃点新鲜的玉米~",
            "在任务栏散步真舒服！",
            "蹭蹭你的鼠标指针~",
            "太阳晒得羽毛暖洋洋的。",
            "你敲键盘的节奏像在打拍子！",
            "牧场的大门今天开着吗？",
            "咯！刚才那颗种子好好吃。",
            "陪你加班，我也很开心。",
            "咯咯——有人在叫我吗？",
            "羽毛梳得顺顺的，准备见客人啦。"
        };

        private static readonly string[] DuckLines = new[]
        {
            "嘎嘎！池塘今天也亮晶晶的~",
            "我最喜欢水边的青草了。",
            "走路摇摇摆摆才可爱嘛！",
            "嘎——别抢我的玉米粒！",
            "雨天我在水洼里跳舞给你看。"
        };

        private static readonly string[] RabbitLines = new[]
        {
            "我的耳朵能听到你打字的每一个字哦。",
            "胡萝卜是世上最棒的东西！",
            "蹦蹦跳跳~ 今天也要元气满满！",
            "偷偷说，我藏在草丛里你看不见我。",
            "你的桌面有阳光的味道。",
            "别抓我的耳朵啦，会害羞的。",
            "蒲公英和苜蓿，今晚吃哪一样？",
            "月亮很圆的时候，我会特别兴奋。"
        };

        private static readonly string[] FarmAnimalLines = new[]
        {
            "哞~ 今天的牧草很新鲜呢。",
            "阳光下的农场最舒服了。",
            "你加班的样子，和农夫一样认真。",
            "嚼嚼…青草真甜。",
            "尾巴一甩，赶走了一只苍蝇！",
            "轻轻摸摸我的背，我会安静站好。",
            "铃铛响的时候，就该回家啦。",
            "你的鼠标是我的小玩具。",
            "慢悠悠的生活才最好。",
            "咩~ 有没有带点小零食来？"
        };

        private static readonly string[] CatLines = new[]
        {
            "喵~ 今天也要好好摸头哦。",
            "晒太阳是农场猫最重要的事。",
            "绳子？毛线球？我什么都不在乎~",
            "轻轻蹭一下你的手背。",
            "午后的工位是我的专属猫窝。",
            "喵呜…罐头什么时候开？",
            "我在键盘上趴一会儿，不许赶我。",
            "半夜的矿洞？我才不去呢。",
            "你走开，让我再睡五分钟…",
            "尾巴竖起来，代表我今天心情不错。"
        };

        private static readonly string[] DogLines = new[]
        {
            "汪！今天也要一起散步哦~",
            "我等你下班等了好久好久！",
            "球呢？我的球去哪里了？",
            "闻闻…你的口袋里有零食！",
            "坐好、握手——再加一块饼干吧？",
            "下雨天也挡不住我想陪你。",
            "汪汪！有邮差经过！",
            "摸摸我的头，我会摇一整天尾巴。"
        };

        private static readonly string[] SebastianLines = new[]
        {
            "……我只是需要在桌边安静待一会儿。",
            "咖啡凉了，不过代码还在跑。",
            "要不要一起看看晚上的星空？",
            "摩托车今天也停在门口呢。",
            "别盯着我看啦…我在想事情。",
            "雨声很好听，适合debug。",
            "我 usually 不喜欢人群，不过你例外。",
            "地下室虽然暗，但服务器需要我。",
            "阿比盖尔说矿洞深处有奇怪的声音…",
            "科幻小说看到第七章了，剧情越来越离谱。",
            "如果有一天我离开鹈鹕镇，你会送我吗？",
            "你敲键盘的样子，像在写一段很棒的诗。",
            "凌晨三点还没睡？我们一样呢。",
            "风从窗缝里进来，带着海的味道。",
            "谢谢你不问我为什么总待在房间里。",
            "……这个 bug 我修了三小时，不要笑我。"
        };

        private static readonly string[] EmilyLines = new[]
        {
            "♪ today is a good day to dance ~",
            "我缝了一件新衣服，想给你看看！",
            "水晶折射的光很好看吧？",
            "跟着音乐动起来吧！♪",
            "要不要和我一起跳舞~",
            "我昨晚梦见了一片紫色晶洞。",
            "海莉说我缝的围巾配色太大胆了。",
            "星之果实蛋糕的配方，我抄在笔记里了。",
            "巫师说我有通灵的天赋，你信吗？",
            "布料要在月光下才会显出真正的颜色。",
            "我今天在广场练了新的舞步！",
            "你听，风里好像有铃铛在响~",
            "星星排成了奇怪的形状，像在给我们指路。",
            "嘿，把手给我，转一圈就好！",
            "水晶会记住每天第一缕阳光的。",
            "困了吗？那就听我唱首歌吧♪"
        };

        private static readonly string[] AbigailLines = new[]
        {
            "晚上一起去矿洞探险吗？",
            "我的紫色水晶在发光呢！",
            "青蛙…啊不，是史莱姆在唱歌！",
            "别怕，幽灵其实很害羞的。",
            "来一局午夜冒险怎么样？",
            "剑要每天磨，怪物可不会等你。",
            "爸爸总担心我跑太远，可外面太有趣了。",
            "我偷偷在背包里藏了放大器，别告诉妈妈。",
            "矿洞120层的风景，我这辈子都忘不了。",
            "你听到地下有回声吗？像谁在敲鼓。",
            "别把我当小孩子，我已经很厉害了！",
            "紫水晶在口袋里暖暖的，今天运气不错。",
            "如果打完 boss，就去海边看星星吧！",
            "蝙蝠从耳边飞过去的时候，心跳好快！",
            "怪物也有故事，只是没人愿意听。"
        };

        private static readonly string[] HaleyLines = new[]
        {
            "你看，那朵云的影子像不像一只猫？",
            "新买的相机滤镜，拍夕阳超好看！",
            "发型要每天换，生活才不会无聊嘛。",
            "讨厌虫子！离我远一点！",
            "海边的棕榈树是我最爱的取景地。",
            "姐姐又在缝奇怪的衣服了…不过挺好看。",
            "粉色和金色才是今年流行色哦。",
            "这张照片我要洗出来贴在房间里。",
            "沙滩上的脚印会被潮水带走，有点可惜。",
            "我其实偷偷收藏了你拍的一张照片。",
            "别把我拍丑了，我会记仇的！",
            "花园里的花今天开得特别整齐。",
            "下午茶时间到了，要不要一起？",
            "垃圾堆旁边居然有好看的野花，真神奇。",
            "灯光暗一点也没关系，我帮你打光。",
            " smile！对，就是这样，别动~"
        };

        private static readonly string[] PennyLines = new[]
        {
            "今天也在图书馆等你哦，安静一点就好~",
            "刚给文森特讲完习题，他进步很大呢。",
            "这本书借给你，记得下周还给我。",
            "社区中心的书架我又整理了一遍。",
            "帕姆今天坐公交准时到了，真好。",
            "窗边的阳光适合读一本小说。",
            "你打字这么快，是在写论文吗？",
            "要不要歇一会儿？我泡了茶。",
            "我最喜欢雨后泥土的味道。",
            "“谢谢你，潘妮”——今天听到这句话就很开心。",
            "课本里夹着的枫叶书签，是去年秋天留下的。",
            "如果你累了，就抬头看看外面的云。",
            "鹈鹕镇的夜晚很安静，适合背单词。",
            "别担心，慢慢来，谁都有不擅长的事。",
            "我把新到的绘本放在桌上，等你发现。",
            "第一次教你读书的时候，我也有点紧张。"
        };

        private static readonly string[] FurnaceLines = new[]
        {
            "炉火噼啪…把烦恼丢进来吧。",
            "烧掉的是烦恼，留下的是好心情。",
            "矿石需要火，心情也需要。",
            "火光暖暖的，别急，慢慢来。",
            "铜矿石和铁矿石，今天炼哪一个？",
            "火焰跳了一下，像是听懂了你的话。",
            "把不开心都扔进来，我替你烧掉。",
            "炉膛很烫，但心会慢慢变轻松。"
        };

        private static readonly string[] Fortunes = new[]
        {
            "🔮 占卜电视：精灵今天非常开心！万事顺遂，适合推进重要任务！",
            "🔮 占卜电视：精灵心情不错，今天会有一点点额外的好运哦~",
            "🔮 占卜电视：精灵今天心情平和，稳步前行就是最好的节奏。",
            "🔮 占卜电视：精灵今天有点调皮，记得多喝水、保存好文件哦！",
            "🔮 占卜电视：星星在云后闪烁，给自己泡杯热茶再出发吧~"
        };

        // 所有角色对白池；只保留 assets/ 中有真实素材的角色。
        public static string GetRandomQuote(PetType pet)
        {
            string[] pool;
            switch (pet)
            {
                case PetType.WhiteChicken:
                case PetType.BlueChicken:
                case PetType.GoldenChicken:
                case PetType.VoidChicken:
                    pool = ChickenLines;
                    break;
                case PetType.Duck:
                    pool = DuckLines;
                    break;
                case PetType.Rabbit:
                    pool = RabbitLines;
                    break;
                case PetType.Goat:
                case PetType.Sheep:
                case PetType.WhiteCow:
                case PetType.Ostrich:
                    pool = FarmAnimalLines;
                    break;
                case PetType.FarmCat:
                    pool = CatLines;
                    break;
                case PetType.FarmDog:
                    pool = DogLines;
                    break;
                case PetType.Sebastian:
                    pool = SebastianLines;
                    break;
                case PetType.Emily:
                    pool = EmilyLines;
                    break;
                case PetType.Abigail:
                    pool = AbigailLines;
                    break;
                case PetType.Haley:
                    pool = HaleyLines;
                    break;
                case PetType.Penny:
                    pool = PennyLines;
                    break;
                case PetType.Furnace:
                    pool = FurnaceLines;
                    break;
                default:
                    pool = ChickenLines;
                    break;
            }
            return pool[Rng.Next(pool.Length)];
        }

        public static string GetDailyFortune()
        {
            DateTime today = DateTime.Today;
            int seed = today.Year * 10000 + today.Month * 100 + today.Day;
            Random dayRng = new Random(seed);
            return Fortunes[dayRng.Next(Fortunes.Length)];
        }

        // 巨型作物不能一口吃完：返回总共需要多少口。普通食物返回 1。
        public static int GetBiteCount(EmoteType food)
        {
            switch (food)
            {
                case EmoteType.GiantCauliflower:
                case EmoteType.GiantMelon:
                case EmoteType.GiantPowdermelon:
                case EmoteType.GiantPumpkin:
                case EmoteType.GiantQiFruit:
                    return 4;
                default:
                    return 1;
            }
        }

        public static bool IsGiantCrop(EmoteType food)
        {
            return GetBiteCount(food) > 1;
        }

        // 分口进食时的每一口对白（bite 从 1 开始）。
        public static string GetBiteReaction(PetType pet, EmoteType food, int bite, int total)
        {
            // 人物是「举手品尝」，不是低头啄食，用各自性格的专属台词。
            if (PixelSprites.IsHuman(pet)) return GetHumanEatLine(pet, food, bite, total);
            if (!IsGiantCrop(food)) return GetFeedReaction(pet, food);
            if (bite >= total)
            {
                return GetFeedReaction(pet, food) + " 总算吃完了，好满足！(" + bite + "/" + total + ")";
            }
            string[] lines = new[]
            {
                "好大一颗…先咬一口尝尝！({0}/{1})",
                "腮帮子鼓鼓的，继续嚼嚼~ ({0}/{1})",
                "还剩下好多呢，再来一口！({0}/{1})",
                "慢慢吃…这可是难得的美味。({0}/{1})"
            };
            string line = lines[Math.Min(bite - 1, lines.Length - 1)];
            return string.Format(line, bite, total);
        }

        // 人物进食台词：每人 4 条，按吃到的第几口轮换；巨型作物附带 (n/4) 进度。
        public static string GetHumanEatLine(PetType pet, EmoteType food, int bite, int total)
        {
            string[] lines;
            switch (pet)
            {
                case PetType.Sebastian:
                    lines = new[] { "…嗯，还行。", "嚼起来比想象中清爽。", "别盯着我看，我只是有点饿。", "肚子暖起来了。" };
                    break;
                case PetType.Emily:
                    lines = new[] { "这份色彩真有能量！", "吃下去感觉能缝出一条新裙子~", "谢谢你，元气满满！", "甜甜的味道像布料一样柔软。" };
                    break;
                case PetType.Abigail:
                    lines = new[] { "比石头好吃多了。", "要不要配点晶球一起吃？", "嘿嘿，吃完了继续去冒险！", "这个味道够怪，我喜欢。" };
                    break;
                case PetType.Haley:
                    lines = new[] { "先拍张照再吃~", "嗯…意外地好吃，别告诉别人。", "吃完要记得补口红。", "偶尔尝尝这个也不赖。" };
                    break;
                case PetType.Penny:
                    lines = new[] { "这个味道书里写过呢。", "谢谢你，我很喜欢。", "慢慢吃，别噎着。", "要是能分给孩子们一点就好了。" };
                    break;
                default:
                    lines = new[] { "嚼嚼嚼…真好吃！", "谢谢你~", "再来一口！", "吃得好满足！" };
                    break;
            }

            int index = Math.Min(Math.Max(0, bite - 1), lines.Length - 1);
            string suffix = "";
            if (total > 1)
            {
                suffix = " (" + bite + "/" + total + ")";
                if (bite >= total) suffix += " 总算吃完了，好满足！";
            }
            return lines[index] + suffix;
        }

        public static string GetFeedReaction(PetType pet, EmoteType food)
        {
            if (food == EmoteType.Stardrop)
            {
                return "★ 太美味了！想起了星露谷的味道！(好感度 +25)";
            }
            if (food == EmoteType.VoidMayo)
            {
                return "唔…味道很神秘，不过你的心意我收下啦！(好感度 +5)";
            }
            if (food == EmoteType.Strawberry)
            {
                return "甜滋滋的草莓！好幸福~ (好感度 +15)";
            }
            if (food == EmoteType.Hay)
            {
                return "香喷喷的干草！吃饱饱啦~ 😊 (好感度 +12)";
            }
            if (IsGiantCrop(food))
            {
                return "哇！好大一颗！今天赚翻啦~";
            }
            if (food == EmoteType.Carrot || food == EmoteType.Parsnip)
            {
                return "咔嚓咔嚓，脆甜的根茎蔬菜！(好感度 +10)";
            }
            if (food == EmoteType.Corn || food == EmoteType.Wheat)
            {
                return "田园的味道，朴素又满足~ (好感度 +10~12)";
            }
            return "嚼嚼嚼…真好吃！谢谢你的投喂！(好感度 +10)";
        }

        // 返回单次投喂的总好感度；巨型作物按口数平分，吃完才给满。
        public static int GetFoodPoints(PetType pet, EmoteType food)
        {
            if (food == EmoteType.Stardrop || food == EmoteType.GiantQiFruit) return 25;
            if (food == EmoteType.VoidMayo) return 5;
            if (food == EmoteType.Strawberry || food == EmoteType.Starfruit ||
                food == EmoteType.GiantMelon || food == EmoteType.GiantPumpkin) return 15;
            if (food == EmoteType.Hay || food == EmoteType.Corn ||
                food == EmoteType.GiantCauliflower || food == EmoteType.GiantPowdermelon) return 12;
            return 10;
        }
    }
}
