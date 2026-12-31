using System.Collections.Generic;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Helper for creating crisp 2.5D camera-aligned painted sprites in Unity URP
    /// with shared bottom-anchored meshes, cached materials, and real-time ground shadows.
    /// </summary>
    public static class IsometricSpriteUtility
    {
        public static readonly Quaternion IsometricSpriteRotation = Quaternion.Euler(35.264f, 45f, 0f);

        private static Mesh _bottomPivotQuad;
        private static Mesh _diamondBaseQuad;
        private static Shader _spriteShader;
        private static Shader _ghostShader;
        private static readonly Dictionary<string, Texture2D> _textureCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> _sharedMaterialCache = new Dictionary<string, Material>();

        public static Mesh GetBottomPivotQuad()
        {
            if (_bottomPivotQuad != null) return _bottomPivotQuad;
            _bottomPivotQuad = CreateAnchoredQuad("IsoBottomPivotQuad", bottomOffsetNormalized: 0f);
            return _bottomPivotQuad;
        }

        /// <summary>
        /// Quad anchored slightly below its visual bottom (14%) so isometric diamond building bases
        /// center naturally over their square grid footprints.
        /// </summary>
        public static Mesh GetBuildingDiamondQuad()
        {
            if (_diamondBaseQuad != null) return _diamondBaseQuad;
            _diamondBaseQuad = CreateAnchoredQuad("IsoDiamondBaseQuad", bottomOffsetNormalized: -0.14f);
            return _diamondBaseQuad;
        }

        public static Texture2D LoadTexture(string resourcesPath)
        {
            if (string.IsNullOrEmpty(resourcesPath)) return null;
            if (_textureCache.TryGetValue(resourcesPath, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            Texture2D tex = Resources.Load<Texture2D>(resourcesPath);
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                _textureCache[resourcesPath] = tex;
            }
            return tex;
        }

        public static Material GetSharedSpriteMaterial(string resourcesPath)
        {
            if (_sharedMaterialCache.TryGetValue(resourcesPath, out Material existing) && existing != null)
            {
                return existing;
            }

            Material mat = CreateInstanceSpriteMaterial(resourcesPath);
            if (mat != null)
            {
                _sharedMaterialCache[resourcesPath] = mat;
            }
            return mat;
        }

        public static Material CreateInstanceSpriteMaterial(string resourcesPath)
        {
            Texture2D tex = LoadTexture(resourcesPath);
            if (tex == null) return null;

            if (_spriteShader == null)
            {
                _spriteShader = Shader.Find("Custom/IsometricSpriteURP");
                if (_spriteShader == null) _spriteShader = Resources.Load<Shader>("Shaders/IsometricSpriteURP");
                if (_spriteShader == null) _spriteShader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            Material mat = new Material(_spriteShader)
            {
                name = $"IsoSpriteMat_{resourcesPath}"
            };
            mat.mainTexture = tex;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.35f);
            if (mat.HasProperty("_BuildProgress")) mat.SetFloat("_BuildProgress", 1.0f);
            return mat;
        }

        public static Material CreateTransparentGhostMaterial(string resourcesPath)
        {
            Texture2D tex = LoadTexture(resourcesPath);
            if (_ghostShader == null)
            {
                _ghostShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (_ghostShader == null) _ghostShader = Shader.Find("Unlit/Transparent");
            }

            Material mat = new Material(_ghostShader)
            {
                name = $"IsoGhostMat_{resourcesPath}"
            };
            if (tex != null)
            {
                mat.mainTexture = tex;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            }
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3008;
            }
            return mat;
        }

        public static GameObject CreateSpriteCard(
            string name,
            Transform parent,
            string resourcesPath,
            float worldWidth,
            bool useBuildingDiamondAnchor,
            bool sharedMaterial,
            bool castShadows,
            out Material usedMaterial)
        {
            Texture2D tex = LoadTexture(resourcesPath);
            float aspect = (tex != null && tex.width > 0) ? (tex.height / (float)tex.width) : 1f;
            float worldHeight = worldWidth * aspect;

            usedMaterial = sharedMaterial
                ? GetSharedSpriteMaterial(resourcesPath)
                : CreateInstanceSpriteMaterial(resourcesPath);

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = IsometricSpriteRotation;
            go.transform.localScale = new Vector3(worldWidth, worldHeight, 1f);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = useBuildingDiamondAnchor ? GetBuildingDiamondQuad() : GetBottomPivotQuad();

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (usedMaterial != null)
            {
                mr.sharedMaterial = usedMaterial;
            }
            mr.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            return go;
        }

        private static Mesh CreateAnchoredQuad(string meshName, float bottomOffsetNormalized)
        {
            float y0 = bottomOffsetNormalized;
            float y1 = 1f + bottomOffsetNormalized;

            Mesh mesh = new Mesh { name = meshName };
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, y0, 0f),
                new Vector3( 0.5f, y0, 0f),
                new Vector3(-0.5f, y1, 0f),
                new Vector3( 0.5f, y1, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
