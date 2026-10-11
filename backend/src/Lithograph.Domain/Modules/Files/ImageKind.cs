namespace Lithograph.Domain.Modules.Files;

public enum ImageKind
{
    Jpeg,
    Png,
    Webp,
}

public static class ImageKinds
{
    public static string MediaType(ImageKind kind) => kind switch
    {
        ImageKind.Jpeg => "image/jpeg",
        ImageKind.Png => "image/png",
        ImageKind.Webp => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Extension(ImageKind kind) => kind switch
    {
        ImageKind.Jpeg => "jpg",
        ImageKind.Png => "png",
        ImageKind.Webp => "webp",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
