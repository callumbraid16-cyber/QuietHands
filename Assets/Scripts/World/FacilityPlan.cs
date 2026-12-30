using System.Collections.Generic;
using UnityEngine;

namespace QuietHands
{
    /// <summary>
    /// The floor plan, one letter per 2 m square.
    /// # rock, L lobby, A lab, G generator room, H hall, F flooded tunnel, C storage, d doorway, v vent,
    /// B blast door, S ramp down, O open shaft, X lower hall, Y lower room,
    /// P hat shop and fitting room, R the reversed copy of the fitting room behind its mirror, E a lift, D a doorway inside a monster mode map, W freight yard, Q ward, N snowy village,
    /// M the tall open spaces (atrium, cargo bay, reactor and canteen). Every doorway d gets a pair of swinging doors.
    /// </summary>
    public static class FacilityPlan
    {
        public const float Cell = 2f;
        public const float LowerFloor = -5f;

        /// <summary>The big lobby hall and the shop lie north of row 0, so their rows are negative.</summary>
        public const int First = -7;
        /// <summary>The three monster mode maps start at this row, sealed off from the rest.</summary>
        public const int BaseRows = 32;

        static readonly string[] North =
        {
            "########################################",
            "#LLLLLLLLL#PPPPPPPPPPPP#################",
            "#LLLLLLLLL#PPPPPPPPPPPP#RRR#############",
            "#LLLLLLLLLPPPPPPPPPPPPP#RRR#############",
            "#LLLLLLLLLPPPPPPPPPPPPP#PPP#############",
            "#LLLLLLLLL#PPPPPPPPPPPPPPPP#############",
            "#LLLLLLLLL#PPPPPPPPPPPP#################",
        };

        public static readonly string[] Upper =
        {
            "#LLLLL##################################",
            "#LLLLL#AAAAAA#AAAAAA#GGGGGG#AAAAA#CCCCC#",
            "#LLLLL#AAAAAA#AAAAAA#GGGGGG#AAAAA#CCCCC#",
            "#LLLLLdAAAAAAvAAAAAAdGGGGGGvAAAAAdCCCCC#",
            "#LLLLL#AAAAAA#AAAAAA#GGGGGG#AAAAA#CCCCC#",
            "#LLLLL#AAAAAA#AAAAAA#GGGGGG#AAAAA#CCCCC#",
            "###d#######d#E##d###E##d######d#E###d###",
            "#HHHHdHHH#MMMMMdHHHHH#HHHHH#HHHHHH#HHHH#",
            "#HHHH#HHHdMMMMM#HHHHHdHHHHHdHHHHHHdHHHH#",
            "##d#####v#MMMMM##B#####v#d#####d#####d##",
            "#FFFFFFFF#MMMMM##S##CCCCCCC##MMMMMMMMMM#",
            "#FFFFFFFFdMMMMM##S##CCCCCCC##MMMMMMMMMM#",
            "#FFF##FFF#MMMMM##S##CCCCCCC##MMMMMMMMMM#",
            "#FFF##FFF#MMMMM##S##CCCCCCC##MMMMMMMMMM#",
            "#FFFFFFFF#MMMMM##S##CCCCCCC##MMMMMMMMMM#",
            "####d#####d##d###S#####d########d#######",
            "#HHHHHH#MMMMMMMM#S#HHHdHHHHdHHHHH#HHHHH#",
            "#HHOHHHdMMMMMMMMdHHHHH#HOHH#HHHHHdHHHHH#",
            "#####d##MMMMMMMM####d####d####d#####d###",
            "#CCCCCC#MMMMMMMM#CCCCCCCCCC#CCCCC#AAAAA#",
            "#CCCCCCdMMMMMMMMdCCCCCCCCCCdCCCCCdAAAAA#",
            "#CCCCCC#MMMMMMMM#CCCCCCCCCC#CCCCC#AAAAA#",
            "#####d#######d#######d########d#####d###",
            "#HHHHHHHH#HHHHHHHdHHHHHHHH#HHHHHHdHHHHH#",
            "#HHHHHHHHdHHHHHHH#HHHHHHHHdHHHHHH#HHHHH#",
            "####d#########d#####d######d#######d####",
            "#FFFFFFFFFF#MMMMMMMMMMM#CCCCCCC#AAAAAAA#",
            "#FFFF##FFFF#MMMMMMMMMMM#CCCCCCC#AAAAAAA#",
            "#FFFFFFFFFFdMMMMMMMMMMMdCCCCCCCdAAAAAAA#",
            "#FFFF##FFFF#MMMMMMMMMMM#CCCCCCC#AAAAAAA#",
            "#FFFFFFFFFF#MMMMMMMMMMM#CCCCCCC#AAAAAAA#",
            "########################################",
            "#WWWWWWWWWWWW#QQQQ#QQQ#QQQ###NNNNNNNNN##",
            "#WWWWWWWWWWWW#QQQQDQQQDQQQ##NNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQ#QQQ#QQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW##D###QQQ##D##NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQQQQQQQQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQQQQQQQQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW##D###QQQ##D##NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQ#QQQ#QQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQDQQQDQQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQ#QQQ#QQQ#NNNNNNNNNNNN#",
            "#WWWWWWWWWWWW#QQQQ#QQQ#QQQ#NNNNNNNNNNN##",
            "#WWWWWWWWWWWW#QQQQDQQQDQQQ##NNNNNNNNN###",
            "########################################",
        };

        /// <summary>Which monster mode map a place belongs to, or -1 for the main game.</summary>
        public static int ArenaAt(Vector3 p) => p.z > -BaseRows * Cell ? -1 : Mathf.Clamp(Mathf.FloorToInt((p.x - 1) / (13 * Cell)), 0, 2);

        /// <summary>Which set of scenery something belongs to: -1 for the top two levels, 0 to 2 for the monster maps, 3 and 4 for the deep floors.</summary>
        public static int SceneryAt(Vector3 p) => LevelAt(p.y) >= 2 ? LevelAt(p.y) + 1 : ArenaAt(p);

        /// <summary>The squares of one monster mode map.</summary>
        public static RectInt Arena(int map) => new RectInt(1 + map % 3 * 13, BaseRows, 12, 12);

        /// <summary>The lobby and shop, where the monster cannot go or hear.</summary>
        public static bool Safe(Vector3 p)
        {
            Vector3 a = Corner(1, 1), b = Corner(6, 6);
            return p.y > -1 && (p.z > a.z || p.x > a.x && p.x < b.x && p.z > b.z);
        }

        public static readonly string[] Lower =
        {
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "##########XXXXXX############",
            "#XXOXXXX##XXXXXXXXXX#XXXOXX#",
            "####d#######YYYYY#######d###",
            "#YYYYYYY#YYYYYYYYYY#YYYYYYY#",
            "#YYYYYYYdYYYYYYYYYYdYYYYYYY#",
            "#YYYYYYY#YYYYYYYYYY#YYYYYYY#",
            "#YYYYYYY#YYYYYYYYYY#YYYYYYY#",
            "############################",
        };

        /// <summary>The wards, 10 m down.</summary>
        static readonly string[] Wards =
        {
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "#############E######E###########E#######",
            "#########HHHHHHHHHdHHHHHHHdHHHHHHH######",
            "#########HHHHHHHHH#HHHHHHH#HHHHHHH######",
            "###########d##########d#######d#########",
            "#########AAAAAA#GGGGGGGGGGG#CCCCCC######",
            "#########AAAAAAdGGGGGGGGGGGdCCCCCC######",
            "#########AAAAAA#GGGGGGGGGGG#CCCCCC######",
            "#########AAAAAA#GGGGGGGGGGG#CCCCCC######",
            "############d########d#########d########",
            "#########FFFFFFFFFFF#HHHHHHHHHHHHH######",
            "#########FFFFFFFFFFFdHHHHHHHHHHHHH######",
            "########################################",
        };

        /// <summary>The nest, 15 m down.</summary>
        static readonly string[] Nest =
        {
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "########################################",
            "#############E######E###########E#######",
            "############HHHHHHHHHHHHHHHHHHHHHH######",
            "############HHHHHHHHHHHHHHHHHHHHHH######",
            "#############d######d######d############",
            "##########YYYYYY#GGGGGGG#YYYYYYY########",
            "##########YYYYYYdGGGGGGGdYYYYYYY########",
            "##########YYYYYY#GGGGGGG#YYYYYYY########",
            "##########YYYYYY#GGGGGGG#YYYYYYY########",
            "###########d########d########d##########",
            "##########FFFFFFFFFFFFFFFFFFFFFF########",
            "##########FFFFFFFFFFFFFFFFFFFFFF########",
            "##########FFFFFFFFFFFFFFFFFFFFFF########",
            "########################################",
        };

        public const int Levels = 4, LiftRow = 6;
        /// <summary>The middle lift, the atrium lift and the east hall lift. Each stops at the same column on every floor.</summary>
        public static readonly int[] LiftCols = { 20, 13, 32 };

        /// <summary>The mirror runs along this line, with the real room to the south.</summary>
        public const float MirrorZ = 6;
        public static bool FittingRoom(Vector3 p, float extra) => p.y > -1 && p.y < 4.2f && p.x > 48 - extra && p.x < 54 && p.z > 2 - extra && p.z < MirrorZ;
        static readonly string[][] Plans = { Upper, Lower, Wards, Nest };

        public static float FloorOf(int level) => level * LowerFloor;
        /// <summary>Which level a height belongs to. Each level's rooms end before the floor above begins.</summary>
        public static int LevelAt(float y) => Mathf.Clamp(Mathf.CeilToInt((-y - .55f) / 5), 0, Levels - 1);

        const int RampFirst = 10, RampLast = 16;

        public static int Rows => Upper.Length;
        public static int Cols => Upper[0].Length;

        public static char At(int level, int col, int row)
        {
            if (row < First || col < 0 || row >= Rows || col >= Cols) return '#';
            if (row < 0) return level == 0 ? North[row - First][col] : '#';
            var plan = Plans[level];
            // The lower level is smaller, with rock all round it.
            return row < plan.Length && col < plan[row].Length ? plan[row][col] : '#';
        }

        /// <summary>Corner of a square. Rows run south, towards -Z.</summary>
        public static Vector3 Corner(int col, int row) => new Vector3(col * Cell, 0, -row * Cell);

        public static Vector3 Centre(int level, float col, float row)
        {
            var c = At(level, Mathf.FloorToInt(col + .5f), Mathf.FloorToInt(row + .5f));
            Heights(level, c, row + .5f, out var floor, out _);
            return new Vector3((col + .5f) * Cell, floor, -(row + .5f) * Cell);
        }

        /// <summary>Floor and ceiling height for a kind of square, at a row edge (only ramps change along it).</summary>
        public static void Heights(int level, char kind, float rowEdge, out float floor, out float ceiling)
        {
            floor = FloorOf(level);
            var tall = 3.2f;
            switch (kind)
            {
                case 'd': case 'B': case 'D': tall = 2.5f; break;
                case 'v': tall = 1.1f; break;
                case 'E': tall = 2.4f; break;
                case 'G': tall = 4.4f; break;
                case 'L': case 'P': case 'R': tall = 4.2f; break;
                case 'W': tall = 5.2f; break;
                case 'N': tall = 7f; break;
                case 'M': tall = 5.2f; break;
                case 'F': floor -= .45f; tall = 3.1f; break;
                case 'S':
                    floor = Mathf.Lerp(0, LowerFloor, Mathf.InverseLerp(RampFirst, RampLast + 1, rowEdge));
                    tall = 2.7f;
                    break;
                case 'X': tall = 2.9f; break;
                case 'Y': tall = 3.6f; break;
            }
            ceiling = floor + tall;
        }

        /// <summary>The square next door, allowing for the ramp, which joins the two levels.</summary>
        public static char Neighbour(int level, int col, int row, int dc, int dr, out int otherLevel)
        {
            otherLevel = level;
            var here = At(level, col, row);
            if (here == 'S' && row == RampLast && dr == 1) otherLevel = 1;
            if (level == 1 && dr == -1 && At(0, col, row - 1) == 'S' && row - 1 == RampLast) otherLevel = 0;
            var there = At(otherLevel, col + dc, row + dr);
            // The lift only opens to the south.
            return here == 'E' && dr != 1 || there == 'E' && dr != -1 ? '#' : there;
        }

        static char Hall(int level, char c) => c != 'O' ? c : level == 0 ? 'H' : 'X';

        public static bool MonsterAllowed(char c) => c != '#' && "LvOPRDWQNE".IndexOf(c) < 0;

        /// <summary>Rooms are joined squares of one kind. Returns the way out of each room, grouped by opening.</summary>
        public static List<(string name, Vector3 centre, int exits, int squares)> Rooms()
        {
            var seen = new HashSet<(int, int, int)>();
            var rooms = new List<(string, Vector3, int, int)>();
            var steps = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            for (var level = 0; level < Levels; level++)
            for (var row = First; row < BaseRows; row++)
            for (var col = 0; col < Cols; col++)
            {
                var kind = Hall(level, At(level, col, row));
                if ("LAGHFCXYM".IndexOf(kind) < 0 || !seen.Add((level, col, row))) continue;
                var queue = new Queue<(int, int)>();
                queue.Enqueue((col, row));
                var ways = new HashSet<(int, int, int)>();
                var sum = Vector3.zero;
                var n = 0;
                while (queue.Count > 0)
                {
                    var (c, r) = queue.Dequeue();
                    sum += Centre(level, c, r);
                    n++;
                    if (At(level, c, r) == 'O') ways.Add((1 - level, c, r));
                    foreach (var (dc, dr) in steps)
                    {
                        var next = Hall(level, Neighbour(level, c, r, dc, dr, out var nl));
                        if (next == '#') continue;
                        if (next == kind && nl == level) { if (seen.Add((level, c + dc, r + dr))) queue.Enqueue((c + dc, r + dr)); }
                        else ways.Add((nl, c + dc, r + dr));
                    }
                }
                rooms.Add((kind + "@" + col + "," + row, sum / n, ways.Count, n));
            }
            return rooms;
        }
    }
}
