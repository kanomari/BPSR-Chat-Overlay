using System.Collections.ObjectModel;
using BPSRChatOverlay.Models;
using BPSR_ZDPSLib;
using Google.Protobuf;
using Zproto;

namespace BPSRChatOverlay.Managers;

internal sealed class StatusMonitorCapture
{
    private const uint EnterSceneMethodId = 0x03;
    private const uint SyncNearEntitiesMethodId = 0x06;
    private const uint SyncContainerDataMethodId = 0x15;
    private const uint SyncNearDeltaInfoMethodId = 0x2D;
    private const uint SyncToMeDeltaInfoMethodId = 0x2E;
    private const int CharacterIdShift = 16;
    private const int EntityTypeShift = 6;

    private static readonly HashSet<EAttrType> MonitoredAttributes =
        StatusMonitorItem.Items.Select(item => item.Attribute).ToHashSet();

    private readonly object _stateLock = new();
    private readonly Dictionary<EAttrType, long> _values = new();
    // Positive while enabled; disabling negates the token so the next enable can advance it.
    private long _activationGeneration;
    private TcpReassembler.TcpConnection? _activeConnection;
    private long _lastConnectionGeneration;
    private long _playerUuid;
    private long _generation;

    internal long GetActiveGeneration() => Math.Max(0, Volatile.Read(ref _activationGeneration));

    internal void SetEnabled(bool enabled)
    {
        lock (_stateLock)
        {
            if ((_activationGeneration > 0) == enabled)
            {
                return;
            }

            _activeConnection = null;
            _playerUuid = 0;
            ResetValues();
            Volatile.Write(ref _activationGeneration, enabled ? 1 - _activationGeneration : -_activationGeneration);
        }
    }

    internal StatusMonitorSnapshot GetSnapshot()
    {
        lock (_stateLock)
        {
            ClearStoppedConnection();
            return new StatusMonitorSnapshot(_generation,
                new ReadOnlyDictionary<EAttrType, long>(new Dictionary<EAttrType, long>(_values)));
        }
    }

    internal void ProcessNotify(uint methodId, ReadOnlySpan<byte> payload,
        TcpReassembler.TcpConnection? connection, long characterId, long activationGeneration)
    {
        if (activationGeneration <= 0 || connection is null ||
            methodId is not (EnterSceneMethodId or SyncNearEntitiesMethodId or
                SyncContainerDataMethodId or SyncNearDeltaInfoMethodId or SyncToMeDeltaInfoMethodId))
        {
            return;
        }

        // Synchronize with enable/disable so an in-flight decode cannot repopulate cleared values.
        lock (_stateLock)
        {
            if (activationGeneration != _activationGeneration || connection.IsStopped ||
                connection.Generation < _lastConnectionGeneration)
            {
                return;
            }

            bool isPlayerConnection = connection == _activeConnection;
            switch (methodId)
            {
                case EnterSceneMethodId:
                    var player = WorldNtfCsharp.Types.EnterScene.Parser.ParseFrom(payload)
                        .EnterSceneInfo?.PlayerEnt;
                    if (player is { Uuid: not 0 })
                    {
                        SetPlayer(connection, player.Uuid);
                        UpdateAttributes(player.Attrs);
                    }
                    break;

                case SyncContainerDataMethodId:
                    if (characterId > 0 &&
                        (!isPlayerConnection || (_playerUuid >> CharacterIdShift) != characterId))
                    {
                        long uuid = (characterId << CharacterIdShift) |
                            ((long)EEntityType.EntChar << EntityTypeShift);
                        SetPlayer(connection, uuid);
                    }
                    break;

                case SyncToMeDeltaInfoMethodId:
                    var toMe = WorldNtfCsharp.Types.SyncToMeDeltaInfo.Parser.ParseFrom(payload).DeltaInfo;
                    if (toMe is null)
                    {
                        break;
                    }

                    if (toMe.Uuid != 0)
                    {
                        SetPlayer(connection, toMe.Uuid);
                        isPlayerConnection = true;
                    }

                    if (isPlayerConnection && toMe.BaseDelta is { } baseDelta &&
                        baseDelta.Uuid == _playerUuid)
                    {
                        UpdateAttributes(baseDelta.Attrs);
                    }
                    break;

                case SyncNearEntitiesMethodId when isPlayerConnection:
                    var nearby = WorldNtfCsharp.Types.SyncNearEntities.Parser.ParseFrom(payload);
                    foreach (var entity in nearby.Appear)
                    {
                        if (entity.Uuid == _playerUuid)
                        {
                            UpdateAttributes(entity.Attrs);
                        }
                    }
                    break;

                case SyncNearDeltaInfoMethodId when isPlayerConnection:
                    var deltas = WorldNtfCsharp.Types.SyncNearDeltaInfo.Parser.ParseFrom(payload);
                    foreach (var delta in deltas.DeltaInfos)
                    {
                        if (delta.Uuid == _playerUuid)
                        {
                            UpdateAttributes(delta.Attrs);
                        }
                    }
                    break;
            }
        }
    }

    private void SetPlayer(TcpReassembler.TcpConnection connection, long uuid)
    {
        if (_activeConnection == connection && _playerUuid == uuid)
        {
            return;
        }

        _activeConnection = connection;
        _lastConnectionGeneration = connection.Generation;
        _playerUuid = uuid;
        ResetValues();
    }

    private void ClearStoppedConnection()
    {
        if (_activeConnection is { IsStopped: true })
        {
            _activeConnection = null;
            _playerUuid = 0;
            ResetValues();
        }
    }

    private void ResetValues()
    {
        _values.Clear();
        _generation++;
    }

    private void UpdateAttributes(AttrCollection? collection)
    {
        if (collection is null || (collection.Uuid != 0 && collection.Uuid != _playerUuid))
        {
            return;
        }

        foreach (var attr in collection.Attrs)
        {
            var attribute = (EAttrType)attr.Id;
            if (!MonitoredAttributes.Contains(attribute) || attr.RawData.IsEmpty)
            {
                continue;
            }

            long value;
            using var input = attr.RawData.CreateCodedInput();
            try
            {
                value = input.ReadInt64();
                if (!input.IsAtEnd)
                {
                    continue;
                }
            }
            catch (InvalidProtocolBufferException)
            {
                continue;
            }

            if (_values.TryGetValue(attribute, out long previous) && previous == value)
            {
                continue;
            }

            _values[attribute] = value;
        }
    }
}
