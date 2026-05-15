using System;
using UnityEngine;

public class MobileImageSource : IImageSource
{
    private readonly IMobileImageBridge bridge;

    public MobileImageSource(int maxTextureSize, MobileImageBackend backend)
    {
        bridge = MobileImageBridgeFactory.Create(backend, maxTextureSize);
    }

    public ImageSourceAvailability GetAvailability(ImageRequestKind requestKind)
    {
        return bridge.GetAvailability(requestKind);
    }

    public void LoadFromGallery(Action<Texture2D> onLoaded)
    {
        if (onLoaded == null)
        {
            Debug.LogWarning("MobileImageSource: onLoaded callback is null.");
            return;
        }

        ImageSourceAvailability availability = GetAvailability(ImageRequestKind.Gallery);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("MobileImageSource: " + availability.Reason);
            return;
        }

        bridge.LoadFromGallery(onLoaded);
    }

    public void LoadFromCamera(Action<Texture2D> onLoaded)
    {
        if (onLoaded == null)
        {
            Debug.LogWarning("MobileImageSource: onLoaded callback is null.");
            return;
        }

        ImageSourceAvailability availability = GetAvailability(ImageRequestKind.Camera);
        if (!availability.IsSupported)
        {
            Debug.LogWarning("MobileImageSource: " + availability.Reason);
            return;
        }

        bridge.LoadFromCamera(onLoaded);
    }
}
