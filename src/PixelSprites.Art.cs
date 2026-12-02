using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace StardewDesktopPet
{
    // 本文件只放「代码绘制」的像素美术资源：字符网格 + 调色板 + RenderGrid。
    // 表格取帧 / 方向映射 / 缓存逻辑在 PixelSprites.cs。两边是同一个 partial class。
    public static partial class PixelSprites
    {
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