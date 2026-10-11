using System.Runtime.InteropServices;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Files;
using SkiaSharp;

namespace Lithograph.Infrastructure.Modules.Files;

internal readonly record struct InspectedImage(ImageKind Kind, string MediaType, int Width, int Height);

/// <summary>
/// Confirms JPEG, PNG, or WebP by decoding the pixels. Header dimensions are checked first so an oversized
/// image is rejected before a bitmap is allocated. The stored bytes are the original file, so PNG and WebP
/// transparency is not re-encoded. SkiaSharp 4.153.1 (MIT; the Skia engine is BSD-3-Clause) performs the decode.
/// </summary>
internal static class ImageContentInspector
{
    public static InspectedImage Inspect(string path)
    {
        var headerBytes = new byte[4096];
        int read;
        using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            read = stream.Read(headerBytes, 0, headerBytes.Length);
        }

        var header = ImageHeaders.Read(headerBytes.AsSpan(0, read));
        switch (header.Sniff)
        {
            case ImageSniff.Unsupported:
                throw Unsupported();
            case ImageSniff.Unrecognized:
                throw Corrupt();
            case ImageSniff.Jpeg:
            case ImageSniff.Png:
            case ImageSniff.Webp:
                if (header.DimensionsKnown && (header.Width <= 0 || header.Height <= 0))
                {
                    throw Corrupt();
                }

                if (header.DimensionsKnown && FileLimits.ExceedsPixelLimits(header.Width, header.Height))
                {
                    throw TooLarge();
                }

                break;
            default:
                throw Corrupt();
        }

        try
        {
            return Decode(path, header);
        }
        catch (RequestException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not RequestException)
        {
            throw Corrupt();
        }
    }

    private static InspectedImage Decode(string path, ImageHeader header)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var codec = SKCodec.Create(stream, out var created);
        if (codec is null || created is not SKCodecResult.Success and not SKCodecResult.IncompleteInput)
        {
            throw Corrupt();
        }

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0)
        {
            throw Corrupt();
        }

        if (FileLimits.ExceedsPixelLimits(info.Width, info.Height))
        {
            throw TooLarge();
        }

        if (header.DimensionsKnown && (info.Width != header.Width || info.Height != header.Height))
        {
            throw Corrupt();
        }

        if (!FormatMatches(header.Sniff, codec.EncodedFormat))
        {
            throw Corrupt();
        }

        var byteCount = (long)info.Width * info.Height * 4;
        if (byteCount <= 0 || byteCount > FileLimits.MaxPixelCount * 4)
        {
            throw TooLarge();
        }

        var pixels = new byte[byteCount];
        var decodeInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var decoded = codec.GetPixels(decodeInfo, pin.AddrOfPinnedObject());
            if (decoded != SKCodecResult.Success)
            {
                throw Corrupt();
            }
        }
        finally
        {
            pin.Free();
        }

        var kind = header.Sniff switch
        {
            ImageSniff.Jpeg => ImageKind.Jpeg,
            ImageSniff.Png => ImageKind.Png,
            ImageSniff.Webp => ImageKind.Webp,
            _ => throw Corrupt(),
        };
        return new InspectedImage(kind, ImageKinds.MediaType(kind), info.Width, info.Height);
    }

    private static bool FormatMatches(ImageSniff sniff, SKEncodedImageFormat format) => sniff switch
    {
        ImageSniff.Jpeg => format == SKEncodedImageFormat.Jpeg,
        ImageSniff.Png => format == SKEncodedImageFormat.Png,
        ImageSniff.Webp => format == SKEncodedImageFormat.Webp,
        _ => false,
    };

    private static RequestException Unsupported() =>
        RequestException.Validation("file", "Only JPEG, PNG, and WebP images are accepted.");

    private static RequestException Corrupt() =>
        RequestException.Validation("file", "The file is not a valid JPEG, PNG, or WebP image.");

    private static RequestException TooLarge() =>
        RequestException.Validation("file", "The image is larger than 8,192 pixels on a side or 8,388,608 pixels in total.");
}
