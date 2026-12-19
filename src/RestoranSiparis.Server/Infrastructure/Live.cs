using Microsoft.AspNetCore.SignalR;

namespace RestoranSiparis.Server.Infrastructure;

public static class Topics
{
    public const string Tables = "tables";
    public const string Kitchen = "kitchen";
    public const string Menu = "menu";
    public const string Appearance = "appearance";
    public const string Devices = "devices";
    public const string Printing = "printing";
    public static readonly string[] All = [Tables, Kitchen, Menu, Appearance, Devices, Printing];
}

public class LiveHub : Hub;

/// <summary>Cihazlara yalnızca "şu konu değişti" haberini yollar; veriyi her cihaz kendi yetkisiyle çeker.</summary>
public class LiveNotifier(IHubContext<LiveHub> hub)
{
    public Task ChangedAsync(params string[] topics) => hub.Clients.All.SendAsync("changed", topics);
}
