using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using d2c_launcher.Util;
using SocketIOClient;
using SocketIOClient.Transport;
using SocketIOClient.Transport.Http;

namespace d2c_launcher.Services;

/// <summary>
/// Production implementation of <see cref="ISocket"/> that wraps
/// <see cref="SocketIOClient.SocketIO"/> and owns the payload parsing logic.
/// </summary>
public sealed class RealSocket : ISocket
{
    private readonly SocketIOClient.SocketIO _socket;

    public bool Connected => _socket.Connected;

    public event EventHandler? OnConnected;
    public event EventHandler<string>? OnDisconnected;

    public RealSocket(string origin, string path, string token)
    {
        var options = new SocketIOOptions
        {
            Path = path,
            Transport = TransportProtocol.Polling,
            AutoUpgrade = false,
            ConnectionTimeout = TimeSpan.FromSeconds(15),
            Auth = new Dictionary<string, string>
            {
                ["token"] = token,
                ["clientType"] = "launcher"
            }
        };

        var sIoHttp = new DefaultHttpClient();
        typeof(DefaultHttpClient)
            .GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(sIoHttp, LauncherHttp.Create(TimeSpan.FromSeconds(30)));

        _socket = new SocketIOClient.SocketIO(origin, options)
        {
            HttpClient = sIoHttp
        };

        _socket.OnConnected += (s, e) => OnConnected?.Invoke(s, e);
        _socket.OnDisconnected += (s, e) => OnDisconnected?.Invoke(s, e);
    }

    public void On(string eventName, Action callback) =>
        _socket.On(eventName, _ => callback());

    public void On<T>(string eventName, Action<T> callback)
    {
        _socket.On(eventName, response =>
        {
            if (TryGetPayload(eventName, response, out T? payload) && payload != null)
                callback(payload);
        });
    }

    public void OnNullable<T>(string eventName, Action<T?> callback) where T : class
    {
        _socket.On(eventName, response =>
        {
            TryGetPayload(eventName, response, out T? payload);
            callback(payload);
        });
    }

    public Task EmitAsync(string eventName) => _socket.EmitAsync(eventName);
    public Task EmitAsync(string eventName, object payload) => _socket.EmitAsync(eventName, payload);
    public Task ConnectAsync() => _socket.ConnectAsync();
    public Task DisconnectAsync() => _socket.DisconnectAsync();

    public void Dispose() => _socket.Dispose();

    private static bool TryGetPayload<T>(string eventName, SocketIOResponse response, out T? payload)
    {
        try
        {
            payload = response.GetValue<T>();
            return true;
        }
        catch
        {
            try
            {
                payload = response.GetValue<T>(0);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error($"Socket event parse failed: {eventName} | raw={response} | type={typeof(T).Name} | {ex}");
                payload = default;
                return false;
            }
        }
    }
}
