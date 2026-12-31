using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Unity View layer for the pure-C# WorldGrid:
    /// - Smooth subdivided URP terrain with vibrant emerald meadow, sandy riverbanks, and sculpted rocky mountains
    /// - Clear sunlit turquoise-blue flowing river
    /// - Lush AI-painted broadleaf oak groves + crisp dark-emerald alpine spruce forests
    /// - Natural clustered pale-limestone boulder piles nestled in the grass for Stonecutters
    /// </summary>
    public sealed class WorldGridView : MonoBehaviour
    {
        private const int SplatPixelsPerCell = 6;
        private const int MeshSubdivisionsPerCell = 2;
        private const float WaterSurfaceElevation = 0.58f;

        private WorldGrid _grid;
        private EventBus _eventBus;

        private MeshFilter _terrainMeshFilter;
        private MeshCollider _terrainCollider;
        private Texture2D _splatMap;
        private Texture2D _waterDepthMap;
        private Material _terrainMaterial;
        private Material _waterMaterial;

        private float[,] _smoothHeights;
        private int _vxCount;
        private int _vzCount;

        private Transform _propsRoot;
        private readonly Dictionary<GridCoord, GameObject> _propInstances = new Dictionary<GridCoord, GameObject>();

        private GameObject _gridOverlayObject;
        private GameObject _hoverCursorObject;
        private Material _hoverMaterial;

        // Clean shared procedural meshes for alpine spruce trees & smooth rounded limestone boulders.
        private Mesh _spruceTrunkMesh;
        private Mesh _spruceConeMesh;
        private Mesh _boulderMeshA;
        private Mesh _boulderMeshB;
        private Material _spruceTrunkMat;
        private Material _spruceDarkMat;
        private Material _spruceMidMat;
        private Material _limestoneMat;
        private Material _limestoneLightMat;

        private bool _usingCustomTerrainShader;

        public bool IsGridOverlayVisible => _gridOverlayObject != null && _gridOverlayObject.activeSelf;

        public void Initialize(WorldGrid grid, EventBus eventBus)
        {
            _grid = grid;
            _eventBus = eventBus;

            CreateSharedMaterialsAndMeshes();
            BuildTerrainMesh();
            BuildWaterSurface();
            BuildGridOverlay();
            BuildHoverCursor();
            PopulateNaturalProps();

            _eventBus?.Subscribe<CellChangedEvent>(OnCellChanged);
        }

        private void OnDestroy()
        {
            _eventBus?.Unsubscribe<CellChangedEvent>(OnCellChanged);
        }

        /// <summary>
        /// Samples exact smoothed terrain height at any world XZ position so roads, flags,
        /// buildings, and carriers rest flush on the ground with zero floating or clipping.
        /// </summary>
        public float SampleWorldElevation(float worldX, float worldZ)
        {
            if (_smoothHeights == null || _grid == null) return 1.4f;

            float fx = (worldX / _grid.CellSize) * MeshSubdivisionsPerCell;
            float fz = (worldZ / _grid.CellSize) * MeshSubdivisionsPerCell;

            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, _vxCount - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, _vzCount - 1);
            int x1 = Mathf.Clamp(x0 + 1, 0, _vxCount - 1);
            int z1 = Mathf.Clamp(z0 + 1, 0, _vzCount - 1);

            float tx = Mathf.Clamp01(fx - x0);
            float tz = Mathf.Clamp01(fz - z0);

            float h00 = _smoothHeights[x0, z0];
            float h10 = _smoothHeights[x1, z0];
            float h01 = _smoothHeights[x0, z1];
            float h11 = _smoothHeights[x1, z1];

            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), tz);
        }

        public void SetGridOverlayVisible(bool visible)
        {
            if (_gridOverlayObject != null)
            {
                _gridOverlayObject.SetActive(visible);
            }
        }

        public void UpdateHoverCursor(GridCoord? hoveredCoord)
        {
            if (_hoverCursorObject == null) return;

            if (!hoveredCoord.HasValue || !_grid.TryGetCell(hoveredCoord.Value, out GridCell cell))
            {
                _hoverCursorObject.SetActive(false);
                return;
            }

            _hoverCursorObject.SetActive(true);
            _grid.GridToWorldCenter(cell.Coord, out float wx, out float wz);
            float y = Mathf.Max(SampleWorldElevation(wx, wz), WaterSurfaceElevation) + 0.08f;
            _hoverCursorObject.transform.position = new Vector3(wx, y, wz);

            Color highlight = cell.IsBuildable
                ? new Color(0.32f, 0.86f, 0.36f, 0.38f)
                : (cell.HasRoad ? new Color(0.95f, 0.80f, 0.28f, 0.42f) : new Color(0.88f, 0.28f, 0.22f, 0.38f));

            if (_hoverMaterial != null)
            {
                _hoverMaterial.color = highlight;
                if (_hoverMaterial.HasProperty("_BaseColor"))
                {
                    _hoverMaterial.SetColor("_BaseColor", highlight);
                }
            }
        }

        public bool TryRaycastCell(Ray ray, out GridCoord coord)
        {
            if (_terrainCollider != null && _terrainCollider.Raycast(ray, out RaycastHit hit, 500f))
            {
                GridCoord candidate = _grid.WorldToGrid(hit.point.x, hit.point.z);
                if (_grid.IsInBounds(candidate))
                {
                    coord = candidate;
                    return true;
                }
            }

            coord = default;
            return false;
        }

        private void OnCellChanged(CellChangedEvent evt)
        {
            if (_grid == null || _splatMap == null) return;

            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = evt.Coord.X + dx;
                    int cz = evt.Coord.Z + dz;
                    if (_grid.IsInBounds(cx, cz))
                    {
                        PaintSplatCellRegion(cx, cz);
                    }
                }
            }
            _splatMap.Apply(false);

            GridCell cell = _grid.GetCell(evt.Coord);
            if (cell.ResourceNode == ResourceNodeType.None && _propInstances.TryGetValue(evt.Coord, out GameObject prop))
            {
                Destroy(prop);
                _propInstances.Remove(evt.Coord);
            }
        }

        private void CreateSharedMaterialsAndMeshes()
        {
            _spruceTrunkMesh = PainterlyMeshFactory.CreateTaperedCylinder(0.20f, 0.08f, 1.35f, 6);
            _spruceConeMesh = PainterlyMeshFactory.CreateStylizedCone(1.0f, 1.95f, 7, 0.10f);
            _boulderMeshA = PainterlyMeshFactory.CreateFacetedBlob(0.55f, 0.22f, 511, 0.68f);
            _boulderMeshB = PainterlyMeshFactory.CreateFacetedBlob(0.48f, 0.24f, 619, 0.62f);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _spruceTrunkMat = MakeLitMat(urpLit, new Color(0.29f, 0.20f, 0.13f), 0.06f);
            _spruceDarkMat = MakeLitMat(urpLit, new Color(0.11f, 0.30f, 0.12f), 0.08f);
            _spruceMidMat = MakeLitMat(urpLit, new Color(0.16f, 0.38f, 0.15f), 0.08f);

            Texture2D rockTex = Resources.Load<Texture2D>("Environment/tex_rock_ground");
            _limestoneMat = MakeLitMat(urpLit, new Color(0.76f, 0.74f, 0.69f), 0.10f);
            _limestoneLightMat = MakeLitMat(urpLit, new Color(0.84f, 0.82f, 0.77f), 0.10f);
            if (rockTex != null)
            {
                _limestoneMat.mainTexture = rockTex;
                _limestoneLightMat.mainTexture = rockTex;
                if (_limestoneMat.HasProperty("_BaseMap")) _limestoneMat.SetTexture("_BaseMap", rockTex);
                if (_limestoneLightMat.HasProperty("_BaseMap")) _limestoneLightMat.SetTexture("_BaseMap", rockTex);
            }

            Shader terrainShader = Shader.Find("Custom/PainterlyTerrainURP");
            if (terrainShader == null)
            {
                terrainShader = Resources.Load<Shader>("Shaders/PainterlyTerrainURP");
            }

            Texture2D meadowTex = Resources.Load<Texture2D>("Environment/tex_meadow");
            Texture2D roadTex = Resources.Load<Texture2D>("Environment/tex_dirt_road");

            if (terrainShader != null && meadowTex != null && roadTex != null && rockTex != null)
            {
                _usingCustomTerrainShader = true;
                _terrainMaterial = new Material(terrainShader) { name = "PainterlyTerrainURPMat" };
                _terrainMaterial.SetTexture("_MeadowTex", meadowTex);
                _terrainMaterial.SetTexture("_ForestTex", meadowTex);
                _terrainMaterial.SetTexture("_RoadTex", roadTex);
                _terrainMaterial.SetTexture("_RockTex", rockTex);
                _terrainMaterial.SetFloat("_TileScale", 0.13f);
                _terrainMaterial.SetFloat("_WaterLevel", WaterSurfaceElevation);
                _terrainMaterial.SetFloat("_UseSynthForest", 1f);
            }
            else
            {
                _usingCustomTerrainShader = false;
                _terrainMaterial = MakeLitMat(urpLit, new Color(0.45f, 0.62f, 0.22f), 0.08f);
            }
        }

        private void BuildTerrainMesh()
        {
            int w = _grid.Width;
            int h = _grid.Height;
            float size = _grid.CellSize;

            GameObject terrainObj = new GameObject("PainterlyTerrainMesh");
            terrainObj.transform.SetParent(transform, false);

            _terrainMeshFilter = terrainObj.AddComponent<MeshFilter>();
            MeshRenderer renderer = terrainObj.AddComponent<MeshRenderer>();
            _terrainCollider = terrainObj.AddComponent<MeshCollider>();

            int resX = w * MeshSubdivisionsPerCell;
            int resZ = h * MeshSubdivisionsPerCell;
            _vxCount = resX + 1;
            _vzCount = resZ + 1;

            float[,] rawHeights = new float[_vxCount, _vzCount];
            for (int vz = 0; vz < _vzCount; vz++)
            {
                float gz = vz / (float)MeshSubdivisionsPerCell;
                for (int vx = 0; vx < _vxCount; vx++)
                {
                    float gx = vx / (float)MeshSubdivisionsPerCell;
                    rawHeights[vx, vz] = SampleBilinearCellElevation(gx, gz);
                }
            }

            _smoothHeights = new float[_vxCount, _vzCount];
            for (int vz = 0; vz < _vzCount; vz++)
            {
                for (int vx = 0; vx < _vxCount; vx++)
                {
                    float sum = 0f;
                    int count = 0;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = Mathf.Clamp(vx + dx, 0, _vxCount - 1);
                            int nz = Mathf.Clamp(vz + dz, 0, _vzCount - 1);
                            int weight = (dx == 0 && dz == 0) ? 4 : ((dx == 0 || dz == 0) ? 2 : 1);
                            sum += rawHeights[nx, nz] * weight;
                            count += weight;
                        }
                    }
                    _smoothHeights[vx, vz] = sum / count;
                }
            }

            Vector3[] vertices = new Vector3[_vxCount * _vzCount];
            Vector2[] uvs = new Vector2[_vxCount * _vzCount];
            float step = size / MeshSubdivisionsPerCell;

            for (int vz = 0; vz < _vzCount; vz++)
            {
                for (int vx = 0; vx < _vxCount; vx++)
                {
                    int idx = vz * _vxCount + vx;
                    vertices[idx] = new Vector3(vx * step, _smoothHeights[vx, vz], vz * step);
                    uvs[idx] = new Vector2((float)vx / resX, (float)vz / resZ);
                }
            }

            int[] triangles = new int[resX * resZ * 6];
            int t = 0;
            for (int z = 0; z < resZ; z++)
            {
                for (int x = 0; x < resX; x++)
                {
                    int bl = z * _vxCount + x;
                    int br = bl + 1;
                    int tl = bl + _vxCount;
                    int tr = tl + 1;

                    triangles[t++] = bl;
                    triangles[t++] = tl;
                    triangles[t++] = tr;
                    triangles[t++] = bl;
                    triangles[t++] = tr;
                    triangles[t++] = br;
                }
            }

            Mesh mesh = new Mesh
            {
                name = "WorldGridSmoothTerrainMesh",
                indexFormat = (vertices.Length > 65000)
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _terrainMeshFilter.sharedMesh = mesh;
            _terrainCollider.sharedMesh = mesh;

            int texW = w * SplatPixelsPerCell;
            int texH = h * SplatPixelsPerCell;
            _splatMap = new Texture2D(texW, texH, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    PaintSplatCellRegion(x, z);
                }
            }
            _splatMap.Apply(false);

            if (_usingCustomTerrainShader)
            {
                _terrainMaterial.SetTexture("_SplatMap", _splatMap);
            }
            renderer.sharedMaterial = _terrainMaterial;
        }

        private void PaintSplatCellRegion(int cellX, int cellZ)
        {
            for (int py = 0; py < SplatPixelsPerCell; py++)
            {
                for (int px = 0; px < SplatPixelsPerCell; px++)
                {
                    int tx = cellX * SplatPixelsPerCell + px;
                    int tz = cellZ * SplatPixelsPerCell + py;

                    float gx = cellX + (px + 0.5f) / SplatPixelsPerCell;
                    float gz = cellZ + (py + 0.5f) / SplatPixelsPerCell;

                    float warpX = (Mathf.PerlinNoise(gx * 0.50f + 7.1f, gz * 0.50f + 2.3f) - 0.5f) * 0.50f;
                    float warpZ = (Mathf.PerlinNoise(gx * 0.50f + 21.4f, gz * 0.50f + 13.8f) - 0.5f) * 0.50f;

                    Color pixel = SampleFeatheredSplatWeights(gx + warpX, gz + warpZ);
                    _splatMap.SetPixel(tx, tz, pixel);
                }
            }
        }

        private Color SampleFeatheredSplatWeights(float gx, float gz)
        {
            float fx = gx - 0.5f;
            float fz = gz - 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, _grid.Width - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, _grid.Height - 1);
            int x1 = Mathf.Clamp(x0 + 1, 0, _grid.Width - 1);
            int z1 = Mathf.Clamp(z0 + 1, 0, _grid.Height - 1);

            float tx = Mathf.Clamp01(fx - x0);
            float tz = Mathf.Clamp01(fz - z0);
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);

            Color c00 = TerrainToSplatColor(_grid.GetCell(x0, z0).Terrain);
            Color c10 = TerrainToSplatColor(_grid.GetCell(x1, z0).Terrain);
            Color c01 = TerrainToSplatColor(_grid.GetCell(x0, z1).Terrain);
            Color c11 = TerrainToSplatColor(_grid.GetCell(x1, z1).Terrain);

            return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), tz);
        }

        private static Color TerrainToSplatColor(TerrainType terrain)
        {
            // Roads are rendered as crisp slim Catmull-Rom ribbon meshes on top of grass,
            // so DirtRoad cells stay clean meadow underneath instead of blurry muddy blobs!
            switch (terrain)
            {
                case TerrainType.Meadow:      return new Color(1f, 0f, 0f, 0f);
                case TerrainType.DirtRoad:    return new Color(1f, 0f, 0f, 0f);
                case TerrainType.CobbleRoad:  return new Color(1f, 0f, 0f, 0f);
                case TerrainType.ForestFloor: return new Color(0.25f, 0.75f, 0f, 0f);
                case TerrainType.RockyGround: return new Color(0f, 0f, 0f, 1f);
                case TerrainType.Water:       return new Color(0f, 0f, 0.40f, 0.60f);
                default:                      return new Color(1f, 0f, 0f, 0f);
            }
        }

        private void BuildWaterSurface()
        {
            int w = _grid.Width;
            int h = _grid.Height;
            float size = _grid.CellSize;

            GameObject waterObj = new GameObject("PainterlyStreamWater");
            waterObj.transform.SetParent(transform, false);

            MeshFilter mf = waterObj.AddComponent<MeshFilter>();
            MeshRenderer mr = waterObj.AddComponent<MeshRenderer>();

            int vxCount = w + 1;
            int vzCount = h + 1;
            Vector3[] verts = new Vector3[vxCount * vzCount];
            Vector2[] uvs = new Vector2[vxCount * vzCount];

            for (int z = 0; z < vzCount; z++)
            {
                for (int x = 0; x < vxCount; x++)
                {
                    int idx = z * vxCount + x;
                    verts[idx] = new Vector3(x * size, WaterSurfaceElevation, z * size);
                    uvs[idx] = new Vector2((float)x / w, (float)z / h);
                }
            }

            int[] tris = new int[w * h * 6];
            int t = 0;
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int bl = z * vxCount + x;
                    int br = bl + 1;
                    int tl = bl + vxCount;
                    int tr = tl + 1;

                    tris[t++] = bl;
                    tris[t++] = tl;
                    tris[t++] = tr;
                    tris[t++] = bl;
                    tris[t++] = tr;
                    tris[t++] = br;
                }
            }

            Mesh waterMesh = new Mesh
            {
                name = "StreamWaterMesh",
                indexFormat = (verts.Length > 65000)
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            waterMesh.vertices = verts;
            waterMesh.uv = uvs;
            waterMesh.triangles = tris;
            waterMesh.RecalculateNormals();
            waterMesh.RecalculateBounds();
            mf.sharedMesh = waterMesh;

            const int maskScale = 3;
            int mw = w * maskScale;
            int mh = h * maskScale;
            _waterDepthMap = new Texture2D(mw, mh, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int py = 0; py < mh; py++)
            {
                float gz = (py + 0.5f) / maskScale;
                for (int px = 0; px < mw; px++)
                {
                    float gx = (px + 0.5f) / maskScale;
                    float elev = SampleBilinearCellElevation(gx, gz);
                    float depth = Mathf.Clamp01((WaterSurfaceElevation - elev + 0.05f) / 0.58f);
                    _waterDepthMap.SetPixel(px, py, new Color(depth, depth, depth, 1f));
                }
            }
            _waterDepthMap.Apply(false);

            Shader waterShader = Shader.Find("Custom/PainterlyWaterURP");
            if (waterShader == null)
            {
                waterShader = Resources.Load<Shader>("Shaders/PainterlyWaterURP");
            }

            if (waterShader != null)
            {
                _waterMaterial = new Material(waterShader) { name = "PainterlyWaterURPMat" };
                _waterMaterial.SetTexture("_WaterDepthMap", _waterDepthMap);
            }
            else
            {
                Shader fallback = Shader.Find("Universal Render Pipeline/Lit");
                if (fallback == null) fallback = Shader.Find("Standard");
                _waterMaterial = MakeLitMat(fallback, new Color(0.32f, 0.62f, 0.74f, 0.85f), 0.85f);
            }

            mr.sharedMaterial = _waterMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private float SampleBilinearCellElevation(float gx, float gz)
        {
            float fx = gx - 0.5f;
            float fz = gz - 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, _grid.Width - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, _grid.Height - 1);
            int x1 = Mathf.Clamp(x0 + 1, 0, _grid.Width - 1);
            int z1 = Mathf.Clamp(z0 + 1, 0, _grid.Height - 1);

            float tx = Mathf.Clamp01(fx - x0);
            float tz = Mathf.Clamp01(fz - z0);

            float e00 = _grid.GetCell(x0, z0).Elevation;
            float e10 = _grid.GetCell(x1, z0).Elevation;
            float e01 = _grid.GetCell(x0, z1).Elevation;
            float e11 = _grid.GetCell(x1, z1).Elevation;

            return Mathf.Lerp(Mathf.Lerp(e00, e10, tx), Mathf.Lerp(e01, e11, tx), tz);
        }

        private void BuildGridOverlay()
        {
            _gridOverlayObject = new GameObject("SquareGridOverlay");
            _gridOverlayObject.transform.SetParent(transform, false);

            MeshFilter mf = _gridOverlayObject.AddComponent<MeshFilter>();
            MeshRenderer mr = _gridOverlayObject.AddComponent<MeshRenderer>();

            int w = _grid.Width;
            int h = _grid.Height;
            float size = _grid.CellSize;

            List<Vector3> verts = new List<Vector3>();
            List<int> indices = new List<int>();

            for (int z = 0; z <= h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i0 = verts.Count;
                    float y0 = Mathf.Max(SampleWorldElevation(x * size, z * size), WaterSurfaceElevation) + 0.06f;
                    float y1 = Mathf.Max(SampleWorldElevation((x + 1) * size, z * size), WaterSurfaceElevation) + 0.06f;
                    verts.Add(new Vector3(x * size, y0, z * size));
                    verts.Add(new Vector3((x + 1) * size, y1, z * size));
                    indices.Add(i0);
                    indices.Add(i0 + 1);
                }
            }

            for (int x = 0; x <= w; x++)
            {
                for (int z = 0; z < h; z++)
                {
                    int i0 = verts.Count;
                    float y0 = Mathf.Max(SampleWorldElevation(x * size, z * size), WaterSurfaceElevation) + 0.06f;
                    float y1 = Mathf.Max(SampleWorldElevation(x * size, (z + 1) * size), WaterSurfaceElevation) + 0.06f;
                    verts.Add(new Vector3(x * size, y0, z * size));
                    verts.Add(new Vector3(x * size, y1, (z + 1) * size));
                    indices.Add(i0);
                    indices.Add(i0 + 1);
                }
            }

            Mesh lineMesh = new Mesh
            {
                name = "GridLinesMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            lineMesh.SetVertices(verts);
            lineMesh.SetIndices(indices.ToArray(), MeshTopology.Lines, 0);
            mf.sharedMesh = lineMesh;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            Material lineMat = new Material(unlit);
            Color lineColor = new Color(1f, 0.96f, 0.84f, 0.18f);
            lineMat.color = lineColor;
            if (lineMat.HasProperty("_BaseColor")) lineMat.SetColor("_BaseColor", lineColor);
            if (lineMat.HasProperty("_Surface"))
            {
                lineMat.SetFloat("_Surface", 1f);
                lineMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                lineMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                lineMat.SetInt("_ZWrite", 0);
                lineMat.renderQueue = 3001;
            }
            mr.sharedMaterial = lineMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _gridOverlayObject.SetActive(false);
        }

        private void BuildHoverCursor()
        {
            _hoverCursorObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _hoverCursorObject.name = "CellHoverCursor";
            _hoverCursorObject.transform.SetParent(transform, false);
            _hoverCursorObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _hoverCursorObject.transform.localScale = new Vector3(_grid.CellSize * 0.92f, _grid.CellSize * 0.92f, 1f);

            Collider col = _hoverCursorObject.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer rend = _hoverCursorObject.GetComponent<Renderer>();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");

            _hoverMaterial = new Material(unlit);
            if (_hoverMaterial.HasProperty("_Surface"))
            {
                _hoverMaterial.SetFloat("_Surface", 1f);
                _hoverMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _hoverMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _hoverMaterial.SetInt("_ZWrite", 0);
                _hoverMaterial.renderQueue = 3002;
            }
            rend.sharedMaterial = _hoverMaterial;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _hoverCursorObject.SetActive(false);
        }

        private void PopulateNaturalProps()
        {
            _propsRoot = new GameObject("NaturalProps").transform;
            _propsRoot.SetParent(transform, false);

            System.Random rng = new System.Random(4201);
            float centerX = _grid.Width * 0.5f;

            for (int z = 0; z < _grid.Height; z++)
            {
                for (int x = 0; x < _grid.Width; x++)
                {
                    GridCell cell = _grid.GetCell(x, z);
                    if (cell.ResourceNode == ResourceNodeType.None) continue;

                    _grid.GridToWorldCenter(cell.Coord, out float wx, out float wz);
                    float jitterX = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.45f;
                    float jitterZ = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.45f;
                    float px = wx + jitterX;
                    float pz = wz + jitterZ;
                    float elev = SampleWorldElevation(px, pz);

                    GameObject prop = null;

                    if (cell.ResourceNode == ResourceNodeType.Timber)
                    {
                        // Dense dark-emerald alpine spruce forests on the eastern foothills & near mountains;
                        // lush painted broadleaf oak groves along the western riverbanks & south.
                        bool spruceZone = (x > centerX + 4f) || (z > _grid.Height * 0.68f);
                        if (spruceZone && rng.NextDouble() < 0.85)
                        {
                            prop = CreateAlpineSpruce(new Vector3(px, elev - 0.06f, pz), rng);
                        }
                        else
                        {
                            double roll = rng.NextDouble();
                            string path = roll < 0.45
                                ? "Sprites/Environment/tree_oak"
                                : (roll < 0.80 ? "Sprites/Environment/tree_oak_deep" : "Sprites/Environment/tree_oak_warm");
                            float width = 3.0f + (float)rng.NextDouble() * 1.45f;

                            prop = IsometricSpriteUtility.CreateSpriteCard(
                                name: $"Oak_{x}_{z}",
                                parent: _propsRoot,
                                resourcesPath: path,
                                worldWidth: width,
                                useBuildingDiamondAnchor: false,
                                sharedMaterial: true,
                                castShadows: true,
                                out _
                            );
                            prop.transform.position = new Vector3(px, elev - 0.06f, pz);
                            if (rng.NextDouble() < 0.5)
                            {
                                Vector3 s = prop.transform.localScale;
                                s.x = -s.x;
                                prop.transform.localScale = s;
                            }
                        }
                    }
                    else if (cell.ResourceNode == ResourceNodeType.Stone || cell.ResourceNode == ResourceNodeType.IronOre)
                    {
                        prop = CreateNaturalLimestonePile(new Vector3(px, elev - 0.04f, pz), rng);
                    }

                    if (prop != null)
                    {
                        if (prop.transform.parent == null) prop.transform.SetParent(_propsRoot, true);
                        _propInstances[cell.Coord] = prop;
                    }
                }
            }
        }

        private GameObject CreateAlpineSpruce(Vector3 pos, System.Random rng)
        {
            GameObject root = new GameObject("AlpineSpruce");
            root.transform.SetParent(_propsRoot, false);
            root.transform.position = pos;
            float scale = 0.82f + (float)rng.NextDouble() * 0.58f;
            root.transform.localScale = Vector3.one * scale;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            AddMeshChild(root.transform, "Trunk", _spruceTrunkMesh, _spruceTrunkMat, Vector3.zero, Vector3.one);
            Material mat = rng.NextDouble() < 0.55 ? _spruceDarkMat : _spruceMidMat;
            AddMeshChild(root.transform, "Tier1", _spruceConeMesh, mat, new Vector3(0f, 0.55f, 0f), new Vector3(1.10f, 1.05f, 1.10f));
            AddMeshChild(root.transform, "Tier2", _spruceConeMesh, mat, new Vector3(0f, 1.48f, 0f), new Vector3(0.84f, 0.96f, 0.84f));
            AddMeshChild(root.transform, "Tier3", _spruceConeMesh, _spruceMidMat, new Vector3(0f, 2.35f, 0f), new Vector3(0.56f, 0.88f, 0.56f));
            return root;
        }

        /// <summary>
        /// Natural clustered pale-limestone boulder pile nestled organically into the grass
        /// (replaces paper-cutout rock triangles with grounded Settlers-style quarry stones).
        /// </summary>
        private GameObject CreateNaturalLimestonePile(Vector3 pos, System.Random rng)
        {
            GameObject root = new GameObject("StoneDepositPile");
            root.transform.SetParent(_propsRoot, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            float mainScale = 0.85f + (float)rng.NextDouble() * 0.55f;
            AddMeshChild(root.transform, "BoulderMain", _boulderMeshA, _limestoneLightMat,
                new Vector3(0f, 0.22f * mainScale, 0f), new Vector3(1.15f, 0.85f, 1.05f) * mainScale);
            AddMeshChild(root.transform, "BoulderSideA", _boulderMeshB, _limestoneMat,
                new Vector3(0.52f * mainScale, 0.16f * mainScale, 0.24f * mainScale), new Vector3(0.78f, 0.65f, 0.72f) * mainScale);
            AddMeshChild(root.transform, "BoulderSideB", _boulderMeshB, _limestoneLightMat,
                new Vector3(-0.44f * mainScale, 0.14f * mainScale, -0.28f * mainScale), new Vector3(0.68f, 0.55f, 0.64f) * mainScale);
            return root;
        }

        private static void AddMeshChild(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 localScale)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = localPos;
            child.transform.localScale = localScale;
            MeshFilter mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
        }

        private static Material MakeLitMat(Shader shader, Color color, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }
    }
}
