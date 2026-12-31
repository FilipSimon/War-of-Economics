using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Unity View layer for the pure-C# WorldGrid in 2.5D Isometric Painterly style:
    /// smooth subdivided URP splat-blended painted ground, flowing European creek water,
    /// and crisp 2.5D painted tree & quarry rock sprites casting real-time shadows.
    /// </summary>
    public sealed class WorldGridView : MonoBehaviour
    {
        private const int SplatPixelsPerCell = 8;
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

        private Transform _propsRoot;
        private readonly Dictionary<GridCoord, GameObject> _propInstances = new Dictionary<GridCoord, GameObject>();

        private GameObject _gridOverlayObject;
        private GameObject _hoverCursorObject;
        private Material _hoverMaterial;

        private bool _usingCustomTerrainShader;

        public bool IsGridOverlayVisible => _gridOverlayObject != null && _gridOverlayObject.activeSelf;

        public void Initialize(WorldGrid grid, EventBus eventBus)
        {
            _grid = grid;
            _eventBus = eventBus;

            CreateTerrainMaterial();
            BuildTerrainMesh();
            BuildWaterSurface();
            BuildGridOverlay();
            BuildHoverCursor();
            PopulatePaintedNaturalProps();

            _eventBus?.Subscribe<CellChangedEvent>(OnCellChanged);
        }

        private void OnDestroy()
        {
            _eventBus?.Unsubscribe<CellChangedEvent>(OnCellChanged);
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
            float y = Mathf.Max(cell.Elevation, WaterSurfaceElevation) + 0.08f;
            _hoverCursorObject.transform.position = new Vector3(wx, y, wz);

            Color highlight = cell.IsBuildable
                ? new Color(0.32f, 0.86f, 0.36f, 0.42f)
                : (cell.HasRoad ? new Color(0.95f, 0.80f, 0.28f, 0.46f) : new Color(0.88f, 0.28f, 0.22f, 0.42f));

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

        private void CreateTerrainMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            Shader terrainShader = Shader.Find("Custom/PainterlyTerrainURP");
            if (terrainShader == null)
            {
                terrainShader = Resources.Load<Shader>("Shaders/PainterlyTerrainURP");
            }

            Texture2D meadowTex = Resources.Load<Texture2D>("Environment/tex_meadow");
            Texture2D roadTex = Resources.Load<Texture2D>("Environment/tex_dirt_road");
            Texture2D rockTex = Resources.Load<Texture2D>("Environment/tex_rock_ground");
            Texture2D forestTex = Resources.Load<Texture2D>("Environment/tex_forest_floor");

            if (terrainShader != null && meadowTex != null && roadTex != null && rockTex != null)
            {
                _usingCustomTerrainShader = true;
                _terrainMaterial = new Material(terrainShader) { name = "PainterlyTerrainURPMat" };
                _terrainMaterial.SetTexture("_MeadowTex", meadowTex);
                _terrainMaterial.SetTexture("_RoadTex", roadTex);
                _terrainMaterial.SetTexture("_RockTex", rockTex);
                _terrainMaterial.SetFloat("_TileScale", 0.125f);
                _terrainMaterial.SetFloat("_WaterLevel", WaterSurfaceElevation);

                if (forestTex != null)
                {
                    _terrainMaterial.SetTexture("_ForestTex", forestTex);
                    _terrainMaterial.SetFloat("_UseSynthForest", 0f);
                }
                else
                {
                    _terrainMaterial.SetTexture("_ForestTex", meadowTex);
                    _terrainMaterial.SetFloat("_UseSynthForest", 1f);
                }
            }
            else
            {
                _usingCustomTerrainShader = false;
                _terrainMaterial = new Material(urpLit) { name = "FallbackTerrainMat" };
                if (_terrainMaterial.HasProperty("_Smoothness")) _terrainMaterial.SetFloat("_Smoothness", 0.08f);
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
            int vxCount = resX + 1;
            int vzCount = resZ + 1;

            float[,] rawHeights = new float[vxCount, vzCount];
            for (int vz = 0; vz < vzCount; vz++)
            {
                float gz = vz / (float)MeshSubdivisionsPerCell;
                for (int vx = 0; vx < vxCount; vx++)
                {
                    float gx = vx / (float)MeshSubdivisionsPerCell;
                    rawHeights[vx, vz] = SampleBilinearElevation(gx, gz);
                }
            }

            float[,] smoothHeights = new float[vxCount, vzCount];
            for (int vz = 0; vz < vzCount; vz++)
            {
                for (int vx = 0; vx < vxCount; vx++)
                {
                    float sum = 0f;
                    int count = 0;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = Mathf.Clamp(vx + dx, 0, vxCount - 1);
                            int nz = Mathf.Clamp(vz + dz, 0, vzCount - 1);
                            int weight = (dx == 0 && dz == 0) ? 4 : ((dx == 0 || dz == 0) ? 2 : 1);
                            sum += rawHeights[nx, nz] * weight;
                            count += weight;
                        }
                    }
                    smoothHeights[vx, vz] = sum / count;
                }
            }

            Vector3[] vertices = new Vector3[vxCount * vzCount];
            Vector2[] uvs = new Vector2[vxCount * vzCount];
            float step = size / MeshSubdivisionsPerCell;

            for (int vz = 0; vz < vzCount; vz++)
            {
                for (int vx = 0; vx < vxCount; vx++)
                {
                    int idx = vz * vxCount + vx;
                    vertices[idx] = new Vector3(vx * step, smoothHeights[vx, vz], vz * step);
                    uvs[idx] = new Vector2((float)vx / resX, (float)vz / resZ);
                }
            }

            int[] triangles = new int[resX * resZ * 6];
            int t = 0;
            for (int z = 0; z < resZ; z++)
            {
                for (int x = 0; x < resX; x++)
                {
                    int bl = z * vxCount + x;
                    int br = bl + 1;
                    int tl = bl + vxCount;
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
            else
            {
                _terrainMaterial.mainTexture = _splatMap;
                if (_terrainMaterial.HasProperty("_BaseMap"))
                {
                    _terrainMaterial.SetTexture("_BaseMap", _splatMap);
                }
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

                    float warpX = (Mathf.PerlinNoise(gx * 0.55f + 7.1f, gz * 0.55f + 2.3f) - 0.5f) * 0.58f;
                    float warpZ = (Mathf.PerlinNoise(gx * 0.55f + 21.4f, gz * 0.55f + 13.8f) - 0.5f) * 0.58f;

                    Color pixel = _usingCustomTerrainShader
                        ? SampleFeatheredSplatWeights(gx + warpX, gz + warpZ)
                        : SampleFallbackColor(cellX, cellZ);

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
            switch (terrain)
            {
                case TerrainType.Meadow:      return new Color(1f, 0f, 0f, 0f);
                case TerrainType.ForestFloor: return new Color(0.15f, 0.85f, 0f, 0f);
                case TerrainType.DirtRoad:    return new Color(0f, 0f, 1f, 0f);
                case TerrainType.CobbleRoad:  return new Color(0f, 0f, 0.45f, 0.55f);
                case TerrainType.RockyGround: return new Color(0f, 0f, 0f, 1f);
                case TerrainType.Water:       return new Color(0f, 0f, 0.35f, 0.65f);
                default:                      return new Color(1f, 0f, 0f, 0f);
            }
        }

        private Color SampleFallbackColor(int x, int z)
        {
            TerrainType t = _grid.GetCell(x, z).Terrain;
            switch (t)
            {
                case TerrainType.Meadow:      return new Color(0.41f, 0.54f, 0.22f);
                case TerrainType.ForestFloor: return new Color(0.28f, 0.40f, 0.17f);
                case TerrainType.RockyGround: return new Color(0.50f, 0.48f, 0.43f);
                case TerrainType.DirtRoad:    return new Color(0.59f, 0.46f, 0.30f);
                default:                      return new Color(0.32f, 0.36f, 0.29f);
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

            Mesh waterMesh = new Mesh { name = "StreamWaterMesh" };
            waterMesh.vertices = verts;
            waterMesh.uv = uvs;
            waterMesh.triangles = tris;
            waterMesh.RecalculateNormals();
            waterMesh.RecalculateBounds();
            mf.sharedMesh = waterMesh;

            const int maskScale = 4;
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
                    float elev = SampleBilinearElevation(gx, gz);
                    float depth = Mathf.Clamp01((WaterSurfaceElevation - elev + 0.04f) / 0.58f);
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
                _waterMaterial = new Material(fallback) { color = new Color(0.18f, 0.45f, 0.54f, 0.82f) };
            }

            mr.sharedMaterial = _waterMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private float SampleBilinearElevation(float gx, float gz)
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
                    float y0 = Mathf.Max(SampleBilinearElevation(x, z), WaterSurfaceElevation) + 0.06f;
                    float y1 = Mathf.Max(SampleBilinearElevation(x + 1, z), WaterSurfaceElevation) + 0.06f;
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
                    float y0 = Mathf.Max(SampleBilinearElevation(x, z), WaterSurfaceElevation) + 0.06f;
                    float y1 = Mathf.Max(SampleBilinearElevation(x, z + 1), WaterSurfaceElevation) + 0.06f;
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
            Color lineColor = new Color(1f, 0.94f, 0.78f, 0.22f);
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
            _hoverCursorObject.transform.localScale = new Vector3(_grid.CellSize * 0.94f, _grid.CellSize * 0.94f, 1f);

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

        private void PopulatePaintedNaturalProps()
        {
            _propsRoot = new GameObject("PaintedNaturalProps").transform;
            _propsRoot.SetParent(transform, false);

            System.Random rng = new System.Random(4201);

            for (int z = 0; z < _grid.Height; z++)
            {
                for (int x = 0; x < _grid.Width; x++)
                {
                    GridCell cell = _grid.GetCell(x, z);
                    if (cell.ResourceNode == ResourceNodeType.None) continue;

                    _grid.GridToWorldCenter(cell.Coord, out float wx, out float wz);
                    float jitterX = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.45f;
                    float jitterZ = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.45f;
                    float sampleElev = SampleBilinearElevation((wx + jitterX) / _grid.CellSize, (wz + jitterZ) / _grid.CellSize);

                    string spritePath = null;
                    float width = 3.6f;

                    if (cell.ResourceNode == ResourceNodeType.Timber)
                    {
                        double roll = rng.NextDouble();
                        if (roll < 0.40) spritePath = "Sprites/Environment/tree_oak";
                        else if (roll < 0.72) spritePath = "Sprites/Environment/tree_oak_deep";
                        else if (roll < 0.90) spritePath = "Sprites/Environment/tree_oak_warm";
                        else spritePath = "Sprites/Environment/tree_spruce";

                        width = 3.1f + (float)rng.NextDouble() * 1.45f;
                    }
                    else if (cell.ResourceNode == ResourceNodeType.Stone)
                    {
                        spritePath = "Sprites/Environment/rock_stone";
                        width = 2.7f + (float)rng.NextDouble() * 1.25f;
                    }
                    else if (cell.ResourceNode == ResourceNodeType.IronOre)
                    {
                        spritePath = "Sprites/Environment/rock_iron";
                        width = 2.9f + (float)rng.NextDouble() * 1.15f;
                    }

                    if (string.IsNullOrEmpty(spritePath)) continue;

                    GameObject card = IsometricSpriteUtility.CreateSpriteCard(
                        name: $"{cell.ResourceNode}_{x}_{z}",
                        parent: _propsRoot,
                        resourcesPath: spritePath,
                        worldWidth: width,
                        useBuildingDiamondAnchor: false,
                        sharedMaterial: true,
                        castShadows: true,
                        out _
                    );
                    card.transform.position = new Vector3(wx + jitterX, sampleElev - 0.08f, wz + jitterZ);

                    // Random horizontal mirror flip breaks repetition completely across the forest.
                    if (rng.NextDouble() < 0.5)
                    {
                        Vector3 s = card.transform.localScale;
                        s.x = -s.x;
                        card.transform.localScale = s;
                    }

                    _propInstances[cell.Coord] = card;
                }
            }
        }
    }
}
