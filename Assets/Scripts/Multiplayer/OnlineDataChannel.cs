using System;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using ExitGames.Client.Photon;

/// <summary>
/// Канал передачи строковых сообщений между игроками поверх Photon RaiseEvent.
/// Большие сообщения (инвентарь, запись мира) режутся на части и собираются на приёмнике.
/// Формат сообщения: "тип\nданные".
/// </summary>
public static class OnlineDataChannel
{
    private const byte EventCode = 173;
    private const int ChunkSize = 180;
    private const int MaxMessageLength = 60000;

    private class PendingMessage
    {
        public int count;
        public string[] parts;
        public int received;
    }

    private static readonly Dictionary<string, PendingMessage> Pending = new Dictionary<string, PendingMessage>();
    private static int _nextMessageId = 1;
    private static bool _installed;

    /// <summary>Пришло полное сообщение: (actor отправителя, тип, данные).</summary>
    public static event Action<int, string, string> MessageReceived;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (_installed) return;
        _installed = true;

        if (PhotonNetwork.NetworkingClient != null)
            PhotonNetwork.NetworkingClient.EventReceived += OnEvent;
    }

    public static void SendToHost(string type, string payload)
    {
        if (!PhotonNetwork.InRoom) return;
        Player master = PhotonNetwork.MasterClient;
        if (master == null) return;
        if (master.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber) return; // себе не шлём

        Raise(type, payload, new RaiseEventOptions { TargetActors = new[] { master.ActorNumber } });
    }

    public static void SendToActor(int actorNumber, string type, string payload)
    {
        if (!PhotonNetwork.InRoom || actorNumber <= 0) return;
        if (PhotonNetwork.LocalPlayer != null && actorNumber == PhotonNetwork.LocalPlayer.ActorNumber) return;

        Raise(type, payload, new RaiseEventOptions { TargetActors = new[] { actorNumber } });
    }

    /// <summary>Отправить всем, кроме себя.</summary>
    public static void BroadcastOthers(string type, string payload)
    {
        if (!PhotonNetwork.InRoom) return;
        Raise(type, payload, new RaiseEventOptions { Receivers = ReceiverGroup.Others });
    }

    public static void ResetPending()
    {
        Pending.Clear();
    }

    private static void Raise(string type, string payload, RaiseEventOptions options)
    {
        string full = type + "\n" + (payload ?? string.Empty);

        if (full.Length > MaxMessageLength)
        {
            Debug.LogWarning("[Online] Сообщение слишком большое: " + type);
            return;
        }

        int messageId = _nextMessageId++;
        if (_nextMessageId <= 0) _nextMessageId = 1;
        int count = Mathf.Max(1, (full.Length + ChunkSize - 1) / ChunkSize);
        SendOptions sendOptions = new SendOptions { Reliability = true };

        for (int i = 0; i < count; i++)
        {
            int start = i * ChunkSize;
            int len = Mathf.Min(ChunkSize, full.Length - start);
            string chunk = len > 0 ? full.Substring(start, len) : string.Empty;
            PhotonNetwork.RaiseEvent(EventCode, new object[] { messageId, i, count, chunk }, options, sendOptions);
        }
    }

    private static void OnEvent(EventData photonEvent)
    {
        if (photonEvent == null || photonEvent.Code != EventCode) return;

        object[] data = photonEvent.CustomData as object[];
        if (data == null || data.Length < 4) return;

        int messageId;
        int index;
        int count;
        try
        {
            messageId = Convert.ToInt32(data[0]);
            index = Convert.ToInt32(data[1]);
            count = Convert.ToInt32(data[2]);
        }
        catch (Exception)
        {
            return;
        }

        string chunk = data[3] as string ?? string.Empty;
        if (count <= 0 || count > 400 || index < 0 || index >= count) return;

        int actor = photonEvent.Sender;
        string key = actor + ":" + messageId;

        PendingMessage pending;
        if (!Pending.TryGetValue(key, out pending))
        {
            pending = new PendingMessage { count = count, parts = new string[count], received = 0 };
            Pending[key] = pending;
        }

        if (pending.parts[index] == null)
        {
            pending.parts[index] = chunk;
            pending.received++;
        }

        if (pending.received < pending.count) return;

        Pending.Remove(key);

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < pending.parts.Length; i++) sb.Append(pending.parts[i]);
        string full = sb.ToString();

        int nl = full.IndexOf('\n');
        string type = nl >= 0 ? full.Substring(0, nl) : full;
        string payload = nl >= 0 ? full.Substring(nl + 1) : string.Empty;

        Action<int, string, string> handler = MessageReceived;
        if (handler != null) handler(actor, type, payload);
    }
}
