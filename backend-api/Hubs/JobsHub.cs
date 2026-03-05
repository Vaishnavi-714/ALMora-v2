using Microsoft.AspNetCore.SignalR;

namespace ALMora.Api.Hubs;

public class JobsHub : Hub
{
    private readonly ILogger<JobsHub> _logger;

    public JobsHub(ILogger<JobsHub> logger)
    {
        _logger = logger;
    }

    public async Task JoinJobGroup(string jobId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, jobId);
        _logger.LogInformation("Client {ConnectionId} joined job group {JobId}", Context.ConnectionId, jobId);
    }

    public async Task LeaveJobGroup(string jobId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, jobId);
        _logger.LogInformation("Client {ConnectionId} left job group {JobId}", Context.ConnectionId, jobId);
    }

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("Client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("Client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}

// ─── Hub Event Types ──────────────────────────────────────────
public record JobStageChangedEvent(Guid JobId, string Stage, string Status);
public record SourceProcessedEvent(Guid JobId, Guid SourceId, string Status, int PageCount);
public record BacklogReadyEvent(Guid JobId, int PbiCount);
public record TestsReadyEvent(Guid JobId, int TestCount);
public record JobFailedEvent(Guid JobId, string Error);
