using System.Runtime.InteropServices;
using System.Text;
using DeadworksManaged.Api;
using DeadworksManaged.Api.Utils;
using Google.Protobuf;

namespace DeadworksManaged;

public static class EntryPoint
{
    /// <summary>Wraps a native entity pointer, or returns null when the pointer is null.</summary>
    private static unsafe CBaseEntity? EntityOrNull(void* entity)
        => entity != null ? new CBaseEntity((nint)entity) : null;

    [UnmanagedCallersOnly]
    public static unsafe void Initialize(nint callbacksPtr)
    {
        var callbacks = (NativeCallbacks*)callbacksPtr;

        Console.SetOut(new NativeLogWriter((delegate* unmanaged[Cdecl]<char*, void>)callbacks->Log));
        Console.WriteLine("Hello from .NET 10!");

        NativeInterop.Bind(callbacks);
        CheatCommandGate.ApplyCheatFlag();
        PluginLoader.LoadAll();
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnStartupServer(byte* mapNamePtr)
    {
        Players.OnMapStart();
        AnimOverrides.Clear();
        DeadworksManaged.Api.UI.UIChannel.OnMapStart();
        Server.OnMapStart(Marshal.PtrToStringUTF8((nint)mapNamePtr) ?? "");
        PluginLoader.DispatchStartupServer();
    }

    [UnmanagedCallersOnly]
    public static void OnGameFrame(byte simulating, byte firstTick, byte lastTick)
    {
        Server.OnGameFrame();
        AnimOverrides.OnGameFrame();
        PluginLoader.DispatchGameFrame(simulating != 0, firstTick != 0, lastTick != 0);
        AdminSystem.AdminTick.OnGameFrame();
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnGameEvent(byte* eventNamePtr, void* eventPtr)
    {
        string name = Marshal.PtrToStringUTF8((nint)eventNamePtr)!;
        var gameEvent = GameEventFactory.Create(name, (nint)eventPtr);
        return (int)PluginLoader.DispatchGameEvent(name, gameEvent);
    }

    [UnmanagedCallersOnly]
    public static unsafe byte OnTakeDamageOld(void* entity, void* info, void* result)
    {
        var args = new TakeDamageEvent
        {
            Entity = new CBaseEntity((nint)entity),
            Info = CTakeDamageInfo.FromExisting((nint)info)
        };

        return PluginLoader.DispatchTakeDamage(args) >= HookResult.Stop ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnClientConCommand(void* controller, byte* commandUtf8, int argc, byte** argv)
    {
        var command = Encoding.UTF8.GetString(
            MemoryMarshal.CreateReadOnlySpanFromNullTerminated(commandUtf8));

        var args = new string[argc];
        for (int i = 0; i < argc; i++)
        {
            args[i] = Encoding.UTF8.GetString(
                MemoryMarshal.CreateReadOnlySpanFromNullTerminated(argv[i]));
        }

        var e = new ClientConCommandEvent
        {
            ControllerPtr = (nint)controller,
            Command = command,
            Args = args
        };

        return (int)PluginLoader.DispatchClientConCommand(e);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnConCommandDispatch(int playerSlot, byte* commandUtf8, int argc, byte** argv)
    {
        var command = Encoding.UTF8.GetString(
            MemoryMarshal.CreateReadOnlySpanFromNullTerminated(commandUtf8));

        var args = new string[argc];
        for (int i = 0; i < argc; i++)
        {
            args[i] = Encoding.UTF8.GetString(
                MemoryMarshal.CreateReadOnlySpanFromNullTerminated(argv[i]));
        }

        ConCommandManager.Dispatch(playerSlot, command, args);
    }

    [UnmanagedCallersOnly]
    public static unsafe byte OnModifyCurrency(void* pawn, uint currencyType, int amount,
        uint source, byte silent, byte forceGain, byte spendOnly,
        void* sourceAbility, void* sourceEntity)
    {
        var args = new ModifyCurrencyEvent
        {
            Pawn = new CCitadelPlayerPawn((nint)pawn),
            CurrencyType = (ECurrencyType)currencyType,
            Amount = amount,
            Source = (ECurrencySource)source,
            Silent = silent != 0,
            ForceGain = forceGain != 0,
            SpendOnly = spendOnly != 0
        };

        return PluginLoader.DispatchModifyCurrency(args) >= HookResult.Stop ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnNetMessageOutgoing(int msgId, byte* protoBytes, int protoLen, ulong recipientMask, byte* outBytes, int* outLen, ulong* outRecipientMask)
    {
        var span = new ReadOnlySpan<byte>(protoBytes, protoLen);
        var result = PluginLoader.DispatchNetMessageOutgoing(msgId, span, recipientMask, out var modifiedBytes, out var modifiedRecipientMask);

        *outRecipientMask = modifiedRecipientMask;

        if (modifiedBytes != null)
        {
            var outSpan = new Span<byte>(outBytes, 65536);
            modifiedBytes.AsSpan().CopyTo(outSpan);
            *outLen = modifiedBytes.Length;
        }
        else
        {
            *outLen = 0;
        }

        return (int)result;
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnNetMessageIncoming(int senderSlot, int msgId, byte* protoBytes, int protoLen)
    {
        // A mute is core's to enforce, like a gag: the voice is dropped before it's relayed or any plugin sees it.
        if (AdminSystem.PenaltyManager.DropsVoice(senderSlot, msgId))
        {
            AdminSystem.PenaltyManager.NoteMutedVoice(senderSlot);
            return (int)HookResult.Stop;
        }

        var span = new ReadOnlySpan<byte>(protoBytes, protoLen);
        var result = PluginLoader.DispatchNetMessageIncoming(senderSlot, msgId, span);
        if (result >= HookResult.Stop)
            return (int)result;

        // Chat message dispatch
        if (msgId == (int)ECitadelClientMessages.CitadelCmChatMsg)
        {
            var chatMsg = CCitadelClientMsg_ChatMsg.Parser.ParseFrom(span);
            if (chatMsg.HasChatText)
            {
                var message = new ChatMessage
                {
                    SenderSlot = senderSlot,
                    ChatText = chatMsg.ChatText,
                    AllChat = chatMsg.HasAllChat && chatMsg.AllChat,
                    LaneColor = chatMsg.HasLaneColor ? (LaneColor)(int)chatMsg.LaneColor : LaneColor.Invalid
                };

                if (PluginLoader.DispatchChatMessage(message) >= HookResult.Stop)
                    return (int)HookResult.Stop;
            }
        }

        return (int)result;
    }

    [UnmanagedCallersOnly]
    public static unsafe byte OnClientConnect(int slot, char* name, ulong xuid, char* ipAddress)
    {
        var args = new ClientConnectEvent
        {
            Slot = slot,
            Name = new string(name),
            SteamId = xuid,
            IpAddress = new string(ipAddress),
            IsMapChangeReconnect = Players.OnConnect(slot, xuid)
        };

        // Record the SteamID the engine connected with before any plugin can see (or rewrite) the controller's.
        PermissionSystem.PermissionManager.OnClientConnect(slot, xuid);

        // Bans are core's to enforce, so they apply before any plugin sees the connection.
        if (AdminSystem.PenaltyManager.ConnectRejection(xuid, args.IsMapChangeReconnect) is { } banned)
        {
            Console.WriteLine($"[Penalties] Rejected banned player {args.Name} ({xuid})");
            RejectConnection(slot, banned);
            return 0;
        }

        if (PluginLoader.DispatchClientConnect(args))
            return 1;
        RejectConnection(slot, args.RejectReason);
        return 0;
    }

    private static unsafe void RejectConnection(int slot, string? reason)
    {
        // A refused client never disconnects, so its slot has to be forgotten here.
        Players.OnDisconnect(slot);
        PermissionSystem.PermissionManager.OnClientDisconnect(slot);
        if (string.IsNullOrEmpty(reason) || NativeInterop.SetConnectRejectReason == null)
            return;
        Span<byte> utf8 = Utf8.Encode(reason, stackalloc byte[Utf8.Size(reason)]);
        fixed (byte* ptr = utf8)
            NativeInterop.SetConnectRejectReason(ptr);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnClientPutInServer(int slot, char* name, ulong xuid, byte isBot)
    {
        Players.OnPutInServer(slot, xuid);
        var args = new ClientPutInServerEvent
        {
            Slot = slot,
            Name = new string(name),
            Xuid = xuid,
            IsBot = isBot != 0,
            IsMapChangeReconnect = Players.IsMapChangeReconnect(slot)
        };

        PermissionSystem.PermissionManager.OnClientPutInServer(slot, args.IsBot);

        PluginLoader.DispatchClientPutInServer(args);
    }

    [UnmanagedCallersOnly]
    public static void OnClientFullConnect(int slot)
    {
        Players.OnFullConnect(slot);
        HostStatus.OnClientFullConnect(slot);
        var args = new ClientFullConnectEvent { Slot = slot, IsMapChangeReconnect = Players.IsMapChangeReconnect(slot) };
        PluginLoader.DispatchClientFullConnect(args);
    }

    [UnmanagedCallersOnly]
    public static void OnClientDisconnecting(int slot, int reason)
    {
        var args = new ClientDisconnectedEvent { Slot = slot, Reason = (ENetworkDisconnectionReason)reason };
        if (args.IsMapChange)
            Server.OnMapShutdown();
        PluginLoader.DispatchClientDisconnecting(args);
    }

    [UnmanagedCallersOnly]
    public static void OnClientDisconnect(int slot, int reason)
    {
        var args = new ClientDisconnectedEvent { Slot = slot, Reason = (ENetworkDisconnectionReason)reason };
        if (args.IsMapChange)
            Server.OnMapShutdown();
        PluginLoader.DispatchClientDisconnect(args);
        // Still connected: they reload into the next map, and Players.OnMapStart counts them as coming back. The
        // engine keeps their SteamID and Steam's confirmation across the reload, so permissions keep them too.
        if (!args.IsMapChange)
        {
            Players.OnDisconnect(slot);
            PermissionSystem.PermissionManager.OnClientDisconnect(slot);
            HostStatus.OnClientDisconnect(slot);
        }
        ZoneRegistry.OnDisconnect(slot);
        DeadworksManaged.Api.UI.UIChannel.OnPlayerDisconnect(slot);
    }

    [UnmanagedCallersOnly]
    public static void OnPrecacheResources()
    {
        PluginLoader.DispatchPrecacheResources();
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityCreated(void* entity)
    {
        var args = new EntityCreatedEvent { Entity = new CBaseEntity((nint)entity) };
        PluginLoader.DispatchEntityCreated(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntitySpawned(void* entity)
    {
        var args = new EntitySpawnedEvent { Entity = new CBaseEntity((nint)entity) };
        PluginLoader.DispatchEntitySpawned(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityDeleted(void* entity)
    {
        var args = new EntityDeletedEvent { Entity = new CBaseEntity((nint)entity) };
        PluginLoader.DispatchEntityDeleted(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityStartTouch(void* entity, void* other)
    {
        if (entity == null || other == null) return;
        var args = new EntityTouchEvent
        {
            Entity = new CBaseEntity((nint)entity),
            Other = new CBaseEntity((nint)other)
        };
        PluginLoader.DispatchEntityStartTouch(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityEndTouch(void* entity, void* other)
    {
        if (entity == null || other == null) return;
        var args = new EntityTouchEvent
        {
            Entity = new CBaseEntity((nint)entity),
            Other = new CBaseEntity((nint)other)
        };
        PluginLoader.DispatchEntityEndTouch(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnModifierEvent(uint modifierEvent, void* caster, void* target, void* castEntity, void* eventData)
    {
        var args = new ModifierEvent
        {
            Event = (EModifierEvent)modifierEvent,
            Caster = EntityOrNull(caster),
            Target = EntityOrNull(target),
            CastEntity = EntityOrNull(castEntity),
            EventData = (nint)eventData
        };
        PluginLoader.DispatchModifierEvent(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnEntityAcceptInput(byte* classNameUtf8, byte* inputNameUtf8,
                                                  void* entity, void* activator, void* caller, void* variantValue)
    {
        if (entity == null) return (int)HookResult.Continue;
        var className = Marshal.PtrToStringUTF8((nint)classNameUtf8) ?? "";
        var inputName = Marshal.PtrToStringUTF8((nint)inputNameUtf8) ?? "";
        var evt = new EntityInputEvent
        {
            Entity = new CBaseEntity((nint)entity),
            ClassName = className,
            InputName = inputName,
            Activator = EntityOrNull(activator),
            Caller = EntityOrNull(caller),
            Value = new EntityIOValue((nint)variantValue),
        };
        return PluginLoader.DispatchEntityAcceptInputPre(className, evt);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityAcceptInputPost(byte* classNameUtf8, byte* inputNameUtf8,
                                                       void* entity, void* activator, void* caller, void* variantValue)
    {
        if (entity == null) return;
        var className = Marshal.PtrToStringUTF8((nint)classNameUtf8) ?? "";
        var inputName = Marshal.PtrToStringUTF8((nint)inputNameUtf8) ?? "";
        var evt = new EntityInputEvent
        {
            Entity = new CBaseEntity((nint)entity),
            ClassName = className,
            InputName = inputName,
            Activator = EntityOrNull(activator),
            Caller = EntityOrNull(caller),
            Value = new EntityIOValue((nint)variantValue),
        };
        PluginLoader.DispatchEntityAcceptInputPost(className, evt);
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnEntityFireOutput(byte* callerClassUtf8, byte* outputNameUtf8,
                                                 void* activator, void* caller, void* variantValue, float delay)
    {
        var callerClass = Marshal.PtrToStringUTF8((nint)callerClassUtf8) ?? "";
        var outputName = Marshal.PtrToStringUTF8((nint)outputNameUtf8) ?? "";
        var evt = new EntityOutputEvent
        {
            CallerClass = callerClass,
            OutputName = outputName,
            Activator = EntityOrNull(activator),
            Caller = EntityOrNull(caller),
            Value = new EntityIOValue((nint)variantValue),
            Delay = delay,
        };
        return PluginLoader.DispatchEntityFireOutputPre(callerClass, evt);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnEntityFireOutputPost(byte* callerClassUtf8, byte* outputNameUtf8,
                                                      void* activator, void* caller, void* variantValue, float delay)
    {
        var callerClass = Marshal.PtrToStringUTF8((nint)callerClassUtf8) ?? "";
        var outputName = Marshal.PtrToStringUTF8((nint)outputNameUtf8) ?? "";
        var evt = new EntityOutputEvent
        {
            CallerClass = callerClass,
            OutputName = outputName,
            Activator = EntityOrNull(activator),
            Caller = EntityOrNull(caller),
            Value = new EntityIOValue((nint)variantValue),
            Delay = delay,
        };
        PluginLoader.DispatchEntityFireOutputPost(callerClass, evt);
    }
    // UTF-8 copies of the schedule names plugins return; native reads them right away, and there are only a
    // few hundred distinct names, so each is allocated once and kept.
    private static readonly Dictionary<string, nint> _scheduleNames = new();

    [UnmanagedCallersOnly]
    public static unsafe byte* OnNpcSelectSchedule(void* npc, byte* chosenId)
    {
        var requested = PluginLoader.DispatchNpcSelectSchedule((nint)npc, chosenId);
        if (requested == null)
            return null;
        if (!_scheduleNames.TryGetValue(requested, out var utf8))
        {
            utf8 = Marshal.StringToCoTaskMemUTF8(requested);
            _scheduleNames[requested] = utf8;
        }
        return (byte*)utf8;
    }

    [UnmanagedCallersOnly]
    public static unsafe ulong OnAbilityAttempt(int playerSlot, void* pawnEntity, ulong heldButtons, ulong changedButtons, ulong scrollButtons, ulong* outForcedButtons)
    {
        var args = new AbilityAttemptEvent
        {
            PlayerSlot = playerSlot,
            HeldButtons = (InputButton)heldButtons,
            ChangedButtons = (InputButton)changedButtons,
            ScrollButtons = (InputButton)scrollButtons
        };

        PluginLoader.DispatchAbilityAttempt(args);

        *outForcedButtons = (ulong)args.ForcedButtons;
        return (ulong)args.BlockedButtons;
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnProcessUsercmds(int playerSlot, byte* batchBytes, int batchLen, int numCmds, byte paused, float margin, byte* outBatchBytes, int* outBatchLen)
    {
        *outBatchLen = 0;

        if (batchLen <= 0 || numCmds <= 0)
            return;

        var cmds = new List<CCitadelUserCmdPB>(numCmds);
        int offset = 0;
        var span = new ReadOnlySpan<byte>(batchBytes, batchLen);

        // Snapshot original bytes for modification detection
        var originalBytes = span.ToArray();

        for (int i = 0; i < numCmds && offset + 4 <= batchLen; i++)
        {
            int len = BitConverter.ToInt32(span.Slice(offset, 4));
            offset += 4;

            // Zero-length entries are blank usercmds (a bot in simple bot mode); they parse to an empty message.
            if (len < 0 || offset + len > batchLen)
                break;

            var cmd = CCitadelUserCmdPB.Parser.ParseFrom(span.Slice(offset, len));
            cmds.Add(cmd);
            offset += len;
        }

        if (cmds.Count == 0)
            return;

        var args = new ProcessUsercmdsEvent
        {
            PlayerSlot = playerSlot,
            Usercmds = cmds,
            Paused = paused != 0,
            Margin = margin
        };

        PluginLoader.DispatchProcessUsercmds(args);

        // Re-serialize and write back if any modifications were made
        var outSpan = new Span<byte>(outBatchBytes, 65536);
        int writeOffset = 0;

        foreach (var cmd in args.Usercmds)
        {
            // Written even when empty: native matches entries to usercmds by position.
            var bytes = cmd.ToByteArray();

            if (writeOffset + 4 + bytes.Length > 65536)
                break;

            BitConverter.TryWriteBytes(outSpan.Slice(writeOffset, 4), bytes.Length);
            writeOffset += 4;

            bytes.CopyTo(outSpan.Slice(writeOffset, bytes.Length));
            writeOffset += bytes.Length;
        }

        // Only signal modification if the serialized output differs from the original
        if (writeOffset > 0 && !outSpan.Slice(0, writeOffset).SequenceEqual(originalBytes.AsSpan()))
        {
            *outBatchLen = writeOffset;
        }
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnCheckTransmit(int playerSlot, void* transmitBits)
    {
        var args = new CheckTransmitEvent(playerSlot, (nint)transmitBits);
        PluginLoader.DispatchCheckTransmit(args);
    }

    [UnmanagedCallersOnly]
    public static unsafe void OnPawnHeroInitialized(void* pawn)
    {
        if (pawn == null) return;
        var p = new CCitadelPlayerPawn((nint)pawn);
        CCitadelPlayerPawn.DrainHeroInitializedContinuations(p);
        PluginLoader.DispatchPawnHeroInitialized(p);
    }

    [UnmanagedCallersOnly]
    public static void OnGameStateChanged(int newState)
    {
        PluginLoader.DispatchGameStateChanged((EGameState)newState);
    }

    [UnmanagedCallersOnly]
    public static byte ShouldAllowGameStateChange(int currentState, int newState)
    {
        var allow = PluginLoader.DispatchShouldAllowGameStateChange((EGameState)currentState, (EGameState)newState);
        return (byte)(allow ? 1 : 0);
    }

    [UnmanagedCallersOnly]
    public static unsafe int OnAddModifier(void* modifierProp, void** pCaster, uint* pHAbility, int* pITeam, void* vdata, void* modifierParams, void* kv)
    {
        if (modifierProp == null || vdata == null)
            return 0;

        var args = new AddModifierEvent
        {
            ModifierProperty = new CModifierProperty((nint)modifierProp),
            Caster = new CBaseEntity((nint)(*pCaster)),
            AbilityHandle = *pHAbility,
            Team = *pITeam,
            ModifierVData = new CCitadelModifierVData((nint)vdata),
            ModifierParams = modifierParams != null ? new KeyValues3((nint)modifierParams) : null,
            KeyValues = kv != null ? new KeyValues3((nint)kv) : null
        };

        var result = PluginLoader.DispatchAddModifier(args);

        // Write back modified values
        *pCaster = (void*)args.Caster.Handle;
        *pHAbility = args.AbilityHandle;
        *pITeam = args.Team;

        return (int)result;
    }
}
