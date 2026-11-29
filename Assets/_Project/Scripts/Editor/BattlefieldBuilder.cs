using System.Collections.Generic;
using Attrition.Presentation;
using Attrition.Simulation;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Generates the playable greybox battlefield scene from the SAME blueprint the simulation rasterises:
    /// terrain from the tactical map heights, structure meshes (walls, floors, roofs, windows, doors) built from the
    /// map's solid spans per 125 m sector with mesh colliders, trees, hedges, water, ladders, crates, objectives,
    /// and the full battle rig (bootstrap, managers, player, UI). Placeholder art only — replace with production
    /// assets following ART_PIPELINE notes in ARCHITECTURE.md.
    /// </summary>
    public static class BattlefieldBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Battlefield.unity";
        const string Gen = "Assets/_Project/Generated";
        const float SectorSize = 125f;
        static readonly string[] WeaponNames = { "AR-5 Warden", "BR-7 Hammer", "SMG-9 Viper", "CB-4 Kestrel", "DMR-8 Longbow", "SR-3 Sentinel", "LMG-6 Bulwark", "SG-12 Breacher" };

        [MenuItem("Attrition/Build Battlefield Scene (greybox)", priority = 10)]
        public static void Build()
        {
            ProjectConfigurator.Configure();
            System.IO.Directory.CreateDirectory(Gen);
            System.IO.Directory.CreateDirectory("Assets/_Project/Scenes");
            var bp = SarvanValleyMap.Create();
            var raster = MapRasterizer.Rasterize(bp, Allocator.Persistent);
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var mats = CreateMaterials();
                var world = new GameObject("World").transform;
                BuildLighting();
                BuildTerrain(raster, bp, mats, world);
                var treeCells = new HashSet<int>();
                foreach (var t in raster.Trees) treeCells.Add(raster.Map.IndexOf(t));
                BuildStructures(raster.Map, treeCells, mats, world);
                BuildVegetation(raster.Map, treeCells, mats, world);
                BuildWater(bp, raster.Map, mats, world);
                BuildMarkers(bp, raster, mats, world);
                BuildRig(bp, raster, mats);
                EditorSceneManager.SaveScene(scene, ScenePath);
                var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
                if (!scenes.Exists(s => s.path == ScenePath)) scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log("Attrition: battlefield scene generated at " + ScenePath);
            }
            finally { raster.Dispose(); }
        }

        // ------------------------------------------------------------------ materials
        static Dictionary<SurfaceMaterial, Material> CreateMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material Make(string name, Color c, float smooth = 0.15f)
            {
                string path = $"{Gen}/M_{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.SetColor("_BaseColor", c); m.color = c;
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                return m;
            }
            return new Dictionary<SurfaceMaterial, Material>
            {
                { SurfaceMaterial.Concrete, Make("Concrete", new Color(0.55f, 0.55f, 0.52f)) },
                { SurfaceMaterial.Brick, Make("Brick", new Color(0.52f, 0.33f, 0.26f)) },
                { SurfaceMaterial.Wood, Make("Wood", new Color(0.42f, 0.31f, 0.2f)) },
                { SurfaceMaterial.Metal, Make("Metal", new Color(0.36f, 0.4f, 0.42f), 0.4f) },
                { SurfaceMaterial.Sandbag, Make("Sandbag", new Color(0.6f, 0.55f, 0.4f)) },
                { SurfaceMaterial.Rock, Make("Rock", new Color(0.48f, 0.46f, 0.42f)) },
                { SurfaceMaterial.Earth, Make("Earth", new Color(0.4f, 0.36f, 0.26f)) },
                { SurfaceMaterial.Foliage, Make("Foliage", new Color(0.22f, 0.33f, 0.16f)) },
                { SurfaceMaterial.Water, Make("Water", new Color(0.18f, 0.26f, 0.28f), 0.85f) },
                { SurfaceMaterial.None, Make("Marker", new Color(0.8f, 0.7f, 0.2f)) },
                { SurfaceMaterial.Flesh, Make("Soldier", new Color(0.45f, 0.47f, 0.38f)) },
            };
        }

        static void BuildLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.23f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 250f; RenderSettings.fogEndDistance = 1300f;
            RenderSettings.fogColor = new Color(0.66f, 0.7f, 0.74f);
        }

        // ------------------------------------------------------------------ terrain
        static Texture2D SolidTexture(string name, Color c)
        {
            string path = $"{Gen}/T_{name}.asset";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t != null) return t;
            t = new Texture2D(4, 4, TextureFormat.RGBA32, true);
            var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = c;
            t.SetPixels(px); t.Apply();
            AssetDatabase.CreateAsset(t, path);
            return t;
        }

        static void BuildTerrain(RasterizedMap raster, MapBlueprint bp, Dictionary<SurfaceMaterial, Material> mats, Transform parent)
        {
            var map = raster.Map;
            const int res = 1025;
            float maxH = 64f;
            var data = new TerrainData { heightmapResolution = res };
            data.size = new Vector3(bp.Width, maxH, bp.Depth);
            var heights = new float[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = x / (float)(res - 1) * bp.Width, wz = z / (float)(res - 1) * bp.Depth;
                    int cx = Mathf.Clamp((int)wx, 0, map.Width - 1), cz = Mathf.Clamp((int)wz, 0, map.Depth - 1);
                    heights[z, x] = Mathf.Clamp01(map.Ground(map.Index(cx, cz)) / maxH);
                }
            data.SetHeights(0, 0, heights);
            var layers = new[]
            {
                Layer("Grass", new Color(0.3f, 0.38f, 0.2f)), Layer("Dirt", new Color(0.42f, 0.36f, 0.25f)),
                Layer("Paving", new Color(0.5f, 0.5f, 0.48f)), Layer("Wheat", new Color(0.62f, 0.55f, 0.3f)), Layer("Mud", new Color(0.25f, 0.22f, 0.17f)),
            };
            data.terrainLayers = layers;
            const int aRes = 512;
            data.alphamapResolution = aRes;
            var alpha = new float[aRes, aRes, layers.Length];
            for (int z = 0; z < aRes; z++)
                for (int x = 0; x < aRes; x++)
                {
                    int cx = Mathf.Clamp((int)(x / (float)aRes * bp.Width), 0, map.Width - 1), cz = Mathf.Clamp((int)(z / (float)aRes * bp.Depth), 0, map.Depth - 1);
                    var c = map.Cells[map.Index(cx, cz)];
                    int l = 0;
                    if ((c.Flags & CellFlags.Water) != 0) l = 4;
                    else if (c.GroundMaterial == SurfaceMaterial.Concrete) l = 2;
                    else if ((c.Flags & CellFlags.Road) != 0) l = 1;
                    else if (c.VegDensity > 100 && c.VegTop >= 8 && c.VegTop <= 24) l = 3;
                    alpha[z, x, l] = 1f;
                }
            data.SetAlphamaps(0, 0, alpha);
            // trees as terrain tree instances (placeholder prefab with a trunk collider)
            var treePrefab = TreePrefab(mats);
            data.treePrototypes = new[] { new TreePrototype { prefab = treePrefab } };
            var instances = new List<TreeInstance>(raster.Trees.Count);
            foreach (var t in raster.Trees)
                instances.Add(new TreeInstance { position = new Vector3(t.x / bp.Width, t.y / maxH, t.z / bp.Depth), prototypeIndex = 0, widthScale = 1f, heightScale = Random.Range(0.85f, 1.2f), color = Color.white, lightmapColor = Color.white });
            data.SetTreeInstances(instances.ToArray(), true);
            AssetDatabase.CreateAsset(data, $"{Gen}/TerrainData.asset");
            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.SetParent(parent, false);
            var terrain = go.GetComponent<Terrain>();
            terrain.basemapDistance = 300f;
            terrain.treeBillboardDistance = 150f;
            terrain.heightmapPixelError = 6f;
            go.isStatic = true;
        }

        static TerrainLayer Layer(string name, Color c)
        {
            string path = $"{Gen}/TL_{name}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, path); }
            l.diffuseTexture = SolidTexture(name, c);
            l.tileSize = new Vector2(4f, 4f);
            EditorUtility.SetDirty(l);
            return l;
        }

        static GameObject TreePrefab(Dictionary<SurfaceMaterial, Material> mats)
        {
            string path = $"{Gen}/P_Tree.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var root = new GameObject("Tree");
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.transform.SetParent(root.transform, false);
            trunk.transform.localPosition = new Vector3(0, 4f, 0); trunk.transform.localScale = new Vector3(0.45f, 4f, 0.45f);
            trunk.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Wood];
            var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(crown.GetComponent<Collider>());
            crown.transform.SetParent(root.transform, false);
            crown.transform.localPosition = new Vector3(0, 8.5f, 0); crown.transform.localScale = new Vector3(5f, 4.5f, 5f);
            crown.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Foliage];
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ structures from spans
        sealed class MeshBuffer
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int> I = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int s = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(n); N.Add(n); N.Add(n); N.Add(n);
                I.Add(s); I.Add(s + 1); I.Add(s + 2); I.Add(s); I.Add(s + 2); I.Add(s + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetTriangles(I, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static bool Covers(in MapCell n, float lo, float hi)
        {
            const float s = TacticalMap.HeightScale;
            if (n.HasSpan0 && n.S0Lo * s <= lo + 0.01f && n.S0Hi * s >= hi - 0.01f) return true;
            if (n.HasSpan1 && n.S1Lo * s <= lo + 0.01f && n.S1Hi * s >= hi - 0.01f) return true;
            return false;
        }

        static void BuildStructures(TacticalMap map, HashSet<int> treeCells, Dictionary<SurfaceMaterial, Material> mats, Transform parent)
        {
            var root = new GameObject("Structures").transform;
            root.SetParent(parent, false);
            int sectorsX = Mathf.CeilToInt(map.Width / SectorSize), sectorsZ = Mathf.CeilToInt(map.Depth / SectorSize);
            for (int sz = 0; sz < sectorsZ; sz++)
                for (int sx = 0; sx < sectorsX; sx++)
                {
                    var buffers = new Dictionary<SurfaceMaterial, MeshBuffer>();
                    int x0 = (int)(sx * SectorSize), z0 = (int)(sz * SectorSize);
                    int x1 = Mathf.Min(map.Width, (int)((sx + 1) * SectorSize)), z1 = Mathf.Min(map.Depth, (int)((sz + 1) * SectorSize));
                    for (int z = z0; z < z1; z++)
                        for (int x = x0; x < x1; x++)
                        {
                            int i = map.Index(x, z);
                            if (treeCells.Contains(i)) continue;
                            var c = map.Cells[i];
                            if (!c.HasSpan0) continue;
                            var mat = c.Material == SurfaceMaterial.None ? SurfaceMaterial.Concrete : c.Material;
                            if (!buffers.TryGetValue(mat, out var buf)) buffers[mat] = buf = new MeshBuffer();
                            EmitSpan(map, x, z, c.S0Lo * TacticalMap.HeightScale, c.S0Hi * TacticalMap.HeightScale, buf);
                            if (c.HasSpan1) EmitSpan(map, x, z, c.S1Lo * TacticalMap.HeightScale, c.S1Hi * TacticalMap.HeightScale, buf);
                        }
                    if (buffers.Count == 0) continue;
                    var sector = new GameObject($"Sector_{sx}_{sz}");
                    sector.transform.SetParent(root, false);
                    sector.isStatic = true;
                    foreach (var kv in buffers)
                    {
                        var mesh = kv.Value.ToMesh($"Structure_{sx}_{sz}_{kv.Key}");
                        AssetDatabase.CreateAsset(mesh, $"{Gen}/Mesh_Structure_{sx}_{sz}_{kv.Key}.asset");
                        var go = new GameObject(kv.Key.ToString());
                        go.transform.SetParent(sector.transform, false);
                        go.isStatic = true;
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = mats[kv.Key];
                        go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    }
                }
        }

        static void EmitSpan(TacticalMap map, int x, int z, float lo, float hi, MeshBuffer b)
        {
            Vector3 p000 = new Vector3(x, lo, z), p100 = new Vector3(x + 1, lo, z), p010 = new Vector3(x, hi, z), p110 = new Vector3(x + 1, hi, z);
            Vector3 p001 = new Vector3(x, lo, z + 1), p101 = new Vector3(x + 1, lo, z + 1), p011 = new Vector3(x, hi, z + 1), p111 = new Vector3(x + 1, hi, z + 1);
            b.Quad(p010, p011, p111, p110, Vector3.up);
            b.Quad(p000, p100, p101, p001, Vector3.down);
            if (!(map.InBounds(x, z - 1) && Covers(map.Cells[map.Index(x, z - 1)], lo, hi))) b.Quad(p000, p010, p110, p100, Vector3.back);
            if (!(map.InBounds(x, z + 1) && Covers(map.Cells[map.Index(x, z + 1)], lo, hi))) b.Quad(p101, p111, p011, p001, Vector3.forward);
            if (!(map.InBounds(x - 1, z) && Covers(map.Cells[map.Index(x - 1, z)], lo, hi))) b.Quad(p001, p011, p010, p000, Vector3.left);
            if (!(map.InBounds(x + 1, z) && Covers(map.Cells[map.Index(x + 1, z)], lo, hi))) b.Quad(p100, p110, p111, p101, Vector3.right);
        }

        static void BuildVegetation(TacticalMap map, HashSet<int> treeCells, Dictionary<SurfaceMaterial, Material> mats, Transform parent)
        {
            // hedges and tall crops (concealment, no collision — the simulation lets soldiers push through)
            var root = new GameObject("Vegetation").transform;
            root.SetParent(parent, false);
            var buf = new MeshBuffer();
            for (int z = 0; z < map.Depth; z++)
                for (int x = 0; x < map.Width; x++)
                {
                    var c = map.Cells[map.Index(x, z)];
                    if (c.VegDensity < 150 || c.VegTop < 15 || c.HasSpan0) continue;
                    float g = c.Ground * TacticalMap.HeightScale;
                    float top = g + c.VegTop * 0.1f;
                    buf.Quad(new Vector3(x, top, z), new Vector3(x, top, z + 1), new Vector3(x + 1, top, z + 1), new Vector3(x + 1, top, z), Vector3.up);
                    buf.Quad(new Vector3(x, g, z + 0.5f), new Vector3(x, top, z + 0.5f), new Vector3(x + 1, top, z + 0.5f), new Vector3(x + 1, g, z + 0.5f), Vector3.back);
                    buf.Quad(new Vector3(x + 0.5f, g, z), new Vector3(x + 0.5f, top, z), new Vector3(x + 0.5f, top, z + 1), new Vector3(x + 0.5f, g, z + 1), Vector3.left);
                }
            if (buf.V.Count == 0) return;
            var mesh = buf.ToMesh("Vegetation");
            AssetDatabase.CreateAsset(mesh, $"{Gen}/Mesh_Vegetation.asset");
            var go = new GameObject("Hedges");
            go.transform.SetParent(root, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats[SurfaceMaterial.Foliage];
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildWater(MapBlueprint bp, TacticalMap map, Dictionary<SurfaceMaterial, Material> mats, Transform parent)
        {
            foreach (var w in bp.Water)
            {
                if (w.Max.x <= w.Min.x) continue;
                var cell = map.CellOf(new Unity.Mathematics.float2((w.Min.x + w.Max.x) * 0.5f, (w.Min.y + w.Max.y) * 0.5f));
                float surface = map.Ground(map.Index(cell.x, cell.y)) + TacticalMap.WaterWadeDepth;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "Water";
                q.transform.SetParent(parent, false);
                q.transform.position = new Vector3((w.Min.x + w.Max.x) * 0.5f, surface, (w.Min.y + w.Max.y) * 0.5f);
                q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                q.transform.localScale = new Vector3(w.Max.x - w.Min.x, w.Max.y - w.Min.y, 1f);
                q.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Water];
            }
        }

        static void BuildMarkers(MapBlueprint bp, RasterizedMap raster, Dictionary<SurfaceMaterial, Material> mats, Transform parent)
        {
            var map = raster.Map;
            var root = new GameObject("Markers").transform;
            root.SetParent(parent, false);
            foreach (var c in bp.Crates)
            {
                var p = BattleFactory.WalkablePoint(map, c.Position);
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = $"Crate_{c.Team}";
                box.transform.SetParent(root, false);
                box.transform.position = new Vector3(p.x, p.y + 0.45f, p.z);
                box.transform.localScale = new Vector3(1.2f, 0.9f, 0.8f);
                box.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Wood];
            }
            foreach (var l in raster.Ladders)
            {
                var a = map.CellCenter(l.Bottom.x, l.Bottom.y, 0); var b = map.CellCenter(l.Top.x, l.Top.y, 1);
                var rung = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(rung.GetComponent<Collider>());
                rung.name = "Ladder";
                rung.transform.SetParent(root, false);
                rung.transform.position = new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);
                rung.transform.localScale = new Vector3(0.5f, Mathf.Max(0.5f, b.y - a.y), 0.08f);
                rung.transform.rotation = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.z - a.z).normalized + new Vector3(0.0001f, 0, 0));
                rung.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Metal];
            }
            foreach (var o in bp.Objectives)
            {
                var go = new GameObject("Objective_" + o.Name);
                go.transform.SetParent(root, false);
                var p = BattleFactory.WalkablePoint(map, o.Position);
                go.transform.position = new Vector3(p.x, p.y, p.z);
            }
        }

        // ------------------------------------------------------------------ battle rig + placeholder content
        static void BuildRig(MapBlueprint bp, RasterizedMap raster, Dictionary<SurfaceMaterial, Material> mats)
        {
            var config = LoadOrCreate<BattleConfigAsset>($"{Gen}/BattleConfig.asset");
            // realistic art (soldiers, weapons, animation, effects, audio) when present, placeholders otherwise
            var art = ArtAssetBuilder.BuildAll();
            WeaponDefinition[] defs;
            SoldierVisualProfile profile;
            if (art.Valid) { defs = art.Weapons; profile = art.Profile; }
            else
            {
                var weaponModel = WeaponPlaceholderPrefab(mats);
                defs = new WeaponDefinition[WeaponCatalog.Count];
                var stats = WeaponCatalog.CreateDefault(Allocator.Temp);
                for (int i = 0; i < defs.Length; i++)
                {
                    var d = LoadOrCreate<WeaponDefinition>($"{Gen}/Weapon_{i}_{WeaponNames[i].Replace(' ', '_')}.asset");
                    d.WeaponId = i; d.DisplayName = WeaponNames[i]; d.WorldPrefab = weaponModel; d.FirstPersonPrefab = weaponModel;
                    d.Stats = stats[i];
                    d.AdsFieldOfView = 70f / Mathf.Max(1f, stats[i].OpticZoom);
                    EditorUtility.SetDirty(d);
                    defs[i] = d;
                }
                stats.Dispose();
                profile = LoadOrCreate<SoldierVisualProfile>($"{Gen}/SoldierVisuals.asset");
                var soldierPrefab = SoldierPlaceholderPrefab(mats);
                profile.Tier0Prefab = soldierPrefab.GetComponent<SoldierVisual>();
                profile.Tier1Prefab = soldierPrefab.GetComponent<SoldierVisual>();
                profile.CrowdMesh = soldierPrefab.GetComponentInChildren<MeshFilter>().sharedMesh;
                profile.CrowdMaterial = mats[SurfaceMaterial.Flesh];
                EditorUtility.SetDirty(profile);
            }
            var panel = LoadOrCreate<PanelSettings>($"{Gen}/PanelSettings.asset");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1f;
            EditorUtility.SetDirty(panel);

            var battle = new GameObject("Battle");
            var boot = battle.AddComponent<BattleBootstrap>();
            boot.Config = config; boot.Weapons = defs;
            var soldiers = battle.AddComponent<SoldierPresentationManager>(); soldiers.Profile = profile;
            var effects = battle.AddComponent<ImpactEffectsManager>();
            var audio = battle.AddComponent<BattleAudioDirector>(); audio.Definitions = defs;
            var drops = battle.AddComponent<DroppedWeaponPresenter>(); drops.Definitions = defs;
            var perf = battle.AddComponent<AdaptivePerformanceManager>();
            var streaming = battle.AddComponent<WorldStreamingManager>(); streaming.Enabled = false;
            var overlay = battle.AddComponent<PerformanceOverlay>();
            if (art.Valid && art.Effects != null)
            {
                var fx = art.Effects;
                effects.BloodSprayPrefab = fx.BloodSpray; effects.BloodMistPrefab = fx.BloodMist; effects.DustPuffPrefab = fx.Dust;
                effects.MuzzleFlashFarPrefab = fx.MuzzleFlashFar; effects.BloodDecalMaterial = fx.BloodDecal; effects.BloodPoolMaterial = fx.BloodPool;
                effects.TracerPrefab = fx.Tracer;
                effects.Surfaces = new[]
                {
                    new SurfaceEffect { Material = SurfaceMaterial.Earth, Particles = fx.Dust, DecalMaterial = fx.HoleEarth, DecalSize = 0.14f },
                    new SurfaceEffect { Material = SurfaceMaterial.Concrete, Particles = fx.Dust, DecalMaterial = fx.HoleConcrete, DecalSize = 0.12f },
                    new SurfaceEffect { Material = SurfaceMaterial.Brick, Particles = fx.Dust, DecalMaterial = fx.HoleConcrete, DecalSize = 0.12f },
                    new SurfaceEffect { Material = SurfaceMaterial.Rock, Particles = fx.Sparks, DecalMaterial = fx.HoleConcrete, DecalSize = 0.1f },
                    new SurfaceEffect { Material = SurfaceMaterial.Wood, Particles = fx.WoodChips, DecalMaterial = fx.HoleWood, DecalSize = 0.1f },
                    new SurfaceEffect { Material = SurfaceMaterial.Metal, Particles = fx.Sparks, DecalMaterial = fx.HoleMetal, DecalSize = 0.08f },
                    new SurfaceEffect { Material = SurfaceMaterial.Sandbag, Particles = fx.Dust, DecalMaterial = fx.HoleEarth, DecalSize = 0.12f },
                    new SurfaceEffect { Material = SurfaceMaterial.Water, Particles = fx.Water, DecalMaterial = null, DecalSize = 0f },
                    new SurfaceEffect { Material = SurfaceMaterial.Foliage, Particles = fx.Dust, DecalMaterial = null, DecalSize = 0f },
                };
            }

            // player body + first person camera
            var player = new GameObject("Player");
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.45f; cc.slopeLimit = 50f;
            var body = player.AddComponent<PlayerSoldierController>();
            var rig = player.AddComponent<PlayerCameraRig>();
            var eyes = new GameObject("Eyes").transform; eyes.SetParent(player.transform, false); eyes.localPosition = new Vector3(0, 1.62f, 0);
            var cam = eyes.gameObject.AddComponent<Camera>(); cam.nearClipPlane = 0.05f; cam.farClipPlane = 1400f; cam.fieldOfView = 72f; cam.tag = "MainCamera";
            var listener = eyes.gameObject.AddComponent<AudioListener>();
            var localAudio = eyes.gameObject.AddComponent<AudioSource>(); localAudio.spatialBlend = 0f; localAudio.playOnAwake = false;
            var reverb = eyes.gameObject.AddComponent<AudioReverbFilter>(); reverb.reverbPreset = AudioReverbPreset.Plain;
            var viewmodelRoot = new GameObject("Viewmodel").transform; viewmodelRoot.SetParent(eyes, false);
            rig.Camera = cam; rig.Pivot = eyes;
            body.CameraRig = rig;
            var weapon = player.AddComponent<PlayerWeaponController>();
            weapon.CameraRig = rig; weapon.Definitions = defs; weapon.ViewmodelRoot = viewmodelRoot; weapon.LocalAudio = localAudio;
            var blueSpawn = BattleFactory.WalkablePoint(raster.Map, new Unity.Mathematics.float2(150, 500));
            player.transform.position = new Vector3(blueSpawn.x, blueSpawn.y, blueSpawn.z);

            if (art.Valid)
            {
                // arms + weapon viewmodel rendered by an overlay camera on its own layer
                var fpRoot = new GameObject("FirstPerson").transform; fpRoot.SetParent(eyes, false);
                var vm = fpRoot.gameObject.AddComponent<FirstPersonViewmodel>();
                vm.Eye = eyes; vm.WorldCamera = cam; vm.ViewmodelLayer = ArtAssetBuilder.ViewmodelLayer;
                vm.RetractMask = ~((1 << ArtAssetBuilder.ViewmodelLayer) | (1 << 2));
                var vcam = new GameObject("ViewmodelCamera").AddComponent<Camera>();
                vcam.transform.SetParent(eyes, false);
                vcam.clearFlags = CameraClearFlags.Depth; vcam.nearClipPlane = 0.01f; vcam.farClipPlane = 4f; vcam.fieldOfView = 52f;
                vm.ViewCamera = vcam;
                var arms = (GameObject)PrefabUtility.InstantiatePrefab(art.ArmsPrefab);
                arms.transform.SetParent(fpRoot, false);
                arms.transform.localPosition = new Vector3(0f, -1.62f, -0.1f);   // eye of the arms' T-pose skeleton on the camera
                vm.ArmsRoot = arms.transform;
                vm.ArmsRenderers = arms.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                vm.ArmsTeamMaterials = art.ArmsMaterials;
                vm.Definitions = defs; vm.WeaponPrefabs = art.FirstPersonWeapons;
                if (art.MedicalProp != null)
                {
                    var prop = (GameObject)PrefabUtility.InstantiatePrefab(art.MedicalProp);
                    prop.transform.SetParent(fpRoot, false); prop.SetActive(false);
                    vm.MedicalProp = prop.transform;
                }
                weapon.Viewmodel = vm; boot.Viewmodel = vm;
                // foley (own 2D source so pitch variation never touches the gunshots)
                var foleySrc = new GameObject("Foley").AddComponent<AudioSource>();
                foleySrc.transform.SetParent(eyes, false); foleySrc.spatialBlend = 0f; foleySrc.playOnAwake = false;
                var foley = player.AddComponent<PlayerFoley>();
                foley.Source = foleySrc; foley.Definitions = defs;
                AudioAssets.ApplyFoley(foley, localAudio);
                boot.Foley = foley;
                var breathing = new GameObject("Breathing").AddComponent<AudioSource>();
                breathing.transform.SetParent(eyes, false);
                AudioAssets.ApplyDirector(audio, breathing);
                audio.ListenerReverb = reverb;
            }

            // UI documents (touch < HUD < loadout)
            UIDocument Doc(string name, int order)
            {
                var go = new GameObject(name);
                var d = go.AddComponent<UIDocument>();
                d.panelSettings = panel; d.sortingOrder = order;
                return d;
            }
            var touchDoc = Doc("TouchControls", 0); var touch = touchDoc.gameObject.AddComponent<TouchControls>(); touch.Document = touchDoc;
            var hudDoc = Doc("HUD", 1); var hud = hudDoc.gameObject.AddComponent<BattleHud>(); hud.Document = hudDoc; hud.Definitions = defs;
            var loadDoc = Doc("Loadout", 2); var loadout = loadDoc.gameObject.AddComponent<LoadoutMenu>(); loadout.Document = loadDoc;

            effects.ViewCamera = cam;
            audio.Listener = listener;
            drops.Viewer = eyes;
            streaming.Viewer = eyes;
            soldiers.Viewer = eyes;
            overlay.Performance = perf; overlay.Soldiers = soldiers; overlay.Audio = audio; overlay.Effects = effects;
            boot.Loadout = loadout; boot.Soldiers = soldiers; boot.Effects = effects; boot.BattleAudio = audio; boot.Hud = hud; boot.Touch = touch;
            boot.PlayerBody = body; boot.CameraRig = rig; boot.PlayerWeapon = weapon; boot.Drops = drops; boot.Performance = perf; boot.Streaming = streaming;
            AssetDatabase.SaveAssets();
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        static GameObject WeaponPlaceholderPrefab(Dictionary<SurfaceMaterial, Material> mats)
        {
            string path = $"{Gen}/P_WeaponPlaceholder.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var root = new GameObject("WeaponPlaceholder");
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetParent(root.transform, false);
            box.transform.localScale = new Vector3(0.06f, 0.1f, 0.85f);
            box.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Metal];
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Mannequin built from the simulation's hit-zone capsules (so what you see is exactly what can be hit).</summary>
        static GameObject SoldierPlaceholderPrefab(Dictionary<SurfaceMaterial, Material> mats)
        {
            string path = $"{Gen}/P_SoldierPlaceholder.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var capsuleMesh = capsule.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(capsule);
            var combine = new List<CombineInstance>();
            for (int i = 0; i < BodyModel.CapsuleCount; i++)
            {
                BodyModel.GetCapsule(Stance.Standing, i, out var a, out var b, out float r, out _);
                Vector3 va = new Vector3(a.x, a.y, a.z), vb = new Vector3(b.x, b.y, b.z);
                Vector3 axis = vb - va;
                float len = axis.magnitude;
                Quaternion rot = len > 1e-4f ? Quaternion.FromToRotation(Vector3.up, axis / len) : Quaternion.identity;
                var m = Matrix4x4.TRS((va + vb) * 0.5f, rot, new Vector3(r * 2f, (len + r * 2f) * 0.5f, r * 2f));
                combine.Add(new CombineInstance { mesh = capsuleMesh, transform = m });
            }
            var mesh = new Mesh { name = "SoldierPlaceholder" };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            AssetDatabase.CreateAsset(mesh, $"{Gen}/Mesh_SoldierPlaceholder.asset");
            var root = new GameObject("SoldierPlaceholder");
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root.transform, false);
            bodyGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            bodyGo.AddComponent<MeshRenderer>().sharedMaterial = mats[SurfaceMaterial.Flesh];
            var visual = root.AddComponent<SoldierVisual>();
            visual.Renderers = new Renderer[] { bodyGo.GetComponent<MeshRenderer>() };
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
