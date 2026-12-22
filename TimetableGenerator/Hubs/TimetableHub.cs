using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TimetableGenerator.Services;

namespace TimetableGenerator.Hubs;

/// <summary>
/// The socket endpoint. Signed-in browsers keep a WebSocket open to it.
/// Clients only LISTEN: the hub has no methods, so nobody can send fake notifications through it.
/// </summary>
[Authorize]
public class TimetableHub : Hub
{
}

/// <summary>Pushes a message to every connected user when a new version is published.</summary>
public sealed class SignalRTimetableNotifier : ITimetableNotifier
{
    private readonly IHubContext<TimetableHub> _hub;
    private readonly ILogger<SignalRTimetableNotifier> _log;

    public SignalRTimetableNotifier(IHubContext<TimetableHub> hub, ILogger<SignalRTimetableNotifier> log)
    {
        _hub = hub;
        _log = log;
    }

    public async Task NotifyPublishedAsync(int versionNumber, string timetableName)
    {
        try
        {
            await _hub.Clients.All.SendAsync("timetablePublished", versionNumber, timetableName);
        }
        catch (Exception ex)
        {
            // The timetable is already saved. A failed notification must not turn publishing into an error.
            _log.LogWarning(ex, "Version {Version} was published but the live notification failed.", versionNumber);
        }
    }
}
