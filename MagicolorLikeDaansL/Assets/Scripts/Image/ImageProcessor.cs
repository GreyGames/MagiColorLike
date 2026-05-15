using UnityEngine;

public class ImageProcessor
{
    private readonly ImageProcessingOptions options;

    public ImageProcessor(ImageProcessingOptions options)
    {
        this.options = options;
    }

    public Texture2D Process(Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        Texture2D processed = EnsureReadableTexture(source);
        if (processed == null)
        {
            return source;
        }

        if (options.autoCropWhitePaper)
        {
            processed = CropWhitePaper(processed);
        }

        if (options.composeToSquare)
        {
            processed = ComposeToSquare(processed);
        }

        processed = ResizeIfNeeded(processed, Mathf.Max(16, options.maxTextureSize));
        if (options.forcePowerOfTwoOutput)
        {
            processed = ResizeToPowerOfTwo(processed, Mathf.Max(16, options.maxTextureSize));
        }

        return FinalizeTexture(processed);
    }

    private Texture2D EnsureReadableTexture(Texture2D source)
    {
        if (source == null)
        {
            return null;
        }

        try
        {
            // Always normalize runtime-loaded images to a predictable RGBA texture.
            return ResizeTexture(source, source.width, source.height);
        }
        catch
        {
            return source;
        }
    }

    private Texture2D ResizeIfNeeded(Texture2D source, int maxSize)
    {
        if (source == null)
        {
            return null;
        }

        int largestSide = Mathf.Max(source.width, source.height);
        if (largestSide <= maxSize)
        {
            return source;
        }

        float scale = maxSize / (float)largestSide;
        int targetWidth = Mathf.Max(2, Mathf.RoundToInt(source.width * scale));
        int targetHeight = Mathf.Max(2, Mathf.RoundToInt(source.height * scale));
        return ResizeTexture(source, targetWidth, targetHeight);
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
        result.wrapMode = TextureWrapMode.Repeat;
        result.filterMode = FilterMode.Bilinear;
        result.anisoLevel = 1;

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return result;
    }

    private Texture2D CropWhitePaper(Texture2D source)
    {
        Color32[] pixels = source.GetPixels32();
        int width = source.width;
        int height = source.height;

        int minX = width;
        int minY = height;
        int maxX = -1;
        int maxY = -1;
        int contentPixels = 0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color32 pixel = pixels[(y * width) + x];
                if (!IsContentPixel(pixel))
                {
                    continue;
                }

                contentPixels++;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }

        if (contentPixels == 0 || maxX < minX || maxY < minY)
        {
            return source;
        }

        float safePaddingPercent = Mathf.Clamp01(options.contentPaddingPercent);
        int padding = Mathf.RoundToInt(Mathf.Max(width, height) * safePaddingPercent);

        minX = Mathf.Max(0, minX - padding);
        minY = Mathf.Max(0, minY - padding);
        maxX = Mathf.Min(width - 1, maxX + padding);
        maxY = Mathf.Min(height - 1, maxY + padding);

        int cropWidth = maxX - minX + 1;
        int cropHeight = maxY - minY + 1;

        Texture2D cropped = new Texture2D(cropWidth, cropHeight, TextureFormat.RGBA32, false);
        cropped.SetPixels(source.GetPixels(minX, minY, cropWidth, cropHeight));
        cropped.Apply(false, false);
        return cropped;
    }

    private Texture2D ComposeToSquare(Texture2D source)
    {
        int sourceWidth = source.width;
        int sourceHeight = source.height;
        int targetSize = Mathf.Max(sourceWidth, sourceHeight);

        if (sourceWidth == sourceHeight)
        {
            return source;
        }

        if (options.compositionMode == ImageCompositionMode.Stretch)
        {
            return ResizeTexture(source, targetSize, targetSize);
        }

        if (options.compositionMode == ImageCompositionMode.Cover)
        {
            float scale = targetSize / (float)Mathf.Min(sourceWidth, sourceHeight);
            int resizedWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * scale));
            int resizedHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * scale));
            Texture2D resized = ResizeTexture(source, resizedWidth, resizedHeight);

            int cropX = Mathf.Max(0, (resizedWidth - targetSize) / 2);
            int cropY = Mathf.Max(0, (resizedHeight - targetSize) / 2);

            Texture2D result = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
            result.SetPixels(resized.GetPixels(cropX, cropY, targetSize, targetSize));
            result.Apply(false, false);
            return result;
        }

        float containScale = targetSize / (float)Mathf.Max(sourceWidth, sourceHeight);
        int containWidth = Mathf.Max(2, Mathf.RoundToInt(sourceWidth * containScale));
        int containHeight = Mathf.Max(2, Mathf.RoundToInt(sourceHeight * containScale));
        Texture2D containResized = ResizeTexture(source, containWidth, containHeight);

        Texture2D canvas = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
        Color[] fill = new Color[targetSize * targetSize];
        for (int i = 0; i < fill.Length; i++)
        {
            fill[i] = options.squareBackgroundColor;
        }

        canvas.SetPixels(fill);

        int offsetX = (targetSize - containWidth) / 2;
        int offsetY = (targetSize - containHeight) / 2;
        canvas.SetPixels(offsetX, offsetY, containWidth, containHeight, containResized.GetPixels());
        canvas.Apply(false, false);
        return canvas;
    }

    private Texture2D FinalizeTexture(Texture2D texture)
    {
        if (texture == null)
        {
            return null;
        }

        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Bilinear;
        texture.anisoLevel = 1;
        return texture;
    }

    private Texture2D ResizeToPowerOfTwo(Texture2D source, int maxSize)
    {
        if (source == null)
        {
            return null;
        }

        int largestSide = Mathf.Max(source.width, source.height);
        int targetSide = Mathf.NextPowerOfTwo(Mathf.Max(2, largestSide));
        targetSide = Mathf.Clamp(targetSide, 2, Mathf.Max(2, maxSize));

        if (source.width == targetSide && source.height == targetSide)
        {
            return source;
        }

        return ResizeTexture(source, targetSide, targetSide);
    }

    private bool IsContentPixel(Color32 pixel)
    {
        if (pixel.a <= 8)
        {
            return false;
        }

        float r = pixel.r / 255f;
        float g = pixel.g / 255f;
        float b = pixel.b / 255f;

        float max = Mathf.Max(r, Mathf.Max(g, b));
        float min = Mathf.Min(r, Mathf.Min(g, b));
        float saturation = max - min;
        float brightness = (r + g + b) / 3f;

        float safeThreshold = Mathf.Clamp(options.whiteThreshold, 0.5f, 0.995f);
        float safeSaturation = Mathf.Clamp01(options.minColorSaturation);

        return brightness < safeThreshold || saturation > safeSaturation;
    }
}
