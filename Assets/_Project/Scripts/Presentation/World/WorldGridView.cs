using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Unity View layer for the pure-C# WorldGrid.
    /// Renders a lit URP terrain mesh with a dynamic color map, procedural placeholder conifers/rocks,
    /// an optional toggleable square-grid overlay, and a hover cell cursor.
    /// </summary>
    public sealed class WorldGridView : MonoBehaviour
    {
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
        private Renderer _hoverCursorRenderer;
        private Material _hoverMaterial;

        private Material _trunkMaterial;
        private Material _foliageDarkMaterial;
        private Material _foliageLightMaterial;
        private Material _stoneMaterial;
        private Material _ironMaterial;

        public bool IsGridOverlayVisible => _gridOverlayObject != null && _gridOverlayObject.activeSelf;

        public void Initialize(WorldGrid grid, EventBus eventBus)
        {
            _grid = grid;
            _eventBus = eventBus;

            CreateSharedMaterials();
            BuildTerrainMesh();
            BuildGridOverlay();
            BuildHoverCursor();
            PopulateNaturalProps();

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
            _hoverCursorObject.transform.position = new Vector3(wx, cell.Elevation + 0.08f, wz);

            Color highlight = cell.IsBuildable
                ? new Color(0.25f, 0.85f, 0.35f, 0.55f)
                : (cell.HasRoad ? new Color(0.95f, 0.82f, 0.25f, 0.55f) : new Color(0.9f, 0.25f, 0.2f, 0.55f));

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

            _terrainColorMap.SetPixel(evt.Coord.X, evt.Coord.Z, GetTerrainColor(cell));
            _terrainColorMap.Apply(false);

            if (cell.ResourceNode == ResourceNodeType.None && _propInstances.TryGetValue(evt.Coord, out GameObject prop))
            {
                Destroy(prop);
                _propInstances.Remove(evt.Coord);
            }
        }

        private void CreateSharedMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _terrainMaterial = new Material(urpLit)
            {
                name = "TerrainColorMapMat"
            };
            SetSmoothness(_terrainMaterial, 0.12f);

            _trunkMaterial = CreateColorMaterial(urpLit, new Color(0.28f, 0.19f, 0.12f), 0.08f);
            _foliageDarkMaterial = CreateColorMaterial(urpLit, new Color(0.11f, 0.26f, 0.13f), 0.10f);
            _foliageLightMaterial = CreateColorMaterial(urpLit, new Color(0.17f, 0.34f, 0.16f), 0.12f);
            _stoneMaterial = CreateColorMaterial(urpLit, new Color(0.45f, 0.46f, 0.44f), 0.15f);
            _ironMaterial = CreateColorMaterial(urpLit, new Color(0.32f, 0.28f, 0.27f), 0.35f);
        }

        private void BuildTerrainMesh()
        {
            int w = _grid.Width;
            int h = _grid.Height;
            float size = _grid.CellSize;

            GameObject terrainObj = new GameObject("TerrainMesh");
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

            // Build color map texture (1 pixel per grid cell with bilinear blending for smooth natural ground).
            _terrainColorMap = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    _terrainColorMap.SetPixel(x, z, GetTerrainColor(_grid.GetCell(x, z)));
                }
            }
            _terrainColorMap.Apply(false);

            _terrainMaterial.mainTexture = _terrainColorMap;
            if (_terrainMaterial.HasProperty("_BaseMap"))
            {
                _terrainMaterial.SetTexture("_BaseMap", _terrainColorMap);
            }
            renderer.sharedMaterial = _terrainMaterial;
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

            // Horizontal and vertical line segments slightly above terrain surface.
            for (int z = 0; z <= h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i0 = verts.Count;
                    verts.Add(new Vector3(x * size, SampleCornerElevation(x, z) + 0.05f, z * size));
                    verts.Add(new Vector3((x + 1) * size, SampleCornerElevation(x + 1, z) + 0.05f, z * size));
                    indices.Add(i0);
                    indices.Add(i0 + 1);
                }
            }

            for (int x = 0; x <= w; x++)
            {
                for (int z = 0; z < h; z++)
                {
                    int i0 = verts.Count;
                    verts.Add(new Vector3(x * size, SampleCornerElevation(x, z) + 0.05f, z * size));
                    verts.Add(new Vector3(x * size, SampleCornerElevation(x, z + 1) + 0.05f, (z + 1) * size));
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
            Color lineColor = new Color(1f, 1f, 1f, 0.28f);
            lineMat.color = lineColor;
            if (lineMat.HasProperty("_BaseColor")) lineMat.SetColor("_BaseColor", lineColor);
            mr.sharedMaterial = lineMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Hidden by default ("invisible square grid") until player toggles G or enters build mode.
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

            _hoverCursorRenderer = _hoverCursorObject.GetComponent<Renderer>();
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");

            _hoverMaterial = new Material(unlit);
            // Enable alpha transparency on URP Unlit.
            if (_hoverMaterial.HasProperty("_Surface"))
            {
                _hoverMaterial.SetFloat("_Surface", 1f);
                _hoverMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _hoverMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _hoverMaterial.SetInt("_ZWrite", 0);
                _hoverMaterial.renderQueue = 3000;
            }
            _hoverCursorRenderer.sharedMaterial = _hoverMaterial;
            _hoverCursorRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
                    float jitterX = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.35f;
                    float jitterZ = (float)(rng.NextDouble() - 0.5) * _grid.CellSize * 0.35f;
                    Vector3 pos = new Vector3(wx + jitterX, cell.Elevation, wz + jitterZ);

                    GameObject prop = null;
                    if (cell.ResourceNode == ResourceNodeType.Timber)
                    {
                        prop = CreatePlaceholderConifer(pos, rng);
                    }
                    else if (cell.ResourceNode == ResourceNodeType.Stone || cell.ResourceNode == ResourceNodeType.IronOre)
                    {
                        prop = CreatePlaceholderRock(pos, cell.ResourceNode == ResourceNodeType.IronOre, rng);
                    }

                    if (prop != null)
                    {
                        prop.transform.SetParent(_propsRoot, true);
                        _propInstances[cell.Coord] = prop;
                    }
                }
            }
        }

        private GameObject CreatePlaceholderConifer(Vector3 position, System.Random rng)
        {
            GameObject root = new GameObject("Tree_Placeholder");
            root.transform.position = position;
            float scale = 0.8f + (float)rng.NextDouble() * 0.55f;
            root.transform.localScale = Vector3.one * scale;
            root.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.transform.SetParent(root.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            trunk.transform.localScale = new Vector3(0.24f, 0.55f, 0.24f);
            Destroy(trunk.GetComponent<Collider>());
            trunk.GetComponent<Renderer>().sharedMaterial = _trunkMaterial;

            Material canopyMat = rng.NextDouble() < 0.5 ? _foliageDarkMaterial : _foliageLightMaterial;
            for (int tier = 0; tier < 3; tier++)
            {
                GameObject layer = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                layer.transform.SetParent(root.transform, false);
                float y = 1.15f + tier * 0.65f;
                float r = 1.05f - tier * 0.26f;
                layer.transform.localPosition = new Vector3(0f, y, 0f);
                layer.transform.localScale = new Vector3(r, 0.85f, r);
                Destroy(layer.GetComponent<Collider>());
                layer.GetComponent<Renderer>().sharedMaterial = canopyMat;
            }

            return root;
        }

        private GameObject CreatePlaceholderRock(Vector3 position, bool isIron, System.Random rng)
        {
            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rock.name = isIron ? "IronOre_Placeholder" : "Stone_Placeholder";
            rock.transform.position = position + new Vector3(0f, 0.28f, 0f);
            rock.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            float sx = 0.7f + (float)rng.NextDouble() * 0.65f;
            float sy = 0.45f + (float)rng.NextDouble() * 0.45f;
            float sz = 0.7f + (float)rng.NextDouble() * 0.65f;
            rock.transform.localScale = new Vector3(sx, sy, sz);
            Destroy(rock.GetComponent<Collider>());
            rock.GetComponent<Renderer>().sharedMaterial = isIron ? _ironMaterial : _stoneMaterial;
            return rock;
        }

        private static Color GetTerrainColor(GridCell cell)
        {
            switch (cell.Terrain)
            {
                case TerrainType.Meadow:
                    return new Color(0.32f, 0.46f, 0.22f);
                case TerrainType.ForestFloor:
                    return new Color(0.21f, 0.34f, 0.16f);
                case TerrainType.RockyGround:
                    return new Color(0.42f, 0.41f, 0.38f);
                case TerrainType.Water:
                    return new Color(0.16f, 0.36f, 0.48f);
                case TerrainType.DirtRoad:
                    return new Color(0.46f, 0.35f, 0.22f);
                case TerrainType.CobbleRoad:
                    return new Color(0.55f, 0.54f, 0.50f);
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
