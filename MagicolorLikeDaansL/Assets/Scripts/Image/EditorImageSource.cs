using System;
using UnityEngine;

public class EditorImageSource : IImageSource
{
    private readonly bool useMockInEditor;
    private readonly Texture2D editorMockTexture;

    public EditorImageSource(bool useMockInEditor, Texture2D editorMockTexture)
    {
        this.useMockInEditor = useMockInEditor;
        this.editorMockTexture = editorMockTexture;
    }

    public ImageSourceAvailability GetAvailability(ImageRequestKind requestKind)
    {
        return ImageSourceAvailability.Supported();
    }

    public void LoadFromGallery(Action<Texture2D> onLoaded)
    {
        LoadFromEditorFile(onLoaded);
    }

    public void LoadFromCamera(Action<Texture2D> onLoaded)
    {
        LoadFromEditorFile(onLoaded);
    }

    private void LoadFromEditorFile(Action<Texture2D> onLoaded)
    {
        if (onLoaded == null)
        {
            Debug.LogWarning("EditorImageSource: onLoaded callback is null.");
            return;
        }

#if UNITY_EDITOR
        if (useMockInEditor && editorMockTexture != null)
        {
            onLoaded.Invoke(editorMockTexture);
            return;
        }

        string path = UnityEditor.EditorUtility.OpenFilePanel("Select image", "", "png,jpg,jpeg");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(bytes))
        {
            Debug.LogWarning("EditorImageSource: Failed to load image from file.");
            return;
        }

        onLoaded.Invoke(texture);
#else
        Debug.LogWarning("EditorImageSource: Editor file picking is only available in the Unity Editor.");
#endif
    }
}
