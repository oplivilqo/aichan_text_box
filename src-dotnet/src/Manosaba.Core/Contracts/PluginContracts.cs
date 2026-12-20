using System.Text.Json;

namespace Manosaba.Core.Contracts;

/// <summary>
/// 面向外部插件（如 AstrBot / 本地 HTTP / WebSocket 适配器）的统一指令请求模型
/// </summary>
public sealed record PluginCommandRequest(
    string Action,
    Dictionary<string, JsonElement>? Params = null);

public sealed record PluginCommandResult(
    bool Success,
    string Message,
    object? Data = null);

/// <summary>
/// 统一指令路由接口：GUI、热键、以及未来的 AstrBot 插件适配器全部通过此接口控制内核
/// </summary>
public interface IAppCommandRouter
{
    Task<PluginCommandResult> ExecuteAsync(PluginCommandRequest request, CancellationToken ct = default);
}

/// <summary>
/// 未来插件适配器生命周期契约（例如 AstrBot WebSocket/HTTP Bridge 插件实现本接口即可接入）
/// </summary>
public interface IPluginAdapter : IAsyncDisposable
{
    string Name { get; }
    Task StartAsync(IAppCommandRouter commandRouter, CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}
