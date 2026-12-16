using System.Runtime.InteropServices;
using AgroFleet.Application;
using AgroFleet.Domain;
using SkiaSharp;
using ZXing;
using ZXing.QrCode;

namespace AgroFleet.Maui.Services;

internal static class EquipmentQr
{
    internal static byte[] Png(Guid id)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions { Width = 480, Height = 480, Margin = 4 }
        };
        var pixels = writer.Write(MachineLocator.Payload(id));
        using var bitmap = new SKBitmap(new SKImageInfo(pixels.Width,pixels.Height,SKColorType.Bgra8888,SKAlphaType.Opaque));
        Marshal.Copy(pixels.Pixels,0,bitmap.GetPixels(),pixels.Pixels.Length);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png,100);
        return encoded.ToArray();
    }

    internal static async Task<string> Decode(FileResult photo)
    {
        await using var stream = await photo.OpenReadAsync();
        byte[] source = await AttachmentFiles.Read(stream, 12 * 1024 * 1024);
        return await Task.Run(() =>
        {
            using var data = SKData.CreateCopy(source);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.Info.Width * (long)codec.Info.Height > 24_000_000)
                throw new RuleViolation("Выберите корректное изображение с разрешением до 24 мегапикселей.");
            var info = codec.Info.WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Opaque);
            using var image = SKBitmap.Decode(codec,info);
            if (image is null) throw new RuleViolation("Изображение не удалось прочитать.");
            var reader = new BarcodeReaderGeneric { AutoRotate = true };
            reader.Options.TryHarder = true;
            reader.Options.TryInverted = true;
            reader.Options.PossibleFormats = [BarcodeFormat.QR_CODE];
            var longest = Math.Max(image.Width,image.Height);
            using var resized = longest > 1600
                ? image.Resize(new SKImageInfo(Math.Max(1,image.Width*1600/longest),Math.Max(1,image.Height*1600/longest),
                    SKColorType.Bgra8888,SKAlphaType.Opaque),SKSamplingOptions.Default)
                : null;
            var bitmap = resized ?? image;
            var result = reader.Decode(new RGBLuminanceSource(bitmap.Bytes,bitmap.Width,bitmap.Height,RGBLuminanceSource.BitmapFormat.BGRA32));
            return result?.Text ?? throw new RuleViolation("QR-код не распознан. Поместите его целиком в кадр и попробуйте ещё раз.");
        });
    }

    internal static Task<FileResult?> Capture() => MediaPicker.Default.IsCaptureSupported
        ? MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "Сфотографировать QR или документ",
            MaximumWidth = 1800, MaximumHeight = 1800, CompressionQuality = 85 })
        : throw new RuleViolation("На этом устройстве камера недоступна. Выберите сохранённое изображение.");
}
