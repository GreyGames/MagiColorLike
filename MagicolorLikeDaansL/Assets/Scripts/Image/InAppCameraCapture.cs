using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

public class InAppCameraCapture : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private RectTransform previewParent;
    [SerializeField] private RectTransform guideFrameRect;
    [SerializeField] private bool keepPanelVisibleOnOpen = true;

    [Header("Capture Processing")]
    [SerializeField] private ImageLoader imageLoader;
    [SerializeField] private bool processWithImageLoader = true;
    [SerializeField] private bool cropToGuideAspect = true;
    [Tooltip("When enabled, the captured image is cropped to the exact pixels that are behind the on-screen guide frame.\n" +
             "This makes the result match what the user aligned inside the frame (instead of a generic center-crop).\n" +
             "Requires both a guide frame and a camera preview RawImage. Falls back to center-crop if unavailable.")]
    [SerializeField] private bool cropToGuideFrameRect = true;
    [Tooltip("Optional inset applied to the guide crop rect (in normalized 0..1 of the preview). Useful to exclude the frame stroke.\n" +
             "0 = no inset.")]
    [SerializeField] [Range(0f, 0.2f)] private float guideCropInsetNormalized = 0f;
    [SerializeField] [Range(0.3f, 1.8f)] private float fallbackGuideAspectRatio = 0.7071f; // A4 portrait
    [SerializeField] private int maxCaptureSize = 2048;

    [Header("Camera")]
    [SerializeField] private bool preferBackCamera = true;
    [SerializeField] private bool requestCameraPermissionOnAndroid = true;
    [SerializeField] private float startupTimeoutSeconds = 6f;
    [SerializeField] [Range(-3, 3)] private int rotationQuarterTurnOffset = 0;
    [SerializeField] private bool forceHorizontalFlip;
    [SerializeField] private bool forceVerticalFlip;
    [SerializeField] private bool verboseLogging;

    private const int RequestedCameraWidth = 1920;
    private const int RequestedCameraHeight = 1080;
    private const int RequestedCameraFps = 30;

    private RawImage previewRawImage;
    private AspectRatioFitter previewAspectFitter;
    private WebCamTexture activeWebCamTexture;
    private Coroutine startupRoutine;

    private Action<Texture2D> onCaptured;
    private Action onCancelled;

    private bool isOpen;
    private bool isReady;
    private bool wasLastStartFailure;
    private string lastFailureReason = string.Empty;

    public bool IsOpen => isOpen;
    public bool IsSupported => WebCamTexture.devices != null && WebCamTexture.devices.Length > 0;
    public bool WasLastStartFailure => wasLastStartFailure;
    public string LastFailureReason => lastFailureReason;

    public void Open(Action<Texture2D> capturedCallback, Action cancelledCallback)
    {
        if (isOpen)
        {
            CloseInternal();
        }

        wasLastStartFailure = false;
        lastFailureReason = string.Empty;
        onCaptured = capturedCallback;
        onCancelled = cancelledCallback;
        isOpen = true;
        isReady = false;

        EnsurePreviewGraphic();

        if (keepPanelVisibleOnOpen && panelRoot != null)
        {
            panelRoot.SetActive(true);
        }

        startupRoutine = StartCoroutine(StartCameraRoutine());
    }

    public void CaptureNow()
    {
        if (!isOpen || !isReady || activeWebCamTexture == null)
        {
            DebugLog("CaptureNow ignored: camera is not ready yet.");
            return;
        }

        Texture2D capturedTexture = CaptureProcessedTexture();
        Action<Texture2D> callback = onCaptured;

        CloseInternal();
        callback?.Invoke(capturedTexture);
    }

    public void Cancel()
    {
        if (!isOpen)
        {
            return;
        }

        Action callback = onCancelled;
        CloseInternal();
        callback?.Invoke();
    }

    private void Update()
    {
        if (!isOpen || !isReady || activeWebCamTexture == null || previewRawImage == null)
        {
            return;
        }

        UpdatePreviewTransform();
    }

    private IEnumerator StartCameraRoutine()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (requestCameraPermissionOnAndroid && !Permission.HasUserAuthorizedPermission(Permission.Camera))
        {
            Permission.RequestUserPermission(Permission.Camera);

            float permissionTimeout = 8f;
            while (permissionTimeout > 0f && !Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                permissionTimeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                FailAndCancel("Camera permission denied.");
                yield break;
            }
        }
#endif

        WebCamDevice[] devices = WebCamTexture.devices;
        if (devices == null || devices.Length == 0)
        {
            FailAndCancel("No camera devices available.");
            yield break;
        }

        int selectedIndex = SelectDeviceIndex(devices);
        string selectedName = devices[selectedIndex].name;

        activeWebCamTexture = new WebCamTexture(selectedName, RequestedCameraWidth, RequestedCameraHeight, RequestedCameraFps);
        previewRawImage.texture = activeWebCamTexture;
        activeWebCamTexture.Play();

        float timeout = Mathf.Max(1f, startupTimeoutSeconds);
        float elapsed = 0f;
        while (elapsed < timeout && (activeWebCamTexture.width <= 16 || activeWebCamTexture.height <= 16))
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        startupRoutine = null;

        if (activeWebCamTexture.width <= 16 || activeWebCamTexture.height <= 16)
        {
            FailAndCancel("Camera did not start in time.");
            yield break;
        }

        isReady = true;
        if (previewRawImage != null)
        {
            previewRawImage.color = Color.white;
        }
        DebugLog("In-app camera ready: " + activeWebCamTexture.width + "x" + activeWebCamTexture.height + " (" + selectedName + ")");
    }

    private int SelectDeviceIndex(WebCamDevice[] devices)
    {
        if (!preferBackCamera || devices == null || devices.Length == 0)
        {
            return 0;
        }

        for (int i = 0; i < devices.Length; i++)
        {
            if (!devices[i].isFrontFacing)
            {
                return i;
            }
        }

        return 0;
    }

    private Texture2D CaptureProcessedTexture()
    {
        Texture2D captured = CaptureRawOrientedTexture();
        if (captured == null)
        {
            return null;
        }

        if (cropToGuideAspect)
        {
            bool croppedToFrame = false;
            if (cropToGuideFrameRect)
            {
                croppedToFrame = TryCropToGuideFrameRect(captured, out Texture2D frameCropped);
                if (croppedToFrame && frameCropped != null)
                {
                    captured = frameCropped;
                }
            }

            if (!croppedToFrame)
            {
                float aspect = ResolveGuideAspectRatio();
                captured = CropCenterToAspect(captured, aspect);
            }
        }

        captured = ResizeIfNeeded(captured, Mathf.Max(64, maxCaptureSize));

        if (processWithImageLoader && imageLoader != null)
        {
            Texture2D processed = imageLoader.ProcessExternalTexture(captured);
            if (processed != null)
            {
                captured = processed;
            }
        }

        captured.wrapMode = TextureWrapMode.Clamp;
        captured.filterMode = FilterMode.Bilinear;
        captured.anisoLevel = 1;
        return captured;
    }

    private Texture2D CaptureRawOrientedTexture()
    {
        if (activeWebCamTexture == null)
        {
            return null;
        }

        int width = activeWebCamTexture.width;
        int height = activeWebCamTexture.height;
        if (width <= 16 || height <= 16)
        {
            return null;
        }

        Color32[] pixels = activeWebCamTexture.GetPixels32();
        Texture2D source = new Texture2D(width, height, TextureFormat.RGBA32, false);
        source.SetPixels32(pixels);
        source.Apply(false, false);

        Texture2D oriented = source;

        if (activeWebCamTexture.videoVerticallyMirrored)
        {
            oriented = FlipTexture(oriented, horizontal: false, vertical: true);
        }

        int rotation = NormalizeRotation(activeWebCamTexture.videoRotationAngle + (rotationQuarterTurnOffset * 90));
        if (rotation != 0)
        {
            oriented = RotateTexture(oriented, rotation);
        }

        if (forceHorizontalFlip || forceVerticalFlip)
        {
            oriented = FlipTexture(oriented, forceHorizontalFlip, forceVerticalFlip);
        }

        oriented.wrapMode = TextureWrapMode.Clamp;
        oriented.filterMode = FilterMode.Bilinear;
        return oriented;
    }

    private void UpdatePreviewTransform()
    {
        if (previewRawImage == null || previewAspectFitter == null || activeWebCamTexture == null)
        {
            return;
        }

        int rotation = NormalizeRotation(activeWebCamTexture.videoRotationAngle + (rotationQuarterTurnOffset * 90));
        previewRawImage.rectTransform.localEulerAngles = new Vector3(0f, 0f, -rotation);

        bool mirroredVertically = activeWebCamTexture.videoVerticallyMirrored ^ forceVerticalFlip;
        float uvX = forceHorizontalFlip ? 1f : 0f;
        float uvY = mirroredVertically ? 1f : 0f;
        float uvW = forceHorizontalFlip ? -1f : 1f;
        float uvH = mirroredVertically ? -1f : 1f;
        previewRawImage.uvRect = new Rect(uvX, uvY, uvW, uvH);

        float ratio = activeWebCamTexture.width / (float)Mathf.Max(1, activeWebCamTexture.height);
        if (rotation == 90 || rotation == 270)
        {
            ratio = 1f / Mathf.Max(0.0001f, ratio);
        }

        previewAspectFitter.aspectRatio = Mathf.Max(0.0001f, ratio);
    }

    private float ResolveGuideAspectRatio()
    {
        if (guideFrameRect != null)
        {
            Rect rect = guideFrameRect.rect;
            if (rect.width > 0.1f && rect.height > 0.1f)
            {
                return Mathf.Abs(rect.width / rect.height);
            }
        }

        return Mathf.Clamp(fallbackGuideAspectRatio, 0.3f, 1.8f);
    }

    private bool TryCropToGuideFrameRect(Texture2D orientedSource, out Texture2D cropped)
    {
        cropped = null;

        if (orientedSource == null || previewRawImage == null || guideFrameRect == null)
        {
            return false;
        }

        RectTransform previewRectTransform = previewRawImage.rectTransform;
        if (previewRectTransform == null)
        {
            return false;
        }

        Canvas canvas = guideFrameRect.GetComponentInParent<Canvas>();
        Camera uiCamera = null;
        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            uiCamera = canvas.worldCamera;
        }

        Rect previewScreenRect = GetScreenRect(previewRectTransform, uiCamera);
        Rect guideScreenRect = GetScreenRect(guideFrameRect, uiCamera);

        if (previewScreenRect.width < 8f || previewScreenRect.height < 8f)
        {
            return false;
        }

        Rect intersection = Intersect(previewScreenRect, guideScreenRect);
        if (intersection.width < 8f || intersection.height < 8f)
        {
            DebugLog("Guide frame does not overlap preview enough; falling back to center crop.");
            return false;
        }

        // Normalized (0..1) rect in preview space
        float nx0 = (intersection.xMin - previewScreenRect.xMin) / previewScreenRect.width;
        float ny0 = (intersection.yMin - previewScreenRect.yMin) / previewScreenRect.height;
        float nx1 = (intersection.xMax - previewScreenRect.xMin) / previewScreenRect.width;
        float ny1 = (intersection.yMax - previewScreenRect.yMin) / previewScreenRect.height;

        // Optional inset to avoid capturing the visible border.
        float inset = Mathf.Clamp01(guideCropInsetNormalized);
        nx0 = Mathf.Clamp01(nx0 + inset);
        ny0 = Mathf.Clamp01(ny0 + inset);
        nx1 = Mathf.Clamp01(nx1 - inset);
        ny1 = Mathf.Clamp01(ny1 - inset);

        if (nx1 <= nx0 || ny1 <= ny0)
        {
            return false;
        }

        int srcW = orientedSource.width;
        int srcH = orientedSource.height;

        int cropX = Mathf.Clamp(Mathf.RoundToInt(nx0 * srcW), 0, srcW - 1);
        int cropY = Mathf.Clamp(Mathf.RoundToInt(ny0 * srcH), 0, srcH - 1);
        int cropW = Mathf.Clamp(Mathf.RoundToInt((nx1 - nx0) * srcW), 1, srcW - cropX);
        int cropH = Mathf.Clamp(Mathf.RoundToInt((ny1 - ny0) * srcH), 1, srcH - cropY);

        DebugLog($"Cropping to guide frame. preview={previewScreenRect} guide={guideScreenRect} intersect={intersection} " +
                 $"n=({nx0:0.###},{ny0:0.###})-({nx1:0.###},{ny1:0.###}) px=({cropX},{cropY},{cropW},{cropH}) " +
                 $"src={srcW}x{srcH}");

        cropped = new Texture2D(cropW, cropH, TextureFormat.RGBA32, false);
        cropped.SetPixels(orientedSource.GetPixels(cropX, cropY, cropW, cropH));
        cropped.Apply(false, false);
        cropped.wrapMode = TextureWrapMode.Clamp;
        cropped.filterMode = FilterMode.Bilinear;
        cropped.anisoLevel = 1;
        return true;
    }

    private static Rect GetScreenRect(RectTransform rectTransform, Camera uiCamera)
    {
        Vector3[] corners = new Vector3[4];
        rectTransform.GetWorldCorners(corners);
        Vector2 bl = RectTransformUtility.WorldToScreenPoint(uiCamera, corners[0]);
        Vector2 tr = RectTransformUtility.WorldToScreenPoint(uiCamera, corners[2]);
        float xMin = Mathf.Min(bl.x, tr.x);
        float xMax = Mathf.Max(bl.x, tr.x);
        float yMin = Mathf.Min(bl.y, tr.y);
        float yMax = Mathf.Max(bl.y, tr.y);
        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    private static Rect Intersect(Rect a, Rect b)
    {
        float xMin = Mathf.Max(a.xMin, b.xMin);
        float yMin = Mathf.Max(a.yMin, b.yMin);
        float xMax = Mathf.Min(a.xMax, b.xMax);
        float yMax = Mathf.Min(a.yMax, b.yMax);

        if (xMax <= xMin || yMax <= yMin)
        {
            return new Rect(0f, 0f, 0f, 0f);
        }

        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    private Texture2D CropCenterToAspect(Texture2D source, float targetAspect)
    {
        if (source == null)
        {
            return null;
        }

        int width = source.width;
        int height = source.height;
        float sourceAspect = width / (float)Mathf.Max(1, height);
        float safeTarget = Mathf.Clamp(targetAspect, 0.3f, 1.8f);

        int cropWidth = width;
        int cropHeight = height;

        if (sourceAspect > safeTarget)
        {
            cropWidth = Mathf.Clamp(Mathf.RoundToInt(height * safeTarget), 1, width);
        }
        else
        {
            cropHeight = Mathf.Clamp(Mathf.RoundToInt(width / safeTarget), 1, height);
        }

        int cropX = (width - cropWidth) / 2;
        int cropY = (height - cropHeight) / 2;

        Texture2D cropped = new Texture2D(cropWidth, cropHeight, TextureFormat.RGBA32, false);
        cropped.SetPixels(source.GetPixels(cropX, cropY, cropWidth, cropHeight));
        cropped.Apply(false, false);
        return cropped;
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
        int width = Mathf.Max(2, Mathf.RoundToInt(source.width * scale));
        int height = Mathf.Max(2, Mathf.RoundToInt(source.height * scale));
        return ResizeTexture(source, width, height);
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
        result.wrapMode = TextureWrapMode.Clamp;
        result.filterMode = FilterMode.Bilinear;
        result.anisoLevel = 1;

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return result;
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

    private Texture2D RotateTexture(Texture2D source, int angle)
    {
        int normalized = NormalizeRotation(angle);
        if (normalized == 0)
        {
            return source;
        }

        int width = source.width;
        int height = source.height;
        Color32[] src = source.GetPixels32();

        if (normalized == 180)
        {
            Color32[] dst180 = new Color32[src.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int sourceIndex = (y * width) + x;
                    int targetIndex = ((height - 1 - y) * width) + (width - 1 - x);
                    dst180[targetIndex] = src[sourceIndex];
                }
            }

            Texture2D rotated180 = new Texture2D(width, height, TextureFormat.RGBA32, false);
            rotated180.SetPixels32(dst180);
            rotated180.Apply(false, false);
            return rotated180;
        }

        Color32[] dst90 = new Color32[src.Length];
        if (normalized == 90)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int sourceIndex = (y * width) + x;
                    int targetX = height - 1 - y;
                    int targetY = x;
                    int targetIndex = (targetY * height) + targetX;
                    dst90[targetIndex] = src[sourceIndex];
                }
            }
        }
        else // 270
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int sourceIndex = (y * width) + x;
                    int targetX = y;
                    int targetY = width - 1 - x;
                    int targetIndex = (targetY * height) + targetX;
                    dst90[targetIndex] = src[sourceIndex];
                }
            }
        }

        Texture2D rotated90 = new Texture2D(height, width, TextureFormat.RGBA32, false);
        rotated90.SetPixels32(dst90);
        rotated90.Apply(false, false);
        return rotated90;
    }

    private int NormalizeRotation(int angle)
    {
        int normalized = angle % 360;
        if (normalized < 0)
        {
            normalized += 360;
        }

        if (normalized < 45)
        {
            return 0;
        }
        if (normalized < 135)
        {
            return 90;
        }
        if (normalized < 225)
        {
            return 180;
        }
        if (normalized < 315)
        {
            return 270;
        }

        return 0;
    }

    private void EnsurePreviewGraphic()
    {
        if (previewParent == null && panelRoot != null)
        {
            previewParent = panelRoot.transform as RectTransform;
        }

        if (previewParent == null)
        {
            Debug.LogWarning("InAppCameraCapture: Preview parent is not assigned.");
            return;
        }

        if (previewRawImage != null)
        {
            return;
        }

        GameObject previewObject = new GameObject("CameraPreview", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        previewObject.layer = previewParent.gameObject.layer;
        RectTransform rectTransform = previewObject.GetComponent<RectTransform>();
        rectTransform.SetParent(previewParent, false);
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.localScale = Vector3.one;
        rectTransform.SetSiblingIndex(0);

        previewRawImage = previewObject.GetComponent<RawImage>();
        previewRawImage.color = Color.clear;
        previewRawImage.raycastTarget = false;

        previewAspectFitter = previewObject.GetComponent<AspectRatioFitter>();
        previewAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        previewAspectFitter.aspectRatio = 1f;
    }

    private void FailAndCancel(string reason)
    {
        wasLastStartFailure = true;
        lastFailureReason = reason ?? string.Empty;
        Debug.LogWarning("InAppCameraCapture: " + reason);
        Action callback = onCancelled;
        CloseInternal();
        callback?.Invoke();
    }

    private void CloseInternal()
    {
        if (startupRoutine != null)
        {
            StopCoroutine(startupRoutine);
            startupRoutine = null;
        }

        isOpen = false;
        isReady = false;

        if (activeWebCamTexture != null)
        {
            if (activeWebCamTexture.isPlaying)
            {
                activeWebCamTexture.Stop();
            }

            Destroy(activeWebCamTexture);
            activeWebCamTexture = null;
        }

        if (previewRawImage != null)
        {
            previewRawImage.texture = null;
            previewRawImage.color = Color.clear;
        }

        if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }

        onCaptured = null;
        onCancelled = null;
    }

    private void DebugLog(string message)
    {
        if (!verboseLogging)
        {
            return;
        }

        Debug.Log("InAppCameraCapture: " + message);
    }
}
