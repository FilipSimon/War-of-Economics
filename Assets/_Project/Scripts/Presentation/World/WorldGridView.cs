using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Unity View layer for the pure-C# WorldGrid, styled in the chosen Concept 2 direction:
    /// Warm Painterly Medieval (high-res painterly ground map, shimmering stream water,
    /// faceted European oak/birch/spruce trees, angular boulders, and toggleable square grid).
    /// </summary>
    public sealed class WorldGridView : MonoBehaviour
    {
        private const int PixelsPerCell = 8;
        private const float WaterSurfaceElevation = 0.55f;

        private WorldGrid _grid;
        private EventBus _eventBus;

        private MeshFilter _terrainMeshFilter;
        private MeshCollider _terrainCollider;
        private Texture2D _terrainColorMap;
        private Material _terrainMaterial;

        private Transform _propsRoot;
        private readonly Dictionary<GridCoord, GameObject> _propInstances = new Dictionary<GridCoord, GameObject>();

        private GameObject _gridOverlayObject;
        private GameObject _hoverCursorObject;
        private Material _hoverMaterial;
        private Material _waterMaterial;

        // Shared stylized procedural meshes (lightweight & instancing-friendly).
        private Mesh _oakTrunkMesh;
        private Mesh _birchTrunkMesh;
        private Mesh _spruceConeMesh;
        private Mesh _canopyMeshA;
        private Mesh _canopyMeshB;
        private Mesh _rockMeshA;
        private Mesh _rockMeshB;

        // Warm Painterly Medieval palette materials.
        private Material _oakBarkMat;
        private Material _birchBarkMat;
        private Material _oakLeafDeepMat;
        private Material _oakLeafWarmMat;
        private Material _birchLeafMat;
        private Material _spruceLeafMat;
        private Material _stoneMat;
        private Material _ironMat;

        public bool IsGridOverlayVisible => _gridOverlayObject != null && _gridOverlayObject.activeSelf;

        public void Initialize(WorldGrid grid, EventBus eventBus)
        {
            _grid = grid;
            _eventBus = eventBus;

            CreateSharedMeshesAndMaterials();
            BuildTerrainMesh();
            BuildWaterPlane();
            BuildGridOverlay();
            BuildHoverCursor();
            PopulateNaturalProps();

            _eventBus?.Subscribe<CellChangedEvent>(OnCellChanged);
        }

        private void Update()
        {
            // Subtle sunlit water shimmer on the creek.
            if (_waterMaterial != null)
            {
                float wave = Mathf.Sin(Time.time * 1.4f) * 0.03f;
                Color baseWater = new Color(0.18f + wave, 0.45f + wave, 0.54f + wave * 0.5f, 0.84f);
                _waterMaterial.color = baseWater;
                if (_waterMaterial.HasProperty("_BaseColor"))
                {
                    _waterMaterial.SetColor("_BaseColor", baseWater);
                }
            }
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
            float y = Mathf.Max(cell.Elevation, WaterSurfaceElevation) + 0.07f;
            _hoverCursorObject.transform.position = new Vector3(wx, y, wz);

            Color highlight = cell.IsBuildable
                ? new Color(0.32f, 0.86f, 0.36f, 0.50f)
                : (cell.HasRoad ? new Color(0.95f, 0.80f, 0.28f, 0.52f) : new Color(0.88f, 0.28f, 0.22f, 0.50f));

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
            if (_grid == null || _terrainColorMap == null) return;
            GridCell cell = _grid.GetCell(evt.Coord);

            PaintCellRegion(evt.Coord.X, evt.Coord.Z);
            _terrainColorMap.Apply(false);

            if (cell.ResourceNode == ResourceNodeType.None && _propInstances.TryGetValue(evt.Coord, out GameObject prop))
            {
                Destroy(prop);
                _propInstances.Remove(evt.Coord);
            }
        }

        private void CreateSharedMeshesAndMaterials()
        {
            _oakTrunkMesh = PainterlyMeshFactory.CreateTaperedCylinder(0.24f, 0.12f, 1.55f, 7);
            _birchTrunkMesh = PainterlyMeshFactory.CreateTaperedCylinder(0.16f, 0.08f, 1.85f, 6);
            _spruceConeMesh = PainterlyMeshFactory.CreateStylizedCone(1.0f, 1.75f, 7, 0.12f);
            _canopyMeshA = PainterlyMeshFactory.CreateFacetedBlob(1.05f, 0.18f, 101, 0.85f);
            _canopyMeshB = PainterlyMeshFactory.CreateFacetedBlob(0.95f, 0.22f, 207, 0.78f);
            _rockMeshA = PainterlyMeshFactory.CreateFacetedBlob(0.85f, 0.30f, 311, 0.65f);
            _rockMeshB = PainterlyMeshFactory.CreateFacetedBlob(0.90f, 0.34f, 419, 0.55f);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _terrainMaterial = new Material(urpLit) { name = "PainterlyTerrainMat" };
            SetSmoothness(_terrainMaterial, 0.08f);

            _oakBarkMat = CreateColorMaterial(urpLit, new Color(0.32f, 0.23f, 0.15f), 0.06f);
            _birchBarkMat = CreateColorMaterial(urpLit, new Color(0.80f, 0.77f, 0.71f), 0.10f);
            _oakLeafDeepMat = CreateColorMaterial(urpLit, new Color(0.24f, 0.42f, 0.17f), 0.08f);
            _oakLeafWarmMat = CreateColorMaterial(urpLit, new Color(0.36f, 0.52f, 0.19f), 0.08f);
            _birchLeafMat = CreateColorMaterial(urpLit, new Color(0.49f, 0.61f, 0.22f), 0.10f);
            _spruceLeafMat = CreateColorMaterial(urpLit, new Color(0.16f, 0.31f, 0.17f), 0.08f);

            _stoneMat = CreateColorMaterial(urpLit, new Color(0.55f, 0.54f, 0.49f), 0.14f);
            _ironMat = CreateColorMaterial(urpLit, new Color(0.39f, 0.34f, 0.31f), 0.38f);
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

            int vxCount = w + 1;
            int vzCount = h + 1;
            Vector3[] vertices = new Vector3[vxCount * vzCount];
            Vector2[] uvs = new Vector2[vxCount * vzCount];

            for (int z = 0; z < vzCount; z++)
            {
                for (int x = 0; x < vxCount; x++)
                {
                    float avgElev = SampleCornerElevation(x, z);
                    int idx = z * vxCount + x;
                    vertices[idx] = new Vector3(x * size, avgElev, z * size);
                    uvs[idx] = new Vector2((float)x / w, (float)z / h);
                }
            }

            int[] triangles = new int[w * h * 6];
            int t = 0;
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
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
                name = "WorldGridTerrainMesh",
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

            // High-res painterly ground texture (8x8 pixels per cell) with organic brushwork variation.
            int texW = w * PixelsPerCell;
            int texH = h * PixelsPerCell;
            _terrainColorMap = new Texture2D(texW, texH, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };

            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    PaintCellRegion(x, z);
                }
            }
            _terrainColorMap.Apply(true);

            _terrainMaterial.mainTexture = _terrainColorMap;
            if (_terrainMaterial.HasProperty("_BaseMap"))
            {
                _terrainMaterial.SetTexture("_BaseMap", _terrainColorMap);
            }
            renderer.sharedMaterial = _terrainMaterial;
        }

        private void PaintCellRegion(int cellX, int cellZ)
        {
            GridCell cell = _grid.GetCell(cellX, cellZ);
            Color baseColor = GetPainterlyBaseColor(cell);

            bool nearWater = IsAdjacentToTerrain(cellX, cellZ, TerrainType.Water);

            for (int py = 0; py < PixelsPerCell; py++)
            {
                for (int px = 0; px < PixelsPerCell; px++)
                {
                    int tx = cellX * PixelsPerCell + px;
                    int tz = cellZ * PixelsPerCell + py;

                    float u = tx * 0.09f;
                    float v = tz * 0.09f;

                    // Multi-frequency painterly brush noise.
                    float macro = Mathf.PerlinNoise(u * 0.35f + 11.2f, v * 0.35f + 4.7f);
                    float detail = Mathf.PerlinNoise(u * 1.4f + 33.1f, v * 1.4f + 19.3f);
                    float fleck = Mathf.PerlinNoise(u * 3.2f, v * 3.2f);

                    Color c = baseColor;

                    if (cell.Terrain == TerrainType.Meadow)
                    {
                        Color sunlitMeadow = new Color(0.49f, 0.59f, 0.25f);
                        Color deepMeadow = new Color(0.30f, 0.44f, 0.18f);
                        c = Color.Lerp(deepMeadow, sunlitMeadow, macro * 0.7f + detail * 0.3f);
                        if (fleck > 0.76f)
                        {
                            // Warm golden wildflower/dry-grass brush accents.
                            c = Color.Lerp(c, new Color(0.68f, 0.65f, 0.31f), 0.35f);
                        }
                    }
                    else if (cell.Terrain == TerrainType.ForestFloor)
                    {
                        Color moss = new Color(0.24f, 0.36f, 0.16f);
                        Color warmLitter = new Color(0.36f, 0.34f, 0.18f);
                        c = Color.Lerp(moss, warmLitter, detail * 0.55f);
                    }
                    else if (cell.Terrain == TerrainType.DirtRoad)
                    {
                        Color sandyDirt = new Color(0.63f, 0.51f, 0.34f);
                        Color wornRut = new Color(0.48f, 0.37f, 0.24f);
                        c = Color.Lerp(wornRut, sandyDirt, detail * 0.65f + macro * 0.35f);
                    }
                    else if (cell.Terrain == TerrainType.RockyGround)
                    {
                        Color stoneLight = new Color(0.57f, 0.55f, 0.49f);
                        Color stoneDark = new Color(0.41f, 0.40f, 0.36f);
                        c = Color.Lerp(stoneDark, stoneLight, detail);
                    }

                    // Warm sandy pebble bank transition next to the stream.
                    if (nearWater && cell.Terrain != TerrainType.Water && cell.Terrain != TerrainType.DirtRoad)
                    {
                        Color riverbank = new Color(0.64f, 0.57f, 0.41f);
                        c = Color.Lerp(c, riverbank, 0.45f * (0.6f + detail * 0.4f));
                    }

                    _terrainColorMap.SetPixel(tx, tz, c);
                }
            }
        }

        private bool IsAdjacentToTerrain(int x, int z, TerrainType target)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx;
                    int nz = z + dz;
                    if (_grid.IsInBounds(nx, nz) && _grid.GetCell(nx, nz).Terrain == target)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void BuildWaterPlane()
        {
            GameObject waterObj = GameObject.CreatePrimitive(PrimitiveType.Plane);
            waterObj.name = "StreamWaterSurface";
            waterObj.transform.SetParent(transform, false);

            float totalW = _grid.Width * _grid.CellSize;
            float totalH = _grid.Height * _grid.CellSize;
            waterObj.transform.position = new Vector3(totalW * 0.5f, WaterSurfaceElevation, totalH * 0.5f);
            waterObj.transform.localScale = new Vector3(totalW * 0.1f, 1f, totalH * 0.1f);

            Collider col = waterObj.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _waterMaterial = new Material(urpLit) { name = "PainterlyStreamWaterMat" };
            Color waterColor = new Color(0.18f, 0.45f, 0.54f, 0.84f);
            _waterMaterial.color = waterColor;
            if (_waterMaterial.HasProperty("_BaseColor")) _waterMaterial.SetColor("_BaseColor", waterColor);
            SetSmoothness(_waterMaterial, 0.86f);

            if (_waterMaterial.HasProperty("_Surface"))
            {
                _waterMaterial.SetFloat("_Surface", 1f);
                _waterMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _waterMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _waterMaterial.SetInt("_ZWrite", 0);
                _waterMaterial.renderQueue = 3000;
            }

            MeshRenderer mr = waterObj.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _waterMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private float SampleCornerElevation(int vx, int vz)
        {
            float sum = 0f;
            int count = 0;
            for (int dz = -1; dz <= 0; dz++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = vx + dx;
                    int cz = vz + dz;
                    if (_grid.IsInBounds(cx, cz))
                    {
                        sum += _grid.GetCell(cx, cz).Elevation;
                        count++;
                    }
                }
            }
            return count > 0 ? sum / count : 0f;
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
                    float y0 = Mathf.Max(SampleCornerElevation(x, z), WaterSurfaceElevation) + 0.05f;
                    float y1 = Mathf.Max(SampleCornerElevation(x + 1, z), WaterSurfaceElevation) + 0.05f;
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
                    float y0 = Mathf.Max(SampleCornerElevation(x, z), WaterSurfaceElevation) + 0.05f;
                    float y1 = Mathf.Max(SampleCornerElevation(x, z + 1), WaterSurfaceElevation) + 0.05f;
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
            Color lineColor = new Color(1f, 0.96f, 0.85f, 0.30f);
            lineMat.color = lineColor;
            if (lineMat.HasProperty("_BaseColor")) lineMat.SetColor("_BaseColor", lineColor);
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
                _hoverMaterial.renderQueue = 3000;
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

            for (int z = 0; z < _grid.Height; z++)
            {
                for (int x = 0; x < _grid.Width; x++)
                {
                    GridCell cell = _grid.GetCell(x, z);
                    if (cell.ResourceNode == ResourceNodeType.None) continue;

                    _grid.GridToWorldCenter(cell.Coord, out float wx, out float wz);
                    float jitterX = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.42f;
                    float jitterZ = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.42f;
                    Vector3 pos = new Vector3(wx + jitterX, cell.Elevation - 0.08f, wz + jitterZ);

                    GameObject prop = null;
                    if (cell.ResourceNode == ResourceNodeType.Timber)
                    {
                        double roll = rng.NextDouble();
                        if (roll < 0.48)
                        {
                            prop = CreateStylizedOak(pos, rng);
                        }
                        else if (roll < 0.78)
                        {
                            prop = CreateStylizedSpruce(pos, rng);
                        }
                        else
                        {
                            prop = CreateStylizedBirch(pos, rng);
                        }
                    }
                    else if (cell.ResourceNode == ResourceNodeType.Stone || cell.ResourceNode == ResourceNodeType.IronOre)
                    {
                        prop = CreateFacetedBoulder(pos, cell.ResourceNode == ResourceNodeType.IronOre, rng);
                    }

                    if (prop != null)
                    {
                        prop.transform.SetParent(_propsRoot, true);
                        _propInstances[cell.Coord] = prop;
                    }
                }
            }
        }

        private GameObject CreateStylizedOak(Vector3 position, System.Random rng)
        {
            GameObject root = new GameObject("Oak_Temp");
            root.transform.position = position;
            float scale = 0.85f + (float)rng.NextDouble() * 0.55f;
            root.transform.localScale = Vector3.one * scale;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            AddMeshChild(root.transform, "Trunk", _oakTrunkMesh, _oakBarkMat, Vector3.zero, Vector3.one);

            Material crownMat = rng.NextDouble() < 0.55 ? _oakLeafWarmMat : _oakLeafDeepMat;
            AddMeshChild(root.transform, "CrownMain", _canopyMeshA, crownMat, new Vector3(0f, 2.05f, 0f), new Vector3(1.15f, 0.95f, 1.15f));
            AddMeshChild(root.transform, "CrownLobe1", _canopyMeshB, _oakLeafWarmMat, new Vector3(0.55f, 1.75f, 0.35f), new Vector3(0.75f, 0.70f, 0.75f));
            AddMeshChild(root.transform, "CrownLobe2", _canopyMeshB, _oakLeafDeepMat, new Vector3(-0.50f, 1.65f, -0.30f), new Vector3(0.72f, 0.68f, 0.72f));
            return root;
        }

        private GameObject CreateStylizedBirch(Vector3 position, System.Random rng)
        {
            GameObject root = new GameObject("Birch_Temp");
            root.transform.position = position;
            float scale = 0.82f + (float)rng.NextDouble() * 0.45f;
            root.transform.localScale = Vector3.one * scale;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            AddMeshChild(root.transform, "Trunk", _birchTrunkMesh, _birchBarkMat, Vector3.zero, Vector3.one);
            AddMeshChild(root.transform, "CrownTop", _canopyMeshB, _birchLeafMat, new Vector3(0f, 2.35f, 0f), new Vector3(0.88f, 1.05f, 0.88f));
            AddMeshChild(root.transform, "CrownSide", _canopyMeshA, _oakLeafWarmMat, new Vector3(0.32f, 1.85f, -0.22f), new Vector3(0.62f, 0.65f, 0.62f));
            return root;
        }

        private GameObject CreateStylizedSpruce(Vector3 position, System.Random rng)
        {
            GameObject root = new GameObject("Spruce_Temp");
            root.transform.position = position;
            float scale = 0.85f + (float)rng.NextDouble() * 0.60f;
            root.transform.localScale = Vector3.one * scale;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            AddMeshChild(root.transform, "Trunk", _oakTrunkMesh, _oakBarkMat, Vector3.zero, new Vector3(0.85f, 0.75f, 0.85f));
            AddMeshChild(root.transform, "Tier1", _spruceConeMesh, _spruceLeafMat, new Vector3(0f, 0.75f, 0f), new Vector3(1.15f, 1.00f, 1.15f));
            AddMeshChild(root.transform, "Tier2", _spruceConeMesh, _spruceLeafMat, new Vector3(0f, 1.60f, 0f), new Vector3(0.88f, 0.92f, 0.88f));
            AddMeshChild(root.transform, "Tier3", _spruceConeMesh, _oakLeafDeepMat, new Vector3(0f, 2.35f, 0f), new Vector3(0.60f, 0.82f, 0.60f));
            return root;
        }

        private GameObject CreateFacetedBoulder(Vector3 position, bool isIron, System.Random rng)
        {
            GameObject root = new GameObject(isIron ? "IronOutcrop_Temp" : "Boulder_Temp");
            root.transform.position = position + new Vector3(0f, 0.12f, 0f);
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            Mesh mesh = rng.NextDouble() < 0.5 ? _rockMeshA : _rockMeshB;
            Material mat = isIron ? _ironMat : _stoneMat;
            float sx = 0.75f + (float)rng.NextDouble() * 0.65f;
            float sy = 0.65f + (float)rng.NextDouble() * 0.55f;
            float sz = 0.75f + (float)rng.NextDouble() * 0.65f;

            AddMeshChild(root.transform, "RockMain", mesh, mat, Vector3.zero, new Vector3(sx, sy, sz));
            AddMeshChild(root.transform, "RockSub", _rockMeshB, _stoneMat, new Vector3(0.52f, -0.08f, 0.25f), new Vector3(sx * 0.55f, sy * 0.50f, sz * 0.55f));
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

        private static Color GetPainterlyBaseColor(GridCell cell)
        {
            switch (cell.Terrain)
            {
                case TerrainType.Meadow:
                    return new Color(0.41f, 0.54f, 0.22f);
                case TerrainType.ForestFloor:
                    return new Color(0.28f, 0.40f, 0.17f);
                case TerrainType.RockyGround:
                    return new Color(0.50f, 0.48f, 0.43f);
                case TerrainType.Water:
                    return new Color(0.32f, 0.36f, 0.29f); // Sandy/mossy riverbed visible through translucent water
                case TerrainType.DirtRoad:
                    return new Color(0.59f, 0.46f, 0.30f);
                case TerrainType.CobbleRoad:
                    return new Color(0.64f, 0.61f, 0.54f);
                default:
                    return Color.magenta;
            }
        }

        private static Material CreateColorMaterial(Shader shader, Color color, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            SetSmoothness(mat, smoothness);
            return mat;
        }

        private static void SetSmoothness(Material mat, float smoothness)
        {
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        }
    }
}
