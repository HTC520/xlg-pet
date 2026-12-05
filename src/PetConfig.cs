using System;
using System.IO;
using System.Text;

namespace StardewDesktopPet
{
    public class PetConfig
    {
        public PetType Pet { get; set; }
        public int Scale { get; set; }
        public bool TopMost { get; set; }
        // 检测到前台全屏窗口（如 LOL 无边框模式）时，临时取消置顶并让位，避免遮挡游戏。
        public bool AvoidFullscreen { get; set; }
        public bool AutoWalk { get; set; }
        public bool FreeRoam { get; set; }
        public bool ClickThrough { get; set; }
        public int MoveSpeed { get; set; }
        public int ActivityLevel { get; set; }
        public bool SoundEnabled { get; set; }
        // 真实动物/人物叫声（assets/sing）；关闭后全部回退到复古程序音效。
        public bool AnimalVoiceEnabled { get; set; }
        // 所有音效（真实叫声 + 复古程序音）的统一音量，0~100。
        public int Volume { get; set; }
        public bool KeyboardDanceEnabled { get; set; }
        // 键盘弹琴：按 A~Z 依次奏出 assets/music 的 25 个音高（M 循环回 0）。全屏/隐藏时自动静音。
        public bool MusicKeyboardEnabled { get; set; }
        // 弹琴音色：0=钢琴（真实钢琴采样），1=长笛。两种基准音都嵌入 exe，运行时切换。
        public int MusicInstrument { get; set; }
        // MIDI 演奏模式：0=关闭（普通键盘弹琴），1=自动播放曲子，2=跟随按键（敲一下推进一个音符）。
        // 记住上次选择：重启后沿用，不再强制回退到普通弹琴。
        public int MidiMode { get; set; }
        // 记住的 MIDI 曲子文件名（复制到应用数据目录的 midi 子目录）；空表示尚未导入。
        public string MidiFile { get; set; }
        // 定时自发声：每隔一段时间用宠物自己的叫声「喊一声」。基准分钟可在 5~240 之间
        // 自由设定（预设 15/25/45），实际间隔在基准 ±2 分钟随机；关闭后完全静默；
        // 没有专属素材的伙伴（兔子/熔炉）不会用复古音代替。
        public bool PeriodicVoiceEnabled { get; set; }
        public int PeriodicVoiceMinutes { get; set; }
        public int FriendshipPoints { get; set; }
        public int BreakReminderMinutes { get; set; }
        public int LastX { get; set; }
        public int LastY { get; set; }

        public PetConfig()
        {
            Pet = PetType.WhiteChicken;
            Scale = 4; // 16x16 * 4 = 64x64 px crisp pixel art
            TopMost = true;
            AvoidFullscreen = true;
            AutoWalk = true;
            FreeRoam = true;
            ClickThrough = false;
            MoveSpeed = 3;
            ActivityLevel = 5;
            SoundEnabled = true;
            AnimalVoiceEnabled = true;
            Volume = 100;
            KeyboardDanceEnabled = true;
            MusicKeyboardEnabled = true;
            MusicInstrument = 0;
            MidiMode = 0;
            MidiFile = string.Empty;
            PeriodicVoiceEnabled = true;
            PeriodicVoiceMinutes = 25;
            FriendshipPoints = 50;
            BreakReminderMinutes = 45;
            LastX = -1;
            LastY = -1;
        }

        // 配置、统计、错误日志共用的数据目录：%APPDATA%\StardewDesktopPet
        internal static string GetAppDataDir()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "StardewDesktopPet");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        private static string GetConfigPath()
        {
            return Path.Combine(GetAppDataDir(), "config.ini");
        }

        public static PetConfig Load()
        {
            PetConfig cfg = new PetConfig();
            try
            {
                string path = GetConfigPath();
                if (!File.Exists(path)) return cfg;

                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string line in lines)
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string key = line.Substring(0, idx).Trim();
                    string val = line.Substring(idx + 1).Trim();

                    switch (key)
                    {
                        case "Pet":
                            PetType pt;
                            // 旧配置里可能存在已移除的程序化角色，忽略非法/过期值。
                            if (Enum.TryParse(val, out pt) && Enum.IsDefined(typeof(PetType), pt)) cfg.Pet = pt;
                            break;
                        case "Scale":
                            int s;
                            if (int.TryParse(val, out s) && s >= 2 && s <= 6) cfg.Scale = s;
                            break;
                        case "TopMost":
                            bool tm;
                            if (bool.TryParse(val, out tm)) cfg.TopMost = tm;
                            break;
                        case "AvoidFullscreen":
                            bool af;
                            if (bool.TryParse(val, out af)) cfg.AvoidFullscreen = af;
                            break;
                        case "AutoWalk":
                            bool aw;
                            if (bool.TryParse(val, out aw)) cfg.AutoWalk = aw;
                            break;
                        case "FreeRoam":
                            bool fr;
                            if (bool.TryParse(val, out fr)) cfg.FreeRoam = fr;
                            break;
                        case "ClickThrough":
                            bool ct;
                            if (bool.TryParse(val, out ct)) cfg.ClickThrough = ct;
                            break;
                        case "MoveSpeed":
                            int ms;
                            if (int.TryParse(val, out ms) && ms >= 2 && ms <= 8) cfg.MoveSpeed = ms;
                            break;
                        case "ActivityLevel":
                            int al;
                            if (int.TryParse(val, out al) && al >= 1 && al <= 10) cfg.ActivityLevel = al;
                            break;
                        case "SoundEnabled":
                            bool se;
                            if (bool.TryParse(val, out se)) cfg.SoundEnabled = se;
                            break;
                        case "AnimalVoiceEnabled":
                            bool av;
                            if (bool.TryParse(val, out av)) cfg.AnimalVoiceEnabled = av;
                            break;
                        case "Volume":
                            int vol;
                            if (int.TryParse(val, out vol)) cfg.Volume = Math.Max(0, Math.Min(100, vol));
                            break;
                        case "KeyboardDanceEnabled":
                            bool kd;
                            if (bool.TryParse(val, out kd)) cfg.KeyboardDanceEnabled = kd;
                            break;
                        case "MusicKeyboardEnabled":
                            bool mk;
                            if (bool.TryParse(val, out mk)) cfg.MusicKeyboardEnabled = mk;
                            break;
                        case "MusicInstrument":
                            int mi;
                            if (int.TryParse(val, out mi) && mi >= 0 && mi <= 1) cfg.MusicInstrument = mi;
                            break;
                        case "MidiMode":
                            int mm;
                            if (int.TryParse(val, out mm) && mm >= 0 && mm <= 2) cfg.MidiMode = mm;
                            break;
                        case "MidiFile":
                            // 只接文件名，防止配置里写入任意路径（实际文件固定在 midi 子目录）。
                            cfg.MidiFile = Path.GetFileName(val);
                            break;
                        case "PeriodicVoiceEnabled":
                            bool pv;
                            if (bool.TryParse(val, out pv)) cfg.PeriodicVoiceEnabled = pv;
                            break;
                        case "PeriodicVoiceMinutes":
                            int pvm;
                            if (int.TryParse(val, out pvm) && pvm >= 5 && pvm <= 240)
                                cfg.PeriodicVoiceMinutes = pvm;
                            break;
                        case "FriendshipPoints":
                            int fp;
                            if (int.TryParse(val, out fp) && fp >= 0) cfg.FriendshipPoints = fp;
                            break;
                        case "BreakReminderMinutes":
                            int br;
                            if (int.TryParse(val, out br) && br >= 0) cfg.BreakReminderMinutes = br;
                            break;
                        case "LastX":
                            int lx;
                            if (int.TryParse(val, out lx)) cfg.LastX = lx;
                            break;
                        case "LastY":
                            int ly;
                            if (int.TryParse(val, out ly)) cfg.LastY = ly;
                            break;
                    }
                }
            }
            catch
            {
                // Return defaults if config is unreadable
            }
            return cfg;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Pet=" + Pet);
                sb.AppendLine("Scale=" + Scale);
                sb.AppendLine("TopMost=" + TopMost);
                sb.AppendLine("AvoidFullscreen=" + AvoidFullscreen);
                sb.AppendLine("AutoWalk=" + AutoWalk);
                sb.AppendLine("FreeRoam=" + FreeRoam);
                sb.AppendLine("ClickThrough=" + ClickThrough);
                sb.AppendLine("MoveSpeed=" + MoveSpeed);
                sb.AppendLine("ActivityLevel=" + ActivityLevel);
                sb.AppendLine("SoundEnabled=" + SoundEnabled);
                sb.AppendLine("AnimalVoiceEnabled=" + AnimalVoiceEnabled);
                sb.AppendLine("Volume=" + Volume);
                sb.AppendLine("KeyboardDanceEnabled=" + KeyboardDanceEnabled);
                sb.AppendLine("MusicKeyboardEnabled=" + MusicKeyboardEnabled);
                sb.AppendLine("MusicInstrument=" + MusicInstrument);
                sb.AppendLine("MidiMode=" + MidiMode);
                sb.AppendLine("MidiFile=" + MidiFile);
                sb.AppendLine("PeriodicVoiceEnabled=" + PeriodicVoiceEnabled);
                sb.AppendLine("PeriodicVoiceMinutes=" + PeriodicVoiceMinutes);
                sb.AppendLine("FriendshipPoints=" + FriendshipPoints);
                sb.AppendLine("BreakReminderMinutes=" + BreakReminderMinutes);
                sb.AppendLine("LastX=" + LastX);
                sb.AppendLine("LastY=" + LastY);
                File.WriteAllText(GetConfigPath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Ignore save errors
            }
        }
    }
}
