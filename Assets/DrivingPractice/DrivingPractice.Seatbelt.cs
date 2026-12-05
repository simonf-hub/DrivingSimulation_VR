using System.Collections.Generic;
using UnityEngine;

namespace BCRoot
{
    // The beaver wears a lap belt, like on a plane: across the top of its thighs and under the belly, with a silver buckle
    // in the middle. Built once in code over the beaver's rest pose. The strap runs along the crease where the belly
    // meets the thighs; at each point it is cast onto the body (feet, hands and arms left out) and lifted a few
    // millimetres, so it lies on the body. Both ends drop down beside the hips toward the seat. It is a child of the beaver, so it breathes with it; only the neck
    // animates (nod, head shake), far from the belt.
    // Positions are in the beaver model's own space (it faces +Z, its right, the door side, is +X; about 1 unit tall).
    public sealed partial class DrivingPractice
    {
        static readonly Color BeltGrey = new(.24f, .25f, .28f), BuckleSilver = new(.72f, .74f, .78f);
        const float BeltWidth = .075f, BeltLift = .016f; // model units (x .6 in the car): about 4.5 cm wide, 1 cm off the body
        const float LapHalfWidth = .2f; // the thigh tops, either side of the middle
        // Bones left out of the surface: feet, hands and arms (they stand clear of the lap; the belt goes behind or under them).
        static readonly string[] NotLap = { "joint17", "joint18", "joint29", "joint30", "joint19", "joint20", "joint21", "joint22",
            "joint23", "joint24", "joint25", "joint26", "joint4", "joint32", "joint11", "joint12", "joint13" };

        Mesh seatbeltMesh;

        void CreateSeatbelt()
        {
            var skin = beaver.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!skin) return;
            var baked = new Mesh();
            skin.BakeMesh(baked, true);
            var toModel = beaver.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var vertices = baked.vertices;
            for (var i = 0; i < vertices.Length; i++) vertices[i] = toModel.MultiplyPoint3x4(vertices[i]);
            var weights = skin.sharedMesh.boneWeights;
            var bones = skin.bones;
            bool Lap(int i) => System.Array.IndexOf(NotLap, bones[weights[i].boneIndex0].name) < 0 && vertices[i].y < .45f;
            var all = baked.triangles;
            var lap = new List<int>();
            for (var t = 0; t < all.Length; t += 3)
                if (Lap(all[t]) && Lap(all[t + 1]) && Lap(all[t + 2])) lap.AddRange(new[] { all[t], all[t + 1], all[t + 2] });
            Destroy(baked);
            var tris = lap.ToArray();

            // How far out along `outward` the lap's surface is from `point` (cast inward from well outside); NaN on a miss.
            float SurfaceAt(Vector3 point, Vector3 outward)
            {
                var o = point + outward * .4f;
                var dir = -outward;
                var best = float.MaxValue;
                for (var t = 0; t < tris.Length; t += 3)
                {
                    var a = vertices[tris[t]];
                    var e1 = vertices[tris[t + 1]] - a;
                    var e2 = vertices[tris[t + 2]] - a;
                    var p = Vector3.Cross(dir, e2);
                    var det = Vector3.Dot(e1, p);
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    var inv = 1f / det;
                    var s = o - a;
                    var u = Vector3.Dot(s, p) * inv;
                    if (u < 0f || u > 1f) continue;
                    var q = Vector3.Cross(s, e1);
                    var v = Vector3.Dot(dir, q) * inv;
                    if (v < 0f || u + v > 1f) continue;
                    var d = Vector3.Dot(e2, q) * inv;
                    if (d > 0f && d < best) best = d;
                }
                return best == float.MaxValue ? float.NaN : .4f - best;
            }

            // The path across the lap at x: along the crease where the belly meets the thighs, facing forward and a little
            // up, so it lies on the thighs and under the belly (the feet, left out of the surface, stand in front of it).
            (Vector3 point, Vector3 outward) PathAt(float x) => (new Vector3(x, .27f, .1f), new Vector3(0f, .3f, 1f).normalized);

            const int samples = 32;
            var rows = new List<(Vector3 left, Vector3 right)>();
            var lifts = new float[samples + 1];
            var frames = new (Vector3 point, Vector3 outward, Vector3 across)[samples + 1];
            for (var i = 0; i <= samples; i++)
            {
                var x = Mathf.Lerp(LapHalfWidth, -LapHalfWidth, i / (float)samples);
                var (point, outward) = PathAt(x);
                var along = (PathAt(x - .01f).point - PathAt(x + .01f).point).normalized;
                var across = Vector3.Cross(outward, along).normalized * (BeltWidth * .5f);
                var left = SurfaceAt(point - across, outward);
                var right = SurfaceAt(point + across, outward);
                // Both edges at whichever surface stands out more, so the strap never cuts into the higher side; a miss
                // (the gap between the legs) bridges straight across.
                lifts[i] = float.IsNaN(left) ? right : float.IsNaN(right) ? left : Mathf.Max(left, right);
                frames[i] = (point, outward, across);
            }
            for (var i = 0; i <= samples; i++)
            {
                // Taut: smoothed along the strap, never below the body under it; gaps take their neighbours' height.
                float sum = 0f;
                var n = 0;
                for (var j = Mathf.Max(0, i - 3); j <= Mathf.Min(samples, i + 3); j++)
                    if (!float.IsNaN(lifts[j])) { sum += lifts[j]; n++; }
                var lift = n == 0 ? 0f : sum / n;
                if (!float.IsNaN(lifts[i])) lift = Mathf.Max(lift, lifts[i]);
                var (point, outward, across) = frames[i];
                var at = point + outward * (lift + BeltLift);
                rows.Add((at - across, at + across));
            }

            // Both ends drop down beside the hips toward the seat.
            (Vector3, Vector3) Drop((Vector3 left, Vector3 right) end, float side)
            {
                var down = new Vector3(side * .03f, -.08f, -.04f);
                return (end.left + down, end.right + down);
            }
            rows.Insert(0, Drop(rows[0], 1f));
            rows.Add(Drop(rows[rows.Count - 1], -1f));

            var positions = new List<Vector3>();
            var indices = new List<int>();
            foreach (var (left, right) in rows)
            {
                positions.Add(left);
                positions.Add(right);
            }
            for (var i = 0; i < rows.Count - 1; i++)
            {
                var k = i * 2;
                indices.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
            }

            // One face out, a copy facing in (own vertices, so normals don't cancel): no gap shows from any side.
            seatbeltMesh = new Mesh { name = "Beaver seatbelt" };
            seatbeltMesh.SetVertices(positions);
            seatbeltMesh.SetTriangles(indices, 0);
            seatbeltMesh.RecalculateNormals();
            var mid = rows[rows.Count / 2];
            var midOutward = PathAt(0f).outward;
            var normals = new List<Vector3>(seatbeltMesh.normals);
            if (Vector3.Dot(normals[rows.Count], midOutward) < 0f) // facing into the body: flip the winding
            {
                for (var t = 0; t < indices.Count; t += 3) (indices[t + 1], indices[t + 2]) = (indices[t + 2], indices[t + 1]);
                seatbeltMesh.SetTriangles(indices, 0);
                seatbeltMesh.RecalculateNormals();
                normals = new List<Vector3>(seatbeltMesh.normals);
            }
            var count = positions.Count;
            for (var i = 0; i < count; i++) normals.Add(-normals[i]);
            positions.AddRange(new List<Vector3>(positions));
            var faces = new List<int>(indices);
            for (var t = 0; t < indices.Count; t += 3)
                faces.AddRange(new[] { indices[t] + count, indices[t + 2] + count, indices[t + 1] + count });
            seatbeltMesh.SetVertices(positions);
            seatbeltMesh.SetNormals(normals);
            seatbeltMesh.SetTriangles(faces, 0);
            seatbeltMesh.RecalculateBounds();
            var belt = new GameObject("Seatbelt");
            belt.transform.SetParent(beaver, false);
            belt.AddComponent<MeshFilter>().sharedMesh = seatbeltMesh;
            var beltRenderer = belt.AddComponent<MeshRenderer>();
            beltRenderer.sharedMaterial = Surface(BeltGrey);
            beltRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Buckle: a small silver plate on the strap, in the middle, lying with it.
            var centre = (mid.left + mid.right) * .5f;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(plate.GetComponent<Collider>());
            plate.name = "Seatbelt buckle";
            plate.transform.SetParent(beaver, false);
            plate.transform.localRotation = Quaternion.LookRotation(midOutward, Vector3.up);
            plate.transform.localPosition = centre + midOutward * .01f;
            plate.transform.localScale = new Vector3(.09f, .055f, .018f);
            var silver = Surface(BuckleSilver);
            silver.SetFloat("_Metallic", .7f);
            silver.SetFloat("_Smoothness", .55f);
            var plateRenderer = plate.GetComponent<MeshRenderer>();
            plateRenderer.sharedMaterial = silver;
            plateRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void DestroySeatbelt()
        {
            if (seatbeltMesh) Destroy(seatbeltMesh);
        }
    }
}
