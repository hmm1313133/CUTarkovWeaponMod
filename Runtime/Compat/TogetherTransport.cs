#nullable disable
using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// Together 5.x 命名消息传输层（v3 W4：唯一的联机传输）。
///
/// v2.1.0 同时保留「Together 命名消息」与「CUCoreLib MultiplayerApi 通道」两套传输，
/// 注册时二选一、发送时每次重新判断，两边可能不一致（审计 R5）。
/// W4 起只保留这一条：Together 是本 mod 唯一支持的联机栈，没有 Together 就没有联机，
/// 因此不存在「注册到 A、发送到 B」的分裂状态。
///
/// 注册失败不静默：Together 可能比本 mod 晚加载，所以只要处于多人会话就持续重试
/// （3 秒一次，上限 120 次≈6 分钟），放弃时写一条 Error。
/// </summary>
internal static class TogetherTransport
{
    private const string ServerChannel = "cutarkovweapon.together.server.v2";
    private const string ClientChannel = "cutarkovweapon.together.client.v2";

    /// <summary>每个发送者保留的会话数上限；超出时淘汰最早的会话并留日志（审计 R24）。</summary>
    private const int MaxSessionsPerSender = 16;

    /// <summary>注册重试上限（3 秒一次，约 6 分钟）；超过后放弃并写 Error（审计 R23）。</summary>
    private const int MaxRegisterAttempts = 120;

    internal static Body CurrentSenderBody { get; private set; }
    private static readonly string Session = Guid.NewGuid().ToString("N");
    private static long _nextOperation;
    private static long _nextBroadcast;
    private static string _remoteSession = "";
    private static long _lastBroadcast;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<string, JObject>> Received = new();
    private static readonly Dictionary<long, float> PendingOperations = new();

    private static Func<JToken, JToken> _serverHandler;
    private static Action<JToken> _clientHandler;
    private static MethodInfo _registerServer;
    private static MethodInfo _registerClient;
    private static MethodInfo _createNamedWriter;
    private static MethodInfo _clientSend;
    private static MethodInfo _serverSendToClients;
    private static MethodInfo _putString;
    private static MethodInfo _getString;
    private static PropertyInfo _allClientsExceptHost;
    private static Type _playerType;
    private static Type _readerType;
    private static Type _writerType;
    private static Type _deliveryMethodType;
    private static object _reliableOrdered;
    private static bool _resolved;
    private static bool _registered;
    private static bool _serverReceiverRegistered;
    private static bool _clientReceiverRegistered;
    private static bool _gaveUp;
    private static int _registerAttempts;
    private static float _nextRegisterAttempt;

    /// <summary>命名消息接收器是否已成功注册。</summary>
    internal static bool IsRegistered => _registered;

    internal static void Register(Func<JToken, JToken> serverHandler, Action<JToken> clientHandler)
    {
        _serverHandler = serverHandler;
        _clientHandler = clientHandler;
        EnsureRegistered();
    }

    internal static void Tick()
    {
        if (!WeaponExecution.IsMultiplayer) PendingOperations.Clear();
        foreach (var operation in PendingOperations.Where(e => Time.unscaledTime - e.Value > 10f).Select(e => e.Key).ToArray())
        {
            PendingOperations.Remove(operation);
            Plugin.Log.LogWarning($"[WeaponTransaction] Operation {operation} confirmation timed out.");
        }
        if (_registered || _gaveUp || _serverHandler == null || _clientHandler == null) return;
        if (!WeaponExecution.IsAvailable || !WeaponExecution.IsMultiplayer) return;
        if (Time.unscaledTime >= _nextRegisterAttempt) EnsureRegistered();
    }

    private static Type Unwrap(Type type) => type.IsByRef ? type.GetElementType() : type;

    private static bool Resolve()
    {
        if (_resolved) return true;
        try
        {
            var multiplayerType = AccessTools.TypeByName("Together.Multiplayer");
            var netType = AccessTools.TypeByName("Together.Net");
            var serverMainType = AccessTools.TypeByName("Together.ServerMain");
            _playerType = AccessTools.TypeByName("Together.ScavPlayer");
            var extensionsType = AccessTools.TypeByName("Together.MyLiteNetLibExtensions");
            if (multiplayerType == null || netType == null || serverMainType == null ||
                _playerType == null || extensionsType == null)
                return false;

            var methods = multiplayerType.GetMethods(BindingFlags.Public | BindingFlags.Static);
            _registerServer = methods.FirstOrDefault(m => m.Name == "RegisterCustomServerReceiver" &&
                m.GetParameters().Length == 2);
            _registerClient = methods.FirstOrDefault(m => m.Name == "RegisterCustomClientReceiver" &&
                m.GetParameters().Length == 2);
            _createNamedWriter = AccessTools.Method(multiplayerType, "CreateNamedWriter", new[] { typeof(string) });
            _writerType = _createNamedWriter?.ReturnType;
            var clientReceiverType = _registerClient?.GetParameters()[1].ParameterType;
            _readerType = clientReceiverType != null && clientReceiverType.IsGenericType
                ? clientReceiverType.GetGenericArguments()[0]
                : null;
            if (_readerType == null || _writerType == null) return false;

            _clientSend = netType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m =>
                {
                    if (m.Name != "Client_Send") return false;
                    var p = m.GetParameters();
                    return p.Length == 2 && Unwrap(p[0].ParameterType).IsEnum &&
                           Unwrap(p[1].ParameterType) == _writerType;
                });
            if (_clientSend != null)
                _deliveryMethodType = Unwrap(_clientSend.GetParameters()[0].ParameterType);
            _serverSendToClients = netType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m =>
                {
                    if (m.Name != "Server_SendToClients") return false;
                    var p = m.GetParameters();
                    if (p.Length != 3 || Unwrap(p[0].ParameterType) != _deliveryMethodType ||
                        Unwrap(p[1].ParameterType) != _writerType) return false;
                    var targets = Unwrap(p[2].ParameterType);
                    return targets.IsGenericType && targets.GetGenericTypeDefinition() == typeof(IEnumerable<>);
                });

            foreach (var method in extensionsType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                var p = method.GetParameters();
                if (method.Name == "Put" && p.Length == 3 && p[0].ParameterType == _writerType &&
                    p[1].ParameterType == typeof(string) && p[2].ParameterType == typeof(bool))
                    _putString = method;
                if (method.Name == "Get" && p.Length == 3 && p[0].ParameterType == _readerType &&
                    p[1].IsOut && p[1].ParameterType == typeof(string).MakeByRefType() &&
                    p[2].ParameterType == typeof(bool))
                    _getString = method;
            }

            _allClientsExceptHost = AccessTools.Property(serverMainType, "AllClientIdsExceptHost");
            if (_deliveryMethodType != null)
                _reliableOrdered = Enum.Parse(_deliveryMethodType, "ReliableOrdered");
            _resolved = _registerServer != null && _registerClient != null && _createNamedWriter != null &&
                        _clientSend != null && _serverSendToClients != null && _putString != null &&
                        _getString != null && _allClientsExceptHost != null && _reliableOrdered != null;
            if (!_resolved)
                Plugin.Log.LogWarning("[TogetherTransport] Together custom-message API signature mismatch.");
            return _resolved;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TogetherTransport] API resolve failed: {ex.Message}");
            return false;
        }
    }

    private static bool EnsureRegistered()
    {
        if (_registered) return true;
        if (!WeaponExecution.IsAvailable || _serverHandler == null || _clientHandler == null)
            return false;
        _registerAttempts++;
        _nextRegisterAttempt = Time.unscaledTime + 3f;
        if (!Resolve())
        {
            if (_registerAttempts >= MaxRegisterAttempts && !_gaveUp)
            {
                _gaveUp = true;
                Plugin.Log.LogError(
                    $"[TogetherTransport] Giving up after {_registerAttempts} attempts; " +
                    "multiplayer sync for this mod is disabled. Check the Together version.");
            }
            return false;
        }
        try
        {
            if (!_serverReceiverRegistered)
            {
                var adapter = typeof(TogetherTransport).GetMethod(nameof(ReceiveServer),
                        BindingFlags.NonPublic | BindingFlags.Static)
                    .MakeGenericMethod(_playerType, _readerType);
                var delegateType = typeof(Action<,>).MakeGenericType(_playerType, _readerType);
                var serverReceiver = Delegate.CreateDelegate(delegateType, adapter);
                _registerServer.Invoke(null, new object[] { ServerChannel, serverReceiver });
                _serverReceiverRegistered = true;
            }

            if (!_clientReceiverRegistered)
            {
                var clientAdapter = typeof(TogetherTransport).GetMethod(nameof(ReceiveClient),
                        BindingFlags.NonPublic | BindingFlags.Static)
                    .MakeGenericMethod(_readerType);
                var clientDelegateType = typeof(Action<>).MakeGenericType(_readerType);
                var clientReceiver = Delegate.CreateDelegate(clientDelegateType, clientAdapter);
                _registerClient.Invoke(null, new object[] { ClientChannel, clientReceiver });
                _clientReceiverRegistered = true;
            }

            _registered = true;
            Plugin.Log.LogInfo("[TogetherTransport] Registered Together named message receivers.");
            return true;
        }
        catch (Exception ex)
        {
            var error = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Plugin.Log.LogWarning($"[TogetherTransport] Receiver registration failed: {error.Message}");
            if (_registerAttempts >= MaxRegisterAttempts && !_gaveUp)
            {
                _gaveUp = true;
                Plugin.Log.LogError(
                    $"[TogetherTransport] Giving up after {_registerAttempts} attempts; " +
                    "multiplayer sync for this mod is disabled.");
            }
            return false;
        }
    }

    private static void ReceiveServer<TPlayer, TReader>(TPlayer player, TReader reader)
    {
        var token = ReadJson(reader);
        if (token is not JObject message || player == null) return;
        string session = message.Value<string>("session") ?? "";
        long operation = message.Value<long>("operation");
        if (session.Length != 32 || operation <= 0) return;
        var sequences = Received.GetOrCreateValue(player);
        if (sequences.TryGetValue(session, out var previous) && operation <= previous.Value<long>("operation"))
        {
            if (operation == previous.Value<long>("operation")) Broadcast((JObject)previous.DeepClone());
            return;
        }
        if (!sequences.ContainsKey(session) && sequences.Count >= MaxSessionsPerSender)
        {
            // 不静默丢弃：淘汰最早的会话并留痕（审计 R24）。
            var oldest = sequences.Keys.First();
            sequences.Remove(oldest);
            Plugin.Log.LogWarning(
                $"[TogetherTransport] Session cache full ({MaxSessionsPerSender}); dropped oldest session '{oldest}'.");
        }
        var receipt = new JObject { ["t"] = "ack", ["clientSession"] = session, ["operation"] = operation, ["accepted"] = false };
        sequences[session] = receipt;
        var saved = CurrentSenderBody;
        try
        {
            CurrentSenderBody = AccessTools.Field(player.GetType(), "body")?.GetValue(player) as Body;
            if (CurrentSenderBody != null)
            {
                var result = _serverHandler?.Invoke(token);
                receipt["accepted"] = result?["accepted"]?.Value<bool>() ?? false;
                receipt["reason"] = result?["reason"]?.Value<string>() ?? "not committed";
            }
        }
        finally
        {
            CurrentSenderBody = saved;
            Broadcast((JObject)receipt.DeepClone());
        }
    }

    private static void ReceiveClient<TReader>(TReader reader)
    {
        var token = ReadJson(reader);
        if (token is not JObject message) return;
        string session = message.Value<string>("serverSession") ?? "";
        long revision = message.Value<long>("revision");
        if (session == _remoteSession && revision <= _lastBroadcast) return;
        _remoteSession = session;
        _lastBroadcast = revision;
        if (message.Value<string>("t") == "ack")
        {
            if (message.Value<string>("clientSession") == Session)
            {
                long operation = message.Value<long>("operation");
                PendingOperations.Remove(operation);
                if (!message.Value<bool>("accepted"))
                    Plugin.Log.LogWarning($"[WeaponTransaction] Operation {operation} rejected: {message.Value<string>("reason")}");
            }
            return;
        }
        _clientHandler?.Invoke(token);
    }

    private static JToken ReadJson(object reader)
    {
        if (reader == null || _getString == null) return null;
        try
        {
            var args = new object[] { reader, null, true };
            _getString.Invoke(null, args);
            if (args[1] is not string json || string.IsNullOrEmpty(json)) return null;
            return JObject.Parse(json);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TogetherTransport] Message decode failed: {ex.Message}");
            return null;
        }
    }

    private static object CreateWriter(string channel, JObject message)
    {
        if (_createNamedWriter == null || _putString == null) return null;
        var writer = _createNamedWriter.Invoke(null, new object[] { channel });
        _putString.Invoke(null, new object[] { writer, message.ToString(Formatting.None), true });
        return writer;
    }

    internal static bool SendToServer(JObject message)
    {
        if (!WeaponExecution.IsMultiplayer || !EnsureRegistered()) return false;
        try
        {
            message["schema"] = 2;
            message["session"] = Session;
            message["operation"] = ++_nextOperation;
            var writer = CreateWriter(ServerChannel, message);
            if (writer == null) return false;
            _clientSend.Invoke(null, new object[] { _reliableOrdered, writer });
            PendingOperations[_nextOperation] = Time.unscaledTime;
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TogetherTransport] SendToServer failed: {ex.Message}");
            return false;
        }
    }

    internal static bool Broadcast(JObject message)
    {
        if (!WeaponExecution.IsMultiplayer || !WeaponExecution.IsServer || !EnsureRegistered()) return false;
        try
        {
            var targets = _allClientsExceptHost.GetValue(null, null);
            if (targets == null) return false;
            message["schema"] = 2;
            message["serverSession"] = Session;
            message["revision"] = ++_nextBroadcast;
            var writer = CreateWriter(ClientChannel, message);
            if (writer == null) return false;
            _serverSendToClients.Invoke(null, new object[] { _reliableOrdered, writer, targets });
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TogetherTransport] Broadcast failed: {ex.Message}");
            return false;
        }
    }
}
