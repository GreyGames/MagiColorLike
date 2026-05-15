using UnityEngine;
using UnityEngine;
using UnityEngine.UI;
using System;

public class CustomizeController : MonoBehaviour
{
    [SerializeField] private ImageLoader imageLoader;
    [SerializeField] private CharacterCustomizer characterCustomizer;
    [Header("UI Feedback")]
    [SerializeField] private Text statusText;
    [SerializeField] private string idleStatusMessage = "Select a body part and choose an image.";
    [SerializeField] private float temporaryStatusDuration = 2.5f;
    [Header("Template Mapping")]
    [SerializeField] private bool useBodyPartTemplateMapper = true;
    [SerializeField] private BodyPartTemplateMapper bodyPartTemplateMapper;
    [Header("In-App Camera")]
    [SerializeField] private bool useInAppCameraCapture = true;
    [SerializeField] private InAppCameraCapture inAppCameraCapture;
    [SerializeField] private bool fallbackToNativeCameraIfInAppFails = true;
    [Header("Camera Guide")]
    [SerializeField] private bool showCameraGuideBeforeCapture = true;
    [SerializeField] private GameObject cameraGuidePanel;
    [SerializeField] private GameObject[] uiPanelsToHideDuringCameraGuide;
    [Header("Camera Guide Overlay (Optional)")]
    [Tooltip("UI RawImage inside the guide frame that shows the selected body part's 'camera cover' overlay (for alignment).")]
    [SerializeField] private RawImage cameraGuideOverlayRawImage;
    [Range(0f, 1f)]
    [SerializeField] private float cameraGuideOverlayAlpha = 0.35f;

    private Coroutine statusRoutine;
    private bool[] uiPanelsActiveBeforeGuide;

    private void Start()
    {
        if (bodyPartTemplateMapper == null)
        {
            bodyPartTemplateMapper = GetComponent<BodyPartTemplateMapper>();
        }

        if (inAppCameraCapture == null)
        {
            inAppCameraCapture = GetComponent<InAppCameraCapture>();
        }

        if (cameraGuidePanel != null)
        {
            cameraGuidePanel.SetActive(false);
        }

        SetPersistentStatus(idleStatusMessage);
    }

    public void SelectHead()
    {
        SelectBodyPart(BodyPartId.Head);
    }

    public void SelectBody()
    {
        SelectBodyPart(BodyPartId.Body);
    }

    public void SelectArmLeft()
    {
        SelectBodyPart(BodyPartId.ArmLeft);
    }

    public void SelectArmRight()
    {
        SelectBodyPart(BodyPartId.ArmRight);
    }

    public void SelectLegLeft()
    {
        SelectBodyPart(BodyPartId.LegLeft);
    }

    public void SelectLegRight()
    {
        SelectBodyPart(BodyPartId.LegRight);
    }

    public bool SelectBodyPart(BodyPartId partId)
    {
        if (characterCustomizer == null)
        {
            Debug.LogWarning("CustomizeController: CharacterCustomizer is not assigned.");
            SetTemporaryStatus("Character customizer is not assigned.");
            return false;
        }

        bool foundExactMatch = characterCustomizer.SetActivePart(partId);
        SetTemporaryStatus(partId + " selected.");
        if (cameraGuidePanel != null && cameraGuidePanel.activeSelf)
        {
            UpdateCameraGuideOverlay();
        }
        return foundExactMatch;
    }

    public void OnSelectImage()
    {
        if (imageLoader == null)
        {
            Debug.LogWarning("CustomizeController: ImageLoader is not assigned.");
            SetTemporaryStatus("Image loader is not assigned.");
            return;
        }

        if (!imageLoader.CanLoadFromGallery())
        {
            Debug.LogWarning("CustomizeController: Gallery input is not available on this platform/setup.");
            SetTemporaryStatus("Gallery is not available on this platform/setup.");
            return;
        }

        SetTemporaryStatus("Opening gallery...", 5f);
        imageLoader.LoadImageFromGallery(OnImageLoaded);
    }

    public void OnTakePhoto()
    {
        if (useInAppCameraCapture && inAppCameraCapture != null)
        {
            SetCameraGuideVisible(true);
            SetTemporaryStatus("Place the A4 inside the frame, then tap Capture.");
            inAppCameraCapture.Open(OnInAppCaptureCompleted, OnInAppCaptureCancelled);
            return;
        }

        if (showCameraGuideBeforeCapture && cameraGuidePanel != null && !cameraGuidePanel.activeSelf)
        {
            SetCameraGuideVisible(true);
            SetTemporaryStatus("Place the A4 inside the frame, then tap Capture.");
            return;
        }

        StartCameraCapture();
    }

    public void ContinueTakePhotoFromGuide()
    {
        if (useInAppCameraCapture && inAppCameraCapture != null && inAppCameraCapture.IsOpen)
        {
            inAppCameraCapture.CaptureNow();
            return;
        }

        SetCameraGuideVisible(false);

        StartCameraCapture();
    }

    public void CancelTakePhotoGuide()
    {
        if (useInAppCameraCapture && inAppCameraCapture != null && inAppCameraCapture.IsOpen)
        {
            inAppCameraCapture.Cancel();
            return;
        }

        SetCameraGuideVisible(false);

        SetTemporaryStatus("Camera cancelled.");
    }

    private void OnInAppCaptureCompleted(Texture2D texture)
    {
        SetCameraGuideVisible(false);
        OnImageLoaded(texture);
    }

    private void OnInAppCaptureCancelled()
    {
        SetCameraGuideVisible(false);

        if (fallbackToNativeCameraIfInAppFails && inAppCameraCapture != null && inAppCameraCapture.WasLastStartFailure)
        {
            string reason = string.IsNullOrWhiteSpace(inAppCameraCapture.LastFailureReason)
                ? "In-app camera unavailable. Opening native camera..."
                : "In-app camera unavailable (" + inAppCameraCapture.LastFailureReason + "). Opening native camera...";
            SetTemporaryStatus(reason, 3f);
            StartCameraCapture();
            return;
        }

        SetTemporaryStatus("Camera cancelled.");
    }

    private void StartCameraCapture()
    {
        if (imageLoader == null)
        {
            Debug.LogWarning("CustomizeController: ImageLoader is not assigned.");
            SetTemporaryStatus("Image loader is not assigned.");
            return;
        }

        if (!imageLoader.CanLoadFromCamera())
        {
            Debug.LogWarning("CustomizeController: Camera input is not available on this platform/setup.");
            SetTemporaryStatus("Camera is not available on this platform/setup.");
            return;
        }

        SetTemporaryStatus("Opening camera...", 5f);
        imageLoader.LoadImageFromCamera(OnImageLoaded);
    }

    private void SetCameraGuideVisible(bool visible)
    {
        if (cameraGuidePanel != null)
        {
            cameraGuidePanel.SetActive(visible);
        }

        if (visible)
        {
            UpdateCameraGuideOverlay();
        }
        else
        {
            ClearCameraGuideOverlay();
        }

        if (uiPanelsToHideDuringCameraGuide == null || uiPanelsToHideDuringCameraGuide.Length == 0)
        {
            return;
        }

        if (visible)
        {
            uiPanelsActiveBeforeGuide = new bool[uiPanelsToHideDuringCameraGuide.Length];
        }

        for (int i = 0; i < uiPanelsToHideDuringCameraGuide.Length; i++)
        {
            if (uiPanelsToHideDuringCameraGuide[i] == null)
            {
                continue;
            }

            if (visible)
            {
                uiPanelsActiveBeforeGuide[i] = uiPanelsToHideDuringCameraGuide[i].activeSelf;
                uiPanelsToHideDuringCameraGuide[i].SetActive(false);
                continue;
            }

            bool restoreState = true;
            if (uiPanelsActiveBeforeGuide != null && i < uiPanelsActiveBeforeGuide.Length)
            {
                restoreState = uiPanelsActiveBeforeGuide[i];
            }

            uiPanelsToHideDuringCameraGuide[i].SetActive(restoreState);
        }

        if (!visible)
        {
            uiPanelsActiveBeforeGuide = null;
        }
    }

    private void UpdateCameraGuideOverlay()
    {
        if (cameraGuideOverlayRawImage == null)
        {
            return;
        }

        Texture2D cover = null;
        if (bodyPartTemplateMapper != null && characterCustomizer != null)
        {
            bodyPartTemplateMapper.TryGetCameraGuideCover(characterCustomizer.ActivePartId, out cover);
        }

        cameraGuideOverlayRawImage.texture = cover;
        if (cover == null)
        {
            cameraGuideOverlayRawImage.color = Color.clear;
            return;
        }

        Color c = Color.white;
        c.a = Mathf.Clamp01(cameraGuideOverlayAlpha);
        cameraGuideOverlayRawImage.color = c;
        cameraGuideOverlayRawImage.raycastTarget = false;
    }

    private void ClearCameraGuideOverlay()
    {
        if (cameraGuideOverlayRawImage == null)
        {
            return;
        }

        cameraGuideOverlayRawImage.texture = null;
        cameraGuideOverlayRawImage.color = Color.clear;
    }

    public void ClearSelectedImage()
    {
        if (characterCustomizer == null)
        {
            Debug.LogWarning("CustomizeController: CharacterCustomizer is not assigned.");
            SetTemporaryStatus("Character customizer is not assigned.");
            return;
        }

        characterCustomizer.ClearActive();
        SetTemporaryStatus("Image cleared.");
    }

    private void OnImageLoaded(Texture2D texture)
    {
        if (characterCustomizer == null)
        {
            Debug.LogWarning("CustomizeController: CharacterCustomizer is not assigned.");
            SetTemporaryStatus("Character customizer is not assigned.");
            return;
        }

        if (texture == null)
        {
            SetTemporaryStatus("No valid image loaded.");
            return;
        }

        SetPersistentStatus("Applying image...");
        try
        {
            Texture2D textureToApply = texture;
            if (useBodyPartTemplateMapper && bodyPartTemplateMapper != null)
            {
                Texture2D mappedTexture = bodyPartTemplateMapper.MapTexture(characterCustomizer.ActivePartId, texture);
                if (mappedTexture != null)
                {
                    textureToApply = mappedTexture;
                }
            }
            else
            {
                Debug.Log("CustomizeController: Template mapper skipped (enabled=" + useBodyPartTemplateMapper + ", ref=" + (bodyPartTemplateMapper != null) + ")");
            }

            characterCustomizer.ApplyToActive(textureToApply);
            SetTemporaryStatus("Image applied.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetTemporaryStatus("Failed to apply image.");
        }
    }

    private void SetPersistentStatus(string message)
    {
        if (statusRoutine != null)
        {
            StopCoroutine(statusRoutine);
            statusRoutine = null;
        }

        ApplyStatus(message);
    }

    private void SetTemporaryStatus(string message)
    {
        SetTemporaryStatus(message, temporaryStatusDuration);
    }

    private void SetTemporaryStatus(string message, float duration)
    {
        SetPersistentStatus(message);

        if (duration <= 0f)
        {
            return;
        }

        statusRoutine = StartCoroutine(RestoreIdleStatusAfterDelay(duration));
    }

    private System.Collections.IEnumerator RestoreIdleStatusAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        statusRoutine = null;
        ApplyStatus(idleStatusMessage);
    }

    private void ApplyStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }

        if (!string.IsNullOrEmpty(message))
        {
            Debug.Log("CustomizeController: " + message);
        }
    }
}
