namespace Futgol.Engine.Tactics
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    public static class FormationRegistry
    {
        // ----------------------------------------------------------------------------------
        // 1. 4-3-3 Attack (Standard Classic)
        // ----------------------------------------------------------------------------------
        public static Formation Create433()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.72f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.72f), // LB
                new(5,  PlayerRole.DM,  -0.22f,  0.00f), // CDM
                new(6,  PlayerRole.CM,   0.08f,  0.35f), // RCM
                new(7,  PlayerRole.CM,   0.08f, -0.35f), // LCM
                new(8,  PlayerRole.RW,   0.62f,  0.75f), // RW
                new(9,  PlayerRole.ST,   0.72f,  0.00f), // ST
                new(10, PlayerRole.LW,   0.62f, -0.75f)  // LW
            };
            return new Formation("4-3-3 Attack", positions);
        }

        // ----------------------------------------------------------------------------------
        // 2. 4-3-3 Holding (Single Pivot & Disciplined Central Midfielders)
        // ----------------------------------------------------------------------------------
        public static Formation Create433Holding()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.DM,  -0.26f,  0.00f), // CDM (Deep Anchor / Pivot)
                new(6,  PlayerRole.CM,   0.02f,  0.30f), // RCM
                new(7,  PlayerRole.CM,   0.02f, -0.30f), // LCM
                new(8,  PlayerRole.RW,   0.58f,  0.74f), // RW
                new(9,  PlayerRole.ST,   0.70f,  0.00f), // ST
                new(10, PlayerRole.LW,   0.58f, -0.74f)  // LW
            };
            return new Formation("4-3-3 Holding", positions);
        }

        // ----------------------------------------------------------------------------------
        // 3. 4-3-3 False Nine (Zone 14 Dropping Center Forward & Inverted Wingers)
        // ----------------------------------------------------------------------------------
        public static Formation Create433FalseNine()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.42f,  0.72f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.42f, -0.72f), // LB
                new(5,  PlayerRole.DM,  -0.22f,  0.00f), // CDM
                new(6,  PlayerRole.CM,   0.08f,  0.32f), // RCM
                new(7,  PlayerRole.CM,   0.08f, -0.32f), // LCM
                new(8,  PlayerRole.RW,   0.58f,  0.55f), // Inverted Inside RW
                new(9,  PlayerRole.CAM,  0.42f,  0.00f), // Dropping False 9 (CF/CAM)
                new(10, PlayerRole.LW,   0.58f, -0.55f)  // Inverted Inside LW
            };
            return new Formation("4-3-3 False Nine", positions);
        }

        // ----------------------------------------------------------------------------------
        // 4. 4-4-2 Flat (Traditional Two-Bank Structure)
        // ----------------------------------------------------------------------------------
        public static Formation Create442()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.25f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.25f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.RM,   0.05f,  0.72f), // RM
                new(6,  PlayerRole.DM,  -0.18f,  0.20f), // RDM (Double Pivot / Shield)
                new(7,  PlayerRole.DM,  -0.18f, -0.20f), // LDM (Double Pivot / Shield)
                new(8,  PlayerRole.LM,   0.05f, -0.72f), // LM
                new(9,  PlayerRole.ST,   0.68f,  0.05f), // ST (leads the line)
                new(10, PlayerRole.CAM,  0.42f, -0.10f)  // CAM (Second Striker / Shadow Playmaker)
            };
            return new Formation("4-4-2 Flat", positions);
        }

        // ----------------------------------------------------------------------------------
        // 5. 4-4-2 Diamond / 4-1-2-1-2 Wide
        // ----------------------------------------------------------------------------------
        public static Formation Create442Diamond()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.72f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.72f), // LB
                new(5,  PlayerRole.DM,  -0.24f,  0.00f), // CDM (Base of Diamond)
                new(6,  PlayerRole.RM,   0.08f,  0.65f), // RM (Right of Diamond)
                new(7,  PlayerRole.LM,   0.08f, -0.65f), // LM (Left of Diamond)
                new(8,  PlayerRole.CAM,  0.34f,  0.00f), // CAM (Tip of Diamond)
                new(9,  PlayerRole.ST,   0.66f,  0.20f), // RST
                new(10, PlayerRole.ST,   0.66f, -0.20f)  // LST
            };
            return new Formation("4-4-2 Diamond", positions);
        }

        // ----------------------------------------------------------------------------------
        // 6. 4-1-2-1-2 Narrow (Narrow Midfield Diamond, Bombing Fullbacks)
        // ----------------------------------------------------------------------------------
        public static Formation Create41212Narrow()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.42f,  0.74f), // RB (Wide Outlet)
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.42f, -0.74f), // LB (Wide Outlet)
                new(5,  PlayerRole.DM,  -0.24f,  0.00f), // CDM (Anchor)
                new(6,  PlayerRole.CM,   0.04f,  0.28f), // RCM (Mezzala)
                new(7,  PlayerRole.CM,   0.04f, -0.28f), // LCM (Mezzala)
                new(8,  PlayerRole.CAM,  0.32f,  0.00f), // CAM (Trequartista)
                new(9,  PlayerRole.ST,   0.65f,  0.18f), // RST
                new(10, PlayerRole.ST,   0.65f, -0.18f)  // LST
            };
            return new Formation("4-1-2-1-2 Narrow", positions);
        }

        // ----------------------------------------------------------------------------------
        // 7. 4-2-3-1 Wide (Standard Modern European)
        // ----------------------------------------------------------------------------------
        public static Formation Create4231()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.DM,  -0.16f,  0.24f), // RDM (Double Pivot)
                new(6,  PlayerRole.DM,  -0.16f, -0.24f), // LDM (Double Pivot)
                new(7,  PlayerRole.CAM,  0.22f,  0.00f), // CAM (Central Playmaker)
                new(8,  PlayerRole.RW,   0.50f,  0.72f), // RW
                new(9,  PlayerRole.LW,   0.50f, -0.72f), // LW
                new(10, PlayerRole.ST,   0.68f,  0.00f)  // ST
            };
            return new Formation("4-2-3-1 Wide", positions);
        }

        // ----------------------------------------------------------------------------------
        // 8. 4-2-3-1 Narrow (Triple Number 10s Behind Lone Striker)
        // ----------------------------------------------------------------------------------
        public static Formation Create4231Narrow()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.42f,  0.74f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.42f, -0.74f), // LB
                new(5,  PlayerRole.DM,  -0.18f,  0.22f), // RDM
                new(6,  PlayerRole.DM,  -0.18f, -0.22f), // LDM
                new(7,  PlayerRole.CAM,  0.30f,  0.32f), // RCAM
                new(8,  PlayerRole.CAM,  0.26f,  0.00f), // CCAM
                new(9,  PlayerRole.CAM,  0.30f, -0.32f), // LCAM
                new(10, PlayerRole.ST,   0.68f,  0.00f)  // ST
            };
            return new Formation("4-2-3-1 Narrow", positions);
        }

        // ----------------------------------------------------------------------------------
        // 9. 3-5-2 (Back Three, Overlapping Wingbacks & Strike Duo)
        // ----------------------------------------------------------------------------------
        public static Formation Create352()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.CB,  -0.58f,  0.36f), // RCB
                new(2,  PlayerRole.CB,  -0.62f,  0.00f), // CCB
                new(3,  PlayerRole.CB,  -0.58f, -0.36f), // LCB
                new(4,  PlayerRole.RM,  -0.12f,  0.78f), // RWB
                new(5,  PlayerRole.LM,  -0.12f, -0.78f), // LWB
                new(6,  PlayerRole.DM,  -0.22f,  0.18f), // RDM
                new(7,  PlayerRole.DM,  -0.22f, -0.18f), // LDM
                new(8,  PlayerRole.CAM,  0.26f,  0.00f), // CAM
                new(9,  PlayerRole.ST,   0.66f,  0.20f), // RST
                new(10, PlayerRole.ST,   0.66f, -0.20f)  // LST
            };
            return new Formation("3-5-2", positions);
        }

        // ----------------------------------------------------------------------------------
        // 10. 5-3-2 Catenaccio (Classic Low-Block Sweeper & Twin Forwards)
        // ----------------------------------------------------------------------------------
        public static Formation Create532Catenaccio()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.50f,  0.74f), // RWB (Defensive Wingback)
                new(2,  PlayerRole.CB,  -0.66f,  0.00f), // Central Libero / Sweeper
                new(3,  PlayerRole.CB,  -0.60f,  0.34f), // Right Stopper CB
                new(4,  PlayerRole.CB,  -0.60f, -0.34f), // Left Stopper CB
                new(5,  PlayerRole.LB,  -0.50f, -0.74f), // LWB (Defensive Wingback)
                new(6,  PlayerRole.DM,  -0.30f,  0.00f), // Regista / Deep Anchor
                new(7,  PlayerRole.CM,  -0.06f,  0.36f), // Mezzala RCM
                new(8,  PlayerRole.CM,  -0.06f, -0.36f), // Mezzala LCM
                new(9,  PlayerRole.ST,   0.58f,  0.14f), // Counter Striker (Prima Punta)
                new(10, PlayerRole.CAM,  0.36f, -0.16f)  // Trequartista / Seconda Punta
            };
            return new Formation("5-3-2 Catenaccio", positions);
        }

        // ----------------------------------------------------------------------------------
        // 11. 5-2-3 (Solid Defensive Shield with Fluid Front Three)
        // ----------------------------------------------------------------------------------
        public static Formation Create523()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.44f,  0.76f), // RWB
                new(2,  PlayerRole.CB,  -0.60f,  0.32f), // RCB
                new(3,  PlayerRole.CB,  -0.64f,  0.00f), // CCB
                new(4,  PlayerRole.CB,  -0.60f, -0.32f), // LCB
                new(5,  PlayerRole.LB,  -0.44f, -0.76f), // LWB
                new(6,  PlayerRole.CM,  -0.06f,  0.22f), // RCM
                new(7,  PlayerRole.CM,  -0.06f, -0.22f), // LCM
                new(8,  PlayerRole.RW,   0.58f,  0.72f), // RW
                new(9,  PlayerRole.ST,   0.68f,  0.00f), // ST
                new(10, PlayerRole.LW,   0.58f, -0.72f)  // LW
            };
            return new Formation("5-2-3", positions);
        }

        // ----------------------------------------------------------------------------------
        // 12. 3-4-3 (Cruyff / Total Football Offensive Triangles)
        // ----------------------------------------------------------------------------------
        public static Formation Create343()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.CB,  -0.58f,  0.38f), // RCB
                new(2,  PlayerRole.CB,  -0.62f,  0.00f), // CCB
                new(3,  PlayerRole.CB,  -0.58f, -0.38f), // LCB
                new(4,  PlayerRole.RM,   0.05f,  0.76f), // RM
                new(5,  PlayerRole.CM,  -0.02f,  0.20f), // RCM
                new(6,  PlayerRole.CM,  -0.02f, -0.20f), // LCM
                new(7,  PlayerRole.LM,   0.05f, -0.76f), // LM
                new(8,  PlayerRole.RW,   0.60f,  0.72f), // RW
                new(9,  PlayerRole.ST,   0.70f,  0.00f), // ST
                new(10, PlayerRole.LW,   0.60f, -0.72f)  // LW
            };
            return new Formation("3-4-3", positions);
        }

        // ----------------------------------------------------------------------------------
        // 13. 4-1-4-1 (Anchor DM, High-Press Midfield Quad & Lone Target Man)
        // ----------------------------------------------------------------------------------
        public static Formation Create4141()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.DM,  -0.24f,  0.00f), // CDM (Shield / Pivot)
                new(6,  PlayerRole.RM,   0.15f,  0.72f), // RM
                new(7,  PlayerRole.CM,   0.12f,  0.24f), // RCM
                new(8,  PlayerRole.CM,   0.12f, -0.24f), // LCM
                new(9,  PlayerRole.LM,   0.15f, -0.72f), // LM
                new(10, PlayerRole.ST,   0.70f,  0.00f)  // ST
            };
            return new Formation("4-1-4-1", positions);
        }

        // ----------------------------------------------------------------------------------
        // 14. 4-5-1 (Dense Midfield Stranglehold)
        // ----------------------------------------------------------------------------------
        public static Formation Create451()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.RM,   0.08f,  0.74f), // RM
                new(6,  PlayerRole.CM,   0.00f,  0.28f), // RCM
                new(7,  PlayerRole.DM,  -0.12f,  0.00f), // CDM
                new(8,  PlayerRole.CM,   0.00f, -0.28f), // LCM
                new(9,  PlayerRole.LM,   0.08f, -0.74f), // LM
                new(10, PlayerRole.ST,   0.68f,  0.00f)  // ST
            };
            return new Formation("4-5-1", positions);
        }

        // ----------------------------------------------------------------------------------
        // 15. 4-3-2-1 Christmas Tree (Ancelotti Dual 10s & Deep Playmaker)
        // ----------------------------------------------------------------------------------
        public static Formation Create4321ChristmasTree()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.CM,  -0.05f,  0.34f), // RCM (Mezzala)
                new(6,  PlayerRole.DM,  -0.16f,  0.00f), // CDM (Regista)
                new(7,  PlayerRole.CM,  -0.05f, -0.34f), // LCM (Mezzala)
                new(8,  PlayerRole.CAM,  0.32f,  0.22f), // RCAM (Dual 10 Right)
                new(9,  PlayerRole.CAM,  0.32f, -0.22f), // LCAM (Dual 10 Left)
                new(10, PlayerRole.ST,   0.70f,  0.00f)  // ST (Apex Striker)
            };
            return new Formation("4-3-2-1 Christmas Tree", positions);
        }

        // ----------------------------------------------------------------------------------
        // 16. 3-4-2-1 (Back Three, Double 10s & Wing Play)
        // ----------------------------------------------------------------------------------
        public static Formation Create3421()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.CB,  -0.58f,  0.36f), // RCB
                new(2,  PlayerRole.CB,  -0.62f,  0.00f), // CCB
                new(3,  PlayerRole.CB,  -0.58f, -0.36f), // LCB
                new(4,  PlayerRole.RM,   0.05f,  0.76f), // RM
                new(5,  PlayerRole.CM,  -0.05f,  0.20f), // RCM
                new(6,  PlayerRole.CM,  -0.05f, -0.20f), // LCM
                new(7,  PlayerRole.LM,   0.05f, -0.76f), // LM
                new(8,  PlayerRole.CAM,  0.35f,  0.25f), // RCAM
                new(9,  PlayerRole.CAM,  0.35f, -0.25f), // LCAM
                new(10, PlayerRole.ST,   0.68f,  0.00f)  // ST
            };
            return new Formation("3-4-2-1", positions);
        }

        // ----------------------------------------------------------------------------------
        // 17. 3-4-1-2 (Back Three, Central Trequartista & Dual Forwards)
        // ----------------------------------------------------------------------------------
        public static Formation Create3412()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.CB,  -0.58f,  0.36f), // RCB
                new(2,  PlayerRole.CB,  -0.62f,  0.00f), // CCB
                new(3,  PlayerRole.CB,  -0.58f, -0.36f), // LCB
                new(4,  PlayerRole.RM,   0.05f,  0.76f), // RM
                new(5,  PlayerRole.CM,  -0.05f,  0.20f), // RCM
                new(6,  PlayerRole.CM,  -0.05f, -0.20f), // LCM
                new(7,  PlayerRole.LM,   0.05f, -0.76f), // LM
                new(8,  PlayerRole.CAM,  0.30f,  0.00f), // CAM (Playmaker)
                new(9,  PlayerRole.ST,   0.66f,  0.20f), // RST
                new(10, PlayerRole.ST,   0.66f, -0.20f)  // LST
            };
            return new Formation("3-4-1-2", positions);
        }

        // ----------------------------------------------------------------------------------
        // 18. 5-4-1 (Low-Block Bunker Defense)
        // ----------------------------------------------------------------------------------
        public static Formation Create541()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.48f,  0.74f), // RWB
                new(2,  PlayerRole.CB,  -0.60f,  0.32f), // RCB
                new(3,  PlayerRole.CB,  -0.65f,  0.00f), // CCB
                new(4,  PlayerRole.CB,  -0.60f, -0.32f), // LCB
                new(5,  PlayerRole.LB,  -0.48f, -0.74f), // LWB
                new(6,  PlayerRole.RM,   0.05f,  0.72f), // RM
                new(7,  PlayerRole.CM,  -0.08f,  0.20f), // RCM
                new(8,  PlayerRole.CM,  -0.08f, -0.20f), // LCM
                new(9,  PlayerRole.LM,   0.05f, -0.72f), // LM
                new(10, PlayerRole.ST,   0.68f,  0.00f)  // Lone Counter ST
            };
            return new Formation("5-4-1", positions);
        }

        // ----------------------------------------------------------------------------------
        // 19. 4-2-2-2 (Brazilian Magic Box / Quadrado Mágico)
        // ----------------------------------------------------------------------------------
        public static Formation Create4222()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.45f,  0.70f), // RB
                new(2,  PlayerRole.CB,  -0.58f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.58f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.45f, -0.70f), // LB
                new(5,  PlayerRole.DM,  -0.18f,  0.22f), // RDM (Volante)
                new(6,  PlayerRole.DM,  -0.18f, -0.22f), // LDM (Volante)
                new(7,  PlayerRole.CAM,  0.26f,  0.42f), // RCAM (Meia Atacante)
                new(8,  PlayerRole.CAM,  0.26f, -0.42f), // LCAM (Meia Atacante)
                new(9,  PlayerRole.ST,   0.68f,  0.20f), // RST
                new(10, PlayerRole.ST,   0.68f, -0.20f)  // LST
            };
            return new Formation("4-2-2-2", positions);
        }

        // ----------------------------------------------------------------------------------
        // 20. 4-3-3 Fluid Attacking (Free-Flow Attacking Triangles & Advanced 10s)
        // ----------------------------------------------------------------------------------
        public static Formation Create433FluidAttacking()
        {
            var positions = new List<FormationPosition>
            {
                new(0,  PlayerRole.GK,  -0.92f,  0.00f), // GK
                new(1,  PlayerRole.RB,  -0.35f,  0.78f), // Attacking Lateral RB
                new(2,  PlayerRole.CB,  -0.56f,  0.26f), // RCB
                new(3,  PlayerRole.CB,  -0.56f, -0.26f), // LCB
                new(4,  PlayerRole.LB,  -0.35f, -0.78f), // Attacking Lateral LB
                new(5,  PlayerRole.DM,  -0.18f,  0.00f), // Deep Central Anchor
                new(6,  PlayerRole.CAM,  0.16f,  0.32f), // Right Free-Flow 10
                new(7,  PlayerRole.CAM,  0.16f, -0.32f), // Left Free-Flow 10
                new(8,  PlayerRole.RW,   0.64f,  0.72f), // Flair Right Winger
                new(9,  PlayerRole.ST,   0.70f,  0.00f), // Fluid Center Forward
                new(10, PlayerRole.LW,   0.64f, -0.72f)  // Flair Left Winger
            };
            return new Formation("4-3-3 Fluid Attacking", positions);
        }

        public static Formation Create433JogoBonito() => Create433FluidAttacking();

        // ----------------------------------------------------------------------------------
        // Complete Registry Catalog of All 20 Authentic Formations
        // ----------------------------------------------------------------------------------
        public static readonly IReadOnlyList<Func<Formation>> AllFactories = new Func<Formation>[]
        {
            Create433,
            Create433Holding,
            Create433FalseNine,
            Create442,
            Create442Diamond,
            Create41212Narrow,
            Create4231,
            Create4231Narrow,
            Create352,
            Create532Catenaccio,
            Create523,
            Create343,
            Create4141,
            Create451,
            Create4321ChristmasTree,
            Create3421,
            Create3412,
            Create541,
            Create4222,
            Create433FluidAttacking
        };

        /// <summary>
        /// Selects a random formation from the full catalog of authentic tactical formations.
        /// </summary>
        public static Formation GetRandomFormation(Random? rng = null)
        {
            rng ??= Random.Shared;
            int index = rng.Next(AllFactories.Count);
            return AllFactories[index]();
        }
    }
}
