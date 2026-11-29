using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// "Sarvan Valley" – the v1 battlefield (1000 m x 1000 m), point-symmetric (180° around the centre) so that
    /// both teams face exactly the same tactical problems. Blue deploys in the west, Red in the east.
    ///
    /// Design pillars (see GAME_DESIGN.md §5):
    ///  * Every strong position has a cost: towers/roofs = long sight lines but slow ladders, silhouettes and a
    ///    single exit; the town = cover everywhere but short sight lines and ambush angles; fields = fast
    ///    movement + concealment but no protection; hills = height advantage but exposed steep approaches.
    ///  * Several parallel lanes (north hill, industrial yards, farmland, town, forest, south hill) so fights
    ///    emerge in different places every match and flanking is always possible.
    ///  * Distances tuned for a ~10 minute average match with 500 soldiers (first contact ~90-150 s).
    /// </summary>
    public static class SarvanValleyMap
    {
        static Opening Door(Side s, float offset, float width = 1.4f, byte storey = 0)
            => new Opening { Side = s, Offset = offset, Width = width, Bottom = 0f, Top = 2.15f, Storey = storey };

        static Opening Win(Side s, float offset, float width = 1.2f, byte storey = 0)
            => new Opening { Side = s, Offset = offset, Width = width, Bottom = 0.95f, Top = 2.05f, Storey = storey };

        static BuildingDef B(string name, float x0, float z0, float x1, float z1, int storeys, SurfaceMaterial mat,
            bool roof = false, Side ladder = Side.North, float ladderOffset = 2f)
            => new BuildingDef
            {
                Name = name, Min = new float2(x0, z0), Max = new float2(x1, z1), Storeys = storeys, Material = mat,
                RoofAccessible = roof, LadderSide = ladder, LadderOffset = ladderOffset,
                StairsAt = new float2(x0 + 2.5f, z0 + 2.5f)
            };

        static void Pair(MapBlueprint m, BuildingDef b) => m.AddBuildingPair(b, b.Name + " (E)");

        public static MapBlueprint Create()
        {
            var m = new MapBlueprint { Name = "Sarvan Valley", Width = 1000, Depth = 1000, BaseHeight = 10f };

            // ------------------------------------------------------------------ terrain
            m.AddHillPair(new HillDef { Center = new float2(70, 500), Radius = new float2(95, 140), Height = 4f, Sharpness = 2f });
            m.AddHillPair(new HillDef { Center = new float2(500, 880), Radius = new float2(150, 85), Height = 30f, Sharpness = 1.7f });
            m.AddHillPair(new HillDef { Center = new float2(230, 625), Radius = new float2(80, 60), Height = 3f, Sharpness = 1f });
            m.AddHillPair(new HillDef { Center = new float2(265, 380), Radius = new float2(70, 70), Height = 2.5f, Sharpness = 1f });
            m.AddHillPair(new HillDef { Center = new float2(200, 175), Radius = new float2(90, 70), Height = 9f, Sharpness = 1.2f });
            m.AddHillPair(new HillDef { Center = new float2(315, 115), Radius = new float2(60, 60), Height = 6f, Sharpness = 1.3f });
            m.AddHillPair(new HillDef { Center = new float2(338, 500), Radius = new float2(22, 150), Height = 1.8f, Sharpness = 2f });
            m.AddHillPair(new HillDef { Center = new float2(120, 300), Radius = new float2(60, 50), Height = 5f, Sharpness = 1f });
            m.AddHillPair(new HillDef { Center = new float2(120, 700), Radius = new float2(60, 50), Height = 4f, Sharpness = 1f });

            m.Flatten.Add(new FlattenDef { Min = new float2(352, 352), Max = new float2(648, 648), Height = 10f, Blend = 24f });
            m.AddFlattenPair(new FlattenDef { Min = new float2(110, 752), Max = new float2(372, 952), Height = 12f, Blend = 26f });
            m.AddFlattenPair(new FlattenDef { Min = new float2(25, 432), Max = new float2(115, 568), Height = 14f, Blend = 16f });
            m.AddFlattenPair(new FlattenDef { Min = new float2(470, 862), Max = new float2(530, 898), Height = 39.5f, Blend = 14f });

            // canal through the old town (self-symmetric) and forest ponds
            m.Water.Add(new WaterDef { Min = new float2(492, 362), Max = new float2(508, 638), BankDrop = 1.4f });
            m.AddWaterPair(new WaterDef { Min = new float2(148, 228), Max = new float2(186, 256), BankDrop = 1.1f });

            // ------------------------------------------------------------------ roads
            m.AddRoadPair(new RoadDef { A = new float2(110, 500), B = new float2(230, 518), Width = 6 });
            m.AddRoadPair(new RoadDef { A = new float2(230, 518), B = new float2(360, 500), Width = 6 });
            m.AddRoadPair(new RoadDef { A = new float2(100, 560), B = new float2(150, 760), Width = 5 });
            m.AddRoadPair(new RoadDef { A = new float2(100, 440), B = new float2(170, 260), Width = 5 });
            m.AddRoadPair(new RoadDef { A = new float2(365, 850), B = new float2(470, 875), Width = 5 });
            m.AddRoadPair(new RoadDef { A = new float2(420, 640), B = new float2(455, 760), Width = 5 });
            m.AddRoadPair(new RoadDef { A = new float2(455, 760), B = new float2(482, 862), Width = 5 });
            // town streets (E-W main streets z=440/500/560, N-S streets x=420/580)
            m.AddRoadPair(new RoadDef { A = new float2(355, 440), B = new float2(645, 440), Width = 8 });
            m.Roads.Add(new RoadDef { A = new float2(355, 500), B = new float2(645, 500), Width = 8 });
            m.AddRoadPair(new RoadDef { A = new float2(420, 355), B = new float2(420, 645), Width = 7 });

            // ------------------------------------------------------------------ farmland (west)
            m.AddFieldPair(new VegetationPatch { Min = new float2(130, 560), Max = new float2(220, 690), Height = 1.1f, Density = 0.55f });
            m.AddFieldPair(new VegetationPatch { Min = new float2(240, 565), Max = new float2(330, 680), Height = 1.0f, Density = 0.5f });
            m.AddFieldPair(new VegetationPatch { Min = new float2(130, 310), Max = new float2(212, 440), Height = 1.1f, Density = 0.55f });
            m.AddFieldPair(new VegetationPatch { Min = new float2(248, 405), Max = new float2(332, 440), Height = 0.9f, Density = 0.45f });
            m.AddFieldPair(new VegetationPatch { Min = new float2(236, 452), Max = new float2(300, 492), Height = 2.2f, Density = 0.65f }); // tall corn
            m.AddFieldPair(new VegetationPatch { Min = new float2(236, 528), Max = new float2(300, 548), Height = 2.2f, Density = 0.65f });

            m.AddHedgePair(new HedgeDef { A = new float2(225, 300), B = new float2(225, 380), Height = 2.0f, Width = 2f, Density = 0.85f });
            m.AddHedgePair(new HedgeDef { A = new float2(225, 389), B = new float2(225, 445), Height = 2.0f, Width = 2f, Density = 0.85f });
            m.AddHedgePair(new HedgeDef { A = new float2(225, 556), B = new float2(225, 700), Height = 2.1f, Width = 2f, Density = 0.85f });
            m.AddHedgePair(new HedgeDef { A = new float2(120, 552), B = new float2(160, 552), Height = 1.8f, Width = 2f, Density = 0.8f });
            m.AddHedgePair(new HedgeDef { A = new float2(167, 552), B = new float2(274, 552), Height = 1.8f, Width = 2f, Density = 0.8f });
            m.AddHedgePair(new HedgeDef { A = new float2(281, 552), B = new float2(330, 552), Height = 1.8f, Width = 2f, Density = 0.8f });
            m.AddHedgePair(new HedgeDef { A = new float2(120, 448), B = new float2(220, 448), Height = 1.8f, Width = 2f, Density = 0.8f });
            m.AddHedgePair(new HedgeDef { A = new float2(342, 300), B = new float2(342, 360), Height = 2.2f, Width = 2f, Density = 0.9f });
            m.AddHedgePair(new HedgeDef { A = new float2(342, 369), B = new float2(342, 494), Height = 2.2f, Width = 2f, Density = 0.9f });
            m.AddHedgePair(new HedgeDef { A = new float2(342, 506), B = new float2(342, 600), Height = 2.2f, Width = 2f, Density = 0.9f });
            m.AddHedgePair(new HedgeDef { A = new float2(342, 610), B = new float2(342, 700), Height = 2.2f, Width = 2f, Density = 0.9f });

            var farmhouse = B("Farmhouse", 175, 600, 191, 612, 2, SurfaceMaterial.Brick);
            farmhouse.Openings.Add(Door(Side.South, 6)); farmhouse.Openings.Add(Door(Side.East, 4));
            farmhouse.Openings.Add(Win(Side.North, 3)); farmhouse.Openings.Add(Win(Side.North, 10));
            farmhouse.Openings.Add(Win(Side.East, 8, 1.2f, 1)); farmhouse.Openings.Add(Win(Side.South, 11, 1.2f, 1));
            farmhouse.Openings.Add(Win(Side.West, 5, 1.2f, 1)); farmhouse.Openings.Add(Win(Side.North, 6.5f, 1.2f, 1));
            farmhouse.StairsAt = new float2(177.5f, 609.5f);
            Pair(m, farmhouse);

            var barn = B("Barn", 255, 380, 277, 396, 1, SurfaceMaterial.Wood, roof: true, ladder: Side.East, ladderOffset: 4);
            barn.StoreyHeight = 4.5f;
            barn.Openings.Add(Door(Side.West, 6, 4f)); barn.Openings.Add(Door(Side.North, 9, 1.4f));
            barn.Openings.Add(Win(Side.South, 5)); barn.Openings.Add(Win(Side.South, 15)); barn.Openings.Add(Win(Side.East, 10));
            Pair(m, barn);

            var shed = B("Shed", 200, 522, 208, 530, 1, SurfaceMaterial.Wood);
            shed.Openings.Add(Door(Side.East, 3)); shed.Openings.Add(Win(Side.North, 3));
            Pair(m, shed);

            // farm yard stone walls
            m.AddWallPair(new WallDef { A = new float2(170, 594), B = new float2(198, 594), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Rock });
            m.AddWallPair(new WallDef { A = new float2(198, 594), B = new float2(198, 618), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Rock });
            m.AddWallPair(new WallDef { A = new float2(250, 374), B = new float2(282, 374), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Rock });
            m.AddWallPair(new WallDef { A = new float2(150, 470), B = new float2(150, 492), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Rock });
            m.AddWallPair(new WallDef { A = new float2(285, 500), B = new float2(300, 506), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Rock });

            // Blue forward line (trench / sandbags) on the berm at x≈335
            m.AddWallPair(new WallDef { A = new float2(333, 470), B = new float2(333, 490), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(336, 512), B = new float2(336, 532), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(331, 428), B = new float2(331, 446), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(331, 560), B = new float2(331, 578), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            var pillbox = B("Pillbox", 318, 494, 328, 506, 1, SurfaceMaterial.Concrete);
            pillbox.StoreyHeight = 2.4f;
            pillbox.Openings.Add(Door(Side.West, 4)); pillbox.Openings.Add(Win(Side.East, 2, 6f)); pillbox.Openings.Add(Win(Side.North, 3, 3f)); pillbox.Openings.Add(Win(Side.South, 3, 3f));
            Pair(m, pillbox);

            // ------------------------------------------------------------------ Blue base
            var hq = B("HQ", 40, 488, 62, 512, 2, SurfaceMaterial.Concrete);
            hq.Openings.Add(Door(Side.East, 10, 2f)); hq.Openings.Add(Door(Side.West, 11));
            hq.Openings.Add(Win(Side.East, 4, 1.2f, 1)); hq.Openings.Add(Win(Side.East, 17, 1.2f, 1)); hq.Openings.Add(Win(Side.North, 6, 1.2f, 1));
            hq.Openings.Add(Win(Side.South, 14, 1.2f, 1)); hq.Openings.Add(Win(Side.North, 15)); hq.Openings.Add(Win(Side.South, 5));
            hq.StairsAt = new float2(42.5f, 490.5f);
            Pair(m, hq);
            var barracks1 = B("Barracks North", 40, 534, 70, 550, 1, SurfaceMaterial.Brick);
            barracks1.Openings.Add(Door(Side.South, 14, 1.6f)); barracks1.Openings.Add(Win(Side.East, 7)); barracks1.Openings.Add(Win(Side.South, 4)); barracks1.Openings.Add(Win(Side.South, 24));
            Pair(m, barracks1);
            var barracks2 = B("Barracks South", 40, 450, 70, 466, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.West, ladderOffset: 6);
            barracks2.Openings.Add(Door(Side.North, 14, 1.6f)); barracks2.Openings.Add(Win(Side.East, 7)); barracks2.Openings.Add(Win(Side.North, 4)); barracks2.Openings.Add(Win(Side.North, 24));
            Pair(m, barracks2);
            m.AddWallPair(new WallDef { A = new float2(96, 468), B = new float2(96, 490), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(96, 510), B = new float2(96, 532), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(104, 494), B = new float2(104, 506), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            // deployment area: the base plus the edge of the farmland (forward assembly area)
            m.SpawnZones.Add(new SpawnZoneDef { Team = TeamId.Blue, Min = new float2(95, 420), Max = new float2(195, 580), FacingYaw = MathX.PI * 0.5f });
            m.SpawnZones.Add(new SpawnZoneDef { Team = TeamId.Red, Min = new float2(1000 - 195, 1000 - 580), Max = new float2(1000 - 95, 1000 - 420), FacingYaw = -MathX.PI * 0.5f });

            // ------------------------------------------------------------------ north-west industrial yard
            var wh1 = B("Warehouse NW1", 140, 800, 180, 824, 1, SurfaceMaterial.Metal, roof: true, ladder: Side.South, ladderOffset: 30);
            wh1.StoreyHeight = 6f;
            wh1.Openings.Add(Door(Side.East, 10, 4.5f)); wh1.Openings.Add(Door(Side.West, 12, 1.4f)); wh1.Openings.Add(Door(Side.North, 20, 1.4f));
            wh1.Openings.Add(new Opening { Side = Side.South, Offset = 6, Width = 3, Bottom = 3.5f, Top = 4.6f });
            wh1.Openings.Add(new Opening { Side = Side.North, Offset = 30, Width = 3, Bottom = 3.5f, Top = 4.6f });
            Pair(m, wh1);
            var wh2 = B("Warehouse NW2", 200, 860, 240, 884, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.East, ladderOffset: 6);
            wh2.StoreyHeight = 6f;
            wh2.Openings.Add(Door(Side.South, 18, 4.5f)); wh2.Openings.Add(Door(Side.North, 8, 1.4f)); wh2.Openings.Add(Door(Side.West, 12, 1.4f));
            wh2.Openings.Add(new Opening { Side = Side.East, Offset = 16, Width = 3, Bottom = 3.5f, Top = 4.6f });
            Pair(m, wh2);
            var office = B("Yard Office", 260, 790, 276, 806, 2, SurfaceMaterial.Concrete);
            office.Openings.Add(Door(Side.West, 7)); office.Openings.Add(Door(Side.North, 10));
            office.Openings.Add(Win(Side.East, 4)); office.Openings.Add(Win(Side.East, 10, 1.2f, 1)); office.Openings.Add(Win(Side.South, 6, 1.2f, 1));
            office.Openings.Add(Win(Side.North, 4, 1.2f, 1)); office.Openings.Add(Win(Side.South, 12));
            office.StairsAt = new float2(262.5f, 803.5f);
            Pair(m, office);
            // containers (climbable, walkable tops)
            float2[] containersMin = { new float2(195, 788), new float2(195, 795), new float2(215, 795), new float2(290, 838), new float2(290, 846), new float2(310, 896), new float2(250, 920), new float2(170, 900) };
            float2[] containersMax = { new float2(207, 791), new float2(207, 798), new float2(218, 807), new float2(302, 841), new float2(302, 849), new float2(313, 908), new float2(262, 923), new float2(182, 903) };
            for (int i = 0; i < containersMin.Length; i++)
                m.AddBoxPair(new BoxDef { Min = containersMin[i], Max = containersMax[i], Height = 2.6f, Material = SurfaceMaterial.Metal, WalkableTop = true, Climbable = true });
            m.AddBoxPair(new BoxDef { Min = new float2(320, 800), Max = new float2(330, 810), Height = 6f, Material = SurfaceMaterial.Metal });
            m.AddBoxPair(new BoxDef { Min = new float2(336, 800), Max = new float2(346, 810), Height = 6f, Material = SurfaceMaterial.Metal });
            m.AddWallPair(new WallDef { A = new float2(120, 760), B = new float2(150, 760), Height = 2.3f, Thickness = 1f, Material = SurfaceMaterial.Concrete, Climbable = true });
            m.AddWallPair(new WallDef { A = new float2(158, 760), B = new float2(290, 760), Height = 2.3f, Thickness = 1f, Material = SurfaceMaterial.Concrete, Climbable = true });
            m.AddWallPair(new WallDef { A = new float2(298, 760), B = new float2(370, 760), Height = 2.3f, Thickness = 1f, Material = SurfaceMaterial.Concrete, Climbable = true });
            m.AddWallPair(new WallDef { A = new float2(370, 760), B = new float2(370, 830), Height = 2.3f, Thickness = 1f, Material = SurfaceMaterial.Concrete, Climbable = true });
            m.AddWallPair(new WallDef { A = new float2(370, 840), B = new float2(370, 950), Height = 2.3f, Thickness = 1f, Material = SurfaceMaterial.Concrete, Climbable = true });

            // ------------------------------------------------------------------ south-west forest
            m.AddForestPair(new ForestDef { Center = new float2(235, 170), Radius = 120, TreesPerHectare = 150, UndergrowthDensity = 0.35f, Seed = 1337 });
            m.AddForestPair(new ForestDef { Center = new float2(370, 255), Radius = 55, TreesPerHectare = 120, UndergrowthDensity = 0.3f, Seed = 4242 });
            m.AddForestPair(new ForestDef { Center = new float2(110, 640), Radius = 40, TreesPerHectare = 110, UndergrowthDensity = 0.3f, Seed = 777 });
            var chapel = B("Ruined Chapel", 300, 188, 314, 206, 1, SurfaceMaterial.Brick);
            chapel.Ruined = true; chapel.StoreyHeight = 4.5f;
            chapel.Openings.Add(Door(Side.East, 6, 2f)); chapel.Openings.Add(Win(Side.North, 4, 1.4f)); chapel.Openings.Add(Win(Side.South, 9, 1.4f));
            Pair(m, chapel);
            m.AddRockPair(new RockDef { Center = new float2(210, 150), Radius = 3.0f, Height = 1.8f });
            m.AddRockPair(new RockDef { Center = new float2(275, 120), Radius = 4.0f, Height = 2.2f });
            m.AddRockPair(new RockDef { Center = new float2(330, 230), Radius = 2.5f, Height = 1.3f });
            m.AddRockPair(new RockDef { Center = new float2(180, 205), Radius = 3.0f, Height = 1.5f });
            m.AddRockPair(new RockDef { Center = new float2(255, 245), Radius = 2.5f, Height = 1.4f });

            // ------------------------------------------------------------------ north hill with radio tower
            m.AddBoxPair(new BoxDef { Min = new float2(497, 877), Max = new float2(503, 883), Height = 10f, Material = SurfaceMaterial.Metal, WalkableTop = true, SlabOnly = true });
            m.AddBoxPair(new BoxDef { Min = new float2(497, 877), Max = new float2(498, 878), Height = 10.4f, Material = SurfaceMaterial.Metal });
            m.AddBoxPair(new BoxDef { Min = new float2(502, 882), Max = new float2(503, 883), Height = 10.4f, Material = SurfaceMaterial.Metal });
            m.AddBoxPair(new BoxDef { Min = new float2(497, 882), Max = new float2(498, 883), Height = 10.4f, Material = SurfaceMaterial.Metal });
            m.AddBoxPair(new BoxDef { Min = new float2(502, 877), Max = new float2(503, 878), Height = 10.4f, Material = SurfaceMaterial.Metal });
            m.AddLadderPair(new LadderDef { Bottom = new float2(500.5f, 875.5f), Top = new float2(500.5f, 877.5f) });
            var bunker = B("Hill Bunker", 478, 838, 496, 850, 1, SurfaceMaterial.Concrete);
            bunker.Ruined = true; bunker.StoreyHeight = 2.6f;
            bunker.Openings.Add(Door(Side.North, 8, 1.6f)); bunker.Openings.Add(Win(Side.South, 2, 5f)); bunker.Openings.Add(Win(Side.South, 11, 5f));
            Pair(m, bunker);
            m.AddRockPair(new RockDef { Center = new float2(460, 832), Radius = 4f, Height = 2.0f });
            m.AddRockPair(new RockDef { Center = new float2(531, 826), Radius = 3f, Height = 1.6f });
            m.AddRockPair(new RockDef { Center = new float2(506, 846), Radius = 3f, Height = 1.8f });
            m.AddRockPair(new RockDef { Center = new float2(444, 862), Radius = 5f, Height = 2.5f });
            m.AddRockPair(new RockDef { Center = new float2(552, 858), Radius = 4f, Height = 2.1f });
            m.AddRockPair(new RockDef { Center = new float2(488, 812), Radius = 2.5f, Height = 1.4f });
            m.AddWallPair(new WallDef { A = new float2(482, 868), B = new float2(492, 868), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });
            m.AddWallPair(new WallDef { A = new float2(508, 868), B = new float2(518, 868), Height = 1.1f, Thickness = 1f, Material = SurfaceMaterial.Sandbag });

            // ------------------------------------------------------------------ old town (west half, mirrored to the east half)
            BuildTown(m);

            // ------------------------------------------------------------------ objectives, crates
            m.AddObjectivePair(new ObjectiveDef { Name = "Town Hall W", Position = new float2(441, 385), Radius = 24, Value = 1.0f }, "Town Hall E");
            m.AddObjectivePair(new ObjectiveDef { Name = "Market W", Position = new float2(457, 500), Radius = 30, Value = 1.2f }, "Market E");
            m.AddObjectivePair(new ObjectiveDef { Name = "Church W", Position = new float2(444, 582), Radius = 22, Value = 1.0f, PreferUpperLevel = 1 }, "Church E");
            m.AddObjectivePair(new ObjectiveDef { Name = "South Bridge", Position = new float2(500, 440), Radius = 15, Value = 0.9f }, "North Bridge");
            m.Objectives.Add(new ObjectiveDef { Name = "Footbridge", Position = new float2(500, 500), Radius = 12, Value = 0.7f });
            m.AddObjectivePair(new ObjectiveDef { Name = "North Hill", Position = new float2(500, 872), Radius = 40, Value = 1.3f, PreferUpperLevel = 1 }, "South Hill");
            m.AddObjectivePair(new ObjectiveDef { Name = "Industrial NW", Position = new float2(235, 845), Radius = 50, Value = 0.8f }, "Industrial SE");
            m.AddObjectivePair(new ObjectiveDef { Name = "Forest SW", Position = new float2(262, 190), Radius = 60, Value = 0.6f }, "Forest NE");
            m.AddObjectivePair(new ObjectiveDef { Name = "Farm W", Position = new float2(230, 500), Radius = 60, Value = 0.6f }, "Farm E");
            m.AddObjectivePair(new ObjectiveDef { Name = "Trench W", Position = new float2(334, 500), Radius = 40, Value = 0.5f }, "Trench E");
            m.AddObjectivePair(new ObjectiveDef { Name = "Base W", Position = new float2(78, 500), Radius = 45, Value = 0.9f }, "Base E");

            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(78, 480.5f), Supply = 2400 });
            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(78, 519.5f), Supply = 2400 });
            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(262.5f, 400.5f), Supply = 1200 });
            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(229.5f, 812.5f), Supply = 1200 });
            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(184.5f, 590.5f), Supply = 1200 });
            m.AddCratePair(new CrateDef { Team = TeamId.Blue, Position = new float2(375.5f, 441.5f), Supply = 900 });
            return m;
        }

        static void BuildTown(MapBlueprint m)
        {
            // canal bridges (raised deck = continuous street level) and the central footbridge.
            // Blend < 0 marks a hard override applied after water carving (see MapRasterizer).
            m.Flatten.Add(new FlattenDef { Min = new float2(490, 436), Max = new float2(510, 444), Height = 10f, Blend = -1f });
            m.Flatten.Add(new FlattenDef { Min = new float2(490, 556), Max = new float2(510, 564), Height = 10f, Blend = -1f });
            m.Flatten.Add(new FlattenDef { Min = new float2(490, 498.5f), Max = new float2(510, 501.5f), Height = 10f, Blend = -1f });
            // bridge parapets (low cover while crossing)
            m.AddWallPair(new WallDef { A = new float2(491, 435.5f), B = new float2(509, 435.5f), Height = 0.95f, Thickness = 0.6f, Material = SurfaceMaterial.Concrete });
            m.AddWallPair(new WallDef { A = new float2(491, 444.5f), B = new float2(509, 444.5f), Height = 0.95f, Thickness = 0.6f, Material = SurfaceMaterial.Concrete });

            // Block A (x 365..414, z 370..432)
            var a1 = B("Apartments A1", 366, 372, 388, 390, 2, SurfaceMaterial.Brick);
            a1.Openings.Add(Door(Side.North, 8)); a1.Openings.Add(Door(Side.East, 12));
            a1.Openings.Add(Win(Side.South, 4)); a1.Openings.Add(Win(Side.South, 15)); a1.Openings.Add(Win(Side.West, 8));
            a1.Openings.Add(Win(Side.North, 16, 1.2f, 1)); a1.Openings.Add(Win(Side.South, 9, 1.2f, 1)); a1.Openings.Add(Win(Side.West, 3, 1.2f, 1)); a1.Openings.Add(Win(Side.East, 5, 1.2f, 1));
            a1.StairsAt = new float2(368.5f, 387.5f);
            Pair(m, a1);
            var a2 = B("Shop A2", 392, 372, 413, 392, 1, SurfaceMaterial.Concrete, roof: true, ladder: Side.East, ladderOffset: 10);
            a2.Openings.Add(Door(Side.North, 6)); a2.Openings.Add(Win(Side.North, 13, 2.5f)); a2.Openings.Add(Win(Side.West, 8)); a2.Openings.Add(Win(Side.South, 10));
            Pair(m, a2);
            var a3 = B("Workshop A3", 366, 396, 386, 431, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.West, ladderOffset: 18);
            a3.Openings.Add(Door(Side.East, 8, 2.5f)); a3.Openings.Add(Door(Side.North, 10)); a3.Openings.Add(Win(Side.West, 6)); a3.Openings.Add(Win(Side.West, 28)); a3.Openings.Add(Win(Side.East, 24));
            Pair(m, a3);
            var a4 = B("Hotel A4", 391, 397, 413, 431, 2, SurfaceMaterial.Brick);
            a4.Openings.Add(Door(Side.West, 14)); a4.Openings.Add(Door(Side.East, 20)); a4.Openings.Add(Door(Side.North, 10));
            a4.Openings.Add(Win(Side.East, 6)); a4.Openings.Add(Win(Side.South, 8)); a4.Openings.Add(Win(Side.East, 4, 1.2f, 1)); a4.Openings.Add(Win(Side.East, 14, 1.2f, 1));
            a4.Openings.Add(Win(Side.East, 26, 1.2f, 1)); a4.Openings.Add(Win(Side.North, 4, 1.2f, 1)); a4.Openings.Add(Win(Side.North, 16, 1.2f, 1)); a4.Openings.Add(Win(Side.West, 24, 1.2f, 1));
            a4.StairsAt = new float2(393.5f, 399.5f);
            Pair(m, a4);

            // Block B (x 426..488, z 370..432)
            var b1 = B("Town Hall", 427, 372, 455, 398, 2, SurfaceMaterial.Concrete);
            b1.Openings.Add(Door(Side.North, 12, 2.4f)); b1.Openings.Add(Door(Side.West, 10)); b1.Openings.Add(Door(Side.South, 20));
            b1.Openings.Add(Win(Side.North, 4)); b1.Openings.Add(Win(Side.North, 21)); b1.Openings.Add(Win(Side.East, 12));
            b1.Openings.Add(Win(Side.North, 3, 1.2f, 1)); b1.Openings.Add(Win(Side.North, 9, 1.2f, 1)); b1.Openings.Add(Win(Side.North, 18, 1.2f, 1)); b1.Openings.Add(Win(Side.North, 24, 1.2f, 1));
            b1.Openings.Add(Win(Side.East, 5, 1.2f, 1)); b1.Openings.Add(Win(Side.East, 19, 1.2f, 1)); b1.Openings.Add(Win(Side.West, 18, 1.2f, 1));
            b1.StairsAt = new float2(429.5f, 374.5f);
            Pair(m, b1);
            var b2 = B("Canal Store B2", 459, 372, 487, 392, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.South, ladderOffset: 14);
            b2.Openings.Add(Door(Side.North, 10, 3f)); b2.Openings.Add(Door(Side.East, 8)); b2.Openings.Add(Win(Side.East, 15)); b2.Openings.Add(Win(Side.West, 6));
            Pair(m, b2);
            var b3 = B("Shops B3", 427, 403, 447, 431, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.West, ladderOffset: 4);
            b3.Openings.Add(Door(Side.North, 8)); b3.Openings.Add(Door(Side.East, 14)); b3.Openings.Add(Win(Side.North, 14, 2f)); b3.Openings.Add(Win(Side.South, 9)); b3.Openings.Add(Win(Side.West, 18));
            Pair(m, b3);
            var b4 = B("Apartments B4", 452, 403, 487, 431, 2, SurfaceMaterial.Concrete);
            b4.Openings.Add(Door(Side.North, 16)); b4.Openings.Add(Door(Side.West, 12)); b4.Openings.Add(Door(Side.East, 18));
            b4.Openings.Add(Win(Side.North, 6)); b4.Openings.Add(Win(Side.North, 26)); b4.Openings.Add(Win(Side.East, 6));
            b4.Openings.Add(Win(Side.North, 4, 1.2f, 1)); b4.Openings.Add(Win(Side.North, 12, 1.2f, 1)); b4.Openings.Add(Win(Side.North, 22, 1.2f, 1)); b4.Openings.Add(Win(Side.North, 30, 1.2f, 1));
            b4.Openings.Add(Win(Side.East, 10, 1.2f, 1)); b4.Openings.Add(Win(Side.East, 22, 1.2f, 1)); b4.Openings.Add(Win(Side.South, 15, 1.2f, 1));
            b4.StairsAt = new float2(484.5f, 405.5f);
            Pair(m, b4);

            // Block C (x 365..414, z 448..492)
            var c1 = B("House C1", 366, 449, 390, 470, 2, SurfaceMaterial.Brick);
            c1.Openings.Add(Door(Side.East, 9)); c1.Openings.Add(Door(Side.North, 6)); c1.Openings.Add(Win(Side.South, 12)); c1.Openings.Add(Win(Side.West, 10));
            c1.Openings.Add(Win(Side.East, 15, 1.2f, 1)); c1.Openings.Add(Win(Side.South, 6, 1.2f, 1)); c1.Openings.Add(Win(Side.West, 4, 1.2f, 1)); c1.Openings.Add(Win(Side.North, 17, 1.2f, 1));
            c1.StairsAt = new float2(368.5f, 451.5f);
            Pair(m, c1);
            var c2 = B("Shop C2", 394, 449, 413, 470, 1, SurfaceMaterial.Concrete, roof: true, ladder: Side.North, ladderOffset: 3);
            c2.Openings.Add(Door(Side.East, 8)); c2.Openings.Add(Door(Side.South, 12)); c2.Openings.Add(Win(Side.East, 15, 2f)); c2.Openings.Add(Win(Side.West, 10));
            Pair(m, c2);
            var c3 = B("Bakery Row C3", 366, 474, 413, 491, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.West, ladderOffset: 8);
            c3.Openings.Add(Door(Side.North, 10)); c3.Openings.Add(Door(Side.North, 34)); c3.Openings.Add(Door(Side.South, 22)); c3.Openings.Add(Door(Side.East, 8));
            c3.Openings.Add(Win(Side.North, 4)); c3.Openings.Add(Win(Side.North, 20)); c3.Openings.Add(Win(Side.North, 42)); c3.Openings.Add(Win(Side.South, 6)); c3.Openings.Add(Win(Side.South, 38));
            Pair(m, c3);

            // Market square (x 426..488, z 448..552): stalls, fountain, low walls
            float2[] stallsMin = { new float2(431, 452), new float2(441, 452), new float2(431, 466), new float2(452, 470), new float2(468, 458), new float2(431, 530), new float2(446, 538), new float2(466, 532), new float2(476, 516), new float2(436, 512) };
            for (int i = 0; i < stallsMin.Length; i++)
                m.AddBoxPair(new BoxDef { Min = stallsMin[i], Max = stallsMin[i] + new float2(4, 2), Height = 1.15f, Material = SurfaceMaterial.Wood, Climbable = true });
            m.AddBoxPair(new BoxDef { Min = new float2(455, 516), Max = new float2(460, 521), Height = 1.0f, Material = SurfaceMaterial.Concrete }); // fountain
            m.AddWallPair(new WallDef { A = new float2(428, 480), B = new float2(428, 492), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Brick });
            m.AddWallPair(new WallDef { A = new float2(486, 508), B = new float2(486, 524), Height = 1.0f, Thickness = 0.8f, Material = SurfaceMaterial.Brick });
            m.AddWallPair(new WallDef { A = new float2(489.5f, 452), B = new float2(489.5f, 472), Height = 0.9f, Thickness = 0.8f, Material = SurfaceMaterial.Concrete });

            // Block D (x 365..414, z 508..552)
            var d1 = B("House D1", 366, 509, 388, 530, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.South, ladderOffset: 18);
            d1.Openings.Add(Door(Side.East, 10)); d1.Openings.Add(Door(Side.North, 4)); d1.Openings.Add(Win(Side.West, 8)); d1.Openings.Add(Win(Side.South, 6)); d1.Openings.Add(Win(Side.East, 16));
            Pair(m, d1);
            var d2 = B("School D2", 392, 509, 413, 551, 2, SurfaceMaterial.Concrete);
            d2.Openings.Add(Door(Side.West, 20, 2f)); d2.Openings.Add(Door(Side.North, 10)); d2.Openings.Add(Door(Side.South, 8)); d2.Openings.Add(Door(Side.East, 28));
            d2.Openings.Add(Win(Side.East, 6)); d2.Openings.Add(Win(Side.East, 14)); d2.Openings.Add(Win(Side.East, 36));
            d2.Openings.Add(Win(Side.East, 4, 1.2f, 1)); d2.Openings.Add(Win(Side.East, 12, 1.2f, 1)); d2.Openings.Add(Win(Side.East, 22, 1.2f, 1)); d2.Openings.Add(Win(Side.East, 32, 1.2f, 1));
            d2.Openings.Add(Win(Side.West, 8, 1.2f, 1)); d2.Openings.Add(Win(Side.West, 30, 1.2f, 1)); d2.Openings.Add(Win(Side.North, 6, 1.2f, 1)); d2.Openings.Add(Win(Side.South, 14, 1.2f, 1));
            d2.StairsAt = new float2(394.5f, 511.5f);
            Pair(m, d2);
            var d3 = B("House D3", 366, 534, 388, 551, 1, SurfaceMaterial.Brick);
            d3.Openings.Add(Door(Side.East, 8)); d3.Openings.Add(Door(Side.North, 14)); d3.Openings.Add(Win(Side.West, 6)); d3.Openings.Add(Win(Side.South, 10));
            Pair(m, d3);

            // Block E (x 365..414, z 568..630)
            var e1 = B("Clinic E1", 366, 569, 390, 595, 2, SurfaceMaterial.Concrete);
            e1.Openings.Add(Door(Side.South, 12, 2f)); e1.Openings.Add(Door(Side.East, 18)); e1.Openings.Add(Win(Side.West, 8)); e1.Openings.Add(Win(Side.North, 12));
            e1.Openings.Add(Win(Side.East, 6, 1.2f, 1)); e1.Openings.Add(Win(Side.South, 4, 1.2f, 1)); e1.Openings.Add(Win(Side.South, 18, 1.2f, 1)); e1.Openings.Add(Win(Side.West, 18, 1.2f, 1));
            e1.StairsAt = new float2(387.5f, 592.5f);
            Pair(m, e1);
            var e2 = B("Shop E2", 394, 569, 413, 590, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.East, ladderOffset: 14);
            e2.Openings.Add(Door(Side.South, 8)); e2.Openings.Add(Door(Side.West, 15)); e2.Openings.Add(Win(Side.East, 6)); e2.Openings.Add(Win(Side.North, 10));
            Pair(m, e2);
            var e3 = B("Garage E3", 366, 600, 413, 629, 1, SurfaceMaterial.Concrete, roof: true, ladder: Side.North, ladderOffset: 40);
            e3.StoreyHeight = 4.2f;
            e3.Openings.Add(Door(Side.South, 8, 4f)); e3.Openings.Add(Door(Side.South, 30, 4f)); e3.Openings.Add(Door(Side.East, 12));
            e3.Openings.Add(Win(Side.West, 14)); e3.Openings.Add(Win(Side.North, 10)); e3.Openings.Add(Win(Side.North, 25));
            Pair(m, e3);

            // Block F (x 426..488, z 568..630)
            var f1 = B("Church", 427, 569, 460, 592, 2, SurfaceMaterial.Rock);
            f1.Openings.Add(Door(Side.South, 15, 2.6f)); f1.Openings.Add(Door(Side.East, 10));
            f1.Openings.Add(Win(Side.North, 8, 1.4f)); f1.Openings.Add(Win(Side.North, 24, 1.4f)); f1.Openings.Add(Win(Side.West, 12, 1.4f));
            f1.Openings.Add(Win(Side.South, 5, 1.4f, 1)); f1.Openings.Add(Win(Side.South, 27, 1.4f, 1)); f1.Openings.Add(Win(Side.East, 16, 1.4f, 1)); f1.Openings.Add(Win(Side.North, 16, 1.4f, 1));
            f1.StairsAt = new float2(457.5f, 571.5f);
            Pair(m, f1);
            // bell tower: 12 m sniper nest with a single interior ladder and a waist-high parapet
            var tower = B("Bell Tower", 427, 593, 433, 599, 1, SurfaceMaterial.Rock, roof: true, ladder: Side.East, ladderOffset: 2);
            tower.StoreyHeight = 12f;
            tower.Openings.Add(Door(Side.East, 1.5f, 1.4f));
            Pair(m, tower);
            var f2 = B("Shop F2", 464, 569, 487, 600, 1, SurfaceMaterial.Brick, roof: true, ladder: Side.South, ladderOffset: 18);
            f2.Openings.Add(Door(Side.West, 12)); f2.Openings.Add(Door(Side.North, 10)); f2.Openings.Add(Win(Side.East, 8)); f2.Openings.Add(Win(Side.East, 22)); f2.Openings.Add(Win(Side.South, 6));
            Pair(m, f2);
            var f3 = B("Market Hall F3", 437, 603, 460, 629, 1, SurfaceMaterial.Concrete);
            f3.StoreyHeight = 4.5f;
            f3.Openings.Add(Door(Side.South, 10, 3f)); f3.Openings.Add(Door(Side.North, 8, 2f)); f3.Openings.Add(Door(Side.East, 12));
            f3.Openings.Add(Win(Side.West, 6, 2f)); f3.Openings.Add(Win(Side.West, 18, 2f)); f3.Openings.Add(Win(Side.East, 20, 2f));
            Pair(m, f3);
            var f4 = B("Apartments F4", 464, 604, 487, 629, 2, SurfaceMaterial.Brick);
            f4.Openings.Add(Door(Side.West, 10)); f4.Openings.Add(Door(Side.South, 16)); f4.Openings.Add(Win(Side.East, 6)); f4.Openings.Add(Win(Side.North, 12));
            f4.Openings.Add(Win(Side.East, 12, 1.2f, 1)); f4.Openings.Add(Win(Side.East, 20, 1.2f, 1)); f4.Openings.Add(Win(Side.South, 6, 1.2f, 1)); f4.Openings.Add(Win(Side.West, 18, 1.2f, 1));
            f4.StairsAt = new float2(466.5f, 626.5f);
            Pair(m, f4);

            // ruined walls at the town's western edge (first cover when arriving from the fields)
            m.AddWallPair(new WallDef { A = new float2(356, 455), B = new float2(356, 470), Height = 1.3f, Thickness = 0.8f, Material = SurfaceMaterial.Brick });
            m.AddWallPair(new WallDef { A = new float2(354, 525), B = new float2(354, 545), Height = 1.7f, Thickness = 0.8f, Material = SurfaceMaterial.Brick, Climbable = true });
            m.AddWallPair(new WallDef { A = new float2(358, 590), B = new float2(358, 606), Height = 1.1f, Thickness = 0.8f, Material = SurfaceMaterial.Brick });
            m.AddWallPair(new WallDef { A = new float2(356, 395), B = new float2(356, 412), Height = 1.2f, Thickness = 0.8f, Material = SurfaceMaterial.Brick });
        }
    }
}
