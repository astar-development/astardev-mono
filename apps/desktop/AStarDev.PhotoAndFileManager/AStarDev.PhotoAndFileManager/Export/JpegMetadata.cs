using System.Buffers.Binary;

namespace AStarDev.PhotoAndFileManager.Export;

/// <summary>Rewrites the metadata segments of a JPEG without decoding its pixels.</summary>
internal static class JpegMetadata
{
    private const byte Marker = 0xFF;
    private const byte StartOfImage = 0xD8;
    private const byte StartOfScan = 0xDA;
    private const byte App1 = 0xE1;
    private const byte App13 = 0xED;
    private const ushort OrientationTag = 0x0112;

    /// <summary>Whether <paramref name="bytes"/> start like a JPEG.</summary>
    public static bool IsJpeg(ReadOnlySpan<byte> bytes) => bytes is [Marker, StartOfImage, Marker, ..];

    /// <summary>The JPEG with every EXIF, XMP and IPTC segment removed and, when given, one EXIF segment holding only <paramref name="orientation"/>.</summary>
    /// <param name="jpeg">The JPEG.</param>
    /// <param name="orientation">The EXIF orientation, 2 to 8, to keep; none or 1 writes no EXIF.</param>
    /// <returns>The JPEG without location, camera or other metadata.</returns>
    public static byte[] Strip(ReadOnlySpan<byte> jpeg, int? orientation)
        => Rewrite(jpeg, orientation is >= 2 and <= 8 ? OrientationOnly((ushort)orientation.Value) : null);

    /// <summary>The JPEG with its metadata segments replaced by <paramref name="exif"/>, an APP1 payload starting <c>Exif\0\0</c>.</summary>
    /// <param name="jpeg">The JPEG, such as one just encoded.</param>
    /// <param name="exif">The EXIF payload to put in; none writes no EXIF.</param>
    /// <returns>The JPEG with that EXIF.</returns>
    public static byte[] Rewrite(ReadOnlySpan<byte> jpeg, byte[]? exif)
    {
        if (!IsJpeg(jpeg)) throw new InvalidDataException("Not a JPEG.");

        using var output = new MemoryStream(jpeg.Length + (exif?.Length ?? 0) + 4);
        output.Write([Marker, StartOfImage]);
        if (exif is not null) WriteSegment(output, App1, exif);
        var position = 2;
        while (position + 4 <= jpeg.Length && jpeg[position] == Marker)
        {
            var marker = jpeg[position + 1];
            if (marker == StartOfScan) break;

            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            var segment = jpeg.Slice(position, 2 + length);
            if (marker is not (App1 or App13)) output.Write(segment);
            position += 2 + length;
        }

        output.Write(jpeg[position..]);

        return output.ToArray();
    }

    /// <summary>The first EXIF APP1 payload of a JPEG, with its orientation set to 1 because the pixels were turned upright; none when it has no EXIF.</summary>
    /// <param name="jpeg">The JPEG.</param>
    /// <returns>The payload, starting <c>Exif\0\0</c>.</returns>
    public static byte[]? UprightExif(ReadOnlySpan<byte> jpeg)
    {
        var position = 2;
        while (IsJpeg(jpeg) && position + 4 <= jpeg.Length && jpeg[position] == Marker && jpeg[position + 1] != StartOfScan)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            var payload = jpeg.Slice(position + 4, length - 2);
            if (jpeg[position + 1] == App1 && payload.StartsWith("Exif\0\0"u8))
            {
                var exif = payload.ToArray();
                SetOrientation(exif.AsSpan(6), 1);

                return exif;
            }

            position += 2 + length;
        }

        return null;
    }

    // A TIFF header and IFD0 with one entry: the orientation.
    private static byte[] OrientationOnly(ushort orientation)
    {
        var exif = new byte[6 + 8 + 2 + 12 + 4];
        "Exif\0\0"u8.CopyTo(exif);
        var tiff = exif.AsSpan(6);
        "II*\0"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff[4..], 8);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff[8..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff[10..], OrientationTag);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff[12..], 3);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff[14..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff[18..], orientation);

        return exif;
    }

    private static void SetOrientation(Span<byte> tiff, ushort orientation)
    {
        if (tiff.Length < 8) return;

        var little = tiff[0] == (byte)'I';
        var ifd = (int)(little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]));
        if (ifd < 8 || ifd + 2 > tiff.Length) return;

        for (var entry = 0; entry < U16(tiff, ifd, little); entry++)
        {
            var at = ifd + 2 + (entry * 12);
            if (at + 12 > tiff.Length) return;
            if (U16(tiff, at, little) != OrientationTag) continue;

            if (little) BinaryPrimitives.WriteUInt16LittleEndian(tiff[(at + 8)..], orientation);
            else BinaryPrimitives.WriteUInt16BigEndian(tiff[(at + 8)..], orientation);

            return;
        }
    }

    private static ushort U16(ReadOnlySpan<byte> tiff, int at, bool little)
        => little ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[at..]) : BinaryPrimitives.ReadUInt16BigEndian(tiff[at..]);

    private static void WriteSegment(Stream output, byte marker, byte[] payload)
    {
        Span<byte> header = [Marker, marker, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(payload.Length + 2));
        output.Write(header);
        output.Write(payload);
    }
}
