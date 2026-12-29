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
        static Mesh _roundedBox;
        static Mesh _unitCylinder;
        static Mesh _unitStrip;
        static Mesh _unitCone;
        static Mesh _unitQuad;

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


        /// <summary>
        /// Unit quad in the XY plane facing +Z, 1×1 centred at the origin. Used by
        /// the LEVEL 4 vehicle contact shadow and the LEVEL 8 wheel-spray motes
        /// (KI-055/KI-051), which are billboards rather than boxes.
        /// </summary>
        public static Mesh UnitQuad()
        {
            if (_unitQuad != null) return _unitQuad;
            _unitQuad = new Mesh { name = "WayfinderUnitQuad" };
            _unitQuad.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f)
            });
            _unitQuad.SetNormals(new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back
            });
            _unitQuad.SetUVs(0, new[]
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f)
            });
            _unitQuad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            _unitQuad.RecalculateBounds();
            return _unitQuad;
        }

        /// <summary>
        /// Chamfered unit cube (prompt 2: near parts get rounded/bevelled
        /// edges). Same 1 m bounds as <see cref="UnitBox"/> so instance scales
        /// carry over unchanged. Every edge is cut back by a small chamfer and
        /// every corner becomes a triangle, giving 6 faces + 12 edge bands + 8
        /// corner cuts (44 triangles) — enough to catch a highlight at arm's
        /// length on a phone screen without a high-poly mesh.
        /// </summary>
        public static Mesh RoundedUnitBox(float chamferFraction = 0.08f)
        {
            if (_roundedBox != null) return _roundedBox;
            float c = Mathf.Clamp(chamferFraction, 0.01f, 0.24f) * 0.5f;
            const float h = 0.5f;
            float i = h - c;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            AddFace(new Vector3(h, -i, -i), new Vector3(h, i, -i), new Vector3(h, i, i), new Vector3(h, -i, i), Vector3.right);
            AddFace(new Vector3(-h, -i, i), new Vector3(-h, i, i), new Vector3(-h, i, -i), new Vector3(-h, -i, -i), Vector3.left);
            AddFace(new Vector3(-i, h, -i), new Vector3(-i, h, i), new Vector3(i, h, i), new Vector3(i, h, -i), Vector3.up);
            AddFace(new Vector3(-i, -h, i), new Vector3(-i, -h, -i), new Vector3(i, -h, -i), new Vector3(i, -h, i), Vector3.down);
            AddFace(new Vector3(-i, -i, h), new Vector3(i, -i, h), new Vector3(i, i, h), new Vector3(-i, i, h), Vector3.forward);
            AddFace(new Vector3(i, -i, -h), new Vector3(-i, -i, -h), new Vector3(-i, i, -h), new Vector3(i, i, -h), Vector3.back);

            // One band per cube edge: it bridges the inset edge of one face to
            // the inset edge of the neighbouring face at 45 degrees.
            for (int axis = 0; axis < 3; axis++)
            {
                int a1 = (axis + 1) % 3;
                int a2 = (axis + 2) % 3;
                for (int s1 = -1; s1 <= 1; s1 += 2)
                for (int s2 = -1; s2 <= 1; s2 += 2)
                {
                    var normal = new Vector3(0f, 0f, 0f);
                    SetComponent(ref normal, a1, s1);
                    SetComponent(ref normal, a2, s2);
                    var a = new Vector3(0f, 0f, 0f);
                    var b = new Vector3(0f, 0f, 0f);
                    var d = new Vector3(0f, 0f, 0f);
                    var e = new Vector3(0f, 0f, 0f);
                    SetComponent(ref a, axis, -h); SetComponent(ref a, a1, s1 * h); SetComponent(ref a, a2, s2 * i);
                    SetComponent(ref b, axis, h); SetComponent(ref b, a1, s1 * h); SetComponent(ref b, a2, s2 * i);
                    SetComponent(ref d, axis, h); SetComponent(ref d, a1, s1 * i); SetComponent(ref d, a2, s2 * h);
                    SetComponent(ref e, axis, -h); SetComponent(ref e, a1, s1 * i); SetComponent(ref e, a2, s2 * h);
                    AddFace(a, b, d, e, normal);
                }
            }

            // One triangle cuts every cube corner.
            for (int s0 = -1; s0 <= 1; s0 += 2)
            for (int s1 = -1; s1 <= 1; s1 += 2)
            for (int s2 = -1; s2 <= 1; s2 += 2)
            {
                var normal = new Vector3(s0, s1, s2);
                var p0 = new Vector3(s0 * h, s1 * i, s2 * i);
                var p1 = new Vector3(s0 * i, s1 * h, s2 * i);
                var p2 = new Vector3(s0 * i, s1 * i, s2 * h);
                AddTriangle(p0, p1, p2, normal);
            }

            _roundedBox = new Mesh { name = "WayfinderRoundedUnitBox" };
            _roundedBox.SetVertices(verts.ToArray());
            _roundedBox.SetNormals(norms.ToArray());
            _roundedBox.SetUVs(0, uvs.ToArray());
            _roundedBox.SetTriangles(tris.ToArray(), 0);
            _roundedBox.RecalculateBounds();
            return _roundedBox;

            void AddFace(Vector3 a, Vector3 b, Vector3 c3, Vector3 d, Vector3 normal)
            {
                normal = normal.normalized;
                // Auto-correct winding so the visible side matches the flat normal.
                if (Vector3.Dot(Vector3.Cross(b - a, c3 - a), normal) < 0f)
                {
                    var swap = b;
                    b = d;
                    d = swap;
                }
                int baseIndex = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c3); verts.Add(d);
                for (int k = 0; k < 4; k++) norms.Add(normal);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
                tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
            }

            void AddTriangle(Vector3 a, Vector3 b, Vector3 c3, Vector3 normal)
            {
                normal = normal.normalized;
                if (Vector3.Dot(Vector3.Cross(b - a, c3 - a), normal) < 0f)
                {
                    var swap = b;
                    b = c3;
                    c3 = swap;
                }
                int baseIndex = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c3);
                for (int k = 0; k < 3; k++) norms.Add(normal);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0.5f, 1f));
                tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
            }
        }

        static void SetComponent(ref Vector3 v, int axis, float value)
        {
            if (axis == 0) v.x = value;
            else if (axis == 1) v.y = value;
            else v.z = value;
        }

        /// <summary>Unit cylinder: radius 0.5, height 1, centred, axis = +Y.
        /// Pipes, lamp posts and bollards read as round at any distance.</summary>
        public static Mesh UnitCylinder(int segments = 12)
        {
            if (_unitCylinder != null) return _unitCylinder;
            if (segments < 3) segments = 3;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * 0.5f;
                float cz = Mathf.Sin(a) * 0.5f;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(new Vector3(cx, -0.5f, cz));
                verts.Add(new Vector3(cx, 0.5f, cz));
                norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2(i / (float)segments, 0f));
                uvs.Add(new Vector2(i / (float)segments, 1f));
                if (i > 0)
                {
                    int b = verts.Count - 2;
                    tris.Add(b - 2); tris.Add(b); tris.Add(b + 1);
                    tris.Add(b - 2); tris.Add(b + 1); tris.Add(b - 1);
                }
            }

            _unitCylinder = new Mesh { name = "WayfinderUnitCylinder" };
            _unitCylinder.SetVertices(verts.ToArray());
            _unitCylinder.SetNormals(norms.ToArray());
            _unitCylinder.SetUVs(0, uvs.ToArray());
            _unitCylinder.SetTriangles(tris.ToArray(), 0);
            _unitCylinder.RecalculateBounds();
            return _unitCylinder;
        }

        /// <summary>Unit strip: 0.06 m square section running along +Y, centred,
        /// for cables between lamp posts and overhead wires.</summary>
        public static Mesh UnitStrip(float thickness = 0.06f)
        {
            if (_unitStrip != null) return _unitStrip;
            float t = Mathf.Clamp(thickness, 0.01f, 0.5f) * 0.5f;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // Four side faces of a thin box (no caps needed for a wire).
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int baseIndex = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                for (int i = 0; i < 4; i++) norms.Add(n);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
                tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
            }

            Face(new Vector3(t, -0.5f, -t), new Vector3(t, 0.5f, -t), new Vector3(t, 0.5f, t), new Vector3(t, -0.5f, t), Vector3.right);
            Face(new Vector3(-t, -0.5f, t), new Vector3(-t, 0.5f, t), new Vector3(-t, 0.5f, -t), new Vector3(-t, -0.5f, -t), Vector3.left);
            Face(new Vector3(-t, -0.5f, t), new Vector3(t, -0.5f, t), new Vector3(t, 0.5f, t), new Vector3(-t, 0.5f, t), Vector3.forward);
            Face(new Vector3(t, -0.5f, -t), new Vector3(-t, -0.5f, -t), new Vector3(-t, 0.5f, -t), new Vector3(t, 0.5f, -t), Vector3.back);

            _unitStrip = new Mesh { name = "WayfinderUnitStrip" };
            _unitStrip.SetVertices(verts.ToArray());
            _unitStrip.SetNormals(norms.ToArray());
            _unitStrip.SetUVs(0, uvs.ToArray());
            _unitStrip.SetTriangles(tris.ToArray(), 0);
            _unitStrip.RecalculateBounds();
            return _unitStrip;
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
