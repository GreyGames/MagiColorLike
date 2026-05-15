using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class DrawingTemplateLibrary : MonoBehaviour
{
    private class SaveOperationToken
    {
        public bool completed;
    }

    private readonly object mainThreadQueueLock = new object();
    private readonly Queue<Action> mainThreadQueue = new Queue<Action>();

    private void Update()
    {
        // Flush callbacks on the Unity main thread (safe to enqueue from native callbacks).
        while (true)
        {
            Action action = null;
            lock (mainThreadQueueLock)
            {
                if (mainThreadQueue.Count == 0)
                {
                    return;
                }

                action = mainThreadQueue.Dequeue();
            }

            try
            {
                action?.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }

    private void InvokeCompleted(Action<string, bool> callback, string message, bool success)
    {
        if (callback == null)
        {
            return;
        }

        // Some native callbacks can arrive off the Unity main thread on Android.
        // Always marshal status updates back to the main thread.
        lock (mainThreadQueueLock)
        {
            mainThreadQueue.Enqueue(() => callback(message, success));
        }
    }

    [Serializable]
    public struct TemplateInfo
    {
        public BodyPartId bodyPart;
        public string displayName;
        public string fileName;
        public Texture2D templateTexture;
    }

    [SerializeField] private CharacterCustomizer characterCustomizer;
    [Header("Editor Source Folder (Optional)")]
    [SerializeField] private string templatesFolderRelativeToProjectRoot = "Assets/Resources/DrawingTemplates";
    [SerializeField] private bool createFolderIfMissing = true;
    [Header("Runtime Loading")]
    [Tooltip("If a template has no explicit Texture2D assigned, the library will try Resources.Load at this path using fileName without extension.")]
    [SerializeField] private bool tryLoadFromResourcesIfMissing = true;
    [SerializeField] private string templatesResourcesPath = "DrawingTemplates";
    [SerializeField] private string mobileGalleryAlbumName = "Magicolor";
    [SerializeField] private string mobileFallbackUrl = "";
    [SerializeField] private TemplateInfo[] templates =
    {
        new TemplateInfo
        {
            bodyPart = BodyPartId.Head,
            displayName = "Head",
            fileName = "head_Drawing_template.png",
            templateTexture = null
        }
    };

    public int TemplateCount => templates != null ? templates.Length : 0;

    public void OpenTemplatesFolder()
    {
        string folderPath = GetTemplatesFolderPath();
        if (string.IsNullOrEmpty(folderPath))
        {
            Debug.LogWarning("DrawingTemplateLibrary: Templates folder path is invalid.");
            return;
        }

        if (!TryOpenPathOrUrl(folderPath))
        {
            Debug.LogWarning("DrawingTemplateLibrary: Could not open templates folder.");
        }
    }

    public void OpenActivePartTemplate()
    {
        BodyPartId partId = characterCustomizer != null ? characterCustomizer.ActivePartId : BodyPartId.Head;
        if (!OpenTemplateForPart(partId))
        {
            Debug.LogWarning("DrawingTemplateLibrary: Could not open template for part: " + partId);
        }
    }

    public bool OpenTemplateAt(int index)
    {
        return OpenTemplateAt(index, null);
    }

    public bool OpenTemplateAt(int index, Action<string, bool> onCompleted)
    {
        if (!TryGetTemplate(index, out TemplateInfo template))
        {
            InvokeCompleted(onCompleted, "Template not found.", false);
            return false;
        }

        return OpenTemplateInternal(template, onCompleted);
    }

    public bool OpenTemplateForPart(BodyPartId partId)
    {
        if (!TryGetIndexForPart(partId, out int index))
        {
            return false;
        }

        return OpenTemplateAt(index);
    }

    public bool TryGetTemplate(int index, out TemplateInfo template)
    {
        if (templates == null || index < 0 || index >= templates.Length)
        {
            template = new TemplateInfo();
            return false;
        }

        template = templates[index];
        template.templateTexture = ResolveTemplateTexture(template);
        return true;
    }

    private bool TryGetIndexForPart(BodyPartId partId, out int index)
    {
        if (templates != null)
        {
            for (int i = 0; i < templates.Length; i++)
            {
                if (templates[i].bodyPart == partId)
                {
                    index = i;
                    return true;
                }
            }
        }

        index = -1;
        return false;
    }

    private bool OpenTemplateInternal(TemplateInfo template, Action<string, bool> onCompleted)
    {
        string folderPath = GetTemplatesFolderPath();
        string filePath = ResolveTemplatePath(template, folderPath);

#if UNITY_ANDROID && !UNITY_EDITOR || UNITY_IOS && !UNITY_EDITOR
        if (TryExportTemplateToGallery(template, filePath, onCompleted))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(mobileFallbackUrl))
        {
            Application.OpenURL(mobileFallbackUrl);
            onCompleted?.Invoke("Opened fallback URL.", true);
            return true;
        }

        InvokeCompleted(onCompleted, "No template available to export on mobile.", false);
        return false;
#else
        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath) && TryOpenPathOrUrl(filePath))
        {
            InvokeCompleted(onCompleted, "Opened template file.", true);
            return true;
        }

        if (TryOpenPathOrUrl(folderPath))
        {
            InvokeCompleted(onCompleted, "Opened templates folder.", true);
            return true;
        }

        InvokeCompleted(onCompleted, "Could not open template file/folder.", false);
        return false;
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR || UNITY_IOS && !UNITY_EDITOR
    private bool TryExportTemplateToGallery(TemplateInfo template, string filePath, Action<string, bool> onCompleted)
    {
        string preferredName = string.IsNullOrWhiteSpace(template.fileName)
            ? template.bodyPart.ToString().ToLowerInvariant() + "_drawing.png"
            : template.fileName.Trim();
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string exportName = Path.GetFileNameWithoutExtension(preferredName) + "_print_" + timestamp + ".png";
        string album = string.IsNullOrWhiteSpace(mobileGalleryAlbumName) ? "Magicolor" : mobileGalleryAlbumName.Trim();

        try
        {
            Texture2D resolvedTexture = template.templateTexture != null ? template.templateTexture : ResolveTemplateTexture(template);
            if (resolvedTexture != null)
            {
                if (!TryEncodeTextureToPng(resolvedTexture, out byte[] textureBytes) || textureBytes == null || textureBytes.Length == 0)
                {
                    InvokeCompleted(onCompleted, "Template encode failed.", false);
                    return true;
                }

                if (TrySaveMobile(textureBytes, album, exportName, onCompleted))
                {
                    return true;
                }

                InvokeCompleted(onCompleted, "Save failed.", false);
                return true;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            InvokeCompleted(onCompleted, "Save failed: " + exception.Message, false);
            return true;
        }

        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            if (TrySaveMobile(bytes, album, exportName, onCompleted))
            {
                return true;
            }

            InvokeCompleted(onCompleted, "Save failed.", false);
            return true;
        }

        return false;
    }

    private bool TrySaveMobile(byte[] pngBytes, string album, string fileName, Action<string, bool> onCompleted)
    {
        if (pngBytes == null || pngBytes.Length == 0)
        {
            InvokeCompleted(onCompleted, "No image bytes to save.", false);
            return false;
        }

        Debug.Log("DrawingTemplateLibrary: Saving template to gallery... (" + fileName + ")");

#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            if (TrySavePngToMediaStoreAndroid(pngBytes, album, fileName, out string savedLocation))
            {
                InvokeCompleted(onCompleted, "Saved to gallery as " + fileName + " (Pictures/" + album + ").", true);
                return true;
            }

            Debug.Log("DrawingTemplateLibrary: MediaStore save did not succeed, falling back to NativeGallery.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            InvokeCompleted(onCompleted, "Save failed: " + exception.Message, false);
            return true;
        }
#endif

        try
        {
            SaveOperationToken token = new SaveOperationToken();
            NativeGallery.SaveImageToGallery(pngBytes, album, fileName, (success, savedPath) =>
            {
                token.completed = true;
                string msg = success
                    ? ("Saved to gallery as " + fileName + " (Album: " + album + ").")
                    : "Save failed. Check storage/photo permissions.";
                InvokeCompleted(onCompleted, msg, success);
            });

            // Some Android variants (or plugin strip issues) can fail to invoke the callback.
            // Avoid leaving the UI stuck on "Processing..." forever.
            StartCoroutine(SaveCallbackTimeout(token, album, fileName, onCompleted));
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            InvokeCompleted(onCompleted, "Save failed: " + exception.Message, false);
            return true;
        }
    }

    private System.Collections.IEnumerator SaveCallbackTimeout(SaveOperationToken token, string album, string fileName, Action<string, bool> onCompleted)
    {
        // Give MediaStore/NativeGallery some time to complete.
        yield return new WaitForSecondsRealtime(8f);

        if (token != null && token.completed)
        {
            yield break;
        }

        InvokeCompleted(onCompleted, "Save requested (no callback). Check your Photos/Gallery app under album '" + album + "' for: " + fileName, true);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private bool TrySavePngToMediaStoreAndroid(byte[] pngBytes, string album, string fileName, out string savedLocation)
    {
        savedLocation = null;

        int sdkInt = GetAndroidSdkInt();
        if (sdkInt < 29)
        {
            return false; // Legacy path handled by NativeGallery (permission based).
        }

        AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
        if (activity == null)
        {
            return false;
        }

        AndroidJavaObject resolver = activity.Call<AndroidJavaObject>("getContentResolver");
        if (resolver == null)
        {
            return false;
        }

        AndroidJavaClass mediaStoreImages = new AndroidJavaClass("android.provider.MediaStore$Images$Media");
        AndroidJavaObject collectionUri = null;
        try
        {
            // Android 10+ prefers explicit volumes (external_primary). EXTERNAL_CONTENT_URI still works on many devices,
            // but getContentUri is more consistent across OEM gallery/indexers.
            AndroidJavaClass mediaStore = new AndroidJavaClass("android.provider.MediaStore");
            string volumeName = mediaStore.GetStatic<string>("VOLUME_EXTERNAL_PRIMARY");
            collectionUri = mediaStoreImages.CallStatic<AndroidJavaObject>("getContentUri", volumeName);
        }
        catch
        {
            // Fallback for older/stricter runtimes.
            collectionUri = mediaStoreImages.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
        }

        AndroidJavaObject contentValues = new AndroidJavaObject("android.content.ContentValues");
        // Prefer the official column constants where possible.
        AndroidJavaClass mediaColumns = new AndroidJavaClass("android.provider.MediaStore$MediaColumns");
        string keyDisplayName = mediaColumns.GetStatic<string>("DISPLAY_NAME");      // "_display_name"
        string keyMimeType = mediaColumns.GetStatic<string>("MIME_TYPE");           // "mime_type"
        string keyRelativePath = mediaColumns.GetStatic<string>("RELATIVE_PATH");   // "relative_path"
        string keyIsPending = mediaColumns.GetStatic<string>("IS_PENDING");         // "is_pending"

        contentValues.Call("put", keyDisplayName, fileName);
        contentValues.Call("put", keyMimeType, "image/png");
        string safeAlbum = string.IsNullOrWhiteSpace(album) ? "Magicolor" : album.Trim();
        // No trailing slash; some OEMs behave oddly with it.
        contentValues.Call("put", keyRelativePath, "Pictures/" + safeAlbum);
        contentValues.Call("put", keyIsPending, new AndroidJavaObject("java.lang.Integer", 1));

        AndroidJavaObject uri = resolver.Call<AndroidJavaObject>("insert", collectionUri, contentValues);
        if (uri == null)
        {
            return false;
        }

        AndroidJavaObject outputStream = resolver.Call<AndroidJavaObject>("openOutputStream", uri);
        if (outputStream == null)
        {
            return false;
        }

        try
        {
            // write(byte[]) has been the most reliable marshal path across devices.
            outputStream.Call("write", pngBytes, 0, pngBytes.Length);
            outputStream.Call("flush");
        }
        finally
        {
            outputStream.Call("close");
        }

        AndroidJavaObject pendingValues = new AndroidJavaObject("android.content.ContentValues");
        pendingValues.Call("put", keyIsPending, new AndroidJavaObject("java.lang.Integer", 0));
        resolver.Call<int>("update", uri, pendingValues, null, null);

        // Best-effort: nudge some OEM gallery apps to refresh immediately.
        try
        {
            AndroidJavaObject intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.MEDIA_SCANNER_SCAN_FILE");
            intent.Call<AndroidJavaObject>("setData", uri);
            activity.Call("sendBroadcast", intent);
        }
        catch
        {
            // Ignore.
        }

        savedLocation = uri.Call<string>("toString");
        return true;
    }

    private int GetAndroidSdkInt()
    {
        try
        {
            AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION");
            return version.GetStatic<int>("SDK_INT");
        }
        catch
        {
            return 0;
        }
    }
#endif

    private bool TryEncodeTextureToPng(Texture2D source, out byte[] pngBytes)
    {
        pngBytes = null;
        if (source == null)
        {
            return false;
        }

        try
        {
            pngBytes = source.EncodeToPNG();
            if (pngBytes != null && pngBytes.Length > 0)
            {
                return true;
            }
        }
        catch
        {
            // Fallback below.
        }

        RenderTexture rt = null;
        RenderTexture previous = null;
        Texture2D readable = null;

        try
        {
            rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            previous = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;

            readable = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            readable.Apply(false, false);
            pngBytes = readable.EncodeToPNG();
            return pngBytes != null && pngBytes.Length > 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return false;
        }
        finally
        {
            if (readable != null)
            {
                Destroy(readable);
            }

            RenderTexture.active = previous;
            if (rt != null)
            {
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
#endif

    private string ResolveTemplatePath(TemplateInfo template, string folderPath)
    {
        if (string.IsNullOrEmpty(folderPath) || string.IsNullOrWhiteSpace(template.fileName))
        {
            return null;
        }

        return Path.Combine(folderPath, template.fileName.Trim());
    }

    private Texture2D ResolveTemplateTexture(TemplateInfo template)
    {
        if (template.templateTexture != null)
        {
            return template.templateTexture;
        }

        if (!tryLoadFromResourcesIfMissing)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(template.fileName))
        {
            return null;
        }

        string fileBaseName = Path.GetFileNameWithoutExtension(template.fileName.Trim());
        if (string.IsNullOrWhiteSpace(fileBaseName))
        {
            return null;
        }

        string resourcesRoot = string.IsNullOrWhiteSpace(templatesResourcesPath) ? "DrawingTemplates" : templatesResourcesPath.Trim().Trim('/');
        string resourcesPath = string.IsNullOrWhiteSpace(resourcesRoot) ? fileBaseName : (resourcesRoot + "/" + fileBaseName);

        // NOTE: Template images should live under Assets/Resources/<templatesResourcesPath>/ for runtime builds.
        Texture2D loadedTex = Resources.Load<Texture2D>(resourcesPath);
        if (loadedTex != null)
        {
            return loadedTex;
        }

        // If the asset is imported as a Sprite, Resources.Load<Texture2D> may return null.
        Sprite loadedSprite = Resources.Load<Sprite>(resourcesPath);
        if (loadedSprite != null)
        {
            return loadedSprite.texture;
        }

        return null;
    }

    private string GetTemplatesFolderPath()
    {
        string relative = string.IsNullOrWhiteSpace(templatesFolderRelativeToProjectRoot)
            ? "Assets/DrawingTemplates"
            : templatesFolderRelativeToProjectRoot.Trim();

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string folderPath = Path.GetFullPath(Path.Combine(projectRoot, relative));

        if (createFolderIfMissing && !Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }

        return folderPath;
    }

    private bool TryOpenPathOrUrl(string path)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!string.IsNullOrWhiteSpace(mobileFallbackUrl))
        {
            Application.OpenURL(mobileFallbackUrl);
            return true;
        }

        return false;
#else
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string urlPath = path.Replace("\\", "/");
        Application.OpenURL("file:///" + urlPath);
        return true;
#endif
    }
}
