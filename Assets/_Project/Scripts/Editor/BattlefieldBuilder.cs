using System.Collections.Generic;
using System.Linq;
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
                bool art = EnvironmentArt.Available;
                if (art) mats = EnvironmentArt.StructureMaterials(mats);
                var world = new GameObject("World").transform;
                BuildLighting(art);
                BuildTerrain(raster, bp, mats, world);
                var treeCells = new HashSet<int>();
                foreach (var t in raster.Trees) treeCells.Add(raster.Map.IndexOf(t));
                BuildStructures(raster.Map, bp, treeCells, mats, world, art);
                BuildVegetation(raster.Map, treeCells, mats, world);
                BuildWater(bp, raster.Map, mats, world);
                BuildMarkers(bp, raster, mats, world, art);
                if (art) { BuildRocks(bp, raster.Map, world); BuildScatter(raster.Map, treeCells, world); }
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

        static void BuildLighting(bool art)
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
            if (art) EnvironmentArt.BuildSky(sun);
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
            bool art = EnvironmentArt.Available;
            var layers = art ? EnvironmentArt.TerrainLayers() : new[]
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
                    float wx = x / (float)aRes * bp.Width, wz = z / (float)aRes * bp.Depth;
                    float n = Mathf.PerlinNoise(wx * 0.045f, wz * 0.045f), n2 = Mathf.PerlinNoise(wx * 0.17f + 31f, wz * 0.17f + 7f);
                    int l = 0;
                    if ((c.Flags & CellFlags.Water) != 0) l = 4;
                    else if (c.GroundMaterial == SurfaceMaterial.Concrete) l = 2;
                    else if ((c.Flags & CellFlags.Road) != 0) l = art && n2 > 0.62f ? 6 : 1;
                    else if (c.VegDensity > 100 && c.VegTop >= 8 && c.VegTop <= 24) l = 3;
                    else if (art && c.GroundMaterial == SurfaceMaterial.Rock) l = 7;
                    else if (art && c.VegDensity > 60) l = 5;                             // forest floor under undergrowth
                    if (!art) { alpha[z, x, l] = 1f; continue; }
                    // natural variation: grass patches mix with dirt / dry ground, slopes show rock
                    float slope = data.GetSteepness(x / (float)(aRes - 1), z / (float)(aRes - 1));
                    if (l == 0)
                    {
                        alpha[z, x, 0] = 1f - n * 0.45f; alpha[z, x, 1] = Mathf.Max(0f, n2 - 0.55f) * 1.2f; alpha[z, x, 3] = n * 0.35f;
                        if (slope > 28f) alpha[z, x, 7] = Mathf.Clamp01((slope - 28f) / 12f) * 2f;
                    }
                    else alpha[z, x, l] = 1f;
                }
            if (art) BlurAlpha(alpha, layers.Length, 2);
            data.SetAlphamaps(0, 0, alpha);
            // trees as terrain tree instances (placeholder prefab with a trunk collider)
            GameObject[] protos = EnvironmentArt.Available ? new[] { EnvironmentArt.Tree(0), EnvironmentArt.Tree(1) } : new[] { TreePrefab(mats) };
            protos = protos.Where(p => p != null).ToArray();
            if (protos.Length == 0) protos = new[] { TreePrefab(mats) };
            data.treePrototypes = protos.Select(p => new TreePrototype { prefab = p }).ToArray();
            var instances = new List<TreeInstance>(raster.Trees.Count);
            foreach (var t in raster.Trees)
            {
                // deterministic per position, identical for the mirrored tree of the other half (visual fairness)
                uint h = Hash(Mathf.Min(t.x, bp.Width - t.x), Mathf.Min(t.z, bp.Depth - t.z));
                instances.Add(new TreeInstance { position = new Vector3(t.x / bp.Width, t.y / maxH, t.z / bp.Depth), prototypeIndex = (int)(h % (uint)protos.Length),
                    widthScale = 0.9f + (h >> 8 & 255) / 255f * 0.25f, heightScale = 0.92f + (h >> 16 & 255) / 255f * 0.16f,
                    rotation = (h >> 4 & 1023) / 1023f * Mathf.PI * 2f, color = Color.white, lightmapColor = Color.white });
            }
            data.SetTreeInstances(instances.ToArray(), true);
            AssetDatabase.CreateAsset(data, $"{Gen}/TerrainData.asset");
            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.SetParent(parent, false);
            var terrain = go.GetComponent<Terrain>();
            terrain.basemapDistance = 220f;
            terrain.treeBillboardDistance = 150f;
            terrain.treeDistance = 1200f;
            terrain.heightmapPixelError = 6f;
            terrain.drawInstanced = true;
            go.isStatic = true;
        }

        static uint Hash(float x, float z)
        {
            uint h = (uint)(Mathf.RoundToInt(x * 10f) * 73856093) ^ (uint)(Mathf.RoundToInt(z * 10f) * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return h;
        }

        static void BlurAlpha(float[,,] a, int layers, int passes)
        {
            int w = a.GetLength(1), hgt = a.GetLength(0);
            var tmp = new float[hgt, w, layers];
            for (int p = 0; p < passes; p++)
            {
                for (int z = 0; z < hgt; z++)
                    for (int x = 0; x < w; x++)
                        for (int l = 0; l < layers; l++)
                        {
                            float sum = 0f; int n = 0;
                            for (int dz = -1; dz <= 1; dz++)
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    int xx = x + dx, zz = z + dz;
                                    if (xx < 0 || zz < 0 || xx >= w || zz >= hgt) continue;
                                    sum += a[zz, xx, l]; n++;
                                }
                            tmp[z, x, l] = sum / n;
                        }
                System.Array.Copy(tmp, a, tmp.Length);
            }
            for (int z = 0; z < hgt; z++)
                for (int x = 0; x < w; x++)
                {
                    float t = 0f; for (int l = 0; l < layers; l++) t += a[z, x, l];
                    if (t > 1e-5f) for (int l = 0; l < layers; l++) a[z, x, l] /= t; else a[z, x, 0] = 1f;
                }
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
            public readonly List<Vector2> UV = new List<Vector2>();
            public float Tile = 2.5f;      // metres per texture repeat (world-space projection)

            Vector2 Project(Vector3 p, Vector3 n)
            {
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y);
                if (ay > 0.5f) return new Vector2(p.x, p.z) / Tile;
                return (ax > 0.5f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) / Tile;
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int s = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(n); N.Add(n); N.Add(n); N.Add(n);
                UV.Add(Project(a, n)); UV.Add(Project(b, n)); UV.Add(Project(c, n)); UV.Add(Project(d, n));
                I.Add(s); I.Add(s + 1); I.Add(s + 2); I.Add(s); I.Add(s + 2); I.Add(s + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV); m.SetTriangles(I, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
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

        static void BuildStructures(TacticalMap map, MapBlueprint bp, HashSet<int> treeCells, Dictionary<SurfaceMaterial, Material> mats, Transform parent, bool art)
        {
            var root = new GameObject("Structures").transform;
            root.SetParent(parent, false);
            // per-cell wall variant of masonry buildings (mirrored pairs share PairSeed -> identical look on both halves)
            var variant = new sbyte[map.Width * map.Depth];
            Material[] walls = art ? EnvironmentArt.WallVariants() : null;
            Material floorMat = art ? EnvironmentArt.FloorMaterial() : null;
            if (art)
                for (int b = 0; b < bp.Buildings.Count; b++)
                {
                    var bd = bp.Buildings[b];
                    uint seed = bd.PairSeed != 0 ? bd.PairSeed : (uint)(bd.Name ?? "b").GetHashCode();
                    sbyte v = (sbyte)(seed % (uint)walls.Length);
                    for (int z = (int)bd.Min.y - 1; z <= (int)bd.Max.y + 1; z++)
                        for (int x = (int)bd.Min.x - 1; x <= (int)bd.Max.x + 1; x++)
                            if (map.InBounds(x, z)) variant[map.Index(x, z)] = (sbyte)(v + 1);
                }
            int sectorsX = Mathf.CeilToInt(map.Width / SectorSize), sectorsZ = Mathf.CeilToInt(map.Depth / SectorSize);
            for (int sz = 0; sz < sectorsZ; sz++)
                for (int sx = 0; sx < sectorsX; sx++)
                {
                    var buffers = new Dictionary<string, MeshBuffer>();
                    MeshBuffer Buf(string k) { if (!buffers.TryGetValue(k, out var bb)) buffers[k] = bb = new MeshBuffer(); return bb; }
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
                            string key = mat.ToString();
                            if (art && mat == SurfaceMaterial.Rock) key = "RockCollider";                       // rock models are placed separately
                            else if (art && mat == SurfaceMaterial.Brick && variant[i] > 0) key = "Wall" + (variant[i] - 1);
                            var side = Buf(key);
                            var top = art && (mat == SurfaceMaterial.Brick || mat == SurfaceMaterial.Concrete) ? Buf("Floor") : side;
                            EmitSpan(map, x, z, c.S0Lo * TacticalMap.HeightScale, c.S0Hi * TacticalMap.HeightScale, side, top);
                            if (c.HasSpan1) EmitSpan(map, x, z, c.S1Lo * TacticalMap.HeightScale, c.S1Hi * TacticalMap.HeightScale, side, top);
                        }
                    if (buffers.Count == 0) continue;
                    var sector = new GameObject($"Sector_{sx}_{sz}");
                    sector.transform.SetParent(root, false);
                    sector.isStatic = true;
                    foreach (var kv in buffers)
                    {
                        var mesh = kv.Value.ToMesh($"Structure_{sx}_{sz}_{kv.Key}");
                        AssetDatabase.CreateAsset(mesh, $"{Gen}/Mesh_Structure_{sx}_{sz}_{kv.Key}.asset");
                        var go = new GameObject(kv.Key);
                        go.transform.SetParent(sector.transform, false);
                        go.isStatic = true;
                        go.AddComponent<MeshCollider>().sharedMesh = mesh;     // collision == simulation solids, always
                        if (kv.Key == "RockCollider") continue;                 // invisible: the boulder model is the visual
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        Material m;
                        if (kv.Key == "Floor") m = floorMat;
                        else if (kv.Key.StartsWith("Wall")) m = walls[int.Parse(kv.Key.Substring(4))];
                        else m = mats[(SurfaceMaterial)System.Enum.Parse(typeof(SurfaceMaterial), kv.Key)];
                        go.AddComponent<MeshRenderer>().sharedMaterial = m;
                    }
                }
        }

        static void EmitSpan(TacticalMap map, int x, int z, float lo, float hi, MeshBuffer b, MeshBuffer top = null)
        {
            top = top ?? b;
            Vector3 p000 = new Vector3(x, lo, z), p100 = new Vector3(x + 1, lo, z), p010 = new Vector3(x, hi, z), p110 = new Vector3(x + 1, hi, z);
            Vector3 p001 = new Vector3(x, lo, z + 1), p101 = new Vector3(x + 1, lo, z + 1), p011 = new Vector3(x, hi, z + 1), p111 = new Vector3(x + 1, hi, z + 1);
            top.Quad(p010, p011, p111, p110, Vector3.up);
            top.Quad(p000, p100, p101, p001, Vector3.down);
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
            var buf = new MeshBuffer { Tile = 1.3f };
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

        static void BuildMarkers(MapBlueprint bp, RasterizedMap raster, Dictionary<SurfaceMaterial, Material> mats, Transform parent, bool art)
        {
            var map = raster.Map;
            var root = new GameObject("Markers").transform;
            root.SetParent(parent, false);
            var cratePrefab = art ? EnvironmentArt.Prop("Props", "wooden_military_crate") : null;
            var ammoPrefab = art ? EnvironmentArt.Prop("Props", "ammo_box") : null;
            foreach (var c in bp.Crates)
            {
                var p = BattleFactory.WalkablePoint(map, c.Position);
                var pos = new Vector3(p.x, p.y, p.z);
                GameObject box;
                if (cratePrefab != null)
                {
                    // supply point: two stacked military crates + ammo cans, one solid collider of the same size
                    box = new GameObject($"Crate_{c.Team}");
                    box.transform.SetParent(root, false);
                    box.transform.position = pos;
                    float yaw = (Hash(Mathf.Min(p.x, bp.Width - p.x), Mathf.Min(p.z, bp.Depth - p.z)) % 360u);
                    box.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    var a = (GameObject)PrefabUtility.InstantiatePrefab(cratePrefab, box.transform);
                    var b = (GameObject)PrefabUtility.InstantiatePrefab(cratePrefab, box.transform);
                    b.transform.localPosition = new Vector3(0.02f, 0.46f, 0.02f); b.transform.localRotation = Quaternion.Euler(0f, 4f, 0f);
                    if (ammoPrefab != null)
                        for (int k = 0; k < 2; k++)
                        {
                            var am = (GameObject)PrefabUtility.InstantiatePrefab(ammoPrefab, box.transform);
                            am.transform.localPosition = new Vector3(-0.35f + k * 0.3f, 0.92f, 0f); am.transform.localRotation = Quaternion.Euler(0f, 80f + k * 15f, 0f);
                            am.transform.localScale = Vector3.one * 1.6f;
                        }
                    var col = box.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.46f, 0f); col.size = new Vector3(0.55f, 0.92f, 1.25f);
                }
                else
                {
                    box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.name = $"Crate_{c.Team}";
                    box.transform.SetParent(root, false);
                    box.transform.position = pos + Vector3.up * 0.45f;
                    box.transform.localScale = new Vector3(1.2f, 0.9f, 0.8f);
                    box.GetComponent<Renderer>().sharedMaterial = mats[SurfaceMaterial.Wood];
                }
            }
            Mesh ladderMesh = null;
            foreach (var l in raster.Ladders)
            {
                var a = map.CellCenter(l.Bottom.x, l.Bottom.y, 0); var b = map.CellCenter(l.Top.x, l.Top.y, 1);
                if (art)
                {
                    float h = Mathf.Max(0.5f, b.y - a.y) + 1f;
                    if (ladderMesh == null || Mathf.Abs(ladderMesh.bounds.size.y - h) > 0.01f)
                    {
                        ladderMesh = EnvironmentArt.LadderMesh(h);
                        AssetDatabase.CreateAsset(ladderMesh, $"{Gen}/Mesh_Ladder_{root.childCount}.asset");
                    }
                    var go = new GameObject("Ladder");
                    go.transform.SetParent(root, false);
                    Vector3 dir = new Vector3(b.x - a.x, 0f, b.z - a.z);
                    go.transform.position = new Vector3(a.x, a.y, a.z) + dir.normalized * 0.45f;
                    go.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward) * Quaternion.Euler(-8f, 0f, 0f);
                    go.AddComponent<MeshFilter>().sharedMesh = ladderMesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mats[SurfaceMaterial.Metal];
                    go.isStatic = true;
                    continue;
                }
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

        /// <summary>Boulder models fitted to each rock of the blueprint (the simulation's solid is the half-ellipsoid
        /// rasterised from the same RockDef; its invisible voxel collider remains the physical shape).</summary>
        static void BuildRocks(MapBlueprint bp, TacticalMap map, Transform parent)
        {
            var root = new GameObject("Rocks").transform; root.SetParent(parent, false);
            var protos = new[] { EnvironmentArt.Rock(0), EnvironmentArt.Rock(1) };
            if (protos[0] == null) return;
            foreach (var r in bp.Rocks)
            {
                uint h = Hash(Mathf.Min(r.Center.x, bp.Width - r.Center.x), Mathf.Min(r.Center.y, bp.Depth - r.Center.y));
                var proto = protos[h % 2] ?? protos[0];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(proto, root);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rend = go.GetComponentInChildren<Renderer>();
                var b = rend != null ? rend.bounds : new Bounds(Vector3.zero, Vector3.one);   // instance at the origin, unscaled (origin at the base)
                var cell = map.CellOf(r.Center);
                float g = map.InBounds(cell.x, cell.y) ? map.Ground(map.Index(cell.x, cell.y)) : 0f;
                go.transform.position = new Vector3(r.Center.x, g - 0.15f, r.Center.y);
                go.transform.rotation = Quaternion.Euler(0f, h % 360u, 0f);
                float sx = r.Radius * 2.1f / Mathf.Max(0.3f, Mathf.Max(b.size.x, b.size.z)), sy = (r.Height + 0.15f) / Mathf.Max(0.3f, b.size.y);
                go.transform.localScale = new Vector3(sx, sy, sx);
                go.isStatic = true;
            }
        }

        /// <summary>Ground clutter that never blocks anything the simulation would not block: ferns and weeds in the
        /// undergrowth (vegetation is passable for everyone), pebbles. Deterministic and mirror-symmetric.</summary>
        static void BuildScatter(TacticalMap map, HashSet<int> treeCells, Transform parent)
        {
            var root = new GameObject("Scatter").transform; root.SetParent(parent, false);
            var plants = new[] { EnvironmentArt.Plant("fern_02"), EnvironmentArt.Plant("weed_plant_02"), EnvironmentArt.Plant("shrub_03") }.Where(p => p != null).ToArray();
            var pebbles = new[] { EnvironmentArt.Prop("Rocks", "rock_07"), EnvironmentArt.Prop("Rocks", "stone_01") }.Where(p => p != null).ToArray();
            int placed = 0, budget = 2400;
            for (int z = 2; z < map.Depth - 2 && placed < budget; z += 3)
                for (int x = 2; x < map.Width - 2 && placed < budget; x += 3)
                {
                    int i = map.Index(x, z);
                    var c = map.Cells[i];
                    if (c.HasSpan0 || (c.Flags & (CellFlags.Water | CellFlags.Road)) != 0 || treeCells.Contains(i)) continue;
                    uint h = Hash(Mathf.Min(x, map.Width - x), Mathf.Min(z, map.Depth - z));
                    GameObject proto = null; float scale = 1f;
                    if (c.VegDensity > 90 && plants.Length > 0 && (h & 7) < 3) { proto = plants[(h >> 3) % (uint)plants.Length]; scale = 0.8f + (h >> 9 & 63) / 63f * 0.6f; }
                    else if (c.GroundMaterial == SurfaceMaterial.Rock && pebbles.Length > 0 && (h & 3) == 0) { proto = pebbles[(h >> 3) % (uint)pebbles.Length]; scale = 2f + (h >> 9 & 63) / 63f * 2f; }
                    if (proto == null) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(proto, root);
                    float ox = ((h >> 12) & 255) / 255f * 2.4f, oz = ((h >> 20) & 255) / 255f * 2.4f;
                    go.transform.position = new Vector3(x + ox, map.Ground(i), z + oz);
                    go.transform.rotation = Quaternion.Euler(0f, h % 360u, 0f);
                    go.transform.localScale = Vector3.one * scale;
                    go.isStatic = true;
                    placed++;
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
            var perf = battle.AddComponent<AdaptivePerformanceManager>(); perf.Soldiers = soldiers;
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
            if (EnvironmentArt.Available) EnvironmentArt.EnablePost(cam);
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
                // shoulders ~0.17 m below and level with the eye: typical first-person framing that keeps every support
                // grip (<= 0.52 m ahead of the eye when aiming) within the arms' reach (~0.6 m shoulder to palm)
                arms.transform.localPosition = new Vector3(0f, -1.6f, 0.03f);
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
            var setDoc = Doc("Settings", 3); var settings = setDoc.gameObject.AddComponent<SettingsMenu>(); settings.Document = setDoc; settings.Touch = touch; settings.Performance = perf;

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
