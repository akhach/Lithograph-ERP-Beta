using Lithograph.Domain.Modules.Files;

namespace Lithograph.Infrastructure.Modules.Files;

internal enum ImageSniff
{
    Unrecognized,
    Unsupported,
    Jpeg,
    Png,
    Webp,
}

internal readonly record struct ImageHeader(ImageSniff Sniff, bool DimensionsKnown, int Width, int Height);

/// <summary>Reads format and dimensions from the file header before a full decode.</summary>
internal static class ImageHeaders
{
    public static ImageHeader Read(ReadOnlySpan<byte> content)
    {
        if (IsPng(content))
        {
            return content.Length >= 24
                ? new ImageHeader(ImageSniff.Png, true, ReadBe(content, 16), ReadBe(content, 20))
                : new ImageHeader(ImageSniff.Png, false, 0, 0);
        }

        if (IsWebP(content))
        {
            return TryWebP(content, out var width, out var height)
                ? new ImageHeader(ImageSniff.Webp, true, width, height)
                : new ImageHeader(ImageSniff.Webp, false, 0, 0);
        }

        if (IsJpeg(content))
        {
            return TryJpeg(content, out var width, out var height)
                ? new ImageHeader(ImageSniff.Jpeg, true, width, height)
                : new ImageHeader(ImageSniff.Jpeg, false, 0, 0);
        }

        if (IsGif(content) || IsBmp(content) || IsTiff(content))
        {
            return new ImageHeader(ImageSniff.Unsupported, false, 0, 0);
        }

        return new ImageHeader(ImageSniff.Unrecognized, false, 0, 0);
    }

    private static bool IsPng(ReadOnlySpan<byte> content) =>
        content.Length >= 8
        && content[0] == 0x89
        && content[1] == 0x50
        && content[2] == 0x4E
        && content[3] == 0x47
        && content[4] == 0x0D
        && content[5] == 0x0A
        && content[6] == 0x1A
        && content[7] == 0x0A;

    private static bool IsWebP(ReadOnlySpan<byte> content) =>
        content.Length >= 12
        && content[0] == (byte)'R'
        && content[1] == (byte)'I'
        && content[2] == (byte)'F'
        && content[3] == (byte)'F'
        && content[8] == (byte)'W'
        && content[9] == (byte)'E'
        && content[10] == (byte)'B'
        && content[11] == (byte)'P';

    private static bool IsJpeg(ReadOnlySpan<byte> content) =>
        content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;

    private static bool IsGif(ReadOnlySpan<byte> content) =>
        content.Length >= 6
        && content[0] == (byte)'G'
        && content[1] == (byte)'I'
        && content[2] == (byte)'F'
        && content[3] == (byte)'8'
        && (content[4] == (byte)'7' || content[4] == (byte)'9')
        && content[5] == (byte)'a';

    private static bool IsBmp(ReadOnlySpan<byte> content) =>
        content.Length >= 2 && content[0] == (byte)'B' && content[1] == (byte)'M';

    private static bool IsTiff(ReadOnlySpan<byte> content) =>
        content.Length >= 4
        && ((content[0] == (byte)'I' && content[1] == (byte)'I' && content[2] == 42 && content[3] == 0)
            || (content[0] == (byte)'M' && content[1] == (byte)'M' && content[2] == 0 && content[3] == 42));

    private static bool TryWebP(ReadOnlySpan<byte> content, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (content.Length < 16)
        {
            return false;
        }

        var fourCc = content.Slice(12, 4);
        if (fourCc.SequenceEqual("VP8X"u8))
        {
            if (content.Length < 30)
            {
                return false;
            }

            width = 1 + content[24] + (content[25] << 8) + (content[26] << 16);
            height = 1 + content[27] + (content[28] << 8) + (content[29] << 16);
            return true;
        }

        if (fourCc.SequenceEqual("VP8L"u8))
        {
            if (content.Length < 25 || content[20] != 0x2F)
            {
                return false;
            }

            var bits = content[21] | (content[22] << 8) | (content[23] << 16) | (content[24] << 24);
            width = (bits & 0x3FFF) + 1;
            height = ((bits >> 14) & 0x3FFF) + 1;
            return true;
        }

        if (fourCc.SequenceEqual("VP8 "u8))
        {
            if (content.Length < 30 || content[23] != 0x9D || content[24] != 0x01 || content[25] != 0x2A)
            {
                return false;
            }

            width = (content[26] | (content[27] << 8)) & 0x3FFF;
            height = (content[28] | (content[29] << 8)) & 0x3FFF;
            return width > 0 && height > 0;
        }

        return false;
    }

    private static bool TryJpeg(ReadOnlySpan<byte> content, out int width, out int height)
    {
        width = 0;
        height = 0;
        var index = 2;
        while (index + 1 < content.Length)
        {
            if (content[index] != 0xFF)
            {
                return false;
            }

            while (index < content.Length && content[index] == 0xFF)
            {
                index++;
            }

            if (index >= content.Length)
            {
                return false;
            }

            var marker = content[index++];
            if (marker == 0xD8 || marker == 0xD9 || marker is >= 0xD0 and <= 0xD7 || marker == 0x01)
            {
                continue;
            }

            if (index + 1 >= content.Length)
            {
                return false;
            }

            var length = ReadBe16(content, index);
            if (length < 2 || index + length > content.Length)
            {
                return false;
            }

            if (IsStartOfFrame(marker))
            {
                if (length < 7)
                {
                    return false;
                }

                height = ReadBe16(content, index + 3);
                width = ReadBe16(content, index + 5);
                return width > 0 && height > 0;
            }

            index += length;
        }

        return false;
    }

    private static bool IsStartOfFrame(byte marker) => marker is
        0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;

    private static int ReadBe(ReadOnlySpan<byte> content, int offset)
    {
        var value = ((uint)content[offset] << 24)
            | ((uint)content[offset + 1] << 16)
            | ((uint)content[offset + 2] << 8)
            | content[offset + 3];
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }

    private static int ReadBe16(ReadOnlySpan<byte> content, int offset) =>
        (content[offset] << 8) | content[offset + 1];
}
