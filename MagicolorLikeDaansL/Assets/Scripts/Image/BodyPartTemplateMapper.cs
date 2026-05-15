using System;
using System.Collections.Generic;
using UnityEngine;

public class BodyPartTemplateMapper : MonoBehaviour
{
    [Serializable]
    private struct BodyPartTemplateSettings
    {
        public BodyPartId bodyPart;
        public bool isEnabled;
        [Header("Camera Guide (Optional)")]
        [Tooltip("Optional overlay image to show in the in-app camera guide for this body part.\nThis is UI-only and is NOT used for masking/mapping.")]
        public Texture2D cameraGuideCoverTexture;
        [Header("Output Canvas")]
        [Tooltip("If enabled, output dimensions will match the assigned mask texture aspect (e.g. A4 762x1077).\nThis is required when your model UVs are authored for a non-square texture layout.")]
        public bool outputUsesMaskAspect;
        [Tooltip("Maximum pixel size for the longest side when outputUsesMaskAspect is enabled. 0 = use mask size as-is.")]
        public int outputMaxSize;
        [Header("A4 To UV Square (Optional)")]
        [Tooltip("If enabled and the source image looks like an A4 photo (portrait/landscape), we crop a centered square region out of it.\nUse this when your drawing template is printed on A4, but your UV texture is a square.")]
        public bool cropUvSquareFromA4;
        [Range(0.5f, 1f)] public float a4UvSquareScale;
        [Range(0f, 1f)] public float a4UvSquareCenterX;
        [Range(0f, 1f)] public float a4UvSquareCenterY;
        [Range(0.02f, 0.25f)] public float a4AspectTolerance;
        public Texture2D maskTexture;
        public bool invertMask;
        [Tooltip("If maskTexture is an opaque line-art template (no alpha), we can build an 'inside islands' mask by flood-filling from the edges.\n0 uses a sensible default. Higher means more pixels count as 'line' (stronger barrier).")]
        [Range(0f, 1f)] public float lineArtBarrierBrightnessThreshold;
        [Header("Opaque Mask Fallback")]
        [Tooltip("If the mask texture has no useful alpha, interpret its brightness as the mask.\nWhite = inside, Black = outside. This matches typical UV mask images (black background, white islands).")]
        public bool opaqueMaskUsesLuminance;
        [Range(0f, 1f)] public float opaqueMaskLuminanceThreshold;
        [Tooltip("When maskTexture is an opaque line-art template, remove the printed UV outlines from the user's image.\nThis assumes the outline is dark/low-saturation. If a kid draws with black ink, it may also get removed.")]
        public bool removeLineArtFromSource;
        [Range(0f, 1f)] public float lineArtRemovalBrightnessThreshold;
        [Range(0f, 1f)] public float lineArtRemovalMaxSaturation;
        public int outputSize;
        public ImageCompositionMode compositionMode;
        public Color backgroundColor;
        [Range(0, 3)] public int rotationQuarterTurns;
        public bool flipHorizontal;
        public bool flipVertical;
    }

    [Header("Per-Part Template Mapping")]
    [SerializeField] private BodyPartTemplateSettings[] templates =
    {
        new BodyPartTemplateSettings
        {
            bodyPart = BodyPartId.Head,
            isEnabled = true,
            cropUvSquareFromA4 = true,
            a4UvSquareScale = 0.92f,
            a4UvSquareCenterX = 0.5f,
            a4UvSquareCenterY = 0.5f,
            a4AspectTolerance = 0.12f,
            maskTexture = null,
            invertMask = false,
            lineArtBarrierBrightnessThreshold = 0.90f,
            opaqueMaskUsesLuminance = true,
            opaqueMaskLuminanceThreshold = 0.50f,
            removeLineArtFromSource = true,
            lineArtRemovalBrightnessThreshold = 0.75f,
            lineArtRemovalMaxSaturation = 0.18f,
            outputSize = 1024,
            compositionMode = ImageCompositionMode.Contain,
            backgroundColor = new Color(1f, 1f, 1f, 1f),
            rotationQuarterTurns = 0,
            flipHorizontal = false,
            flipVertical = false
        }
    };
    [SerializeField] private bool logWarnings = true;
    [SerializeField] private bool verboseLogging;

    private readonly Dictionary<int, Texture2D> generatedMaskCache = new Dictionary<int, Texture2D>();

    public bool TryGetCameraGuideCover(BodyPartId bodyPart, out Texture2D coverTexture)
    {
        coverTexture = null;
        if (!TryGetSettings(bodyPart, out BodyPartTemplateSettings settings))
        {
            return false;
        }

        coverTexture = settings.cameraGuideCoverTexture;
        return coverTexture != null;
    }

    public Texture2D MapTexture(BodyPartId bodyPart, Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        if (!TryGetSettings(bodyPart, out BodyPartTemplateSettings settings) || !settings.isEnabled)
        {
            return source;
        }

        int targetWidth;
        int targetHeight;
        ResolveOutputSize(settings, source, out targetWidth, out targetHeight);
        Color safeBackgroundColor = settings.backgroundColor.a <= 0f ? Color.white : settings.backgroundColor;

        Texture2D normalizedSource = EnsureReadableTexture(source);

        Texture2D working = normalizedSource;
        bool willOutputSquare = !settings.outputUsesMaskAspect;
        bool looksA4 = willOutputSquare && settings.cropUvSquareFromA4 && LooksLikeA4(working.width, working.height, settings.a4AspectTolerance);
        if (looksA4)
        {
            working = CropCenteredSquare(
                working,
                Mathf.Clamp01(settings.a4UvSquareScale <= 0f ? 0.92f : settings.a4UvSquareScale),
                Mathf.Clamp01(settings.a4UvSquareCenterX <= 0f ? 0.5f : settings.a4UvSquareCenterX),
                Mathf.Clamp01(settings.a4UvSquareCenterY <= 0f ? 0.5f : settings.a4UvSquareCenterY));
        }

        if (verboseLogging)
        {
            Debug.Log(
                "BodyPartTemplateMapper: " + bodyPart +
                " src=" + source.width + "x" + source.height +
                " readable=" + normalizedSource.width + "x" + normalizedSource.height +
                " looksA4=" + looksA4 +
                " working=" + working.width + "x" + working.height +
                " out=" + targetWidth + "x" + targetHeight +
                " mask=" + (settings.maskTexture != null));
        }

        Texture2D composed = settings.outputUsesMaskAspect
            ? ComposeToTarget(working, targetWidth, targetHeight, settings.compositionMode, safeBackgroundColor)
            : ComposeToSquare(working, Mathf.Clamp(settings.outputSize <= 0 ? Mathf.Max(targetWidth, targetHeight) : settings.outputSize, 64, 4096), settings.compositionMode, safeBackgroundColor);

        Texture2D transformed = ApplyFlipAndRotation(composed, settings.flipHorizontal, settings.flipVertical, settings.rotationQuarterTurns);

        Texture2D resolvedMask = ResolveMaskTexture(settings, transformed.width, transformed.height, out bool maskWasLineArt, out Texture2D resizedMaskSource);
        if (resolvedMask == null)
        {
            return FinalizeTexture(transformed);
        }

        Texture2D maskTransformed = ApplyFlipAndRotation(resolvedMask, settings.flipHorizontal, settings.flipVertical, settings.rotationQuarterTurns);

        Texture2D sourceForMasking = transformed;
        if (maskWasLineArt && settings.removeLineArtFromSource && resizedMaskSource != null)
        {
            Texture2D lineArtTransformed = ApplyFlipAndRotation(resizedMaskSource, settings.flipHorizontal, settings.flipVertical, settings.rotationQuarterTurns);
            sourceForMasking = RemoveLineArtFromSource(sourceForMasking, lineArtTransformed, safeBackgroundColor, settings.lineArtRemovalBrightnessThreshold, settings.lineArtRemovalMaxSaturation);
        }

        Texture2D masked = ApplyMask(sourceForMasking, maskTransformed, safeBackgroundColor, settings.invertMask);
        return FinalizeTexture(masked);
    }

    private void ResolveOutputSize(BodyPartTemplateSettings settings, Texture2D source, out int width, out int height)
    {
        width = Mathf.Clamp(source != null ? source.width : 1024, 64, 4096);
        height = Mathf.Clamp(source != null ? source.height : 1024, 64, 4096);

        if (!settings.outputUsesMaskAspect || settings.maskTexture == null)
        {
            int s = Mathf.Clamp(settings.outputSize <= 0 ? Mathf.Max(width, height) : settings.outputSize, 64, 4096);
            width = s;
            height = s;
            return;
        }

        int mw = Mathf.Max(2, settings.maskTexture.width);
        int mh = Mathf.Max(2, settings.maskTexture.height);

        int maxDim = settings.outputMaxSize <= 0 ? Mathf.Max(mw, mh) : Mathf.Clamp(settings.outputMaxSize, 64, 4096);
        float scale = maxDim / (float)Mathf.Max(mw, mh);
        width = Mathf.Clamp(Mathf.RoundToInt(mw * scale), 64, 4096);
        height = Mathf.Clamp(Mathf.RoundToInt(mh * scale), 64, 4096);
    }

    private bool LooksLikeA4(int width, int height, float tolerance)
    {
        if (width <= 1 || height <= 1)
        {
            return false;
        }

        float aspect = width / (float)height;
        const float A4Portrait = 0.70710678f; // 1 / sqrt(2)
        const float A4Landscape = 1.41421356f; // sqrt(2)
        float tol = Mathf.Clamp(tolerance, 0.02f, 0.25f);
        return Mathf.Abs(aspect - A4Portrait) <= tol || Mathf.Abs(aspect - A4Landscape) <= tol;
    }

    private Texture2D CropCenteredSquare(Texture2D source, float squareScale01, float centerX01, float centerY01)
    {
        if (source == null)
        {
            return null;
        }

        int width = source.width;
        int height = source.height;
        int minSide = Mathf.Max(2, Mathf.Min(width, height));
        int squareSize = Mathf.Clamp(Mathf.RoundToInt(minSide * Mathf.Clamp(squareScale01, 0.5f, 1f)), 2, minSide);

        int centerX = Mathf.RoundToInt(Mathf.Clamp01(centerX01) * width);
        int centerY = Mathf.RoundToInt(Mathf.Clamp01(centerY01) * height);

        int cropX = Mathf.Clamp(centerX - (squareSize / 2), 0, Mathf.Max(0, width - squareSize));
        int cropY = Mathf.Clamp(centerY - (squareSize / 2), 0, Mathf.Max(0, height - squareSize));

        Texture2D cropped = new Texture2D(squareSize, squareSize, TextureFormat.RGBA32, false);
        cropped.SetPixels(source.GetPixels(cropX, cropY, squareSize, squareSize));
        cropped.Apply(false, false);
        return cropped;
    }

    private Texture2D ResolveMaskTexture(BodyPartTemplateSettings settings, int width, int height, out bool wasLineArt, out Texture2D resizedMaskSource)
    {
        wasLineArt = false;
        resizedMaskSource = null;

        if (settings.maskTexture == null)
        {
            return null;
        }

        // Resize first so our mask analysis matches the final output pixels.
        Texture2D resized = ResizeTexture(settings.maskTexture, width, height);
        resizedMaskSource = resized;

        if (TextureHasUsefulAlpha(resized))
        {
            if (verboseLogging)
            {
                Debug.Log("BodyPartTemplateMapper: Using alpha mask texture (" + settings.maskTexture.name + ").");
            }
            // Normal alpha mask.
            return resized;
        }

        // Opaque texture: either a binary UV mask (black background / white islands) or a line-art template.
        // Existing scenes may have default values for new fields, so we auto-detect when not explicitly forced.
        bool shouldUseLuminance = settings.opaqueMaskUsesLuminance || LooksLikeBinaryIslandsMask(resized);
        if (shouldUseLuminance)
        {
            float threshold = settings.opaqueMaskLuminanceThreshold <= 0f ? 0.5f : Mathf.Clamp01(settings.opaqueMaskLuminanceThreshold);
            if (verboseLogging)
            {
                Debug.Log("BodyPartTemplateMapper: Mask texture is opaque, using luminance threshold to build alpha mask (" + settings.maskTexture.name + ", t=" + threshold.ToString("0.00") + ").");
            }

            // Use a background flood fill so internal dark UV lines inside islands don't punch holes in the mask.
            return BuildInsideMaskFromBackgroundFloodFill(resized, threshold);
        }

        // Opaque texture as line-art: build an "inside islands" mask by flood filling from edges.
        if (verboseLogging)
        {
            Debug.Log("BodyPartTemplateMapper: Mask texture is opaque, generating inside-mask from line art (" + settings.maskTexture.name + ").");
        }
        wasLineArt = true;
        float barrierThreshold = settings.lineArtBarrierBrightnessThreshold <= 0f
            ? 0.90f
            : Mathf.Clamp01(settings.lineArtBarrierBrightnessThreshold);

        int cacheKey = BuildMaskCacheKey(settings.maskTexture, width, height, barrierThreshold);
        if (generatedMaskCache.TryGetValue(cacheKey, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        Texture2D insideMask = BuildInsideMaskFromLineArt(resized, barrierThreshold);
        generatedMaskCache[cacheKey] = insideMask;
        return insideMask;
    }

    private bool LooksLikeBinaryIslandsMask(Texture2D tex)
    {
        if (tex == null)
        {
            return false;
        }

        Color32[] pixels = tex.GetPixels32();
        if (pixels == null || pixels.Length == 0)
        {
            return false;
        }

        int length = pixels.Length;
        int step = Mathf.Max(1, length / 256);

        int dark = 0;
        int bright = 0;
        int sampled = 0;

        for (int i = 0; i < length; i += step)
        {
            Color32 c = pixels[i];
            float b = (c.r + c.g + c.b) / (3f * 255f);
            if (b <= 0.15f) dark++;
            if (b >= 0.85f) bright++;
            sampled++;
        }

        if (sampled <= 0)
        {
            return false;
        }

        float darkRatio = dark / (float)sampled;
        float brightRatio = bright / (float)sampled;

        // Binary UV masks typically have a lot of black background and a lot of white islands.
        // Line-art templates are usually mostly bright with very little dark.
        bool likelyBinary = darkRatio >= 0.20f && brightRatio >= 0.20f;
        if (verboseLogging)
        {
            Debug.Log("BodyPartTemplateMapper: Opaque mask classify dark=" + darkRatio.ToString("0.00") + " bright=" + brightRatio.ToString("0.00") + " => binary=" + likelyBinary);
        }

        return likelyBinary;
    }

    private Texture2D BuildInsideMaskFromBackgroundFloodFill(Texture2D source, float backgroundBrightnessThreshold01)
    {
        if (source == null)
        {
            return null;
        }

        int width = source.width;
        int height = source.height;
        Color32[] src = source.GetPixels32();
        int count = src.Length;

        bool[] candidate = new bool[count];
        bool[] outside = new bool[count];

        float t = Mathf.Clamp01(backgroundBrightnessThreshold01);
        for (int i = 0; i < count; i++)
        {
            Color32 c = src[i];
            float brightness = (c.r + c.g + c.b) / (3f * 255f);
            // "Background-ish" pixels, typically the black outside area.
            candidate[i] = brightness <= t;
        }

        int[] queue = new int[count];
        int qh = 0;
        int qt = 0;

        void EnqueueIf(int x, int y)
        {
            int idx = (y * width) + x;
            if (outside[idx] || !candidate[idx])
            {
                return;
            }
            outside[idx] = true;
            queue[qt++] = idx;
        }

        for (int x = 0; x < width; x++)
        {
            EnqueueIf(x, 0);
            EnqueueIf(x, height - 1);
        }

        for (int y = 0; y < height; y++)
        {
            EnqueueIf(0, y);
            EnqueueIf(width - 1, y);
        }

        while (qh < qt)
        {
            int idx = queue[qh++];
            int x = idx % width;
            int y = idx / width;

            if (x > 0) EnqueueIf(x - 1, y);
            if (x < width - 1) EnqueueIf(x + 1, y);
            if (y > 0) EnqueueIf(x, y - 1);
            if (y < height - 1) EnqueueIf(x, y + 1);
        }

        Color32[] dst = new Color32[count];
        for (int i = 0; i < count; i++)
        {
            byte a = outside[i] ? (byte)0 : (byte)255;
            dst[i] = new Color32(255, 255, 255, a);
        }

        Texture2D mask = new Texture2D(width, height, TextureFormat.RGBA32, false);
        mask.SetPixels32(dst);
        mask.Apply(false, false);
        mask.wrapMode = TextureWrapMode.Clamp;
        mask.filterMode = FilterMode.Point;
        return mask;
    }

    private Texture2D RemoveLineArtFromSource(Texture2D source, Texture2D lineArtTemplate, Color backgroundColor, float brightnessThreshold01, float maxSaturation01)
    {
        if (source == null || lineArtTemplate == null)
        {
            return source;
        }

        int width = source.width;
        int height = source.height;
        if (lineArtTemplate.width != width || lineArtTemplate.height != height)
        {
            lineArtTemplate = ResizeTexture(lineArtTemplate, width, height);
        }

        float brightnessThreshold = brightnessThreshold01 <= 0f ? 0.75f : Mathf.Clamp01(brightnessThreshold01);
        float maxSat = maxSaturation01 <= 0f ? 0.18f : Mathf.Clamp01(maxSaturation01);

        Color32[] src = source.GetPixels32();
        Color32[] mask = lineArtTemplate.GetPixels32();
        Color32 bg = (Color32)backgroundColor;
        bg.a = 255;

        for (int i = 0; i < src.Length; i++)
        {
            Color32 m = mask[i];
            float mBrightness = (m.r + m.g + m.b) / (3f * 255f);
            if (mBrightness >= brightnessThreshold)
            {
                continue;
            }

            Color32 p = src[i];
            float pr = p.r / 255f;
            float pg = p.g / 255f;
            float pb = p.b / 255f;
            float max = Mathf.Max(pr, Mathf.Max(pg, pb));
            float min = Mathf.Min(pr, Mathf.Min(pg, pb));
            float sat = max - min;

            // Only remove pixels that are likely part of the printed outline (dark + low saturation).
            if (sat <= maxSat)
            {
                src[i] = bg;
            }
        }

        Texture2D cleaned = new Texture2D(width, height, TextureFormat.RGBA32, false);
        cleaned.SetPixels32(src);
        cleaned.Apply(false, false);
        return cleaned;
    }

    private int BuildMaskCacheKey(Texture2D source, int width, int height, float threshold)
    {
        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + (source != null ? source.GetInstanceID() : 0);
            hash = (hash * 31) + width;
            hash = (hash * 31) + height;
            hash = (hash * 31) + Mathf.RoundToInt(threshold * 1000f);
            return hash;
        }
    }

    private bool TextureHasUsefulAlpha(Texture2D tex)
    {
        if (tex == null)
        {
            return false;
        }

        Color32[] pixels = tex.GetPixels32();
        if (pixels == null || pixels.Length == 0)
        {
            return false;
        }

        int length = pixels.Length;
        int step = Mathf.Max(1, length / 64);
        for (int i = 0; i < length; i += step)
        {
            if (pixels[i].a < 250)
            {
                return true;
            }
        }

        return false;
    }

    private Texture2D BuildInsideMaskFromLineArt(Texture2D template, float barrierBrightnessThreshold)
    {
        if (template == null)
        {
            return null;
        }

        int width = template.width;
        int height = template.height;
        Color32[] src = template.GetPixels32();
        int count = src.Length;

        bool[] isBarrier = new bool[count];
        bool[] outside = new bool[count];

        float t = Mathf.Clamp01(barrierBrightnessThreshold);
        for (int i = 0; i < count; i++)
        {
            Color32 c = src[i];
            float brightness = (c.r + c.g + c.b) / (3f * 255f);
            isBarrier[i] = brightness < t;
        }

        int[] queue = new int[count];
        int qh = 0;
        int qt = 0;

        void EnqueueIf(int x, int y)
        {
            int idx = (y * width) + x;
            if (outside[idx] || isBarrier[idx])
            {
                return;
            }
            outside[idx] = true;
            queue[qt++] = idx;
        }

        for (int x = 0; x < width; x++)
        {
            EnqueueIf(x, 0);
            EnqueueIf(x, height - 1);
        }

        for (int y = 0; y < height; y++)
        {
            EnqueueIf(0, y);
            EnqueueIf(width - 1, y);
        }

        while (qh < qt)
        {
            int idx = queue[qh++];
            int x = idx % width;
            int y = idx / width;

            if (x > 0) EnqueueIf(x - 1, y);
            if (x < width - 1) EnqueueIf(x + 1, y);
            if (y > 0) EnqueueIf(x, y - 1);
            if (y < height - 1) EnqueueIf(x, y + 1);
        }

        Color32[] maskPixels = new Color32[count];
        for (int i = 0; i < count; i++)
        {
            bool inside = !outside[i]; // barrier pixels become inside too
            maskPixels[i] = new Color32(255, 255, 255, inside ? (byte)255 : (byte)0);
        }

        Texture2D mask = new Texture2D(width, height, TextureFormat.RGBA32, false);
        mask.SetPixels32(maskPixels);
        mask.Apply(false, false);
        mask.wrapMode = TextureWrapMode.Clamp;
        mask.filterMode = FilterMode.Point;
        return mask;
    }

    private bool TryGetSettings(BodyPartId bodyPart, out BodyPartTemplateSettings settings)
    {
        if (templates != null)
        {
            for (int i = 0; i < templates.Length; i++)
            {
                if (templates[i].bodyPart == bodyPart)
                {
                    settings = templates[i];
                    return true;
                }
            }
        }

        if (logWarnings)
        {
            Debug.Log("BodyPartTemplateMapper: No template mapping for " + bodyPart + ". Using source image.");
        }

        settings = new BodyPartTemplateSettings();
        return false;
    }

    private Texture2D ComposeToSquare(Texture2D source, int targetSize, ImageCompositionMode mode, Color backgroundColor)
    {
        int sourceWidth = source.width;
        int sourceHeight = source.height;

        if (sourceWidth == targetSize && sourceHeight == targetSize)
        {
            return source;
        }

        if (mode == ImageCompositionMode.Stretch)
        {
            return ResizeTexture(source, targetSize, targetSize);
        }

        if (mode == ImageCompositionMode.Cover)
        {
            float scale = targetSize / (float)Mathf.Min(sourceWidth, sourceHeight);
            int scaledWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * scale));
            int scaledHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * scale));
            Texture2D scaled = ResizeTexture(source, scaledWidth, scaledHeight);

            int cropX = Mathf.Max(0, (scaledWidth - targetSize) / 2);
            int cropY = Mathf.Max(0, (scaledHeight - targetSize) / 2);

            Texture2D output = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
            output.SetPixels(scaled.GetPixels(cropX, cropY, targetSize, targetSize));
            output.Apply(false, false);
            return output;
        }

        float containScale = targetSize / (float)Mathf.Max(sourceWidth, sourceHeight);
        int containWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * containScale));
        int containHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * containScale));
        Texture2D contain = ResizeTexture(source, containWidth, containHeight);

        Texture2D canvas = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
        Color[] fill = new Color[targetSize * targetSize];
        for (int i = 0; i < fill.Length; i++)
        {
            fill[i] = backgroundColor;
        }

        canvas.SetPixels(fill);
        int offsetX = (targetSize - containWidth) / 2;
        int offsetY = (targetSize - containHeight) / 2;
        canvas.SetPixels(offsetX, offsetY, containWidth, containHeight, contain.GetPixels());
        canvas.Apply(false, false);
        return canvas;
    }

    private Texture2D ComposeToTarget(Texture2D source, int targetWidth, int targetHeight, ImageCompositionMode mode, Color backgroundColor)
    {
        int sourceWidth = source.width;
        int sourceHeight = source.height;

        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            return source;
        }

        if (mode == ImageCompositionMode.Stretch)
        {
            return ResizeTexture(source, targetWidth, targetHeight);
        }

        if (mode == ImageCompositionMode.Cover)
        {
            float scale = Mathf.Max(targetWidth / (float)sourceWidth, targetHeight / (float)sourceHeight);
            int scaledWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * scale));
            int scaledHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * scale));
            Texture2D scaled = ResizeTexture(source, scaledWidth, scaledHeight);

            int cropX = Mathf.Max(0, (scaledWidth - targetWidth) / 2);
            int cropY = Mathf.Max(0, (scaledHeight - targetHeight) / 2);

            Texture2D output = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
            output.SetPixels(scaled.GetPixels(cropX, cropY, targetWidth, targetHeight));
            output.Apply(false, false);
            return output;
        }

        float containScale = Mathf.Min(targetWidth / (float)sourceWidth, targetHeight / (float)sourceHeight);
        int containWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * containScale));
        int containHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * containScale));
        Texture2D contain = ResizeTexture(source, containWidth, containHeight);

        Texture2D canvas = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
        Color[] fill = new Color[targetWidth * targetHeight];
        for (int i = 0; i < fill.Length; i++)
        {
            fill[i] = backgroundColor;
        }

        canvas.SetPixels(fill);
        int offsetX = (targetWidth - containWidth) / 2;
        int offsetY = (targetHeight - containHeight) / 2;
        canvas.SetPixels(offsetX, offsetY, containWidth, containHeight, contain.GetPixels());
        canvas.Apply(false, false);
        return canvas;
    }

    private Texture2D ApplyFlipAndRotation(Texture2D source, bool flipHorizontal, bool flipVertical, int rotationQuarterTurns)
    {
        Texture2D working = source;

        if (flipHorizontal || flipVertical)
        {
            working = FlipTexture(working, flipHorizontal, flipVertical);
        }

        int normalizedTurns = ((rotationQuarterTurns % 4) + 4) % 4;
        for (int i = 0; i < normalizedTurns; i++)
        {
            working = Rotate90Clockwise(working);
        }

        return working;
    }

    private Texture2D FlipTexture(Texture2D source, bool horizontal, bool vertical)
    {
        int width = source.width;
        int height = source.height;
        Color32[] src = source.GetPixels32();
        Color32[] dst = new Color32[src.Length];

        for (int y = 0; y < height; y++)
        {
            int sourceY = vertical ? (height - 1 - y) : y;
            for (int x = 0; x < width; x++)
            {
                int sourceX = horizontal ? (width - 1 - x) : x;
                dst[(y * width) + x] = src[(sourceY * width) + sourceX];
            }
        }

        Texture2D flipped = new Texture2D(width, height, TextureFormat.RGBA32, false);
        flipped.SetPixels32(dst);
        flipped.Apply(false, false);
        return flipped;
    }

    private Texture2D Rotate90Clockwise(Texture2D source)
    {
        int width = source.width;
        int height = source.height;
        Color32[] src = source.GetPixels32();
        Color32[] dst = new Color32[src.Length];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int dstX = height - 1 - y;
                int dstY = x;
                dst[(dstY * width) + dstX] = src[(y * width) + x];
            }
        }

        Texture2D rotated = new Texture2D(width, height, TextureFormat.RGBA32, false);
        rotated.SetPixels32(dst);
        rotated.Apply(false, false);
        return rotated;
    }

    private Texture2D ApplyMask(Texture2D source, Texture2D mask, Color backgroundColor, bool invertMask)
    {
        if (source == null || mask == null)
        {
            return source;
        }

        int width = source.width;
        int height = source.height;
        if (mask.width != width || mask.height != height)
        {
            mask = ResizeTexture(mask, width, height);
        }

        Color32[] sourcePixels = source.GetPixels32();
        Color32[] maskPixels = mask.GetPixels32();
        Color32[] outputPixels = new Color32[sourcePixels.Length];
        Color32 background = (Color32)backgroundColor;
        background.a = 255;

        for (int i = 0; i < sourcePixels.Length; i++)
        {
            bool insideMask = maskPixels[i].a >= 128;
            if (invertMask)
            {
                insideMask = !insideMask;
            }

            outputPixels[i] = insideMask ? sourcePixels[i] : background;
        }

        Texture2D output = new Texture2D(width, height, TextureFormat.RGBA32, false);
        output.SetPixels32(outputPixels);
        output.Apply(false, false);
        return output;
    }

    private Texture2D EnsureReadableTexture(Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        return ResizeTexture(source, source.width, source.height);
    }

    private Texture2D ResizeTexture(Texture source, int width, int height)
    {
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;

        Graphics.Blit(source, rt);
        RenderTexture.active = rt;

        Texture2D result = new Texture2D(width, height, TextureFormat.RGBA32, false);
        result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        result.Apply(false, false);
        // These textures are meant to be sampled once (not tiled). Clamp prevents edge wrapping artifacts.
        result.wrapMode = TextureWrapMode.Clamp;
        result.filterMode = FilterMode.Bilinear;
        result.anisoLevel = 1;

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return result;
    }

    private Texture2D FinalizeTexture(Texture2D texture)
    {
        if (texture == null)
        {
            return null;
        }

        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.anisoLevel = 1;
        return texture;
    }
}
