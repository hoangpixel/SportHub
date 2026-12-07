using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace SportHub.API.Helpers;

public static partial class ImageUpload
{
    public const int MaxBytes = 5 * 1024 * 1024;
    [GeneratedRegex(@"^(?:(?:avatars|sports|teams)/[1-9][0-9]*|tournaments|venues|courts)$")]
    private static partial Regex FolderPattern();
    [GeneratedRegex(@"^uploads/(?:(?:avatars|sports|teams)/[1-9][0-9]*|tournaments|venues|courts)/[a-f0-9]{32}\.(jpg|png|webp)$")]
    private static partial Regex ManagedPathPattern();

    public static void ValidateFolder(string folder)
    {
        if (!FolderPattern().IsMatch(folder))
        {
            throw new ArgumentException("Thư mục ảnh không hợp lệ.");
        }
    }

    public static bool IsManagedPath(string path, string folder) =>
        ManagedPathPattern().IsMatch(path) && path.StartsWith($"uploads/{folder}/", StringComparison.Ordinal);

    public static async Task<(byte[] Bytes, string Extension, string ContentType)> ReadAsync(IFormFile? file)
    {
        if (file == null || file.Length <= 0)
        {
            throw new ArgumentException("File ảnh không hợp lệ.");
        }
        if (file.Length > MaxBytes)
        {
            throw new ArgumentException("Ảnh không được vượt quá 5MB.");
        }
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
        {
            throw new ArgumentException("Chỉ chấp nhận JPG, JPEG, PNG hoặc WEBP.");
        }
        await using var stream = file.OpenReadStream();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer)) > 0)
        {
            if (output.Length + count > MaxBytes)
            {
                throw new ArgumentException("Ảnh không được vượt quá 5MB.");
            }
            output.Write(buffer, 0, count);
        }
        var bytes = output.ToArray();
        var valid = extension switch
        {
            ".jpg" or ".jpeg" => bytes.Length >= 4 && bytes[0] == 0xff && bytes[1] == 0xd8 &&
                bytes[2] == 0xff && bytes[^2] == 0xff && bytes[^1] == 0xd9,
            ".png" => bytes.Length >= 45 && bytes.AsSpan(0, 8).SequenceEqual(new byte[]
            {
                137,
                80,
                78,
                71,
                13,
                10,
                26,
                10
            }) &&
                bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) &&
                BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(8, 4)) == 13 &&
                bytes.AsSpan(bytes.Length - 8, 8).SequenceEqual(new byte[]
                {
                    73,
                    69,
                    78,
                    68,
                    174,
                    66,
                    96,
                    130
                }),
            ".webp" => bytes.Length >= 20 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8) &&
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4, 4)) == bytes.Length - 8
                &&
                (bytes.AsSpan(12, 4).SequenceEqual("VP8 "u8)
                    || bytes.AsSpan(12, 4).SequenceEqual("VP8L"u8)
                    || bytes.AsSpan(12, 4).SequenceEqual("VP8X"u8)),
            _ => false
        };
        if (!valid)
        {
            throw new ArgumentException("Nội dung file không khớp định dạng ảnh hoặc ảnh bị cắt cụt.");
        }
        return (bytes, extension == ".jpeg" ? ".jpg" : extension,
            extension is ".jpg" or ".jpeg" ? "image/jpeg" : extension == ".png" ? "image/png" : "image/webp");
    }
}
