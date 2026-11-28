namespace Futgol.Engine.Identity
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    /// <summary>
    /// Allocates authentic football squad shirt numbers according to positional conventions.
    /// Starting Goalkeeper: #1
    /// Starting Defenders: Standard ranges #2 - #6 (#2 RB, #3 LB, #4/#5/#6 CB)
    /// Starting Midfielders: Standard ranges #4, #6, #8, #10, #7, #11
    /// Starting Forwards / Wingers: Standard ranges #7, #9, #10, #11
    /// Substitutes: Authentic secondary squad ranges #12 - #35
    /// </summary>
    public static class ShirtNumberAllocator
    {
        private static readonly int[] StarterGkPreferences = { 1 };
        private static readonly int[] SubGkPreferences = { 13, 25, 31, 12, 22, 30 };

        private static readonly int[] RbPreferences = { 2, 12, 20, 22, 16 };
        private static readonly int[] LbPreferences = { 3, 14, 17, 23, 24, 18 };
        private static readonly int[] CbPreferences = { 4, 5, 6, 15, 16, 21, 25, 26, 33 };

        private static readonly int[] DmPreferences = { 4, 6, 8, 14, 16, 18, 20 };
        private static readonly int[] CmPreferences = { 8, 6, 10, 16, 17, 18, 20, 22, 24 };
        private static readonly int[] CamPreferences = { 10, 8, 18, 20, 21, 23, 25 };
        private static readonly int[] RmPreferences = { 7, 8, 14, 17, 19, 20, 22 };
        private static readonly int[] LmPreferences = { 11, 8, 14, 17, 19, 20, 23 };

        private static readonly int[] RwPreferences = { 7, 11, 17, 19, 20, 22, 27 };
        private static readonly int[] LwPreferences = { 11, 7, 17, 19, 20, 22, 23 };
        private static readonly int[] StPreferences = { 9, 10, 11, 14, 17, 19, 21, 29 };

        private static readonly int[] SubDefPreferences = { 12, 14, 15, 16, 21, 23, 24, 26, 33, 28 };
        private static readonly int[] SubMidPreferences = { 14, 16, 17, 18, 20, 22, 24, 25, 28, 30, 32 };
        private static readonly int[] SubFwdPreferences = { 14, 17, 19, 20, 21, 22, 27, 29, 34, 35 };

        public static int[] AllocateNumbers(IReadOnlyList<PlayerRole> roles, Random? rng = null)
        {
            if (roles == null || roles.Count == 0)
            {
                return Array.Empty<int>();
            }

            int[] result = new int[roles.Count];
            var used = new HashSet<int>();
            int starterLimit = System.Math.Min(11, roles.Count);

            // Phase 1: Allocate starting GK strictly to #1
            for (int i = 0; i < starterLimit; i++)
            {
                if (roles[i] == PlayerRole.GK && !used.Contains(1))
                {
                    result[i] = 1;
                    used.Add(1);
                    break;
                }
            }

            // Phase 2: Allocate starting fullbacks (#2 RB, #3 LB)
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] != 0) continue;
                if (roles[i] == PlayerRole.RB && !used.Contains(2))
                {
                    result[i] = 2;
                    used.Add(2);
                }
                else if (roles[i] == PlayerRole.LB && !used.Contains(3))
                {
                    result[i] = 3;
                    used.Add(3);
                }
            }

            // Phase 3: Allocate starting center backs (#4, #5, #6)
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] != 0) continue;
                if (roles[i] == PlayerRole.CB)
                {
                    int num = FindFirstAvailable(CbPreferences, used);
                    if (num != 0)
                    {
                        result[i] = num;
                        used.Add(num);
                    }
                }
            }

            // Phase 4: Allocate starting forwards (#9 ST, #7 RW/RM, #11 LW/LM, #10 CAM/ST)
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] != 0) continue;
                if (roles[i] == PlayerRole.ST)
                {
                    int num = FindFirstAvailable(StPreferences, used);
                    if (num != 0)
                    {
                        result[i] = num;
                        used.Add(num);
                    }
                }
            }

            // Wingers and Wide Midfielders
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] != 0) continue;
                if (roles[i] == PlayerRole.RW || roles[i] == PlayerRole.RM)
                {
                    int num = FindFirstAvailable(roles[i] == PlayerRole.RW ? RwPreferences : RmPreferences, used);
                    if (num != 0)
                    {
                        result[i] = num;
                        used.Add(num);
                    }
                }
                else if (roles[i] == PlayerRole.LW || roles[i] == PlayerRole.LM)
                {
                    int num = FindFirstAvailable(roles[i] == PlayerRole.LW ? LwPreferences : LmPreferences, used);
                    if (num != 0)
                    {
                        result[i] = num;
                        used.Add(num);
                    }
                }
            }

            // Central Midfielders (CAM, CM, DM)
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] != 0) continue;
                int[] prefs = roles[i] switch
                {
                    PlayerRole.CAM => CamPreferences,
                    PlayerRole.CM => CmPreferences,
                    PlayerRole.DM => DmPreferences,
                    _ => CmPreferences
                };
                int num = FindFirstAvailable(prefs, used);
                if (num != 0)
                {
                    result[i] = num;
                    used.Add(num);
                }
            }

            // Phase 5: Any remaining starters get lowest unused standard 1-11 number or 12-35
            for (int i = 0; i < starterLimit; i++)
            {
                if (result[i] == 0)
                {
                    int num = AllocateStarterFallback(roles[i], used);
                    result[i] = num;
                    used.Add(num);
                }
            }

            // Phase 6: Allocate substitutes (indices >= 11) within secondary range #12 - #35
            for (int i = starterLimit; i < roles.Count; i++)
            {
                PlayerRole role = roles[i];
                int[] subPrefs = role switch
                {
                    PlayerRole.GK => SubGkPreferences,
                    PlayerRole.CB or PlayerRole.RB or PlayerRole.LB => SubDefPreferences,
                    PlayerRole.DM or PlayerRole.CM or PlayerRole.CAM or PlayerRole.RM or PlayerRole.LM => SubMidPreferences,
                    PlayerRole.ST or PlayerRole.RW or PlayerRole.LW => SubFwdPreferences,
                    _ => SubMidPreferences
                };

                int num = FindFirstAvailable(subPrefs, used);
                if (num == 0)
                {
                    num = FindLowestUnusedInRange(12, 35, used);
                }
                if (num == 0)
                {
                    num = FindLowestUnusedInRange(36, 99, used);
                }
                result[i] = num;
                used.Add(num);
            }

            return result;
        }

        public static void AssignSquadNumbers(IList<Player> squad, Random? rng = null)
        {
            if (squad == null || squad.Count == 0) return;
            var roles = new PlayerRole[squad.Count];
            for (int i = 0; i < squad.Count; i++)
            {
                roles[i] = squad[i].Role;
            }
            int[] numbers = AllocateNumbers(roles, rng);
            for (int i = 0; i < squad.Count; i++)
            {
                squad[i].Number = numbers[i];
            }
        }

        public static void AssignSquadNumbers(List<Player> squad) => AssignSquadNumbers((IList<Player>)squad, null);

        public static int AllocateNumber(PlayerRole role, bool isStarter, ISet<int> usedNumbers, Random? rng = null)
        {
            var set = usedNumbers as HashSet<int> ?? new HashSet<int>(usedNumbers);
            if (isStarter)
            {
                int[] prefs = role switch
                {
                    PlayerRole.GK => StarterGkPreferences,
                    PlayerRole.RB => RbPreferences,
                    PlayerRole.LB => LbPreferences,
                    PlayerRole.CB => CbPreferences,
                    PlayerRole.DM => DmPreferences,
                    PlayerRole.CM => CmPreferences,
                    PlayerRole.CAM => CamPreferences,
                    PlayerRole.RM => RmPreferences,
                    PlayerRole.LM => LmPreferences,
                    PlayerRole.RW => RwPreferences,
                    PlayerRole.LW => LwPreferences,
                    PlayerRole.ST => StPreferences,
                    _ => CmPreferences
                };
                int num = FindFirstAvailable(prefs, set);
                if (num != 0) return num;
                return AllocateStarterFallback(role, set);
            }
            else
            {
                int[] subPrefs = role switch
                {
                    PlayerRole.GK => SubGkPreferences,
                    PlayerRole.CB or PlayerRole.RB or PlayerRole.LB => SubDefPreferences,
                    PlayerRole.DM or PlayerRole.CM or PlayerRole.CAM or PlayerRole.RM or PlayerRole.LM => SubMidPreferences,
                    PlayerRole.ST or PlayerRole.RW or PlayerRole.LW => SubFwdPreferences,
                    _ => SubMidPreferences
                };
                int num = FindFirstAvailable(subPrefs, set);
                if (num != 0) return num;
                return FindLowestUnusedInRange(12, 35, set);
            }
        }

        private static int FindFirstAvailable(int[] preferences, HashSet<int> used)
        {
            foreach (int num in preferences)
            {
                if (!used.Contains(num)) return num;
            }
            return 0;
        }

        private static int AllocateStarterFallback(PlayerRole role, HashSet<int> used)
        {
            // Try role-specific standard 1-11 range first
            int[] range = role switch
            {
                PlayerRole.GK => new[] { 1, 13, 25 },
                PlayerRole.RB => new[] { 2, 12, 16 },
                PlayerRole.LB => new[] { 3, 14, 18 },
                PlayerRole.CB => new[] { 4, 5, 6, 2, 3 },
                PlayerRole.DM or PlayerRole.CM => new[] { 6, 8, 4, 10, 5 },
                PlayerRole.CAM => new[] { 10, 8, 7, 11 },
                PlayerRole.RM or PlayerRole.RW => new[] { 7, 11, 8 },
                PlayerRole.LM or PlayerRole.LW => new[] { 11, 7, 8 },
                PlayerRole.ST => new[] { 9, 10, 11, 7 },
                _ => new[] { 8, 6, 10, 7, 11, 4 }
            };

            foreach (int n in range)
            {
                if (!used.Contains(n)) return n;
            }

            // Try any 1-11
            for (int n = 1; n <= 11; n++)
            {
                if (!used.Contains(n)) return n;
            }

            // Try 12-35
            return FindLowestUnusedInRange(12, 35, used);
        }

        private static int FindLowestUnusedInRange(int min, int max, HashSet<int> used)
        {
            for (int n = min; n <= max; n++)
            {
                if (!used.Contains(n)) return n;
            }
            for (int n = 1; n <= 99; n++)
            {
                if (!used.Contains(n)) return n;
            }
            return 99;
        }
    }
}
