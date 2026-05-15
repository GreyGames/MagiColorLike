using UnityEngine;
using System.Collections.Generic;
using System;

public class BodyPartTarget : MonoBehaviour
{
    [Serializable]
    private struct MaterialUvRect
    {
        public int materialSlot;
        public Vector2 min;
        public Vector2 size;
    }

    [SerializeField] private BodyPartId id = BodyPartId.Head;
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private int materialIndex = 0;
    [SerializeField] private int[] materialIndices;
    [SerializeField] private string customBaseTextureProperty = "_BaseTexture";
    [SerializeField] private string baseMapProperty = "_BaseMap";
    [SerializeField] private string fallbackProperty = "_MainTex";
    [SerializeField] private string uvOffsetProperty = "_UV_Offset";
    [SerializeField] private string uvTilingProperty = "_UV_Tiling";
    [SerializeField] private bool flattenTransparencyToWhite = true;
    [SerializeField] private bool useUvNormalization = false;
    [SerializeField] private bool bakeImageIntoUvRect = true;
    [SerializeField] private bool preferRuntimeUvRect = true;
    [SerializeField] private MaterialUvRect[] bakedUvRectsByMaterialSlot;

    public BodyPartId Id => id;

    private Material[] runtimeMaterials;
    private Texture[] originalTextures;
    private Vector4[] originalUvOffsets;
    private Vector4[] originalUvTilings;
    private Color[] originalBaseColors;
    private Color[] originalColors;
    private Vector2[] normalizedTextureScales;
    private Vector2[] normalizedTextureOffsets;
    private Vector2[] uvRectMins;
    private Vector2[] uvRectSizes;
    private bool isInitialized;

    private void Awake()
    {
        Initialize();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        BakeUvRectsInEditor();
    }

    [ContextMenu("Rebake UV Rects")]
    private void RebakeUvRects()
    {
        BakeUvRectsInEditor();
    }

    private void BakeUvRectsInEditor()
    {
        if (targetRenderer == null)
        {
            return;
        }

        Material[] sharedMaterials = targetRenderer.sharedMaterials;
        if (sharedMaterials == null || sharedMaterials.Length == 0)
        {
            return;
        }

        List<MaterialUvRect> baked = new List<MaterialUvRect>();
        for (int materialSlot = 0; materialSlot < sharedMaterials.Length; materialSlot++)
        {
            if (!GetSubMeshUvRect(materialSlot, out Vector2 min, out Vector2 size))
            {
                continue;
            }

            baked.Add(new MaterialUvRect
            {
                materialSlot = materialSlot,
                min = min,
                size = size
            });
        }

        bakedUvRectsByMaterialSlot = baked.ToArray();
    }
#endif

    public void Apply(Texture2D texture)
    {
        if (texture == null)
        {
            Debug.LogWarning("BodyPartTarget: Texture is null.");
            return;
        }

        if (!Initialize())
        {
            return;
        }

        try
        {
            Texture2D readableTexture = EnsureReadableTexture(texture);
            Texture2D preparedTexture = flattenTransparencyToWhite ? FlattenTransparency(readableTexture) : readableTexture;
            if (preparedTexture != null)
            {
                // Clamp avoids UV edge wrapping artifacts (especially when UV islands touch the texture border).
                preparedTexture.wrapMode = TextureWrapMode.Clamp;
                preparedTexture.filterMode = FilterMode.Bilinear;
            }
            SetTexture(preparedTexture != null ? preparedTexture : texture);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetTexture(texture);
        }
    }

    public void Clear()
    {
        if (!Initialize())
        {
            return;
        }

        for (int i = 0; i < originalTextures.Length; i++)
        {
            RestoreMaterial(runtimeMaterials[i], i);
        }
    }

    private bool Initialize()
    {
        if (isInitialized)
        {
            return true;
        }

        if (targetRenderer == null)
        {
            Debug.LogWarning("BodyPartTarget: Target renderer is not assigned.");
            return false;
        }

        if (!targetRenderer.gameObject.scene.IsValid())
        {
            Debug.LogWarning("BodyPartTarget: Target renderer must reference a scene object, not a prefab asset.");
            return false;
        }

        Material[] materials = targetRenderer.materials;
        if (materials == null || materials.Length == 0)
        {
            Debug.LogWarning("BodyPartTarget: Renderer has no materials.");
            return false;
        }

        int[] resolvedIndices = ResolveMaterialIndices(materials.Length);
        runtimeMaterials = new Material[resolvedIndices.Length];
        originalTextures = new Texture[resolvedIndices.Length];
        originalUvOffsets = new Vector4[resolvedIndices.Length];
        originalUvTilings = new Vector4[resolvedIndices.Length];
        originalBaseColors = new Color[resolvedIndices.Length];
        originalColors = new Color[resolvedIndices.Length];
        normalizedTextureScales = new Vector2[resolvedIndices.Length];
        normalizedTextureOffsets = new Vector2[resolvedIndices.Length];
        uvRectMins = new Vector2[resolvedIndices.Length];
        uvRectSizes = new Vector2[resolvedIndices.Length];

        for (int i = 0; i < resolvedIndices.Length; i++)
        {
            int materialSlot = resolvedIndices[i];
            Material runtimeMaterial = materials[materialSlot];
            if (runtimeMaterial == null)
            {
                Debug.LogWarning("BodyPartTarget: Material slot is null.");
                return false;
            }

            runtimeMaterials[i] = runtimeMaterial;
            originalTextures[i] = GetTexture(runtimeMaterial);
            originalUvOffsets[i] = runtimeMaterial.HasProperty(uvOffsetProperty)
                ? runtimeMaterial.GetVector(uvOffsetProperty)
                : Vector4.zero;
            originalUvTilings[i] = runtimeMaterial.HasProperty(uvTilingProperty)
                ? runtimeMaterial.GetVector(uvTilingProperty)
                : new Vector4(1f, 1f, 0f, 0f);
            originalBaseColors[i] = runtimeMaterial.HasProperty("_BaseColor")
                ? runtimeMaterial.GetColor("_BaseColor")
                : Color.white;
            originalColors[i] = runtimeMaterial.HasProperty("_Color")
                ? runtimeMaterial.GetColor("_Color")
                : Color.white;

            bool hasUvRect = false;
            if (preferRuntimeUvRect)
            {
                hasUvRect = GetSubMeshUvRect(materialSlot, out uvRectMins[i], out uvRectSizes[i]);
                if (!hasUvRect)
                {
                    hasUvRect = TryGetBakedUvRect(materialSlot, out uvRectMins[i], out uvRectSizes[i]);
                }
            }
            else
            {
                hasUvRect = TryGetBakedUvRect(materialSlot, out uvRectMins[i], out uvRectSizes[i]);
                if (!hasUvRect)
                {
                    hasUvRect = GetSubMeshUvRect(materialSlot, out uvRectMins[i], out uvRectSizes[i]);
                }
            }

            if (!hasUvRect)
            {
                uvRectMins[i] = Vector2.zero;
                uvRectSizes[i] = Vector2.one;
            }

            if (useUvNormalization)
            {
                float width = Mathf.Max(0.0001f, uvRectSizes[i].x);
                float height = Mathf.Max(0.0001f, uvRectSizes[i].y);
                normalizedTextureScales[i] = new Vector2(1f / width, 1f / height);
                normalizedTextureOffsets[i] = new Vector2(-uvRectMins[i].x / width, -uvRectMins[i].y / height);
            }
            else
            {
                normalizedTextureScales[i] = Vector2.one;
                normalizedTextureOffsets[i] = Vector2.zero;
            }
        }

        isInitialized = true;
        return true;
    }

    private void SetTexture(Texture texture)
    {
        if (runtimeMaterials == null || runtimeMaterials.Length == 0)
        {
            Debug.LogWarning("BodyPartTarget: Runtime materials are not available.");
            return;
        }

        for (int i = 0; i < runtimeMaterials.Length; i++)
        {
            Texture textureForSlot = texture;

            if (bakeImageIntoUvRect && texture is Texture2D texture2D)
            {
                textureForSlot = BakeTextureToUvRect(texture2D, i);
            }

            ApplyTextureToMaterial(runtimeMaterials[i], textureForSlot, i);
        }
    }

    private void ApplyTextureToMaterial(Material runtimeMaterial, Texture texture, int index)
    {
        bool textureAssigned = false;

        if (runtimeMaterial == null)
        {
            return;
        }

        if (runtimeMaterial.HasProperty(customBaseTextureProperty))
        {
            runtimeMaterial.SetTexture(customBaseTextureProperty, texture);
            textureAssigned = true;
        }

        if (runtimeMaterial.HasProperty(baseMapProperty))
        {
            runtimeMaterial.SetTexture(baseMapProperty, texture);
            textureAssigned = true;
        }

        if (runtimeMaterial.HasProperty(fallbackProperty))
        {
            runtimeMaterial.SetTexture(fallbackProperty, texture);
            textureAssigned = true;
        }

        if (!textureAssigned)
        {
            Debug.LogWarning("BodyPartTarget: Material has no supported texture property.");
        }

        runtimeMaterial.mainTexture = texture;

        if (runtimeMaterial.HasProperty("_BaseColor"))
        {
            runtimeMaterial.SetColor("_BaseColor", Color.white);
        }

        if (runtimeMaterial.HasProperty("_Color"))
        {
            runtimeMaterial.SetColor("_Color", Color.white);
        }

        if (runtimeMaterial.HasProperty(baseMapProperty))
        {
            Vector2 scale = bakeImageIntoUvRect ? Vector2.one : normalizedTextureScales[index];
            Vector2 offset = bakeImageIntoUvRect ? Vector2.zero : normalizedTextureOffsets[index];
            runtimeMaterial.SetTextureScale(baseMapProperty, scale);
            runtimeMaterial.SetTextureOffset(baseMapProperty, offset);
            runtimeMaterial.mainTextureScale = scale;
            runtimeMaterial.mainTextureOffset = offset;
        }

        if (runtimeMaterial.HasProperty(fallbackProperty))
        {
            Vector2 scale = bakeImageIntoUvRect ? Vector2.one : normalizedTextureScales[index];
            Vector2 offset = bakeImageIntoUvRect ? Vector2.zero : normalizedTextureOffsets[index];
            runtimeMaterial.SetTextureScale(fallbackProperty, scale);
            runtimeMaterial.SetTextureOffset(fallbackProperty, offset);
            runtimeMaterial.mainTextureScale = scale;
            runtimeMaterial.mainTextureOffset = offset;
        }

        if (runtimeMaterial.HasProperty(customBaseTextureProperty))
        {
            Vector2 scale = bakeImageIntoUvRect ? Vector2.one : normalizedTextureScales[index];
            Vector2 offset = bakeImageIntoUvRect ? Vector2.zero : normalizedTextureOffsets[index];
            runtimeMaterial.SetTextureScale(customBaseTextureProperty, scale);
            runtimeMaterial.SetTextureOffset(customBaseTextureProperty, offset);
            runtimeMaterial.mainTextureScale = scale;
            runtimeMaterial.mainTextureOffset = offset;
        }

        if (runtimeMaterial.HasProperty(uvOffsetProperty))
        {
            runtimeMaterial.SetVector(uvOffsetProperty, Vector4.zero);
        }

        if (runtimeMaterial.HasProperty(uvTilingProperty))
        {
            runtimeMaterial.SetVector(uvTilingProperty, new Vector4(1f, 1f, 0f, 0f));
        }
    }

    private int[] ResolveMaterialIndices(int materialCount)
    {
        if (materialIndices != null && materialIndices.Length > 0)
        {
            System.Collections.Generic.List<int> resolved = new System.Collections.Generic.List<int>();

            for (int i = 0; i < materialIndices.Length; i++)
            {
                int index = materialIndices[i];
                if (index < 0 || index >= materialCount || resolved.Contains(index))
                {
                    continue;
                }

                resolved.Add(index);
            }

            if (resolved.Count > 0)
            {
                return resolved.ToArray();
            }
        }

        return new[] { Mathf.Clamp(materialIndex, 0, materialCount - 1) };
    }

    private void RestoreMaterial(Material runtimeMaterial, int originalIndex)
    {
        if (runtimeMaterial == null)
        {
            return;
        }

        SetTextureWithoutUvChanges(runtimeMaterial, originalTextures[originalIndex]);

        if (runtimeMaterial.HasProperty("_BaseColor"))
        {
            runtimeMaterial.SetColor("_BaseColor", originalBaseColors[originalIndex]);
        }

        if (runtimeMaterial.HasProperty("_Color"))
        {
            runtimeMaterial.SetColor("_Color", originalColors[originalIndex]);
        }

        if (runtimeMaterial.HasProperty(baseMapProperty))
        {
            runtimeMaterial.SetTextureScale(baseMapProperty, Vector2.one);
            runtimeMaterial.SetTextureOffset(baseMapProperty, Vector2.zero);
        }

        if (runtimeMaterial.HasProperty(fallbackProperty))
        {
            runtimeMaterial.SetTextureScale(fallbackProperty, Vector2.one);
            runtimeMaterial.SetTextureOffset(fallbackProperty, Vector2.zero);
        }

        if (runtimeMaterial.HasProperty(customBaseTextureProperty))
        {
            runtimeMaterial.SetTextureScale(customBaseTextureProperty, Vector2.one);
            runtimeMaterial.SetTextureOffset(customBaseTextureProperty, Vector2.zero);
        }

        runtimeMaterial.mainTextureScale = Vector2.one;
        runtimeMaterial.mainTextureOffset = Vector2.zero;

        if (runtimeMaterial.HasProperty(uvOffsetProperty))
        {
            runtimeMaterial.SetVector(uvOffsetProperty, originalUvOffsets[originalIndex]);
        }

        if (runtimeMaterial.HasProperty(uvTilingProperty))
        {
            runtimeMaterial.SetVector(uvTilingProperty, originalUvTilings[originalIndex]);
        }
    }

    private void SetTextureWithoutUvChanges(Material runtimeMaterial, Texture texture)
    {
        bool textureAssigned = false;

        if (runtimeMaterial.HasProperty(customBaseTextureProperty))
        {
            runtimeMaterial.SetTexture(customBaseTextureProperty, texture);
            textureAssigned = true;
        }

        if (runtimeMaterial.HasProperty(baseMapProperty))
        {
            runtimeMaterial.SetTexture(baseMapProperty, texture);
            textureAssigned = true;
        }

        if (runtimeMaterial.HasProperty(fallbackProperty))
        {
            runtimeMaterial.SetTexture(fallbackProperty, texture);
            textureAssigned = true;
        }

        if (!textureAssigned)
        {
            Debug.LogWarning("BodyPartTarget: Material has no supported texture property.");
        }

        runtimeMaterial.mainTexture = texture;
    }

    private Texture GetTexture(Material material)
    {
        if (material == null)
        {
            return null;
        }

        if (material.HasProperty(customBaseTextureProperty))
        {
            return material.GetTexture(customBaseTextureProperty);
        }

        if (material.HasProperty(baseMapProperty))
        {
            return material.GetTexture(baseMapProperty);
        }

        if (material.HasProperty(fallbackProperty))
        {
            return material.GetTexture(fallbackProperty);
        }

        return null;
    }

    private bool TryGetBakedUvRect(int materialSlot, out Vector2 min, out Vector2 size)
    {
        min = Vector2.zero;
        size = Vector2.one;

        if (bakedUvRectsByMaterialSlot == null || bakedUvRectsByMaterialSlot.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < bakedUvRectsByMaterialSlot.Length; i++)
        {
            if (bakedUvRectsByMaterialSlot[i].materialSlot != materialSlot)
            {
                continue;
            }

            min = bakedUvRectsByMaterialSlot[i].min;
            size = bakedUvRectsByMaterialSlot[i].size;
            return true;
        }

        return false;
    }

    private bool GetSubMeshUvRect(int materialSlot, out Vector2 min, out Vector2 size)
    {
        min = Vector2.zero;
        size = Vector2.one;

        try
        {
            Mesh mesh = GetTargetMesh();
            if (mesh == null || materialSlot < 0 || materialSlot >= mesh.subMeshCount)
            {
                return false;
            }

            Vector2[] uvs = mesh.uv;
            if (uvs == null || uvs.Length == 0)
            {
                return false;
            }

            int[] triangles = mesh.GetTriangles(materialSlot);
            if (triangles == null || triangles.Length == 0)
            {
                return false;
            }

            bool foundAny = false;
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            min = new Vector2(float.MaxValue, float.MaxValue);
            HashSet<int> visited = new HashSet<int>();

            for (int i = 0; i < triangles.Length; i++)
            {
                int vertexIndex = triangles[i];
                if (vertexIndex < 0 || vertexIndex >= uvs.Length || !visited.Add(vertexIndex))
                {
                    continue;
                }

                Vector2 uv = uvs[vertexIndex];
                min = Vector2.Min(min, uv);
                max = Vector2.Max(max, uv);
                foundAny = true;
            }

            if (!foundAny)
            {
                min = Vector2.zero;
                size = Vector2.one;
                return false;
            }

            size = new Vector2(
                Mathf.Max(0.0001f, max.x - min.x),
                Mathf.Max(0.0001f, max.y - min.y)
            );
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("BodyPartTarget: Failed reading UV data for slot " + materialSlot + ". " + exception.Message);
            min = Vector2.zero;
            size = Vector2.one;
            return false;
        }
    }

    private Mesh GetTargetMesh()
    {
        if (targetRenderer is SkinnedMeshRenderer skinnedMeshRenderer)
        {
            return skinnedMeshRenderer.sharedMesh;
        }

        if (targetRenderer.TryGetComponent(out MeshFilter meshFilter))
        {
            return meshFilter.sharedMesh;
        }

        return null;
    }

    private Texture2D FlattenTransparency(Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        Color32[] pixels = source.GetPixels32();
        bool hasTransparency = false;
        int nearZeroAlphaCount = 0;
        int nonBlackRgbCount = 0;

        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[i];
            if (pixel.a < 255)
            {
                hasTransparency = true;
            }

            if (pixel.a <= 8)
            {
                nearZeroAlphaCount++;
            }

            if (pixel.r > 8 || pixel.g > 8 || pixel.b > 8)
            {
                nonBlackRgbCount++;
            }
        }

        if (!hasTransparency)
        {
            return source;
        }

        // Some mobile decoders return meaningful RGB but near-zero alpha for most pixels.
        // In that case, alpha-based white blending would wash the whole image to white.
        float nearZeroAlphaRatio = nearZeroAlphaCount / (float)Mathf.Max(1, pixels.Length);
        float nonBlackRgbRatio = nonBlackRgbCount / (float)Mathf.Max(1, pixels.Length);
        bool likelyBogusAlpha = nearZeroAlphaRatio > 0.9f && nonBlackRgbRatio > 0.1f;

        Texture2D flattened = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        Color32[] flattenedPixels = new Color32[pixels.Length];

        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[i];
            if (likelyBogusAlpha)
            {
                flattenedPixels[i] = new Color32(pixel.r, pixel.g, pixel.b, 255);
            }
            else
            {
                float alpha = pixel.a / 255f;
                byte r = (byte)Mathf.RoundToInt((pixel.r * alpha) + (255f * (1f - alpha)));
                byte g = (byte)Mathf.RoundToInt((pixel.g * alpha) + (255f * (1f - alpha)));
                byte b = (byte)Mathf.RoundToInt((pixel.b * alpha) + (255f * (1f - alpha)));
                flattenedPixels[i] = new Color32(r, g, b, 255);
            }
        }

        flattened.SetPixels32(flattenedPixels);
        flattened.Apply(false, false);
        return flattened;
    }

    private Texture2D EnsureReadableTexture(Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        try
        {
            source.GetPixel(0, 0);
            return source;
        }
        catch
        {
            RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;

            Graphics.Blit(source, rt);
            RenderTexture.active = rt;

            Texture2D readable = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            readable.Apply(false, false);

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            return readable;
        }
    }

    private Texture2D BakeTextureToUvRect(Texture2D source, int runtimeIndex)
    {
        if (source == null || runtimeIndex < 0 || runtimeIndex >= uvRectMins.Length)
        {
            return source;
        }

        Vector2 rectMin = uvRectMins[runtimeIndex];
        Vector2 rectSize = uvRectSizes[runtimeIndex];

        float minXNorm = Mathf.Clamp01(rectMin.x);
        float minYNorm = Mathf.Clamp01(rectMin.y);
        float widthNorm = Mathf.Clamp(rectSize.x, 0.0001f, 1f);
        float heightNorm = Mathf.Clamp(rectSize.y, 0.0001f, 1f);

        if (Mathf.Abs(minXNorm) < 0.0001f && Mathf.Abs(minYNorm) < 0.0001f &&
            Mathf.Abs(widthNorm - 1f) < 0.0001f && Mathf.Abs(heightNorm - 1f) < 0.0001f)
        {
            return source;
        }

        int canvasWidth = Mathf.Max(2, source.width);
        int canvasHeight = Mathf.Max(2, source.height);
        Texture2D canvas = new Texture2D(canvasWidth, canvasHeight, TextureFormat.RGBA32, false);

        Color[] fill = new Color[canvasWidth * canvasHeight];
        for (int i = 0; i < fill.Length; i++)
        {
            fill[i] = Color.white;
        }
        canvas.SetPixels(fill);

        int targetWidth = Mathf.Clamp(Mathf.RoundToInt(canvasWidth * widthNorm), 1, canvasWidth);
        int targetHeight = Mathf.Clamp(Mathf.RoundToInt(canvasHeight * heightNorm), 1, canvasHeight);
        int targetX = Mathf.Clamp(Mathf.RoundToInt(canvasWidth * minXNorm), 0, canvasWidth - targetWidth);
        int targetY = Mathf.Clamp(Mathf.RoundToInt(canvasHeight * minYNorm), 0, canvasHeight - targetHeight);

        Texture2D resized = ResizeTextureForBake(source, targetWidth, targetHeight);
        canvas.SetPixels(targetX, targetY, targetWidth, targetHeight, resized.GetPixels());
        canvas.Apply(false, false);
        canvas.wrapMode = TextureWrapMode.Repeat;
        canvas.filterMode = FilterMode.Bilinear;
        return canvas;
    }

    private Texture2D ResizeTextureForBake(Texture source, int width, int height)
    {
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;

        Graphics.Blit(source, rt);
        RenderTexture.active = rt;

        Texture2D result = new Texture2D(width, height, TextureFormat.RGBA32, false);
        result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        result.Apply(false, false);
        result.wrapMode = TextureWrapMode.Repeat;
        result.filterMode = FilterMode.Bilinear;

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return result;
    }
}
