using UnityEngine;

public static class MobilePlatformInfo
{
    public static bool IsMobilePlatform
    {
        get
        {
            RuntimePlatform platform = Application.platform;
            return platform == RuntimePlatform.Android || platform == RuntimePlatform.IPhonePlayer;
        }
    }

    public static bool IsAndroid
    {
        get { return Application.platform == RuntimePlatform.Android; }
    }

    public static bool IsIos
    {
        get { return Application.platform == RuntimePlatform.IPhonePlayer; }
    }

    public static string PlatformLabel
    {
        get
        {
            if (IsAndroid)
            {
                return "Android";
            }

            if (IsIos)
            {
                return "iOS";
            }

            return Application.platform.ToString();
        }
    }
}
