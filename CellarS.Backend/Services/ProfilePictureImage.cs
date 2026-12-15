using SkiaSharp;

namespace CellarS.Backend.Services;

public static class ProfilePictureImage
{
    public const int MaximumBytes = 5 * 1024 * 1024;

    public static byte[] Normalize(byte[] input)
    {
        if (input.Length is 0 or > MaximumBytes)
            throw new ArgumentException("Choose a JPEG or PNG image smaller than 5 MB.");
        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png))
            throw new ArgumentException("Choose a valid JPEG or PNG image.");
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > 8192 || info.Height > 8192
            || (long)info.Width * info.Height > 16_000_000)
            throw new ArgumentException("This image is too large. Choose an image up to 16 megapixels.");

        using var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ArgumentException("This image could not be read. Choose another picture.");
        // Render pixels into a new image: original metadata and extra file contents are not retained.
        var scale = Math.Min(1d, 512d / Math.Max(info.Width, info.Height));
        var width = Math.Max(1, (int)Math.Round(info.Width * scale));
        var height = Math.Max(1, (int)Math.Round(info.Height * scale));
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.White);
        using var source = SKImage.FromBitmap(bitmap);
        surface.Canvas.DrawImage(source, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
        using var normalized = surface.Snapshot();
        using var encoded = normalized.Encode(SKEncodedImageFormat.Jpeg, 85);
        return encoded.ToArray();
    }
}