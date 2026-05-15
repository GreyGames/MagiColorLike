using UnityEngine;
using UnityEngine.UI;

public class DrawingTemplatesTabUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DrawingTemplateLibrary drawingTemplateLibrary;
    [SerializeField] private Canvas canvasRoot;
    [SerializeField] private Text appStatusText;

    [Header("Scene UI (Optional)")]
    [Tooltip("If you already placed the Drawings UI in the scene, assign its root RectTransform here (usually a GameObject named 'DrawingTemplatesTabUI').\nIf left empty, the script will try to find it under the assigned Canvas by name.")]
    [SerializeField] private RectTransform sceneUiRoot;
    [Tooltip("If true, this script will auto-wire button callbacks on the scene UI by matching the runtime-generated names.\nTurn this off if you prefer to wire the buttons manually in the Inspector.")]
    [SerializeField] private bool autoWireSceneUiButtons = true;

    [Header("Panel Visibility")]
    [Tooltip("Panels to hide while the Drawings tab is open (e.g. CustomizePanel). States are restored on close.")]
    [SerializeField] private GameObject[] panelsToHideWhenOpen;

    [Header("Behavior")]
    [SerializeField] private bool autoBuildRuntimeUi = true;
    [SerializeField] private bool startPanelOpen;

    [Header("Labels")]
    [SerializeField] private string tabButtonLabel = "Drawings";
    [SerializeField] private string openPrintButtonLabel = "Save / Print";
    [SerializeField] private string openFolderButtonLabel = "Open Folder";
    [SerializeField] private string closeButtonLabel = "Close";

    private GameObject runtimeRoot;
    private GameObject panel;
    private RawImage previewImage;
    private Text headerText;
    private Text nameText;
    private Text statusText;
    private Button prevButton;
    private Button nextButton;
    private Button openPrintButton;

    private int currentIndex;
    private Font cachedFont;
    private bool[] panelsActiveBeforeOpen;
    private bool lastPanelVisible;
    private bool hasCapturedPanelsState;

    private void Start()
    {
        if (drawingTemplateLibrary == null)
        {
            drawingTemplateLibrary = GetComponent<DrawingTemplateLibrary>();
            if (drawingTemplateLibrary == null)
            {
                drawingTemplateLibrary = FindAnyObjectByType<DrawingTemplateLibrary>();
            }
        }

        if (canvasRoot == null)
        {
            canvasRoot = FindAnyObjectByType<Canvas>();
        }

        bool boundToSceneUi = BindSceneUiIfPresent();
        if (!boundToSceneUi && autoBuildRuntimeUi)
        {
            BuildRuntimeUiIfNeeded();
        }

        if (panel == null)
        {
            Debug.LogWarning("DrawingTemplatesTabUI: No panel is configured/found. (autoBuildRuntimeUi=" + autoBuildRuntimeUi + ")");
            return;
        }

        SetPanelVisible(startPanelOpen);
        lastPanelVisible = panel != null && panel.activeSelf;
        SetExternalPanelsVisible(!startPanelOpen);
        Refresh();
    }

    private bool BindSceneUiIfPresent()
    {
        if (canvasRoot == null)
        {
            return false;
        }

        if (sceneUiRoot == null)
        {
            Transform found = canvasRoot.transform.Find("DrawingTemplatesTabUI");
            if (found != null)
            {
                sceneUiRoot = found as RectTransform;
            }
        }

        if (sceneUiRoot == null)
        {
            return false;
        }

        runtimeRoot = sceneUiRoot.gameObject;

        // Expected hierarchy matches the runtime-generated UI names.
        Transform panelTransform = sceneUiRoot.Find("DrawingTemplatesPanel");
        if (panelTransform != null)
        {
            panel = panelTransform.gameObject;
        }

        if (panel == null)
        {
            return false;
        }

        Transform panelRoot = panel.transform;

        // Bind UI elements (optional but enables preview/status/disable behavior).
        Transform preview = panelRoot.Find("PreviewImage");
        if (preview != null) previewImage = preview.GetComponent<RawImage>();

        Transform name = panelRoot.Find("TemplateNameText");
        if (name != null) nameText = name.GetComponent<Text>();

        Transform status = panelRoot.Find("StatusText");
        if (status != null) statusText = status.GetComponent<Text>();

        prevButton = FindButton(panelRoot, "PrevTemplateButton", prevButton);
        nextButton = FindButton(panelRoot, "NextTemplateButton", nextButton);
        openPrintButton = FindButton(panelRoot, "OpenPrintTemplateButton", openPrintButton);

        if (autoWireSceneUiButtons)
        {
            Button openTabButton = FindButton(sceneUiRoot, "OpenDrawingsTabButton", null);
            Button openFolderButton = FindButton(panelRoot, "OpenTemplateFolderButton", null);
            Button closeButton = FindButton(panelRoot, "CloseDrawingsTabButton", null);

            if (openTabButton != null)
            {
                openTabButton.onClick.RemoveAllListeners();
                openTabButton.onClick.AddListener(OpenTab);
            }

            if (prevButton != null)
            {
                prevButton.onClick.RemoveAllListeners();
                prevButton.onClick.AddListener(PreviousTemplate);
            }

            if (nextButton != null)
            {
                nextButton.onClick.RemoveAllListeners();
                nextButton.onClick.AddListener(NextTemplate);
            }

            if (openPrintButton != null)
            {
                openPrintButton.onClick.RemoveAllListeners();
                openPrintButton.onClick.AddListener(OpenOrPrintSelected);
            }

            if (openFolderButton != null)
            {
                openFolderButton.onClick.RemoveAllListeners();
                openFolderButton.onClick.AddListener(OpenFolder);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(CloseTab);
            }
        }

        return true;
    }

    private Button FindButton(Transform root, string objectName, Button fallback)
    {
        if (root == null)
        {
            return fallback;
        }

        Transform t = root.Find(objectName);
        if (t == null)
        {
            return fallback;
        }

        Button b = t.GetComponent<Button>();
        return b != null ? b : fallback;
    }

    private void Update()
    {
        if (panel == null)
        {
            return;
        }

        bool visibleNow = panel.activeSelf;
        if (visibleNow != lastPanelVisible)
        {
            // Transition: store/restore exactly once.
            SetExternalPanelsVisible(!visibleNow);
            lastPanelVisible = visibleNow;
        }

        // If some other script re-enables panels while the drawings tab is open,
        // force them back off without overwriting the stored "before open" state.
        if (visibleNow)
        {
            ForceExternalPanelsActive(false);
        }
    }

    public void OpenTab()
    {
        if (panel != null && panel.activeSelf)
        {
            // Already open; don't overwrite stored external panel states.
            Refresh();
            return;
        }

        SetPanelVisible(true);
        SetExternalPanelsVisible(false);
        lastPanelVisible = true;
        Refresh();
    }

    public void CloseTab()
    {
        if (panel != null && !panel.activeSelf)
        {
            // Already closed.
            SetExternalPanelsVisible(true);
            lastPanelVisible = false;
            return;
        }

        SetPanelVisible(false);
        SetExternalPanelsVisible(true);
        lastPanelVisible = false;
    }

    public void ToggleTab()
    {
        bool makeVisible = panel == null || !panel.activeSelf;
        SetPanelVisible(makeVisible);
        SetExternalPanelsVisible(!makeVisible);
        if (makeVisible)
        {
            Refresh();
        }
    }

    public void NextTemplate()
    {
        int count = drawingTemplateLibrary != null ? drawingTemplateLibrary.TemplateCount : 0;
        if (count <= 0)
        {
            return;
        }

        currentIndex = (currentIndex + 1) % count;
        Refresh();
    }

    public void PreviousTemplate()
    {
        int count = drawingTemplateLibrary != null ? drawingTemplateLibrary.TemplateCount : 0;
        if (count <= 0)
        {
            return;
        }

        currentIndex = (currentIndex - 1 + count) % count;
        Refresh();
    }

    public void OpenOrPrintSelected()
    {
        if (drawingTemplateLibrary == null)
        {
            ApplyStatus("Template library missing.");
            return;
        }

        // Set feedback before starting; OpenTemplateAt can complete synchronously on some platforms.
        ApplyStatus("Processing...");

        bool started = drawingTemplateLibrary.OpenTemplateAt(currentIndex, OnOpenOrPrintCompleted);
        if (!started)
        {
            ApplyStatus("Could not open/export template.");
            return;
        }
    }

    public void OpenFolder()
    {
        if (drawingTemplateLibrary == null)
        {
            ApplyStatus("Template library missing.");
            return;
        }

        drawingTemplateLibrary.OpenTemplatesFolder();
        ApplyStatus("Opened template folder.");
    }

    private void OnOpenOrPrintCompleted(string message, bool success)
    {
        ApplyStatus(string.IsNullOrWhiteSpace(message) ? (success ? "Done." : "Failed.") : message);
    }

    private void BuildRuntimeUiIfNeeded()
    {
        if (runtimeRoot != null || canvasRoot == null)
        {
            return;
        }

        runtimeRoot = CreateUiObject("DrawingTemplatesTabUI", canvasRoot.transform);
        RectTransform rootRect = runtimeRoot.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        Button openTabButton = CreateButton(runtimeRoot.transform, "OpenDrawingsTabButton", tabButtonLabel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-130f, -36f), new Vector2(190f, 56f));
        openTabButton.onClick.AddListener(OpenTab);

        panel = CreateUiObject("DrawingTemplatesPanel", runtimeRoot.transform);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(760f, 1080f);
        panelRect.anchoredPosition = Vector2.zero;

        Image panelBg = panel.AddComponent<Image>();
        panelBg.color = new Color(0f, 0f, 0f, 0.84f);
        panelBg.raycastTarget = true;

        headerText = CreateText(panel.transform, "HeaderText", "Drawing Templates", 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(680f, 54f), Color.white);

        previewImage = CreateRawImage(panel.transform, "PreviewImage", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 95f), new Vector2(530f, 750f));
        AspectRatioFitter previewFitter = previewImage.gameObject.AddComponent<AspectRatioFitter>();
        previewFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        previewFitter.aspectRatio = 0.7071f;

        nameText = CreateText(panel.transform, "TemplateNameText", "-", 28, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -320f), new Vector2(650f, 44f), Color.white);
        statusText = CreateText(panel.transform, "StatusText", "", 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -470f), new Vector2(700f, 40f), new Color(0.88f, 0.88f, 0.88f, 1f));
        statusText.text = " ";

        prevButton = CreateButton(panel.transform, "PrevTemplateButton", "<", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-295f, -320f), new Vector2(78f, 52f));
        prevButton.onClick.AddListener(PreviousTemplate);

        nextButton = CreateButton(panel.transform, "NextTemplateButton", ">", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(295f, -320f), new Vector2(78f, 52f));
        nextButton.onClick.AddListener(NextTemplate);

        openPrintButton = CreateButton(panel.transform, "OpenPrintTemplateButton", openPrintButtonLabel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 112f), new Vector2(240f, 56f));
        openPrintButton.onClick.AddListener(OpenOrPrintSelected);

        Button openFolderButton = CreateButton(panel.transform, "OpenTemplateFolderButton", openFolderButtonLabel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(240f, 48f));
        openFolderButton.onClick.AddListener(OpenFolder);

        Button closeButton = CreateButton(panel.transform, "CloseDrawingsTabButton", closeButtonLabel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -56f), new Vector2(130f, 48f));
        closeButton.onClick.AddListener(CloseTab);
    }

    private void Refresh()
    {
        if (drawingTemplateLibrary == null)
        {
            ApplyStatus("Template library missing.");
            if (previewImage != null)
            {
                previewImage.texture = null;
                previewImage.color = Color.clear;
            }
            if (nameText != null)
            {
                nameText.text = "-";
            }
            return;
        }

        int count = drawingTemplateLibrary.TemplateCount;
        if (count <= 0)
        {
            ApplyStatus("No templates configured.");
            if (previewImage != null)
            {
                previewImage.texture = null;
                previewImage.color = Color.clear;
            }
            if (nameText != null)
            {
                nameText.text = "-";
            }

            if (prevButton != null) prevButton.interactable = false;
            if (nextButton != null) nextButton.interactable = false;
            if (openPrintButton != null) openPrintButton.interactable = false;
            return;
        }

        currentIndex = Mathf.Clamp(currentIndex, 0, count - 1);
        drawingTemplateLibrary.TryGetTemplate(currentIndex, out DrawingTemplateLibrary.TemplateInfo template);

        if (previewImage != null)
        {
            previewImage.texture = template.templateTexture;
            previewImage.color = template.templateTexture != null ? Color.white : new Color(0f, 0f, 0f, 0.18f);
        }

        if (nameText != null)
        {
            string displayName = string.IsNullOrWhiteSpace(template.displayName)
                ? template.bodyPart.ToString()
                : template.displayName.Trim();
            nameText.text = displayName + " (" + (currentIndex + 1) + "/" + count + ")";
        }

        if (prevButton != null) prevButton.interactable = count > 1;
        if (nextButton != null) nextButton.interactable = count > 1;
        if (openPrintButton != null) openPrintButton.interactable = true;
        ApplyStatus("");
    }

    private void SetPanelVisible(bool visible)
    {
        if (panel != null)
        {
            panel.SetActive(visible);
        }
    }

    private void SetExternalPanelsVisible(bool visible)
    {
        if (panelsToHideWhenOpen == null || panelsToHideWhenOpen.Length == 0)
        {
            return;
        }

        if (!visible)
        {
            if (!hasCapturedPanelsState || panelsActiveBeforeOpen == null || panelsActiveBeforeOpen.Length != panelsToHideWhenOpen.Length)
            {
                panelsActiveBeforeOpen = new bool[panelsToHideWhenOpen.Length];
                for (int i = 0; i < panelsToHideWhenOpen.Length; i++)
                {
                    GameObject go = panelsToHideWhenOpen[i];
                    panelsActiveBeforeOpen[i] = go != null && go.activeSelf;
                }

                hasCapturedPanelsState = true;
            }

            ForceExternalPanelsActive(false);
            return;
        }

        // visible == true => restore (or default to true if nothing was captured)
        for (int i = 0; i < panelsToHideWhenOpen.Length; i++)
        {
            GameObject go = panelsToHideWhenOpen[i];
            if (go == null)
            {
                continue;
            }

            bool restoreState = true;
            if (hasCapturedPanelsState && panelsActiveBeforeOpen != null && i < panelsActiveBeforeOpen.Length)
            {
                restoreState = panelsActiveBeforeOpen[i];
            }

            go.SetActive(restoreState);
        }

        hasCapturedPanelsState = false;
        panelsActiveBeforeOpen = null;
    }

    private void ForceExternalPanelsActive(bool active)
    {
        if (panelsToHideWhenOpen == null || panelsToHideWhenOpen.Length == 0)
        {
            return;
        }

        for (int i = 0; i < panelsToHideWhenOpen.Length; i++)
        {
            GameObject go = panelsToHideWhenOpen[i];
            if (go == null)
            {
                continue;
            }

            if (go.activeSelf != active)
            {
                go.SetActive(active);
            }
        }
    }

    private void ApplyStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }

        if (appStatusText != null && !string.IsNullOrWhiteSpace(message))
        {
            appStatusText.text = message;
        }
    }

    private GameObject CreateUiObject(string objectName, Transform parent)
    {
        GameObject uiObject = new GameObject(objectName, typeof(RectTransform));
        uiObject.layer = parent.gameObject.layer;
        uiObject.transform.SetParent(parent, false);
        return uiObject;
    }

    private RawImage CreateRawImage(Transform parent, string objectName, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        GameObject go = CreateUiObject(objectName, parent);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;

        RawImage image = go.AddComponent<RawImage>();
        image.color = Color.clear;
        image.raycastTarget = false;
        return image;
    }

    private Button CreateButton(Transform parent, string objectName, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        GameObject buttonObject = CreateUiObject(objectName, parent);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;

        Image buttonImage = buttonObject.AddComponent<Image>();
        buttonImage.color = new Color(1f, 1f, 1f, 0.94f);

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;

        CreateText(buttonObject.transform, objectName + "_Label", label, 24, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.15f, 0.15f, 0.15f, 1f));
        return button;
    }

    private Text CreateText(Transform parent, string objectName, string value, int fontSize, TextAnchor alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta, Color color)
    {
        GameObject textObject = CreateUiObject(objectName, parent);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;

        Text text = textObject.AddComponent<Text>();
        text.font = GetFont();
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    private Font GetFont()
    {
        if (cachedFont != null)
        {
            return cachedFont;
        }

        cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (cachedFont == null)
        {
            cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        return cachedFont;
    }
}
