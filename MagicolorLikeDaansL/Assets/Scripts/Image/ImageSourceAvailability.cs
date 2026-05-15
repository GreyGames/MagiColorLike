public readonly struct ImageSourceAvailability
{
    public bool IsSupported { get; }
    public string Reason { get; }

    public ImageSourceAvailability(bool isSupported, string reason)
    {
        IsSupported = isSupported;
        Reason = reason;
    }

    public static ImageSourceAvailability Supported()
    {
        return new ImageSourceAvailability(true, string.Empty);
    }

    public static ImageSourceAvailability Unsupported(string reason)
    {
        return new ImageSourceAvailability(false, reason);
    }
}
