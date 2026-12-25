using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using WinRtClipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace Manosaba.Platform.Windows;

public sealed partial class Win32ClipboardService
{
    private const uint CF_DIB = 8;
    private const uint CF_UNICODETEXT = 13;
    private const uint CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(nint hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetClipboardData(uint uFormat);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetClipboardData(uint uFormat, nint hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalAlloc(uint uFlags, nuint dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalLock(nint hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(nint hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalFree(nint hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint GlobalSize(nint hMem);

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    public bool Clear()
    {
        if (!TryOpenClipboard()) return false;
        try
        {
            return EmptyClipboard();
        }
        finally
        {
            CloseClipboard();
        }
    }

    public bool HasImage()
    {
        if (!TryOpenClipboard()) return false;
        try
        {
            return IsClipboardFormatAvailable(CF_DIB) || IsClipboardFormatAvailable(CF_HDROP);
        }
        finally
        {
            CloseClipboard();
        }
    }

    public string? GetText()
    {
        if (!TryOpenClipboard()) return null;
        try
        {
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return null;
            var handle = GetClipboardData(CF_UNICODETEXT);
            if (handle == nint.Zero) return null;

            var ptr = GlobalLock(handle);
            if (ptr == nint.Zero) return null;
            try
            {
                return Marshal.PtrToStringUni(ptr);
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 构造标准 24-bit bottom-up (biHeight > 0, 每行 4 字节对齐) CF_DIB，
    /// 与原版 Pillow RGB BMP[14:] 字节格式完全一致，确保 QQ / 微信 / TIM 100% 兼容。
    /// </summary>
    public static unsafe byte[] BuildBottomUpBgr24Dib(byte[] bgraPixels, int width, int height)
    {
        var headerSize = sizeof(BITMAPINFOHEADER);
        var dstStride = ((width * 3) + 3) & ~3; // 4-byte aligned
        var imageSize = dstStride * height;
        var dib = new byte[headerSize + imageSize];

        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)headerSize,
            biWidth = width,
            biHeight = height, // 正高度 = 标准 bottom-up DIB
            biPlanes = 1,
            biBitCount = 24,
            biCompression = 0, // BI_RGB
            biSizeImage = (uint)imageSize
        };

        fixed (byte* dstBase = dib)
        {
            *(BITMAPINFOHEADER*)dstBase = header;
            var dstPixels = dstBase + headerSize;

            fixed (byte* srcBase = bgraPixels)
            {
                var srcStride = width * 4;
                for (var y = 0; y < height; y++)
                {
                    var srcRow = srcBase + (height - 1 - y) * srcStride;
                    var dstRow = dstPixels + y * dstStride;
                    for (var x = 0; x < width; x++)
                    {
                        var si = x * 4;
                        var di = x * 3;
                        dstRow[di] = srcRow[si];         // B
                        dstRow[di + 1] = srcRow[si + 1]; // G
                        dstRow[di + 2] = srcRow[si + 2]; // R
                    }
                }
            }
        }

        return dib;
    }

    public bool SetBgra32Image(byte[] bgraPixels, int width, int height)
    {
        var dib = BuildBottomUpBgr24Dib(bgraPixels, width, height);

        var hGlobal = GlobalAlloc(GMEM_MOVEABLE, (nuint)dib.Length);
        if (hGlobal == nint.Zero) return false;

        var ptr = GlobalLock(hGlobal);
        if (ptr == nint.Zero)
        {
            GlobalFree(hGlobal);
            return false;
        }

        try
        {
            Marshal.Copy(dib, 0, ptr, dib.Length);
        }
        finally
        {
            GlobalUnlock(hGlobal);
        }

        if (!TryOpenClipboard())
        {
            GlobalFree(hGlobal);
            return false;
        }

        try
        {
            EmptyClipboard();
            if (SetClipboardData(CF_DIB, hGlobal) == nint.Zero)
            {
                GlobalFree(hGlobal);
                return false;
            }

            // 写入 Windows 10/11 官方剪贴板历史排除标记，阻止生成的图片进入 Win+V 与云剪贴板
            SetClipboardExclusionMarkers();
            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// 以 CF_HDROP 文件剪贴板格式写入已编码的图片文件（如 .jpg / .webp），
    /// 让 QQ / 微信直接按原编码与实际压缩体积发送，避免把 CF_DIB 位图重新编码成超大 PNG。
    /// </summary>
    public bool SetImageFileDrop(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;

        // DROPFILES 固定 20 字节头（pFiles=20, pt.x=0, pt.y=0, fNC=0, fWide=1）+ 双空结尾 UTF-16LE 路径
        const int headerSize = 20;
        var pathBytes = Encoding.Unicode.GetBytes(filePath + "\0\0");
        var totalSize = headerSize + pathBytes.Length;

        var hGlobal = GlobalAlloc(GMEM_MOVEABLE, (nuint)totalSize);
        if (hGlobal == nint.Zero) return false;

        var ptr = GlobalLock(hGlobal);
        if (ptr == nint.Zero)
        {
            GlobalFree(hGlobal);
            return false;
        }

        try
        {
            Marshal.WriteInt32(ptr, 0, headerSize); // pFiles
            Marshal.WriteInt32(ptr, 4, 0);          // pt.x
            Marshal.WriteInt32(ptr, 8, 0);          // pt.y
            Marshal.WriteInt32(ptr, 12, 0);         // fNC
            Marshal.WriteInt32(ptr, 16, 1);         // fWide = TRUE (Unicode)
            Marshal.Copy(pathBytes, 0, ptr + headerSize, pathBytes.Length);
        }
        finally
        {
            GlobalUnlock(hGlobal);
        }

        if (!TryOpenClipboard())
        {
            GlobalFree(hGlobal);
            return false;
        }

        try
        {
            EmptyClipboard();
            if (SetClipboardData(CF_HDROP, hGlobal) == nint.Zero)
            {
                GlobalFree(hGlobal);
                return false;
            }

            SetClipboardExclusionMarkers();
            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static void SetClipboardExclusionMarkers()
    {
        TrySetDwordMarker("CanIncludeInClipboardHistory", 0);
        TrySetDwordMarker("CanUploadToCloudClipboard", 0);
        TrySetDwordMarker("ExcludeClipboardContentFromMonitorProcessing", 1);
    }

    private static void TrySetDwordMarker(string formatName, int value)
    {
        var fmt = RegisterClipboardFormat(formatName);
        if (fmt == 0) return;

        var hMem = GlobalAlloc(GMEM_MOVEABLE, 4);
        if (hMem == nint.Zero) return;

        var p = GlobalLock(hMem);
        if (p == nint.Zero)
        {
            GlobalFree(hMem);
            return;
        }

        try
        {
            Marshal.WriteInt32(p, value);
        }
        finally
        {
            GlobalUnlock(hMem);
        }

        if (SetClipboardData(fmt, hMem) == nint.Zero)
        {
            GlobalFree(hMem);
        }
    }

    /// <summary>
    /// 在 Ctrl+X 前记录当前 Win+V 剪贴板历史中已有的条目 ID，避免误删用户原有历史
    /// </summary>
    public async Task<HashSet<string>> SnapshotHistoryIdsAsync()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (!WinRtClipboard.IsHistoryEnabled()) return ids;
            var res = await WinRtClipboard.GetHistoryItemsAsync();
            if (res.Status == global::Windows.ApplicationModel.DataTransfer.ClipboardHistoryItemsResultStatus.Success)
            {
                foreach (var item in res.Items)
                {
                    ids.Add(item.Id);
                }
            }
        }
        catch
        {
            // 剪贴板历史未开启或受策略限制时静默跳过
        }

        return ids;
    }

    /// <summary>
    /// 删除本次发送期间新增的 Win+V 历史记录（主要是 Ctrl+X 剪切出的原文），保留用户原本的历史
    /// </summary>
    public async Task DeleteHistoryItemsAddedSinceAsync(HashSet<string> beforeIds)
    {
        try
        {
            if (!WinRtClipboard.IsHistoryEnabled()) return;
            var res = await WinRtClipboard.GetHistoryItemsAsync();
            if (res.Status != global::Windows.ApplicationModel.DataTransfer.ClipboardHistoryItemsResultStatus.Success) return;

            foreach (var item in res.Items)
            {
                if (!beforeIds.Contains(item.Id))
                {
                    WinRtClipboard.DeleteItemFromHistory(item);
                }
            }
        }
        catch
        {
            // 静默兜底
        }
    }

    /// <summary>
    /// 读取剪贴板内容：
    /// - 返回清洗后的文本（文图文格式自动把图片位换成换行）
    /// - 返回原图字节列表（纯图时原样发回；图文混合时先发文本框再补发原图，不吞图）
    /// </summary>
    public (string Text, List<byte[]> OriginalImages) GetNormalizedTextAndImages()
    {
        var plainText = string.Empty;
        string? html = null;
        byte[]? dibBmp = null;

        if (!TryOpenClipboard()) return (string.Empty, []);
        try
        {
            if (IsClipboardFormatAvailable(CF_UNICODETEXT))
            {
                var hText = GetClipboardData(CF_UNICODETEXT);
                if (hText != nint.Zero)
                {
                    var pText = GlobalLock(hText);
                    if (pText != nint.Zero)
                    {
                        try { plainText = Marshal.PtrToStringUni(pText) ?? string.Empty; }
                        finally { GlobalUnlock(hText); }
                    }
                }
            }

            if (IsClipboardFormatAvailable(CF_DIB))
            {
                var hDib = GetClipboardData(CF_DIB);
                if (hDib != nint.Zero)
                {
                    var size = (int)GlobalSize(hDib);
                    var pDib = GlobalLock(hDib);
                    if (pDib != nint.Zero && size >= 40)
                    {
                        try
                        {
                            var bmp = new byte[14 + size];
                            bmp[0] = (byte)'B';
                            bmp[1] = (byte)'M';
                            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
                            BitConverter.GetBytes(54).CopyTo(bmp, 10);
                            Marshal.Copy(pDib, bmp, 14, size);
                            dibBmp = bmp;
                        }
                        finally { GlobalUnlock(hDib); }
                    }
                }
            }

            var htmlFormat = RegisterClipboardFormat("HTML Format");
            if (htmlFormat != 0 && IsClipboardFormatAvailable(htmlFormat))
            {
                var hHtml = GetClipboardData(htmlFormat);
                if (hHtml != nint.Zero)
                {
                    var size = (int)GlobalSize(hHtml);
                    var pHtml = GlobalLock(hHtml);
                    if (pHtml != nint.Zero && size > 0)
                    {
                        try
                        {
                            var raw = new byte[size];
                            Marshal.Copy(pHtml, raw, 0, size);
                            html = Encoding.UTF8.GetString(raw);
                        }
                        finally { GlobalUnlock(hHtml); }
                    }
                }
            }
        }
        finally
        {
            CloseClipboard();
        }

        var images = new List<byte[]>();
        if (!string.IsNullOrWhiteSpace(html))
        {
            foreach (Match m in ImgSrcRegex().Matches(html))
            {
                var loaded = TryLoadImageFromSrc(m.Groups[1].Value.Trim());
                if (loaded is { Length: > 0 })
                {
                    images.Add(loaded);
                }
            }
        }

        if (images.Count == 0 && dibBmp is not null)
        {
            images.Add(dibBmp);
        }

        var normalized = Manosaba.Core.Services.ClipboardTextNormalizer.Normalize(plainText, html);
        return (normalized, images);
    }

    private static byte[]? TryLoadImageFromSrc(string src)
    {
        try
        {
            if (src.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                var comma = src.IndexOf(',');
                if (comma > 0) return Convert.FromBase64String(src[(comma + 1)..]);
            }
            else if (src.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                var uri = new Uri(src);
                if (File.Exists(uri.LocalPath)) return File.ReadAllBytes(uri.LocalPath);
            }
            else if (File.Exists(src))
            {
                return File.ReadAllBytes(src);
            }
        }
        catch
        {
            return null;
        }
        return null;
    }

    [GeneratedRegex(@"<img[^>]+src=[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ImgSrcRegex();

    private static bool TryOpenClipboard(int maxRetries = 8)
    {
        for (var i = 0; i < maxRetries; i++)
        {
            if (OpenClipboard(nint.Zero)) return true;
            Thread.Sleep(15);
        }
        return false;
    }
}
