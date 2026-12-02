// 帧对照图导出工具（开发用）。
//
// 用途：把程序「实际取到」的每个角色 × 4 个方向 × 走路 4 帧画成一张放大对照图，
// 肉眼核对朝向和迈步是否正确。走路方向 bug（白牛横着平移正面站姿帧）出现时，
// 自检的断言和代码出自同一份错误假设，只有看图能发现——所以把工具留在仓库里，
// 改过 PixelSprites 的取帧/方向映射后跑一次 tools\dump_frames.bat 即可。
//
// 用法见 tools\dump_frames.bat（需先 build.bat 生成 StardewPet.exe）。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using StardewDesktopPet;

internal static class FrameDump
{
    private static readonly string[] DirNames = { "下", "右", "上", "左" };
    private const int Zoom = 3;
    private const int RowLabelWidth = 132;
    private const int DirLabelHeight = 16;

    private static int Main(string[] args)
    {
        bool quiet = Array.IndexOf(args, "--quiet") >= 0; // scripted runs: no message box
        string outDir = (args.Length > 0 && !args[0].StartsWith("--")) ? args[0]
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "frames");
        try
        {
            Directory.CreateDirectory(outDir);
            string sheetPath = Path.Combine(outDir, "walk_directions.png");
            int pets = BuildWalkSheet(sheetPath);
            string eatPath = Path.Combine(outDir, "eat_frames.png");
            int eaters = BuildEatSheet(eatPath);

            // 可选：--row <PetType> 把单个角色按 8 倍放大单独导出，便于逐像素核对。
            int rowIdx = Array.IndexOf(args, "--row");
            if (rowIdx >= 0 && rowIdx + 1 < args.Length)
            {
                PetType one;
                if (TryParsePet(args[rowIdx + 1], out one))
                {
                    BuildWalkRow(Path.Combine(outDir, "row_" + one + "_walk.png"), one, 8);
                    BuildEatRow(Path.Combine(outDir, "row_" + one + "_eat.png"), one, 8);
                }
            }
            if (quiet)
            {
                // winexe 没有控制台，用退出码 + 文件是否存在表示结果。
                File.WriteAllText(Path.Combine(outDir, "result.txt"),
                    "OK " + pets + " walk rows, " + eaters + " eat rows");
                return 0;
            }
            MessageBox.Show(
                "帧对照图已导出：\n\n" + sheetPath + "\n（" + pets + " 个角色的走路 4 方向 × 4 帧）\n\n" +
                eatPath + "\n（" + eaters + " 个会进食角色的进食 4 帧）\n\n" +
                "核对要点：\n" +
                "1. 每一行 4 组应依次是「正面朝下 / 侧面朝右 / 背面朝上 / 侧面朝左」。\n" +
                "2. 每组 4 帧的腿应有交替变化，且全程朝向不变。\n" +
                "3. 「左」一组应是「右」一组的水平镜像。",
                "星露谷桌宠 · 帧对照图", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            if (quiet)
            {
                try { File.WriteAllText(Path.Combine(outDir, "result.txt"), "FAILED " + ex); } catch { }
                return 1;
            }
            MessageBox.Show("导出失败：\n\n" + ex, "星露谷桌宠 · 帧对照图",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    // 每行一个角色：[标签] [下 f0 f1 f2 f3] [右 ...] [上 ...] [左 ...]
    private static int BuildWalkSheet(string path)
    {
        List<PetType> pets = new List<PetType>();
        foreach (PetType pt in Enum.GetValues(typeof(PetType)))
        {
            if (pt != PetType.Furnace) pets.Add(pt);
        }

        int maxFrame = 32 * Zoom;
        int groupWidth = 4 * maxFrame;
        int rowHeight = maxFrame + 8;
        int width = RowLabelWidth + 4 * groupWidth + 12;
        int height = DirLabelHeight + pets.Count * rowHeight + 12;
        using (Bitmap sheet = new Bitmap(width, height, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font font = new Font("Microsoft YaHei", 8.5f))
        using (Font small = new Font("Microsoft YaHei", 7.5f))
        using (SolidBrush text = new SolidBrush(Color.FromArgb(74, 34, 10)))
        using (Pen grid = new Pen(Color.FromArgb(210, 220, 180), 1f))
        {
            g.Clear(Color.FromArgb(252, 216, 157));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            for (int d = 0; d < 4; d++)
            {
                g.DrawString("方向 " + DirNames[d] + "（走路 4 帧）", small, text,
                    RowLabelWidth + d * groupWidth + 4, 2);
            }

            int y = DirLabelHeight;
            foreach (PetType pt in pets)
            {
                g.DrawString(PixelSprites.GetPetDisplayName(pt), font, text, 6, y + maxFrame / 2 - 10);
                for (int d = 0; d < 4; d++)
                {
                    int gx = RowLabelWidth + d * groupWidth;
                    g.DrawRectangle(grid, gx + 1, y + 1, groupWidth - 2, rowHeight - 4);
                    int frames = PixelSprites.GetWalkFrameCount(pt);
                    for (int f = 0; f < 4; f++)
                    {
                        // 取不到的帧留白，避免越界。
                        if (f >= frames) continue;
                        Bitmap frame = PixelSprites.GetPetFrame(pt, PetAnim.Walk, f, d);
                        int dw = frame.Width * Zoom;
                        int dh = frame.Height * Zoom;
                        g.DrawImage(frame, gx + 4 + f * maxFrame, y + 4, dw, dh);
                    }
                }
                y += rowHeight;
            }
            SavePng(sheet, path);
        }
        return pets.Count;
    }

    // 每行一个会进食的角色：[标签] [进食 f0 f1 f2 f3]（朝右）
    private static int BuildEatSheet(string path)
    {
        List<PetType> eaters = new List<PetType>();
        foreach (PetType pt in Enum.GetValues(typeof(PetType)))
        {
            if (pt != PetType.Furnace) eaters.Add(pt);
        }

        int maxFrame = 32 * Zoom;
        int rowHeight = maxFrame + 8;
        int width = RowLabelWidth + 4 * maxFrame + 12;
        int height = DirLabelHeight + eaters.Count * rowHeight + 12;
        using (Bitmap sheet = new Bitmap(width, height, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font font = new Font("Microsoft YaHei", 8.5f))
        using (Font small = new Font("Microsoft YaHei", 7.5f))
        using (SolidBrush text = new SolidBrush(Color.FromArgb(74, 34, 10)))
        using (Pen grid = new Pen(Color.FromArgb(210, 220, 180), 1f))
        {
            g.Clear(Color.FromArgb(252, 216, 157));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.DrawString("进食 / 品尝 4 帧（朝右）", small, text, RowLabelWidth + 4, 2);

            int y = DirLabelHeight;
            foreach (PetType pt in eaters)
            {
                g.DrawString(PixelSprites.GetPetDisplayName(pt), font, text, 6, y + maxFrame / 2 - 10);
                g.DrawRectangle(grid, RowLabelWidth + 1, y + 1, 4 * maxFrame - 2, rowHeight - 4);
                for (int f = 0; f < 4; f++)
                {
                    Bitmap frame = PixelSprites.GetPetEatFrame(pt, f, 1);
                    g.DrawImage(frame, RowLabelWidth + 4 + f * maxFrame, y + 4,
                        frame.Width * Zoom, frame.Height * Zoom);
                }
                y += rowHeight;
            }
            SavePng(sheet, path);
        }
        return eaters.Count;
    }

    // 把 BuildWalkSheet 的「一行」抽出来：整表用，--row 单独放大也用。
    private static void DrawWalkRow(Graphics g, PetType pt, int y, int maxFrame, int zoom,
        Font font, SolidBrush text, Pen grid)
    {
        g.DrawString(PixelSprites.GetPetDisplayName(pt), font, text, 6, y + maxFrame / 2 - 10);
        for (int d = 0; d < 4; d++)
        {
            int groupWidth = 4 * maxFrame;
            int gx = RowLabelWidth + d * groupWidth;
            g.DrawRectangle(grid, gx + 1, y + 1, groupWidth - 2, maxFrame + 8 - 4);
            int frames = PixelSprites.GetWalkFrameCount(pt);
            for (int f = 0; f < 4; f++)
            {
                if (f >= frames) continue;
                Bitmap frame = PixelSprites.GetPetFrame(pt, PetAnim.Walk, f, d);
                g.DrawImage(frame, gx + 4 + f * maxFrame, y + 4, frame.Width * zoom, frame.Height * zoom);
            }
        }
    }

    private static bool TryParsePet(string name, out PetType pet)
    {
        foreach (PetType pt in Enum.GetValues(typeof(PetType)))
        {
            if (string.Equals(pt.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                pet = pt;
                return true;
            }
        }
        pet = PetType.WhiteChicken;
        return false;
    }

    private static void BuildWalkRow(string path, PetType pt, int zoom)
    {
        int maxFrame = 32 * zoom;
        int rowHeight = maxFrame + 8;
        int width = RowLabelWidth + 4 * 4 * maxFrame + 12;
        using (Bitmap sheet = new Bitmap(width, DirLabelHeight + rowHeight + 12, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font font = new Font("Microsoft YaHei", 11f))
        using (Font small = new Font("Microsoft YaHei", 8.5f))
        using (SolidBrush text = new SolidBrush(Color.FromArgb(74, 34, 10)))
        using (Pen grid = new Pen(Color.FromArgb(210, 220, 180), 1f))
        {
            PrepareGraphics(g);
            for (int d = 0; d < 4; d++)
            {
                g.DrawString(DirNames[d] + "（走路 4 帧）", small, text, RowLabelWidth + d * 4 * maxFrame + 4, 2);
            }
            DrawWalkRow(g, pt, DirLabelHeight, maxFrame, zoom, font, text, grid);
            SavePng(sheet, path);
        }
    }

    private static void BuildEatRow(string path, PetType pt, int zoom)
    {
        int maxFrame = 32 * zoom;
        int rowHeight = maxFrame + 8;
        int width = RowLabelWidth + 4 * maxFrame + 12;
        using (Bitmap sheet = new Bitmap(width, DirLabelHeight + rowHeight + 12, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font font = new Font("Microsoft YaHei", 11f))
        using (Font small = new Font("Microsoft YaHei", 8.5f))
        using (SolidBrush text = new SolidBrush(Color.FromArgb(74, 34, 10)))
        using (Pen grid = new Pen(Color.FromArgb(210, 220, 180), 1f))
        {
            PrepareGraphics(g);
            g.DrawString("进食 / 品尝 4 帧（朝右）", small, text, RowLabelWidth + 4, 2);
            g.DrawString(PixelSprites.GetPetDisplayName(pt), font, text, 6, DirLabelHeight + maxFrame / 2 - 12);
            g.DrawRectangle(grid, RowLabelWidth + 1, DirLabelHeight + 1, 4 * maxFrame - 2, rowHeight - 4);
            for (int f = 0; f < 4; f++)
            {
                Bitmap frame = PixelSprites.GetPetEatFrame(pt, f, 1);
                g.DrawImage(frame, RowLabelWidth + 4 + f * maxFrame, DirLabelHeight + 4,
                    frame.Width * zoom, frame.Height * zoom);
            }
            SavePng(sheet, path);
        }
    }

    private static void PrepareGraphics(Graphics g)
    {
        g.Clear(Color.FromArgb(252, 216, 157));
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    private static void SavePng(Bitmap bmp, string path)
    {
        // 先写临时文件再替换，避免上次打开着的图片查看器锁住目标文件。
        string tmp = path + ".tmp";
        bmp.Save(tmp, ImageFormat.Png);
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
    }
}
