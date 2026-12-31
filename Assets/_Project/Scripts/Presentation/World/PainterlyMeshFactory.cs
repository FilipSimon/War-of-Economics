using System.Collections.Generic;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Builds clean, faceted stylized meshes (tapered trunks, flared spruce cones, painterly oak canopies,
    /// angular medieval boulders) shared across all props so placeholder visuals already match
    /// the warm painterly medieval direction instead of raw Unity primitive spheres.
    /// </summary>
    public static class PainterlyMeshFactory
    {
        public static Mesh CreateTaperedCylinder(float bottomRadius, float topRadius, float height, int sides = 7)
        {
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;

                Vector3 b0 = new Vector3(Mathf.Cos(a0) * bottomRadius, 0f, Mathf.Sin(a0) * bottomRadius);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * bottomRadius, 0f, Mathf.Sin(a1) * bottomRadius);
                Vector3 t0 = new Vector3(Mathf.Cos(a0) * topRadius, height, Mathf.Sin(a0) * topRadius);
                Vector3 t1 = new Vector3(Mathf.Cos(a1) * topRadius, height, Mathf.Sin(a1) * topRadius);

                int idx = verts.Count;
                verts.Add(b0);
                verts.Add(t0);
                verts.Add(t1);
                verts.Add(b1);

                tris.Add(idx + 0);
                tris.Add(idx + 1);
                tris.Add(idx + 2);
                tris.Add(idx + 0);
                tris.Add(idx + 2);
                tris.Add(idx + 3);
            }

            Mesh mesh = new Mesh { name = "TaperedTrunk" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh CreateStylizedCone(float radius, float height, int sides = 7, float jagAmount = 0.08f)
        {
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            Vector3 apex = new Vector3(0f, height, 0f);
            Vector3 bottomCenter = Vector3.zero;

            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float r = radius * (1f + ((i % 2 == 0) ? jagAmount : -jagAmount * 0.6f));
                ring[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }

            for (int i = 0; i < sides; i++)
            {
                Vector3 p0 = ring[i];
                Vector3 p1 = ring[(i + 1) % sides];

                int sideIdx = verts.Count;
                verts.Add(p0);
                verts.Add(apex);
                verts.Add(p1);
                tris.Add(sideIdx);
                tris.Add(sideIdx + 1);
                tris.Add(sideIdx + 2);

                int capIdx = verts.Count;
                verts.Add(bottomCenter);
                verts.Add(p0);
                verts.Add(p1);
                tris.Add(capIdx);
                tris.Add(capIdx + 1);
                tris.Add(capIdx + 2);
            }

            Mesh mesh = new Mesh { name = "StylizedSpruceCone" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Creates a flat-shaded displaced icosahedron suitable for painterly deciduous foliage clusters
        /// or angular medieval rock boulders.
        /// </summary>
        public static Mesh CreateFacetedBlob(float radius, float irregularity, int seed, float verticalScale = 1f)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts = new Vector3[]
            {
                new Vector3(-1,  t,  0).normalized,
                new Vector3( 1,  t,  0).normalized,
                new Vector3(-1, -t,  0).normalized,
                new Vector3( 1, -t,  0).normalized,
                new Vector3( 0, -1,  t).normalized,
                new Vector3( 0,  1,  t).normalized,
                new Vector3( 0, -1, -t).normalized,
                new Vector3( 0,  1, -t).normalized,
                new Vector3( t,  0, -1).normalized,
                new Vector3( t,  0,  1).normalized,
                new Vector3(-t,  0, -1).normalized,
                new Vector3(-t,  0,  1).normalized
            };

            int[] baseTris = new int[]
            {
                0,11,5,  0,5,1,  0,1,7,  0,7,10,  0,10,11,
                1,5,9,   5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4,   3,4,2,  3,2,6,  3,6,8,   3,8,9,
                4,9,5,   2,4,11, 6,2,10, 8,6,7,   9,8,1
            };

            // Subdivide once for richer painterly silhouette (80 flat facets).
            List<Vector3> subVerts = new List<Vector3>(baseVerts);
            Dictionary<long, int> midpointCache = new Dictionary<long, int>();
            List<int> subTris = new List<int>(baseTris.Length * 4);

            for (int i = 0; i < baseTris.Length; i += 3)
            {
                int a = baseTris[i];
                int b = baseTris[i + 1];
                int c = baseTris[i + 2];

                int ab = GetMidpoint(a, b, subVerts, midpointCache);
                int bc = GetMidpoint(b, c, subVerts, midpointCache);
                int ca = GetMidpoint(c, a, subVerts, midpointCache);

                subTris.Add(a);  subTris.Add(ab); subTris.Add(ca);
                subTris.Add(b);  subTris.Add(bc); subTris.Add(ab);
                subTris.Add(c);  subTris.Add(ca); subTris.Add(bc);
                subTris.Add(ab); subTris.Add(bc); subTris.Add(ca);
            }

            System.Random rng = new System.Random(seed);
            for (int i = 0; i < subVerts.Count; i++)
            {
                float displace = 1f + (float)(rng.NextDouble() * 2.0 - 1.0) * irregularity;
                Vector3 v = subVerts[i] * (radius * displace);
                v.y *= verticalScale;
                subVerts[i] = v;
            }

            // Duplicate vertices per triangle for crisp painterly flat-shaded facets.
            Vector3[] flatVerts = new Vector3[subTris.Count];
            int[] flatTris = new int[subTris.Count];
            for (int i = 0; i < subTris.Count; i++)
            {
                flatVerts[i] = subVerts[subTris[i]];
                flatTris[i] = i;
            }

            Mesh mesh = new Mesh { name = "FacetedPainterlyBlob" };
            mesh.vertices = flatVerts;
            mesh.triangles = flatTris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int GetMidpoint(int i0, int i1, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long low = i0 < i1 ? i0 : i1;
            long high = i0 < i1 ? i1 : i0;
            long key = (low << 32) | (uint)high;

            if (cache.TryGetValue(key, out int existing))
            {
                return existing;
            }

            Vector3 mid = ((verts[i0] + verts[i1]) * 0.5f).normalized;
            int idx = verts.Count;
            verts.Add(mid);
            cache[key] = idx;
            return idx;
        }
    }
}
