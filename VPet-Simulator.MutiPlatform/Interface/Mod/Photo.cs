//跨平台: 对应 VPet-Simulator.Windows.Interface/Mod/Photo.cs (照片的 Windows 半). 位图解码、缩略图、灰度化
//这几处是 WPF 的东西, 这里用 Avalonia 的 Bitmap 与 SkiaSharp 做; 解压、另存为、解锁记录逐行相同.
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LinePutScript;
using LinePutScript.Localization;
using SkiaSharp;
using VPet_Simulator.Core.MutiPlatform.Display.Shell;
using System;
using System.IO;
using System.IO.Compression;
using VPet_Simulator.Core;

namespace VPet_Simulator.Windows.Interface;

/// <summary>
/// 照片的跨平台半
/// </summary>
/// 留在这里的是位图解码、缩略图、灰度化、剪贴板和另存为.
/// 解锁条件、标签、存档里的解锁记录都在共享源码那一半.
public partial class Photo
{
    public string? ResolveZipPath(IMainWindow imw) =>
        imw.FileSources.FindSource(Zip + ".zlps") ?? imw.FileSources.FindSource(Zip + ".zip");

    /// <summary>优先用解码器支持的缩放尺寸，再一次绘制完成等比缩放和可选灰度转换。</summary>
    public static Bitmap DecodeThumbnail(Stream stream, int maxWidth, int maxHeight, bool grayScale = false)
    {
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException();
        var info = codec.Info;
        var scale = Math.Min(1f, Math.Min((float)maxWidth / info.Width, (float)maxHeight / info.Height));
        var size = codec.GetScaledDimensions(scale);
        using var decoded = SKBitmap.Decode(codec, new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul))
            ?? throw new InvalidDataException();
        int width = Math.Max(1, (int)Math.Round(info.Width * scale));
        int height = Math.Max(1, (int)Math.Round(info.Height * scale));
        using var thumbnail = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(thumbnail);
        using var image = SKImage.FromBitmap(decoded);
        const float g = 1f / 3;
        using var filter = grayScale ? SKColorFilter.CreateColorMatrix([
            g, g, g, 0, 0,
            g, g, g, 0, 0,
            g, g, g, 0, 0,
            0, 0, 0, 1, 0]) : null;
        using var paint = new SKPaint { ColorFilter = filter, BlendMode = SKBlendMode.Src };
        canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear), paint);
        return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, thumbnail.GetPixels(),
            new Avalonia.PixelSize(width, height), new Avalonia.Vector(96, 96), thumbnail.RowBytes);
    }

    /// <summary>
    /// 获得当前图片图片
    /// </summary>
    public Bitmap GetImage(IMainWindow imw) => LoadImage(imw) ?? ImageResources.NewSafeBitmapImage("avares://VPet-Simulator.MutiPlatform/Res/img/error.png");

    public Bitmap? LoadImage(IMainWindow imw)
    {
        //解压zip
        string? zippath = ResolveZipPath(imw);
        if (zippath == null)
        {
            return null;
        }
        using (ZipArchive archive = ZipFile.OpenRead(zippath))
        {
            // 找到指定的文件
            ZipArchiveEntry? entry = archive.GetEntry(Path);
            if (entry != null)
            {
                using (Stream stream = entry.Open())
                {
                    // 将流内容复制到内存流中
                    using (MemoryStream memoryStream = new MemoryStream())
                    {
                        stream.CopyTo(memoryStream);
                        memoryStream.Position = 0; // 重置内存流的位置

                        // 创建 Bitmap (Avalonia 的 Bitmap 本来就能跨线程用, 不需要 Freeze)
                        return new Bitmap(memoryStream);
                    }
                }
            }
            else
            {
                return null;
            }
        }
    }

    /// <summary>
    /// 获取适用于GIF的图片
    /// </summary>
    /// 跨平台: Avalonia 的 Bitmap 不会自己播 GIF, 这里把各帧解出来 (AnimatedBitmap), 交给 ImageBehavior 播; 静图就只有一帧
    public AnimatedBitmap GetGifImage(IMainWindow imw)
    {
        // 解压zip
        string? zippath = ResolveZipPath(imw);
        if (zippath == null)
        {
            return AnimatedBitmap.FromBitmap(ImageResources.NewSafeBitmapImage(ImageResources.ErrorImage));
        }

        using (ZipArchive archive = ZipFile.OpenRead(zippath))
        {
            // 找到指定的文件
            ZipArchiveEntry? entry = archive.GetEntry(Path);
            if (entry != null)
            {
                using (Stream stream = entry.Open())
                {
                    return AnimatedBitmap.Load(stream);
                }
            }
            else
            {
                return AnimatedBitmap.FromBitmap(ImageResources.NewSafeBitmapImage(ImageResources.ErrorImage));
            }
        }
    }

    /// <summary>
    /// 图片另存为文件
    /// </summary>
    public void SaveAs(IMainWindow imw, string filepath)
    {
        //解压zip
        string? zippath = ResolveZipPath(imw);
        if (zippath == null)
        {
            return;
        }
        using (ZipArchive archive = ZipFile.OpenRead(zippath))
        {
            // 找到指定的文件
            ZipArchiveEntry? entry = archive.GetEntry(Path);
            if (entry != null)
            {
                // 打开源文件流
                using (Stream sourceStream = entry.Open())
                {
                    // 创建目标文件流
                    using (FileStream destinationStream = new FileStream(filepath, FileMode.Create, FileAccess.Write))
                    {
                        // 将源文件流复制到目标文件流
                        sourceStream.CopyTo(destinationStream);
                    }
                }
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>
    /// 复制图片到剪贴板
    /// </summary>
    /// 跨平台: 先解到缓存目录 (与 Windows 版同一个位置), 再把文件路径放进剪贴板
    public bool CopyImageToClipboard(IMainWindow imw)
    {
        // 解压zip
        string? zippath = ResolveZipPath(imw);
        if (zippath == null)
        {
            return false;
        }
        //先看看缓存里面有没有
        if (!Directory.Exists(System.IO.Path.Combine(VPet_Simulator.Core.MutiPlatform.AppPaths.CacheRoot, "photo")))
        {
            Directory.CreateDirectory(System.IO.Path.Combine(VPet_Simulator.Core.MutiPlatform.AppPaths.CacheRoot, "photo"));
        }
        string filepath = System.IO.Path.Combine(VPet_Simulator.Core.MutiPlatform.AppPaths.CacheRoot, "photo", $"pic_{Zip}_{Sub.GetHashCode(Path):x}.png");
        if (!File.Exists(filepath))
        {
            using (ZipArchive archive = ZipFile.OpenRead(zippath))
            {
                // 找到指定的文件
                ZipArchiveEntry? entry = archive.GetEntry(Path);
                if (entry != null)
                {
                    // 打开源文件流
                    using (Stream sourceStream = entry.Open())
                    {
                        // 创建目标文件流
                        using (FileStream destinationStream = new FileStream(filepath, FileMode.Create, FileAccess.Write))
                        {
                            // 将源文件流复制到目标文件流
                            sourceStream.CopyTo(destinationStream);
                        }
                    }
                }
                else
                {
                    return false;
                }
            }
        }

        // 把图片放进剪贴板 (WPF 版放的是文件列表; Avalonia 各平台对文件列表的支持不一, 放位图最稳)
        var clipboard = Avalonia.Controls.TopLevel.GetTopLevel(imw.Main)?.Clipboard;
        if (clipboard == null)
            return false;
        Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(clipboard, new Bitmap(filepath));

        return true;
    }

    /// <summary>
    /// 解锁这张图片
    /// </summary>
    public void Unlock(IMainWindow imw)
    {
        ISub sub = imw.GameSavesData["photo"][Name];
        PlayerInfo = new Info(sub);
        PlayerInfo.UnlockTime = DateTime.Now;
    }

    public void LoadUserInfo(IMainWindow imw)
    {
        if (imw.GameSavesData["photo"].Contains(Name))
        {
            PlayerInfo = new Info(imw.GameSavesData["photo"][Name]);
        }
        else
            PlayerInfo = null;
    }

}
