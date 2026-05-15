using System;
using UnityEngine;

public interface IMobileImageBridge
{
    ImageSourceAvailability GetAvailability(ImageRequestKind requestKind);
    void LoadFromGallery(Action<Texture2D> onLoaded);
    void LoadFromCamera(Action<Texture2D> onLoaded);
}
