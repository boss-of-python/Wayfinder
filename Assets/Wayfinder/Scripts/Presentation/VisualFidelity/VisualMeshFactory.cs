using System.Collections.Generic;
using UnityEngine;

namespace Wayfinder.Presentation
{
    /// <summary>Generated unit meshes for the LEVEL 1 instanced view and the
    /// LEVEL 7 light cones, so the scatter plan renders even before real part
    /// meshes are authored. Units are metres before instance scaling:
    /// box = 1×1×1 centred at the origin; cone = apex at the origin extending
    /// along +Z to z=1 with radius 1 (uv.y runs 0 at the apex to 1 at the base).</summary>
    public static class VisualMeshFactory
    {
        static Mesh _unitBox;
        static Mesh _unitCone;

        public static Mesh UnitBox()
        {
            if (_unitBox != null) return _unitBox;
            // Six faces, outward normals, centred unit cube.
            float[][] faces =
            {
                // +X
                new float[] { 0.5f, -0.5f, -0.5f,  0.5f, 0.5f, -0.5f,  0.5f, 0.5f, 0.5f,  0.5f, -0.5f, 0.5f },
                // -X
                new float[] { -0.5f, -0.5f, 0.5f,  -0.5f, 0.5f, 0.5f,  -0.5f, 0.5f, -0.5f,  -0.5f, -0.5f, -0.5f },
                // +Y
                new float[] { -0.5f, 0.5f, -0.5f,  -0.5f, 0.5f, 0.5f,  0.5f, 0.5f, 0.5f,  0.5f, 0.5f, -0.5f },
                // -Y
                new float[] { -0.5f, -0.5f, 0.5f,  -0.5f, -0.5f, -0.5f,  0.5f, -0.5f, -0.5f,  0.5f, -0.5f, 0.5f },
                // +Z
                new float[] { -0.5f, -0.5f, 0.5f,  0.5f, -0.5f, 0.5f,  0.5f, 0.5f, 0.5f,  -0.5f, 0.5f, 0.5f },
                // -Z
                new float[] { 0.5f, -0.5f, -0.5f,  -0.5f, -0.5f, -0.5f,  -0.5f, 0.5f, -0.5f,  0.5f, 0.5f, -0.5f },
            };
            float[][] normals =
            {
                new float[] { 1, 0, 0 }, new float[] { -1, 0, 0 }, new float[] { 0, 1, 0 },
                new float[] { 0, -1, 0 }, new float[] { 0, 0, 1 }, new float[] { 0, 0, -1 },
            };

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int[] cornerOrder = { 0, 1, 2, 0, 2, 3 };
            Vector2[] cornerUv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int f = 0; f < 6; f++)
            {
                int baseIndex = verts.Count;
                for (int c = 0; c < 4; c++)
                {
                    verts.Add(new Vector3(faces[f][c * 3], faces[f][c * 3 + 1], faces[f][c * 3 + 2]));
                    norms.Add(new Vector3(normals[f][0], normals[f][1], normals[f][2]));
                    uvs.Add(cornerUv[c]);
                }
                for (int k = 0; k < 6; k++) tris.Add(baseIndex + cornerOrder[k]);
            }

            _unitBox = new Mesh { name = "WayfinderUnitBox" };
            _unitBox.SetVertices(verts.ToArray());
            _unitBox.SetNormals(norms.ToArray());
            _unitBox.SetUVs(0, uvs.ToArray());
            _unitBox.SetTriangles(tris.ToArray(), 0);
            _unitBox.RecalculateBounds();
            return _unitBox;
        }

        public static Mesh UnitCone(int segments = 16)
        {
            if (_unitCone != null) return _unitCone;
            if (segments < 3) segments = 3;
            var verts = new List<Vector3> { Vector3.zero };
            var norms = new List<Vector3> { new Vector3(0, 0, -1) };
            var uvs = new List<Vector2> { new Vector2(0.5f, 0f) };
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float cx = Mathf.Cos(a);
                float cy = Mathf.Sin(a);
                verts.Add(new Vector3(cx, cy, 1f));
                norms.Add(new Vector3(cx, cy, 0f).normalized);
                uvs.Add(new Vector2(i / (float)segments, 1f));
                if (i > 0)
                {
                    int rimPrev = i;       // vertex index of previous rim point (apex is 0, rim starts at 1)
                    int rimCur = i + 1;
                    tris.Add(0);
                    tris.Add(rimCur);
                    tris.Add(rimPrev);
                }
            }
            _unitCone = new Mesh { name = "WayfinderUnitCone" };
            _unitCone.SetVertices(verts.ToArray());
            _unitCone.SetNormals(norms.ToArray());
            _unitCone.SetUVs(0, uvs.ToArray());
            _unitCone.SetTriangles(tris.ToArray(), 0);
            _unitCone.RecalculateBounds();
            return _unitCone;
        }
    }
}
