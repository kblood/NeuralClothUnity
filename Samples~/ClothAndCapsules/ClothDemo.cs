// SPDX-License-Identifier: Apache-2.0
// Original procedural mesh coordinates generated below are dedicated to CC0-1.0.
using UnityEngine;
using NeuralCloth.Unity;

namespace NeuralCloth.Samples
{
    public sealed class ClothDemo : MonoBehaviour
    {
        public ClothQuality quality = ClothQuality.High;
        private GameObject cloth, obstacle;
        private Mesh ownedMesh;
        private Material clothMaterial, obstacleMaterial;
        private NeuralClothComponent simulation;
        public NeuralClothComponent Simulation => simulation;
        private void Start()
        {
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Capsule); obstacle.name = "Animated capsule";
            obstacle.transform.position = new Vector3(0, 0.9f, 0.08f); obstacle.transform.localScale = new Vector3(0.42f, 0.5f, 0.42f);
            cloth = new GameObject("CC0 demonstration cape"); cloth.SetActive(false);
            var filter = cloth.AddComponent<MeshFilter>(); var renderer = cloth.AddComponent<MeshRenderer>();
            ownedMesh = MakeMesh(17, 21); filter.sharedMesh = ownedMesh;
            var shader = Resources.Load<Shader>("NeuralCloth/Fallback");
            if (!shader) throw new System.InvalidOperationException("Missing NeuralCloth/Fallback shader resource.");
            clothMaterial = new Material(shader); clothMaterial.SetColor("_BaseColor", new Color(0.12f, 0.35f, 0.65f));
            renderer.sharedMaterial = clothMaterial;
            obstacleMaterial = new Material(shader); obstacleMaterial.SetColor("_BaseColor", new Color(.6f, .65f, .7f));
            obstacle.GetComponent<Renderer>().sharedMaterial = obstacleMaterial;
            simulation = cloth.AddComponent<NeuralClothComponent>(); simulation.quality = quality;
            simulation.colliders = new[] { obstacle.GetComponent<CapsuleCollider>() }; cloth.SetActive(true);
        }
        public static Mesh MakeMesh(int nx, int ny)
        {
            var vertices = new Vector3[nx * ny]; var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length]; var triangles = new int[(nx - 1) * (ny - 1) * 6];
            for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++)
            {
                int i = y * nx + x; float u = x / (float)(nx - 1), v = y / (float)(ny - 1);
                vertices[i] = new Vector3((u - 0.5f) * (0.65f + v * 0.45f), 1.8f - 1.45f * v, -0.15f - 0.08f * Mathf.Cos(u * Mathf.PI * 2));
                colors[i] = y == 0 ? Color.red : Color.black; uv[i] = new Vector2(u, v);
            }
            int t = 0;
            for (int y = 0; y < ny - 1; y++) for (int x = 0; x < nx - 1; x++)
            {
                int a = y * nx + x;
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = a + nx;
                triangles[t++] = a + 1; triangles[t++] = a + nx + 1; triangles[t++] = a + nx;
            }
            var mesh = new Mesh { name = "CC0 procedural cape", vertices = vertices, triangles = triangles, colors = colors, uv = uv };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        private void Update()
        {
            if (!cloth || !obstacle || !simulation) return;
            cloth.transform.position = new Vector3(0.1f * Mathf.Sin(Time.time * 2), 0, 0);
            obstacle.transform.position = new Vector3(0.18f * Mathf.Sin(Time.time * 1.7f), 0.9f, -0.13f + 0.15f * Mathf.Sin(Time.time));
            if (simulation.quality != quality) simulation.quality = quality;
        }
        private void OnDestroy()
        {
            if (simulation) simulation.enabled = false;
            if (cloth) Destroy(cloth); if (obstacle) Destroy(obstacle);
            if (ownedMesh) Destroy(ownedMesh); if (clothMaterial) Destroy(clothMaterial); if (obstacleMaterial) Destroy(obstacleMaterial);
        }
    }
}
