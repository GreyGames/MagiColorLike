using System;
using System.IO;
using UnityEngine;

public class NativeGalleryCameraBridge : IMobileImageBridge
{
    private readonly int maxTextureSize;

    public NativeGalleryCameraBridge(int maxTextureSize)
    {
        this.maxTextureSize = maxTextureSize;
    }

    public ImageSourceAvailability GetAvailability(ImageRequestKind requestKind)
    {
        if (!MobilePlatformInfo.IsMobilePlatform)
        {
            return ImageSourceAvailability.Unsupported("Image input is only configured for Android/iOS builds.");
        }

        if (requestKind == ImageRequestKind.Gallery)
        {
#if NATIVE_GALLERY
            return ImageSourceAvailability.Supported();
#else
            return ImageSourceAvailability.Unsupported("Gallery input for " + MobilePlatformInfo.PlatformLabel + " still needs the NativeGallery plugin.");
#endif
        }

#if NATIVE_CAMERA
        return ImageSourceAvailability.Supported();
#else
        return ImageSourceAvailability.Unsupported("Camera input for " + MobilePlatformInfo.PlatformLabel + " still needs the NativeCamera plugin.");
#endif
    }

    public void LoadFromGallery(Action<Texture2D> onLoaded)
    {
        if (onLoaded == null)
        {
            Debug.LogWarning("NativeGalleryCameraBridge: onLoaded callback is null.");
            return;
        }

        ImageSourceAvailability availability = GetAvailability(ImageRequestKind.Gallery);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("NativeGalleryCameraBridge: " + availability.Reason);
            return;
        }

#if NATIVE_GALLERY
        NativeGallery.GetImageFromGallery(path =>
        {
            if (string.IsNullOrEmpty(path))
            {
                onLoaded.Invoke(null);
                return;
            }

            try
            {
                Texture2D texture = LoadTextureFromPath(path, false);
                if (texture == null)
                {
                    Debug.LogWarning("NativeGalleryCameraBridge: Failed to load image at path.");
                    onLoaded.Invoke(null);
                    return;
                }

                onLoaded.Invoke(texture);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                onLoaded.Invoke(null);
            }
        }, "Select an image", "image/*");
#else
        Debug.LogWarning("NativeGalleryCameraBridge: NativeGallery not available.");
#endif
    }

    public void LoadFromCamera(Action<Texture2D> onLoaded)
    {
        if (onLoaded == null)
        {
            Debug.LogWarning("NativeGalleryCameraBridge: onLoaded callback is null.");
            return;
        }

        ImageSourceAvailability availability = GetAvailability(ImageRequestKind.Camera);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("NativeGalleryCameraBridge: " + availability.Reason);
            return;
        }

#if NATIVE_CAMERA
        if (!NativeCamera.DeviceHasCamera())
        {
            Debug.LogWarning("NativeGalleryCameraBridge: No device camera detected.");
            return;
        }

        NativeCamera.TakePicture(path =>
        {
            if (string.IsNullOrEmpty(path))
            {
                onLoaded.Invoke(null);
                return;
            }

            try
            {
                Texture2D texture = LoadTextureFromPath(path, true);
                if (texture == null)
                {
                    Debug.LogWarning("NativeGalleryCameraBridge: Failed to load captured image.");
                    onLoaded.Invoke(null);
                    return;
                }

                onLoaded.Invoke(texture);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                onLoaded.Invoke(null);
            }
        }, -1);
#else
        Debug.LogWarning("NativeGalleryCameraBridge: NativeCamera not available.");
#endif
    }

    private Texture2D LoadTextureFromPath(string path, bool fromCamera)
    {
        Texture2D directLoaded = LoadTextureFromBytes(path);
        if (directLoaded != null)
        {
            return directLoaded;
        }

        int requestedSize = Mathf.Max(128, maxTextureSize);

#if NATIVE_GALLERY
        if (!fromCamera)
        {
            Texture2D galleryTexture = NativeGallery.LoadImageAtPath(path, requestedSize, false, false);
            if (galleryTexture != null)
            {
                return galleryTexture;
            }

            return NativeGallery.LoadImageAtPath(path, -1, false, false);
        }
#endif

#if NATIVE_CAMERA
        Texture2D cameraTexture = NativeCamera.LoadImageAtPath(path, requestedSize, false, false);
        if (cameraTexture != null)
        {
            return cameraTexture;
        }

        return NativeCamera.LoadImageAtPath(path, -1, false, false);
#else
        return null;
#endif
    }

    private Texture2D LoadTextureFromBytes(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(bytes, false))
            {
                return null;
            }

            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 1;
            return texture;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("NativeGalleryCameraBridge: Direct byte load failed. " + exception.Message);
            return null;
        }
    }
}
