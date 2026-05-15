using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Quick diagnostic tool to verify which UV channel (UV0/UV1/...) contains your authored layout.
/// Attach to any GameObject and assign a Renderer (or leave null to auto-pick on same GO).
/// Use the context menu in the Inspector to print UV bounds per submesh.
/// </summary>
[ExecuteAlways]
public class UvChannelDebugger : MonoBehaviour
{
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private bool logPerSubmesh = true;
    [SerializeField] private int[] channelsToCheck = { 0, 1 };

    [ContextMenu("Print UV Bounds")]
    public void PrintUvBounds()
    {
        Renderer r = targetRenderer != null ? targetRenderer : GetComponent<Renderer>();
        if (r == null)
        {
            Debug.LogWarning("UvChannelDebugger: No Renderer assigned/found.");
            return;
        }

        Mesh mesh = null;
        if (r is SkinnedMeshRenderer skinned)
        {
            mesh = skinned.sharedMesh;
        }
        else if (r.TryGetComponent(out MeshFilter mf))
        {
            mesh = mf.sharedMesh;
        }

        if (mesh == null)
        {
            Debug.LogWarning("UvChannelDebugger: Renderer has no mesh.");
            return;
        }

        Debug.Log($"UvChannelDebugger: '{r.gameObject.name}' mesh='{mesh.name}' subMeshes={mesh.subMeshCount}");

        for (int i = 0; i < channelsToCheck.Length; i++)
        {
            int channel = channelsToCheck[i];
            if (!TryGetUvArray(mesh, channel, out var uvs))
            {
                Debug.Log($"UvChannelDebugger: UV{channel}: <missing or empty>");
                continue;
            }

            GetUvBounds(uvs, out Vector2 minAll, out Vector2 maxAll);
            Debug.Log($"UvChannelDebugger: UV{channel} overall min={minAll} max={maxAll} size={(maxAll - minAll)}");

            if (!logPerSubmesh)
            {
                continue;
            }

            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                int[] tris = null;
                try { tris = mesh.GetTriangles(sm); }
                catch { /* ignore */ }

                if (tris == null || tris.Length == 0)
                {
                    Debug.Log($"UvChannelDebugger: UV{channel} subMesh[{sm}] <no triangles>");
                    continue;
                }

                GetUvBoundsForTriangles(uvs, tris, out Vector2 min, out Vector2 max);
                Debug.Log($"UvChannelDebugger: UV{channel} subMesh[{sm}] min={min} max={max} size={(max - min)}");
            }
        }
    }

    private bool TryGetUvArray(Mesh mesh, int channel, out Vector2[] uvs)
    {
        uvs = null;
        if (mesh == null)
        {
            return false;
        }

        // mesh.uv / uv2 are the most common; fall back to GetUVs for higher channels.
        if (channel == 0)
        {
            uvs = mesh.uv;
            return uvs != null && uvs.Length > 0;
        }

        if (channel == 1)
        {
            uvs = mesh.uv2;
            return uvs != null && uvs.Length > 0;
        }

        var list = new List<Vector2>();
        mesh.GetUVs(channel, list);
        if (list == null || list.Count == 0)
        {
            return false;
        }

        uvs = list.ToArray();
        return true;
    }

    private void GetUvBounds(Vector2[] uvs, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);

        for (int i = 0; i < uvs.Length; i++)
        {
            Vector2 uv = uvs[i];
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }
    }

    private void GetUvBoundsForTriangles(Vector2[] uvs, int[] triangles, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);

        var visited = new HashSet<int>();
        for (int i = 0; i < triangles.Length; i++)
        {
            int vi = triangles[i];
            if (vi < 0 || vi >= uvs.Length || !visited.Add(vi))
            {
                continue;
            }

            Vector2 uv = uvs[vi];
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }

        if (min.x == float.MaxValue)
        {
            min = Vector2.zero;
            max = Vector2.one;
        }
    }
}

