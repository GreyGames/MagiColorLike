using UnityEngine;

public struct ImageProcessingOptions
{
    public int maxTextureSize;
    public bool forcePowerOfTwoOutput;
    public bool autoCropWhitePaper;
    public float whiteThreshold;
    public float contentPaddingPercent;
    public float minColorSaturation;
    public bool composeToSquare;
    public ImageCompositionMode compositionMode;
    public Color squareBackgroundColor;
}
