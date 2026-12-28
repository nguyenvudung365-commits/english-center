using System.Buffers.Binary;

namespace EnglishCenter.Modules.Academic.Application.Practice;

public static class PracticeWave
{
    public const int MaxBytes = 10 * 1024 * 1024;
    private const int BytesPerSecond = 16000 * 2;

    public static bool IsValid(ReadOnlySpan<byte> wave)
    {
        if (wave.Length is < 44 or > MaxBytes || !wave.StartsWith("RIFF"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave[4..]) != wave.Length - 8 ||
            !wave[8..].StartsWith("WAVE"u8)) return false;

        var hasFormat = false;
        var hasData = false;
        var chunks = wave[12..];
        while (!chunks.IsEmpty)
        {
            if (chunks.Length < 8) return false;
            var size = BinaryPrimitives.ReadInt32LittleEndian(chunks[4..]);
            if (size < 0 || size > chunks.Length - 8) return false;
            var padded = size + (size & 1); // RIFF pads odd-length chunks to a word boundary.
            if (padded > chunks.Length - 8) return false;
            if (chunks.StartsWith("fmt "u8))
            {
                var format = chunks.Slice(8, size);
                if (hasFormat || size < 16 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format) != 1 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[2..]) != 1 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(format[4..]) != 16000 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(format[8..]) != BytesPerSecond ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[12..]) != 2 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[14..]) != 16) return false;
                hasFormat = true;
            }
            else if (chunks.StartsWith("data"u8))
            {
                if (!hasFormat || hasData || size is < 800 or > 30 * BytesPerSecond || size % 2 != 0) return false;
                hasData = true;
            }
            chunks = chunks[(8 + padded)..];
        }
        return hasData;
    }
}
