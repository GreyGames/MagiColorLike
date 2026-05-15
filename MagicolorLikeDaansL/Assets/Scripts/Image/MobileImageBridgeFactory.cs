public static class MobileImageBridgeFactory
{
    public static IMobileImageBridge Create(MobileImageBackend backend, int maxTextureSize)
    {
        switch (backend)
        {
            case MobileImageBackend.NativeGalleryAndCamera:
                return new NativeGalleryCameraBridge(maxTextureSize);

            case MobileImageBackend.None:
            default:
                return new UnsupportedMobileImageBridge(backend.ToString());
        }
    }
}
