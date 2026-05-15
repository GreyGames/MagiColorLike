using System;
using UnityEngine;

public class UnsupportedMobileImageBridge : IMobileImageBridge
{
    private readonly string backendLabel;

    public UnsupportedMobileImageBridge(string backendLabel)
    {
        this.backendLabel = backendLabel;
    }

    public ImageSourceAvailability GetAvailability(ImageRequestKind requestKind)
    {
        string sourceLabel = requestKind == ImageRequestKind.Gallery ? "Gallery" : "Camera";
        return ImageSourceAvailability.Unsupported(sourceLabel + " input is not configured for mobile backend '" + backendLabel + "'.");
    }

    public void LoadFromGallery(Action<Texture2D> onLoaded)
    {
        Debug.LogWarning("UnsupportedMobileImageBridge: " + GetAvailability(ImageRequestKind.Gallery).Reason);
    }

    public void LoadFromCamera(Action<Texture2D> onLoaded)
    {
        Debug.LogWarning("UnsupportedMobileImageBridge: " + GetAvailability(ImageRequestKind.Camera).Reason);
    }
}
