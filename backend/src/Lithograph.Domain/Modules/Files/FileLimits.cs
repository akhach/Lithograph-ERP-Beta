namespace Lithograph.Domain.Modules.Files;

/// <summary>Limits for one stored image. The byte cap is A-FIL-03. The pixel caps are engineering limits.</summary>
public static class FileLimits
{
    public const long MaxBytes = 10_485_760;

    public const int MultipartOverheadBytes = 65_536;

    public const long MaxRequestBytes = MaxBytes + MultipartOverheadBytes;

    public const int MaxEdgePixels = 8_192;

    public const long MaxPixelCount = 8_388_608;

    public const int MaxDisplayNameLength = 255;

    /// <summary>
    /// Retention for a temporary file, measured from <see cref="StoredFile.UploadedAt"/> when it was never attached,
    /// and from <see cref="StoredFile.DetachedAt"/> after an owner releases it.
    /// </summary>
    public static readonly TimeSpan TemporaryRetention = TimeSpan.FromHours(24);

    public const int AbandonedBatchSize = 100;

    public static bool ExceedsPixelLimits(int width, int height) =>
        width > MaxEdgePixels
        || height > MaxEdgePixels
        || (long)width * height > MaxPixelCount;
}
