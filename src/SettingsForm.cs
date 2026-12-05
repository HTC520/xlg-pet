using System;
using System.Drawing;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    public class SettingsForm : Form
    {
        private readonly PetWindow _ownerPet;
        private Point _dragOffset;
        private bool _dragging;

        public SettingsForm(PetWindow ownerPet)
        {
            _ownerPet = ownerPet;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            // 层级由 PetWindow 统一管理（跟随置顶设置 / 全屏游戏让位）。
            TopMost = false;
            Size = new Size(380, 716);
            BackColor = ColorTranslator.FromHtml("#FCD89D");
            DoubleBuffered = true;

            BuildControls();
        }

        private void BuildControls()
        {
            PetConfig cfg = _ownerPet.Config;

            Button btnClose = new Button
            {
                Text = "✕",
                Size = new Size(28, 26),
                Location = new Point(Width - 38, 10),
                FlatStyle = FlatStyle.Flat,
                BackColor = ColorTranslator.FromHtml("#D96B43"),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#592A0E");
            btnClose.Click += (s, e) => Hide();
            Controls.Add(btnClose);

            Label lblHeader = new Label
            {
                Text = "⚙ 星露谷桌宠设置",
                Location = new Point(16, 11),
                Size = new Size(280, 26),
                Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#592A0E"),
                BackColor = Color.Transparent
            };
            lblHeader.MouseDown += HeaderMouseDown;
            lblHeader.MouseMove += HeaderMouseMove;
            lblHeader.MouseUp += HeaderMouseUp;
            Controls.Add(lblHeader);

            int y = 52;

            // Scale slider
            Label lblScale = AddLabel(string.Format("宠物大小：{0}x ({1}px)", cfg.Scale, cfg.Scale * 16), 20, y);
            TrackBar tbScale = AddTrackBar(2, 5, cfg.Scale, 175, y - 4, 180);
            tbScale.ValueChanged += (s, e) =>
            {
                lblScale.Text = string.Format("宠物大小：{0}x ({1}px)", tbScale.Value, tbScale.Value * 16);
                _ownerPet.ApplyScale(tbScale.Value);
            };
            y += 42;

            // Speed slider
            Label lblSpeed = AddLabel(string.Format("移动速度：{0} px/帧", cfg.MoveSpeed), 20, y);
            TrackBar tbSpeed = AddTrackBar(2, 8, cfg.MoveSpeed, 175, y - 4, 180);
            tbSpeed.ValueChanged += (s, e) =>
            {
                lblSpeed.Text = string.Format("移动速度：{0} px/帧", tbSpeed.Value);
                cfg.MoveSpeed = tbSpeed.Value;
                cfg.Save();
            };
            y += 42;

            // Activity slider
            Label lblActivity = AddLabel(string.Format("活跃度：{0} / 10", cfg.ActivityLevel), 20, y);
            TrackBar tbActivity = AddTrackBar(1, 10, cfg.ActivityLevel, 175, y - 4, 180);
            tbActivity.ValueChanged += (s, e) =>
            {
                lblActivity.Text = string.Format("活跃度：{0} / 10", tbActivity.Value);
                cfg.ActivityLevel = tbActivity.Value;
                cfg.Save();
            };
            y += 48;

            // Checkboxes
            CheckBox cbFreeRoam = AddCheck("桌面全屏自由漫步（关闭则贴合任务栏）", cfg.FreeRoam, 22, y);
            cbFreeRoam.CheckedChanged += (s, e) => _ownerPet.SetFreeRoam(cbFreeRoam.Checked);
            y += 30;

            CheckBox cbAutoWalk = AddCheck("自动随机走动", cfg.AutoWalk, 22, y);
            cbAutoWalk.CheckedChanged += (s, e) =>
            {
                cfg.AutoWalk = cbAutoWalk.Checked;
                cfg.Save();
            };
            y += 30;

            CheckBox cbTopMost = AddCheck("始终置顶显示（气泡、食物一起跟随）", cfg.TopMost, 22, y);
            cbTopMost.CheckedChanged += (s, e) => _ownerPet.SetTopMostEnabled(cbTopMost.Checked);
            y += 30;

            CheckBox cbAvoidFullscreen = AddCheck("全屏游戏时自动让位（不遮挡无边框全屏）", cfg.AvoidFullscreen, 22, y);
            cbAvoidFullscreen.CheckedChanged += (s, e) => _ownerPet.SetAvoidFullscreenEnabled(cbAvoidFullscreen.Checked);
            y += 30;

            CheckBox cbClickThrough = AddCheck("鼠标穿透（开启后请用托盘图标操作）", cfg.ClickThrough, 22, y);
            cbClickThrough.CheckedChanged += (s, e) => _ownerPet.SetClickThroughEnabled(cbClickThrough.Checked);
            y += 30;

            CheckBox cbKbDance = AddCheck("敲击键盘/鼠标时头顶冒出字符气泡", cfg.KeyboardDanceEnabled, 22, y);
            cbKbDance.CheckedChanged += (s, e) =>
            {
                cfg.KeyboardDanceEnabled = cbKbDance.Checked;
                cfg.Save();
            };
            y += 30;

            CheckBox cbMusic = AddCheck("键盘弹琴：A~Z 依次奏出 25 个音高（Q=C3 … N=C5，M 回到 C3）", cfg.MusicKeyboardEnabled, 22, y);
            cbMusic.CheckedChanged += (s, e) =>
            {
                cfg.MusicKeyboardEnabled = cbMusic.Checked;
                cfg.Save();
                if (!cfg.MusicKeyboardEnabled) _ownerPet.ClearMusicQueue();
            };
            y += 30;

            CheckBox cbSound = AddCheck("复古交互音效（无专属叫声时的回退音）", cfg.SoundEnabled, 22, y);
            cbSound.CheckedChanged += (s, e) =>
            {
                cfg.SoundEnabled = cbSound.Checked;
                RetroAudio.Enabled = cfg.SoundEnabled;
                cfg.Save();
            };
            y += 30;

            CheckBox cbVoice = AddCheck("真实角色叫声（独立开关，不受复古音影响）", cfg.AnimalVoiceEnabled, 22, y);
            cbVoice.CheckedChanged += (s, e) =>
            {
                cfg.AnimalVoiceEnabled = cbVoice.Checked;
                PetVoice.Enabled = cfg.AnimalVoiceEnabled;
                cfg.Save();
            };
            y += 30;

            CheckBox cbPeriodicVoice = AddCheck("定时自发声：按间隔用伙伴自己的声音叫一次", cfg.PeriodicVoiceEnabled, 22, y);
            cbPeriodicVoice.CheckedChanged += (s, e) =>
            {
                _ownerPet.SetPeriodicVoiceEnabled(cbPeriodicVoice.Checked);
            };
            y += 30;

            // 自发声间隔：预设 15/25/45，也允许在这里直接输入 5~240 的任意分钟数。
            AddLabel("间隔（分钟，±2 抖动）：", 38, y);
            NumericUpDown nudPeriodicMinutes = new NumericUpDown
            {
                Minimum = 5,
                Maximum = 240,
                Value = PetWindow.ClampPeriodicVoiceMinutes(cfg.PeriodicVoiceMinutes),
                Location = new Point(175, y - 4),
                Size = new Size(100, 26)
            };
            nudPeriodicMinutes.ValueChanged += (s, e) =>
            {
                int value = (int)nudPeriodicMinutes.Value;
                if (cfg.PeriodicVoiceMinutes == value) return;
                _ownerPet.SetPeriodicVoiceMinutes(value);
            };
            Controls.Add(nudPeriodicMinutes);
            y += 34;

            // Volume slider：统一作用于真实叫声与复古音。
            Label lblVolume = AddLabel(string.Format("音量：{0}%", cfg.Volume), 20, y);
            TrackBar tbVolume = AddTrackBar(0, 100, cfg.Volume, 175, y - 4, 180);
            bool previewing = false;
            Action playPreview = () =>
            {
                if (previewing || tbVolume.Value == 0) return;
                previewing = true;
                try
                {
                    // 松手时听一下新音量；拖动过程中不出声。
                    bool restored = PetVoice.Enabled;
                    PetVoice.Enabled = true;
                    bool ok = PetVoice.TestPlay(_ownerPet.Config.Pet);
                    PetVoice.Enabled = restored;
                    if (!ok && cfg.SoundEnabled) RetroAudio.PlayChirp();
                }
                finally
                {
                    previewing = false;
                }
            };
            tbVolume.ValueChanged += (s, e) =>
            {
                if (cfg.Volume == tbVolume.Value) return;
                lblVolume.Text = string.Format("音量：{0}%", tbVolume.Value);
                _ownerPet.SetVolume(tbVolume.Value);
            };
            tbVolume.MouseUp += (s, e) => playPreview();
            tbVolume.KeyUp += (s, e) => playPreview();
            y += 36;

            CheckBox cbAutoStart = AddCheck("开机自动启动（Windows 启动文件夹）", AutoStartHelper.IsEnabled(), 22, y);
            cbAutoStart.CheckedChanged += (s, e) =>
            {
                if (!AutoStartHelper.SetEnabled(cbAutoStart.Checked))
                {
                    MessageBox.Show("设置开机自启快捷方式失败。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            y += 36;

            // MIDI 演奏：导入曲子 + 三种模式（普通弹琴 / 自动播放 / 跟随按键）。
            AddLabel("🎼 MIDI 演奏：", 20, y);
            Button btnImport = new Button
            {
                Text = "📂 导入 MIDI 文件…",
                Location = new Point(120, y - 4),
                Size = new Size(148, 28),
                Font = new Font("Microsoft YaHei", 9f),
                FlatStyle = FlatStyle.Flat,
                BackColor = ColorTranslator.FromHtml("#FBE7C6"),
                ForeColor = ColorTranslator.FromHtml("#4A220A"),
                Cursor = Cursors.Hand
            };
            btnImport.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#D96B43");
            btnImport.Click += (s, e) => _ownerPet.ImportMidi();
            Controls.Add(btnImport);
            y += 34;

            ComboBox cmbMidiMode = new ComboBox
            {
                Location = new Point(38, y - 4),
                Size = new Size(310, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Microsoft YaHei", 9f)
            };
            cmbMidiMode.Items.Add("🎹 普通键盘弹琴（A~Z 各弹一个音）");
            cmbMidiMode.Items.Add("▶ 自动播放导入的曲子");
            cmbMidiMode.Items.Add("🎤 跟随按键演奏（敲一下弹一个音，像你在弹）");
            cmbMidiMode.SelectedIndex = Math.Max(0, Math.Min(2, cfg.MidiMode));
            cmbMidiMode.SelectedIndexChanged += (s, e) => _ownerPet.SetMidiMode(cmbMidiMode.SelectedIndex);
            Controls.Add(cmbMidiMode);
            y += 34;

            // 弹琴音色：钢琴 / 长笛，记住上次选择。
            AddLabel("🎵 弹琴音色：", 20, y);
            ComboBox cmbInstrument = new ComboBox
            {
                Location = new Point(120, y - 4),
                Size = new Size(228, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Microsoft YaHei", 9f)
            };
            cmbInstrument.Items.Add("🎹 钢琴（真实钢琴采样）");
            cmbInstrument.Items.Add("🎵 长笛");
            cmbInstrument.SelectedIndex = Math.Max(0, Math.Min(1, cfg.MusicInstrument));
            cmbInstrument.SelectedIndexChanged += (s, e) => _ownerPet.SetMusicInstrument(cmbInstrument.SelectedIndex);
            Controls.Add(cmbInstrument);
        }

        private Label AddLabel(string text, int x, int y)
        {
            Label lbl = new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(155, 24),
                Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#4A220A"),
                BackColor = Color.Transparent
            };
            Controls.Add(lbl);
            return lbl;
        }

        private TrackBar AddTrackBar(int min, int max, int val, int x, int y, int width)
        {
            TrackBar tb = new TrackBar
            {
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val)),
                Location = new Point(x, y),
                Size = new Size(width, 32),
                TickStyle = TickStyle.None,
                BackColor = ColorTranslator.FromHtml("#FCD89D")
            };
            Controls.Add(tb);
            return tb;
        }

        private CheckBox AddCheck(string text, bool checkedState, int x, int y)
        {
            CheckBox cb = new CheckBox
            {
                Text = text,
                Checked = checkedState,
                Location = new Point(x, y),
                Size = new Size(340, 24),
                Font = new Font("Microsoft YaHei", 9f),
                ForeColor = ColorTranslator.FromHtml("#4A220A"),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            Controls.Add(cb);
            return cb;
        }

        public void RefreshSettings()
        {
            // Controls.Clear() 只移除不释放，每次刷新都会泄漏一批字体/滚动条句柄。
            while (Controls.Count > 0)
            {
                Control c = Controls[0];
                Controls.RemoveAt(0);
                c.Dispose();
            }
            BuildControls();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen outer = new Pen(ColorTranslator.FromHtml("#592A0E"), 4))
            using (Pen mid = new Pen(ColorTranslator.FromHtml("#A65B26"), 2))
            using (SolidBrush headerBar = new SolidBrush(ColorTranslator.FromHtml("#F0BC6B")))
            {
                e.Graphics.FillRectangle(headerBar, 4, 4, Width - 8, 36);
                e.Graphics.DrawRectangle(outer, 2, 2, Width - 4, Height - 4);
                e.Graphics.DrawRectangle(mid, 5, 5, Width - 10, Height - 10);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HeaderMouseDown(this, e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HeaderMouseMove(this, e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            HeaderMouseUp(this, e);
        }

        private void HeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragOffset = Control.MousePosition;
                _dragOffset.Offset(-Location.X, -Location.Y);
            }
        }

        private void HeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Point p = Control.MousePosition;
                Location = new Point(p.X - _dragOffset.X, p.Y - _dragOffset.Y);
            }
        }

        private void HeaderMouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }
    }
}
