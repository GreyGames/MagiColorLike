using System;
using UnityEngine;

public class ImageLoader : MonoBehaviour
{
    [Header("Editor Mock")]
    [SerializeField] private bool useMockInEditor = true;
    [SerializeField] private Texture2D editorMockTexture;

    [Header("Texture Limits")]
    [SerializeField] private int maxTextureSize = 1024;
    [SerializeField] private bool forcePowerOfTwoOutput = true;

    [Header("Mobile Readiness")]
    [SerializeField] private bool logImageSupportOnAwake = true;
    [SerializeField] private MobileImageBackend mobileBackend = MobileImageBackend.None;
    [SerializeField] private bool processImagesOnMobile = true;

    [Header("Image Processing")]
    [SerializeField] private bool autoCropWhitePaper = true;
    [SerializeField] [Range(0.75f, 0.99f)] private float whiteThreshold = 0.97f;
    [SerializeField] [Range(0.02f, 0.35f)] private float contentPaddingPercent = 0.05f;
    [SerializeField] [Range(0f, 1f)] private float minColorSaturation = 0.03f;
    [SerializeField] private bool composeToSquare = true;
    [SerializeField] private ImageCompositionMode compositionMode = ImageCompositionMode.Cover;
    [SerializeField] private Color squareBackgroundColor = Color.white;

    private void Awake()
    {
        if (!logImageSupportOnAwake)
        {
            return;
        }

        Debug.Log(GetSupportSummary());
    }

    public void LoadImageFromGallery(Action<Texture2D> onLoaded)
    {
        if (!ValidateCallback(onLoaded))
        {
            return;
        }

        IImageSource source = CreateImageSource();
        ImageSourceAvailability availability = source.GetAvailability(ImageRequestKind.Gallery);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("ImageLoader: " + availability.Reason);
            return;
        }

        source.LoadFromGallery(texture => ProcessAndReturn(texture, onLoaded));
    }

    public void LoadImageFromCamera(Action<Texture2D> onLoaded)
    {
        if (!ValidateCallback(onLoaded))
        {
            return;
        }

        IImageSource source = CreateImageSource();
        ImageSourceAvailability availability = source.GetAvailability(ImageRequestKind.Camera);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("ImageLoader: " + availability.Reason);
            return;
        }

        source.LoadFromCamera(texture => ProcessAndReturn(texture, onLoaded));
    }

    public bool CanLoadFromGallery()
    {
        return CreateImageSource().GetAvailability(ImageRequestKind.Gallery).IsSupported;
    }

    public bool CanLoadFromCamera()
    {
        return CreateImageSource().GetAvailability(ImageRequestKind.Camera).IsSupported;
    }

    public Texture2D ProcessExternalTexture(Texture2D texture)
    {
        return ProcessTexture(texture);
    }

    public string GetSupportSummary()
    {
        IImageSource source = CreateImageSource();
        ImageSourceAvailability gallery = source.GetAvailability(ImageRequestKind.Gallery);
        ImageSourceAvailability camera = source.GetAvailability(ImageRequestKind.Camera);

        string gallerySummary = gallery.IsSupported ? "Gallery ready" : "Gallery unavailable: " + gallery.Reason;
        string cameraSummary = camera.IsSupported ? "Camera ready" : "Camera unavailable: " + camera.Reason;

        return "ImageLoader: " + gallerySummary + " | " + cameraSummary;
    }

    private bool ValidateCallback(Action<Texture2D> onLoaded)
    {
        if (onLoaded != null)
        {
            return true;
        }

        Debug.LogWarning("ImageLoader: onLoaded callback is null.");
        return false;
    }

    private IImageSource CreateImageSource()
    {
#if UNITY_EDITOR
        return new EditorImageSource(useMockInEditor, editorMockTexture);
#else
        return new MobileImageSource(maxTextureSize, mobileBackend);
#endif
    }

    private void ProcessAndReturn(Texture2D texture, Action<Texture2D> onLoaded)
    {
        onLoaded.Invoke(ProcessTexture(texture));
    }

    private Texture2D ProcessTexture(Texture2D texture)
    {
        if (texture == null)
        {
            return null;
        }

        if (!ShouldProcessOnCurrentPlatform())
        {
            return NormalizeTextureForRuntimeUse(texture);
        }

        try
        {
            ImageProcessingOptions options = new ImageProcessingOptions
            {
                maxTextureSize = maxTextureSize,
                forcePowerOfTwoOutput = forcePowerOfTwoOutput,
                autoCropWhitePaper = autoCropWhitePaper,
                whiteThreshold = whiteThreshold,
                contentPaddingPercent = contentPaddingPercent,
                minColorSaturation = minColorSaturation,
                composeToSquare = composeToSquare,
                compositionMode = compositionMode,
                squareBackgroundColor = squareBackgroundColor
            };

            ImageProcessor processor = new ImageProcessor(options);
            Texture2D processed = processor.Process(texture);
            Texture2D finalTexture = processed != null ? processed : texture;
            return NormalizeTextureForRuntimeUse(finalTexture);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return NormalizeTextureForRuntimeUse(texture);
        }
    }

    private bool ShouldProcessOnCurrentPlatform()
    {
#if UNITY_EDITOR
        return true;
#else
        if (!MobilePlatformInfo.IsMobilePlatform)
        {
            return true;
        }

        return processImagesOnMobile;
#endif
    }

    private Texture2D NormalizeTextureForRuntimeUse(Texture2D texture)
    {
        if (texture == null)
        {
            return null;
        }

        try
        {
            RenderTexture rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;

            Graphics.Blit(texture, rt);
            RenderTexture.active = rt;

            Texture2D normalized = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            normalized.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            normalized.Apply(false, false);
            normalized.wrapMode = TextureWrapMode.Repeat;
            normalized.filterMode = FilterMode.Bilinear;
            normalized.anisoLevel = 1;

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            return normalized;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return texture;
        }
    }
}
