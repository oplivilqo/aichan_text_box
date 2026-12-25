using System.Diagnostics;
using Manosaba.Core.Services;
using Manosaba.Rendering;

namespace Manosaba.Platform.Windows;

/// <summary>
/// 1:1 对齐原版 core.py 的 Windows 自动发图闭环：
/// 白名单校验 -> 等修饰键释放 -> 按 3 种剪切模式取文（全选剪切/选中剪切/整行剪切）
/// -> 情绪分析/轮换 -> Skia 渲染（含像素削减压缩）-> 标准 24-bit CF_DIB 写剪贴板 -> 确认剪贴板 -> 自动粘贴 -> 等400ms自动发送
/// </summary>
public sealed class AutoSendWorkflow
{
    private readonly AppController _controller;
    private readonly SkiaTextboxRenderer _renderer;
    private readonly Win32WindowService _windowService;
    private readonly Win32ClipboardService _clipboardService;
    private readonly Win32InputService _inputService;
    private readonly SemaphoreSlim _singleFlight = new(1, 1);

    public event Action<string>? StatusChanged;

    public AutoSendWorkflow(
        AppController controller,
        SkiaTextboxRenderer renderer,
        Win32WindowService? windowService = null,
        Win32ClipboardService? clipboardService = null,
        Win32InputService? inputService = null)
    {
        _controller = controller;
        _renderer = renderer;
        _windowService = windowService ?? new Win32WindowService();
        _clipboardService = clipboardService ?? new Win32ClipboardService();
        _inputService = inputService ?? new Win32InputService();
    }

    public async Task ExecuteOnceAsync(CancellationToken ct = default)
    {
        if (!_controller.Settings.GlobalEnabled)
        {
            return;
        }

        if (_controller.Settings.WhitelistEnabled &&
            !_windowService.IsForegroundAllowed(_controller.Settings.ProcessWhitelist))
        {
            var proc = _windowService.GetForegroundProcessName() ?? "未知进程";
            StatusChanged?.Invoke($"已忽略：前台窗口 {proc} 不在白名单中");
            return;
        }

        if (!await _singleFlight.WaitAsync(0, ct))
        {
            return;
        }

        try
        {
            var totalSw = Stopwatch.StartNew();

            // 并行启动 Win+V 历史快照（与等修饰键释放、Ctrl+A 重叠执行，不阻塞发送主路径）
            var historySnapshotTask = _clipboardService.SnapshotHistoryIdsAsync();

            await _inputService.WaitModifiersReleasedAsync(400, ct);
            _clipboardService.Clear();
            await Task.Delay(10, ct);

            // 1:1 对齐原版 core.py 的 3 种剪切模式
            switch (_controller.Settings.CutMode)
            {
                case "选中剪切":
                    await _inputService.SendCtrlXAsync(ct);
                    break;
                case "整行剪切":
                    await _inputService.SendEndAsync(ct);
                    await Task.Delay(10, ct);
                    await _inputService.SendShiftHomeAsync(ct);
                    await Task.Delay(15, ct);
                    await _inputService.SendCtrlXAsync(ct);
                    break;
                default: // "全选剪切"
                    await _inputService.SendCtrlAAsync(ct);
                    await Task.Delay(25, ct);
                    await _inputService.SendCtrlXAsync(ct);
                    break;
            }

            // 轮询等待聊天软件把剪切内容写入剪贴板（最多 350ms）
            var text = string.Empty;
            List<byte[]> originalImages = [];
            for (var waited = 0; waited < 350; waited += 20)
            {
                await Task.Delay(20, ct);
                var (t, imgs) = _clipboardService.GetNormalizedTextAndImages();
                text = t;
                originalImages = imgs;
                if (!string.IsNullOrWhiteSpace(text) || originalImages.Count > 0)
                {
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(text) && originalImages.Count == 0)
            {
                StatusChanged?.Invoke("未读取到可发送文本或图片（剪切板为空）");
                return;
            }

            // 1) 纯图片消息：不走文本框合成，直接把原图贴回并发送
            if (string.IsNullOrWhiteSpace(text) && originalImages.Count > 0)
            {
                if (_controller.Settings.AutoPasteImage)
                {
                    await _inputService.SendCtrlVAsync(ct);
                    if (_controller.Settings.AutoSendEnter)
                    {
                        await Task.Delay(300, ct);
                        await _inputService.SendEnterAsync(ct);
                    }

                    ScheduleBackgroundClipboardCleanup(historySnapshotTask);
                }

                totalSw.Stop();
                StatusChanged?.Invoke($"检测到纯图片消息，已跳过合成直接原样发出（耗时 {totalSw.ElapsedMilliseconds} ms）");
                return;
            }

            // 2) 纯文本 或 图文混合（先用文字合成文本框，若有原图则紧接着补发原图，不吞图）
            var (request, note) = await _controller.PrepareSendRequestAsync(text, pastedImageBytes: null, ct);

            int? maxWidth = _controller.Settings.OutputWidth is >= 640 and < 2560
                ? _controller.Settings.OutputWidth
                : null;
            if (maxWidth is null && _controller.Settings.PixelReductionEnabled)
            {
                var ratio = Math.Clamp(_controller.Settings.PixelReductionRatio, 0, 80);
                var keep = (100 - ratio) / 100f;
                maxWidth = Math.Max(320, (int)MathF.Round(request.CanvasWidth * keep));
            }

            var renderSw = Stopwatch.StartNew();
            var fmt = (_controller.Settings.OutputFormat ?? "jpeg").Trim().ToLowerInvariant();
            var quality = _controller.Settings.OutputQuality;
            bool clipboardOk;
            int w, h;

            if (fmt is "jpeg" or "jpg" or "webp")
            {
                var encoded = _renderer.RenderToEncodedBytes(request, fmt, quality, maxOutputWidth: maxWidth);
                renderSw.Stop();
                w = encoded.Width;
                h = encoded.Height;

                var tempDir = Path.Combine(Path.GetTempPath(), "aichan_textbox_send");
                Directory.CreateDirectory(tempDir);
                CleanupOldTempImages(tempDir);
                var tempFile = Path.Combine(tempDir, $"tb_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{encoded.Extension}");
                await File.WriteAllBytesAsync(tempFile, encoded.Bytes, ct);
                clipboardOk = _clipboardService.SetImageFileDrop(tempFile);
            }
            else
            {
                var bgra = _renderer.RenderToBgra32(request, maxOutputWidth: maxWidth);
                renderSw.Stop();
                w = bgra.Width;
                h = bgra.Height;
                clipboardOk = _clipboardService.SetBgra32Image(bgra.Pixels, w, h);
            }

            if (!clipboardOk)
            {
                StatusChanged?.Invoke("写入剪贴板图像失败");
                return;
            }

            for (var waited = 0; waited < 300; waited += 15)
            {
                if (_clipboardService.HasImage()) break;
                await Task.Delay(15, ct);
            }

            if (_controller.Settings.AutoPasteImage)
            {
                await _inputService.SendCtrlVAsync(ct);

                if (_controller.Settings.AutoSendEnter)
                {
                    await Task.Delay(400, ct);
                    await _inputService.SendEnterAsync(ct);
                }

                // 若是图文混合，紧接着把原图逐张补发出去，绝不吞图
                foreach (var origImg in originalImages)
                {
                    var decoded = SkiaTextboxRenderer.DecodeToBgra32(origImg);
                    if (decoded is null) continue;

                    await Task.Delay(120, ct);
                    if (!_clipboardService.SetBgra32Image(decoded.Value.Pixels, decoded.Value.Width, decoded.Value.Height))
                    {
                        continue;
                    }

                    for (var waited = 0; waited < 200; waited += 15)
                    {
                        if (_clipboardService.HasImage()) break;
                        await Task.Delay(15, ct);
                    }

                    await _inputService.SendCtrlVAsync(ct);
                    if (_controller.Settings.AutoSendEnter)
                    {
                        await Task.Delay(320, ct);
                        await _inputService.SendEnterAsync(ct);
                    }
                }

                ScheduleBackgroundClipboardCleanup(historySnapshotTask);
            }

            totalSw.Stop();
            var imgNote = originalImages.Count > 0 ? $" + 补发 {originalImages.Count} 张原图" : string.Empty;
            var extra = string.IsNullOrWhiteSpace(note) ? string.Empty : $" | {note}";
            StatusChanged?.Invoke($"已发送 {w}x{h}{imgNote}（渲染 {renderSw.ElapsedMilliseconds} ms / 总耗时 {totalSw.ElapsedMilliseconds} ms{extra}）");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"自动发送异常: {ex.Message}");
        }
        finally
        {
            _singleFlight.Release();
        }
    }

    private void ScheduleBackgroundClipboardCleanup(Task<HashSet<string>> historySnapshotTask)
    {
        var delayBeforeClearMs = _controller.Settings.AutoSendEnter ? 40 : 140;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayBeforeClearMs);
                _clipboardService.Clear();
                var beforeIds = await historySnapshotTask;
                await _clipboardService.DeleteHistoryItemsAddedSinceAsync(beforeIds);
            }
            catch
            {
                // 后台清理静默兜底
            }
        });
    }

    private static void CleanupOldTempImages(string tempDir)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddSeconds(-60);
            foreach (var file in Directory.EnumerateFiles(tempDir, "tb_*.*"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // 静默忽略正在被聊天软件读取的文件
        }
    }
}
