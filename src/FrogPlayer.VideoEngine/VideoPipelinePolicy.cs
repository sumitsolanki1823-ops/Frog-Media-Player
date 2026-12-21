namespace FrogPlayer.VideoEngine;

public enum HardwareDecodeMode
{
    Auto = 0,
    D3D11VA = 1,
    DXVA2 = 2,
    SoftwareOnly = 3,
}

public enum AspectRatioMode
{
    Default = 0,
    Ratio16x9 = 1,
    Ratio16x10 = 2,
    Ratio21x9 = 3,
    Ratio4x3 = 4,
    Ratio1x1 = 5,
    Ratio235x1 = 6,
    Fill = 7,
}

public enum DeinterlaceAlgorithm
{
    Off = 0,
    Yadif = 1,
    Yadif2x = 2,
    Bob = 3,
    Linear = 4,
    Discard = 5,
    Blend = 6,
    Mean = 7,
    X = 8,
}

public enum VideoTransformMode
{
    None = 0,
    Rotate90 = 1,
    Rotate180 = 2,
    Rotate270 = 3,
    FlipHorizontal = 4,
    FlipVertical = 5,
}

public enum AudioVisualizationMode
{
    Off = 0,
    Spectrum = 1,
    Spectrometer = 2,
    Scope = 3,
    VuMeter = 4,
}

public enum VideoCropMode
{
    Default = 0,
    Ratio16x9 = 1,
    Ratio16x10 = 2,
    Ratio4x3 = 3,
    Ratio1x1 = 4,
    Ratio21x9 = 5,
}

public enum VideoScaleMode
{
    FitWindow = 0,
    Quarter = 1,
    Half = 2,
    Original = 3,
    OneAndHalf = 4,
    DoubleZoom = 5,
}

public enum VideoStylizeEffect
{
    None = 0,
    Hqdn3dDenoise = 1,
    Anaglyph3D = 2,
    Posterize = 3,
    OldMovie = 4,
    Vhs = 5,
    Wave = 6,
    EdgeDetection = 7,
    AntiFlicker = 8,
    GradfunDeband = 9,
    MotionBlur = 10,
    FilmGrain = 11,
    Ripple = 12,
    Psychedelic = 13,
}

public sealed record Viewpoint360Options(
    float Yaw = 0.0f,
    float Pitch = 0.0f,
    float Roll = 0.0f,
    float Fov = 80.0f)
{
    public Viewpoint360Options Normalize() => new(
        Math.Clamp(Yaw, -180.0f, 180.0f),
        Math.Clamp(Pitch, -90.0f, 90.0f),
        Math.Clamp(Roll, -180.0f, 180.0f),
        Math.Clamp(Fov, 20.0f, 150.0f));
}

public sealed record AudioCompressorOptions(
    bool IsEnabled = false,
    float ThresholdDb = -18.0f,
    float Ratio = 4.0f,
    float MakeupGainDb = 4.0f)
{
    public AudioCompressorOptions Normalize() => new(
        IsEnabled,
        Math.Clamp(ThresholdDb, -30.0f, 0.0f),
        Math.Clamp(Ratio, 1.0f, 20.0f),
        Math.Clamp(MakeupGainDb, 0.0f, 24.0f));
}

public sealed record AudioSpatializerOptions(
    bool IsEnabled = false,
    float RoomSize = 0.85f,
    float Width = 2.0f,
    float Wet = 0.25f)
{
    public AudioSpatializerOptions Normalize() => new(
        IsEnabled,
        Math.Clamp(RoomSize, 0.0f, 1.1f),
        Math.Clamp(Width, 0.0f, 10.0f),
        Math.Clamp(Wet, 0.0f, 1.0f));
}

public sealed record VideoAdjustOptions(
    bool IsEnabled = false,
    float Contrast = 1.0f,
    float Brightness = 1.0f,
    float Hue = 0.0f,
    float Saturation = 1.0f,
    float Gamma = 1.0f)
{
    public VideoAdjustOptions Normalize() => this with
    {
        Contrast = Math.Clamp(Contrast, 0.0f, 2.0f),
        Brightness = Math.Clamp(Brightness, 0.0f, 2.0f),
        Hue = Math.Clamp(Hue, -180.0f, 180.0f),
        Saturation = Math.Clamp(Saturation, 0.0f, 3.0f),
        Gamma = Math.Clamp(Gamma, 0.01f, 10.0f),
    };
}

public sealed record VideoTransformOptions(
    AspectRatioMode AspectRatio = AspectRatioMode.Default,
    double ZoomFactor = 1.0,
    int RotationDegrees = 0,
    bool FlipHorizontal = false,
    bool EnableHdrToneMapping = true)
{
    public VideoTransformOptions Normalize() => this with
    {
        ZoomFactor = Math.Clamp(ZoomFactor, 0.25, 4.0),
        RotationDegrees = ((RotationDegrees % 360) + 360) % 360 / 90 * 90,
    };
}

public interface IVideoRenderer
{
    HardwareDecodeMode ActiveDecodeMode { get; }
    VideoTransformOptions Transforms { get; }
    VideoAdjustOptions Adjustments { get; }
    void ApplyTransforms(VideoTransformOptions options);
    void ApplyAdjustments(VideoAdjustOptions options);
    HardwareDecodeMode ReportHardwareDecodeFailure();
}

public sealed class VideoPipelinePolicy : IVideoRenderer
{
    public HardwareDecodeMode ActiveDecodeMode { get; private set; } = HardwareDecodeMode.Auto;
    public VideoTransformOptions Transforms { get; private set; } = new();
    public VideoAdjustOptions Adjustments { get; private set; } = new();

    public void ApplyTransforms(VideoTransformOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Transforms = options.Normalize();
    }

    public void ApplyAdjustments(VideoAdjustOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Adjustments = options.Normalize();
    }

    public HardwareDecodeMode ReportHardwareDecodeFailure()
    {
        ActiveDecodeMode = ActiveDecodeMode switch
        {
            HardwareDecodeMode.Auto or HardwareDecodeMode.D3D11VA => HardwareDecodeMode.DXVA2,
            _ => HardwareDecodeMode.SoftwareOnly,
        };
        return ActiveDecodeMode;
    }

    public static string? ToCropGeometry(VideoCropMode crop) => crop switch
    {
        VideoCropMode.Ratio16x9 => "16:9",
        VideoCropMode.Ratio16x10 => "16:10",
        VideoCropMode.Ratio4x3 => "4:3",
        VideoCropMode.Ratio1x1 => "1:1",
        VideoCropMode.Ratio21x9 => "21:9",
        _ => null,
    };

    public static float ToScaleFactor(VideoScaleMode scale) => scale switch
    {
        VideoScaleMode.Quarter => 0.25f,
        VideoScaleMode.Half => 0.5f,
        VideoScaleMode.Original => 1.0f,
        VideoScaleMode.OneAndHalf => 1.5f,
        VideoScaleMode.DoubleZoom => 2.0f,
        _ => 0.0f,
    };

    public static string? ToAspectRatioString(AspectRatioMode aspectRatio) => aspectRatio switch
    {
        AspectRatioMode.Ratio16x9 => "16:9",
        AspectRatioMode.Ratio16x10 => "16:10",
        AspectRatioMode.Ratio21x9 => "21:9",
        AspectRatioMode.Ratio4x3 => "4:3",
        AspectRatioMode.Ratio1x1 => "1:1",
        AspectRatioMode.Ratio235x1 => "235:100",
        _ => null,
    };

    public static string? ToDeinterlaceFilterName(DeinterlaceAlgorithm mode) => mode switch
    {
        DeinterlaceAlgorithm.Yadif => "yadif",
        DeinterlaceAlgorithm.Yadif2x => "yadif2x",
        DeinterlaceAlgorithm.Bob => "bob",
        DeinterlaceAlgorithm.Linear => "linear",
        DeinterlaceAlgorithm.Discard => "discard",
        DeinterlaceAlgorithm.Blend => "blend",
        DeinterlaceAlgorithm.Mean => "mean",
        DeinterlaceAlgorithm.X => "x",
        _ => null,
    };

    public static string? ToTransformTypeString(VideoTransformMode mode) => mode switch
    {
        VideoTransformMode.Rotate90 => "90",
        VideoTransformMode.Rotate180 => "180",
        VideoTransformMode.Rotate270 => "270",
        VideoTransformMode.FlipHorizontal => "hflip",
        VideoTransformMode.FlipVertical => "vflip",
        _ => null,
    };

    public static string? ToVisualizationEffectName(AudioVisualizationMode mode) => mode switch
    {
        AudioVisualizationMode.Spectrum => "spectrum",
        AudioVisualizationMode.Spectrometer => "spectrometer",
        AudioVisualizationMode.Scope => "scope",
        AudioVisualizationMode.VuMeter => "vuMeter",
        _ => null,
    };

    public static string? ToStylizeFilterName(VideoStylizeEffect effect) => effect switch
    {
        VideoStylizeEffect.Hqdn3dDenoise => "hqdn3d",
        VideoStylizeEffect.Anaglyph3D => "anaglyph",
        VideoStylizeEffect.Posterize => "posterize",
        VideoStylizeEffect.OldMovie => "oldmovie",
        VideoStylizeEffect.Vhs => "vhs",
        VideoStylizeEffect.Wave => "wave",
        VideoStylizeEffect.EdgeDetection => "edgedetection",
        VideoStylizeEffect.AntiFlicker => "antiflicker",
        VideoStylizeEffect.GradfunDeband => "gradfun",
        VideoStylizeEffect.MotionBlur => "motionblur",
        VideoStylizeEffect.FilmGrain => "grain",
        VideoStylizeEffect.Ripple => "ripple",
        VideoStylizeEffect.Psychedelic => "psychedelic",
        _ => null,
    };
}
