#include "NativeCallbacks.hpp"
#include "NativeOffsets.hpp"
#include "NativeAbility.hpp"
#include "NativeCollision.hpp"
#include "NativeDamage.hpp"
#include "NativeHero.hpp"
#include "NativeBot.hpp"
#include "NativeNav.hpp"
#include "NativeNpc.hpp"
#include "NativeAnimGraph.hpp"
#include "Deadworks.hpp"

#include "Hooks/CCitadelPlayerPawn.hpp"
#include "Hooks/CBaseEntity.hpp"
#include "Hooks/GameEvents.hpp"
#include "Hooks/PostEventAbstract.hpp"
#include "Hooks/BuildGameSessionManifest.hpp"
#include "Hooks/ChangeGameState.hpp"
#include "Hooks/AreAllLobbyPlayersConnected.hpp"
#include "Hooks/MatchMapOverride.hpp"

#include "Hooks/TraceShape.hpp"
#include "../Memory/MemoryDataLoader.hpp"
#include "../Lib/Virtual.hpp"
#include <interfaces/interfaces.h>
#include "../SDK/CBaseEntity.hpp"
#include "../SDK/CCitadelPlayerController.hpp"
#include "../SDK/CEntitySystem.hpp"
#include "../SDK/Core.hpp"
#include "../SDK/Util.hpp"

#include <cstring>
#include <tier1/convar.h>
#include <igameevents.h>
#include <igameeventsystem.h>
#include <filesystem.h>
#include <tier1/keyvalues3.h>
#include <tier1/utlvector.h>
#include <variant.h>
#include <irecipientfilter.h>
#include <netmessages.h>
#include <entity2/entitysystem.h>
#include <entity2/entityclass.h>
#include <server_class.h>
#include <icvar.h>
#include <tier0/icommandline.h>
#include <steam/isteamgameserver.h>

using namespace deadworks;

// --- Recipient filter classes for NativeSendNetMessage ---

class CRecipientFilter : public IRecipientFilter {
public:
    CRecipientFilter(NetChannelBufType_t nBufType = BUF_RELIABLE, bool bInitMessage = false)
        : m_nBufType(nBufType)
        , m_bInitMessage(bInitMessage) {}

    CRecipientFilter(IRecipientFilter *source, CPlayerSlot exceptSlot = -1) {
        m_Recipients = source->GetRecipients();
        m_nBufType = source->GetNetworkBufType();
        m_bInitMessage = source->IsInitMessage();

        if (exceptSlot.Get() != -1)
            m_Recipients.Clear(exceptSlot.Get());
    }

    ~CRecipientFilter() override {}

    NetChannelBufType_t GetNetworkBufType(void) const override { return m_nBufType; }
    bool IsInitMessage(void) const override { return m_bInitMessage; }
    const CPlayerBitVec &GetRecipients(void) const override { return m_Recipients; }
    CPlayerSlot GetPredictedByPlayerSlot(void) const override { return -1; }

    void AddRecipient(CPlayerSlot slot) {
        if (slot.Get() >= 0 && slot.Get() < ABSOLUTE_PLAYER_LIMIT)
            m_Recipients.Set(slot.Get());
    }

    int GetRecipientCount() {
        const uint64 bits = *reinterpret_cast<const uint64 *>(&GetRecipients());
        return std::popcount(bits);
    }

protected:
    NetChannelBufType_t m_nBufType;
    bool m_bInitMessage;
    CPlayerBitVec m_Recipients;
};

class CSingleRecipientFilter : public CRecipientFilter {
public:
    CSingleRecipientFilter(CPlayerSlot nRecipientSlot, NetChannelBufType_t nBufType = BUF_RELIABLE, bool bInitMessage = false)
        : CRecipientFilter(nBufType, bInitMessage) {
        if (nRecipientSlot.Get() >= 0 && nRecipientSlot.Get() < ABSOLUTE_PLAYER_LIMIT)
            m_Recipients.Set(nRecipientSlot.Get());
    }
};

// --- Entity manipulation types ---

using AcceptInputFn = bool(__thiscall *)(void *thisptr, const char *pInputName, CEntityInstance *pActivator, CEntityInstance *pCaller, variant_t *pValue);

// ---------------------------------------------------------------------------
// Native callback implementations - Core / Entity / Schema / ConVar / Events
// ---------------------------------------------------------------------------

static void __cdecl ManagedLogCallback(const char16_t *message) {
    if (!g_Log || !message)
        return;

    std::wstring_view wv(reinterpret_cast<const wchar_t *>(message));
    while (!wv.empty() && (wv.back() == L'\n' || wv.back() == L'\r'))
        wv.remove_suffix(1);
    if (wv.empty())
        return;

    int len = WideCharToMultiByte(CP_UTF8, 0, wv.data(), static_cast<int>(wv.size()), nullptr, 0, nullptr, nullptr);
    std::string utf8(len, '\0');
    WideCharToMultiByte(CP_UTF8, 0, wv.data(), static_cast<int>(wv.size()), utf8.data(), len, nullptr, nullptr);

    g_Log->Info("[managed] {}", utf8);
}

static void *__cdecl NativeGetPlayerController(int slot) {
    return g_Deadworks.GetEntity<CCitadelPlayerController>(CEntityIndex(slot + 1));
}

static void *__cdecl NativeGetHeroPawn(void *controller) {
    if (!controller)
        return nullptr;
    return static_cast<CCitadelPlayerController *>(controller)->GetHeroPawn();
}

static void __cdecl NativeModifyCurrency(void *pPawnThis, uint32_t nCurrencyType, int32_t nAmount,
                                         uint32_t nSource, uint8_t bSilent, uint8_t bForceGain,
                                         uint8_t bSpendOnly, void *pSourceAbility, void *pSourceEntity) {
    if (!pPawnThis)
        return;
    hooks::g_CCitadelPlayerPawn_ModifyCurrency.thiscall<void>(
        pPawnThis, static_cast<ECurrencyType>(nCurrencyType), nAmount,
        static_cast<ECurrencySource>(nSource),
        // Full dwords, not bools: see Hook_CCitadelPlayerPawn_ModifyCurrency.
        int32_t{bSilent != 0}, int32_t{bForceGain != 0}, int32_t{bSpendOnly != 0},
        pSourceAbility, pSourceEntity);
}

static const char *__cdecl NativeGetEntityDesignerName(void *entity) {
    if (!entity)
        return "";
    return static_cast<CBaseEntity *>(entity)->GetClassname();
}

static const char *__cdecl NativeGetEntityClassname(void *entity) {
    if (!entity)
        return "";
    auto *ent = static_cast<CBaseEntity *>(entity);
    if (!ent->m_pEntity || !ent->m_pEntity->m_pClass)
        return "";

    auto *entityClass = ent->m_pEntity->m_pClass;
    if (entityClass->m_pServerClass && entityClass->m_pServerClass->m_pDLLClassName)
        return entityClass->m_pServerClass->m_pDLLClassName;

    // Classes such as CEnvBeam have no ServerClass of their own.
    if (!entityClass->m_pClassInfo)
        return "";
    auto *binding = entityClass->GetSchemaBinding();
    return binding && binding->m_pszName ? binding->m_pszName : "";
}

// Walks the schema base classes of the entity's DLL class name.
static uint8_t __cdecl NativeEntityDerivesFrom(void *entity, const char *baseClassName) {
    if (!entity || !baseClassName)
        return 0;
    const char *className = NativeGetEntityClassname(entity);
    if (!*className)
        return 0;
    return schema::IsDerivedFrom(className, baseClassName) ? 1 : 0;
}

static int32_t __cdecl NativeGetUtlVectorSize(void *vec) {
    if (!vec) return 0;
    return reinterpret_cast<CUtlVectorBase<uint8_t> *>(vec)->Count();
}

static void *__cdecl NativeGetUtlVectorData(void *vec) {
    if (!vec) return nullptr;
    return reinterpret_cast<CUtlVectorBase<uint8_t> *>(vec)->Base();
}

static uint8_t __cdecl NativeGrowUtlVector(void *vec, int32_t elementSize, int32_t count) {
    struct Layout {
        int32_t size;
        void *pMemory;
        int32_t allocationCount;
        int32_t growSize;
    };
    auto *pVector = static_cast<Layout *>(vec);
    if (!pVector || elementSize <= 0 || count < 0 || pVector->growSize != 0)
        return 0;
    if (count <= pVector->allocationCount)
        return 1;

    int32_t allocationCount = (std::max)({count, pVector->allocationCount * 2, 4});
    void *pMemory = g_pMemAlloc->Realloc(pVector->pMemory, static_cast<size_t>(allocationCount) * elementSize);
    if (!pMemory)
        return 0;
    pVector->pMemory = pMemory;
    pVector->allocationCount = allocationCount;
    return 1;
}

static void *__cdecl NativeGetEntityFromHandle(uint32_t handle) {
    CEntityHandle eh(handle);
    if (!eh.IsValid())
        return nullptr;
    return eh.Get();
}

static void *__cdecl NativeGetEntityByIndex(int32_t index) {
    return GameEntitySystem()->GetEntityInstance(CEntityIndex(index));
}

// Walks m_pFirstActiveEntity -> m_pNext, returning the next match after pStart
// (pStart == nullptr starts from the head).
static void *__cdecl NativeFindEntityByName(void *pStart, const char *name) {
    if (!name) return nullptr;
    auto *system = GameEntitySystem();
    if (!system) return nullptr;

    CEntityIdentity *ident;
    if (pStart) {
        auto *prev = static_cast<CEntityInstance *>(pStart)->m_pEntity;
        ident = prev ? prev->m_pNext : nullptr;
    } else {
        ident = system->m_EntityList.m_pFirstActiveEntity;
    }

    for (; ident; ident = ident->m_pNext) {
        const char *entName = ident->GetName();
        if (entName && strcmp(entName, name) == 0)
            return ident->m_pInstance;
    }
    return nullptr;
}

static uint32_t __cdecl NativeGetEntityHandle(void *entity) {
    if (!entity)
        return 0xFFFFFFFF;
    return static_cast<uint32_t>(static_cast<CBaseEntity *>(entity)->GetRefEHandle().ToInt());
}

static void __cdecl NativeGetSchemaField(const char *className, const char *fieldName, SchemaFieldResult *result) {
    uint32_t classHash = hash_32_fnv1a_const(className);
    uint32_t memberHash = hash_32_fnv1a_const(fieldName);
    SchemaKey key = schema::GetOffset(className, classHash, fieldName, memberHash);
    result->offset = key.Offset;
    result->chainOffset = schema::FindChainOffset(className, classHash);
    result->networked = static_cast<uint8_t>(schema::FieldNetworked(className, classHash, memberHash));
    result->found = schema::HasField(className, classHash, memberHash) ? 1 : 2;
}

static int32_t __cdecl NativeGetSchemaClassSize(const char *className) {
    return className ? schema::GetClassSize(className) : 0;
}

static int32_t __cdecl NativeGetSchemaClassAlignment(const char *className) {
    return className ? schema::GetClassAlignment(className) : 0;
}

static uint64_t __cdecl NativeFindConVar(const char *name) {
    if (!g_pCVar || !name)
        return 0;
    ConVarRef ref = g_pCVar->FindConVar(name);
    return ref.IsValidRef() ? static_cast<uint64_t>(ref) : 0;
}

static void __cdecl NativeSetConVarInt(uint64_t handle, int32_t value) {
    if (!handle)
        return;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return;
    ConVarRefAbstract cvarAbs(ref, data);
    cvarAbs.SetAs<int>(value);
}

static int32_t __cdecl NativeGetConVarInt(uint64_t handle) {
    if (!handle)
        return 0;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return 0;
    ConVarRefAbstract cvarAbs(ref, data);
    return cvarAbs.GetAs<int>();
}

static float __cdecl NativeGetConVarFloat(uint64_t handle) {
    if (!handle)
        return 0.0f;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return 0.0f;
    ConVarRefAbstract cvarAbs(ref, data);
    return cvarAbs.GetAs<float>();
}

// GetAs<bool> converts from the cvar's own type: a float cvar reads true for any non-zero value
// and a string cvar is parsed as a bool. Going through GetAs<int> instead truncates 0.5 to 0 and
// fails to parse "true".
static uint8_t __cdecl NativeGetConVarBool(uint64_t handle) {
    if (!handle)
        return 0;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return 0;
    ConVarRefAbstract cvarAbs(ref, data);
    return cvarAbs.GetAs<bool>() ? 1 : 0;
}

static const char *__cdecl NativeGetConVarString(uint64_t handle) {
    if (!handle)
        return "";
    ConVarRef ref(handle);
    ConVarRefAbstract cvarAbs(ref);
    if (!cvarAbs.IsValidRef() || !cvarAbs.IsConVarDataValid())
        return "";
    static CBufferStringGrowable<256> s_buf;
    cvarAbs.GetValueAsString(s_buf);
    return s_buf.Get();
}

static void __cdecl NativeSetConVarFloat(uint64_t handle, float value) {
    if (!handle)
        return;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return;
    ConVarRefAbstract cvarAbs(ref, data);
    cvarAbs.SetAs<float>(value);
}

// ConVarRefAbstract::SetString parses the text into the cvar's own type and returns false only when
// that fails; the new value is then clamped to the cvar's min/max. Nothing on this path checks
// FCVAR_CHEAT, so it sets cheat cvars while sv_cheats is off, which the console refuses.
static uint8_t __cdecl NativeSetConVarString(uint64_t handle, const char *value) {
    if (!handle || !value)
        return 0;
    ConVarRef ref(handle);
    ConVarData *data = g_pCVar->GetConVarData(ref);
    if (!data)
        return 0;
    ConVarRefAbstract cvarAbs(ref, data);
    return cvarAbs.SetString(CUtlString(value)) ? 1 : 0;
}

static void __cdecl NativeNotifyStateChanged(void *entity, int32_t fieldOffset, int16_t chainOffset, int32_t networkStateChangedOffset) {
    if (!entity)
        return;
    auto p = reinterpret_cast<uintptr_t>(entity);
    if (chainOffset != 0)
        ChainNetworkStateChanged(p + chainOffset, static_cast<uint32_t>(fieldOffset));
    else if (!networkStateChangedOffset)
        EntityNetworkStateChanged(p, static_cast<uint32_t>(fieldOffset));
    else
        NetworkVarStateChanged(p, static_cast<uint32_t>(fieldOffset), static_cast<uint32_t>(networkStateChangedOffset));
}

static void __cdecl NativeRegisterGameEvent(const char *name) {
    if (!g_pGameEventManager2 || !name)
        return;
    g_pGameEventManager2->AddListener(&g_DeadworksEventListener, name, true);
}

static uint8_t __cdecl NativeGameEventGetBool(void *event, const char *key, uint8_t def) {
    if (!event || !key)
        return def;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetBool(keySymbol, def != 0) ? 1 : 0;
}

static int32_t __cdecl NativeGameEventGetInt(void *event, const char *key, int32_t def) {
    if (!event || !key)
        return def;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetInt(keySymbol, def);
}

static float __cdecl NativeGameEventGetFloat(void *event, const char *key, float def) {
    if (!event || !key)
        return def;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetFloat(keySymbol, def);
}

static const char *__cdecl NativeGameEventGetString(void *event, const char *key, const char *def) {
    if (!event || !key)
        return def ? def : "";
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetString(keySymbol, def ? def : "");
}

static void __cdecl NativeGameEventSetBool(void *event, const char *key, uint8_t val) {
    if (!event || !key)
        return;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    static_cast<IGameEvent *>(event)->SetBool(keySymbol, val != 0);
}

static void __cdecl NativeGameEventSetInt(void *event, const char *key, int32_t val) {
    if (!event || !key)
        return;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    static_cast<IGameEvent *>(event)->SetInt(keySymbol, val);
}

static void __cdecl NativeGameEventSetFloat(void *event, const char *key, float val) {
    if (!event || !key)
        return;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    static_cast<IGameEvent *>(event)->SetFloat(keySymbol, val);
}

static void __cdecl NativeGameEventSetString(void *event, const char *key, const char *val) {
    if (!event || !key)
        return;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    static_cast<IGameEvent *>(event)->SetString(keySymbol, val ? val : "");
}

static uint64_t __cdecl NativeGameEventGetUint64(void *event, const char *key, uint64_t def) {
    if (!event || !key)
        return def;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetUint64(keySymbol, def);
}

static void *__cdecl NativeGameEventGetPlayerController(void *event, const char *key) {
    if (!event || !key)
        return nullptr;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetPlayerController(keySymbol);
}

static void *__cdecl NativeGameEventGetPlayerPawn(void *event, const char *key) {
    if (!event || !key)
        return nullptr;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    return static_cast<IGameEvent *>(event)->GetPlayerPawn(keySymbol);
}

static uint32_t __cdecl NativeGameEventGetEHandle(void *event, const char *key) {
    if (!event || !key)
        return INVALID_EHANDLE_INDEX;
    auto keySymbol = GameEventKeySymbol_t::Make(key);
    CEntityHandle eh = static_cast<IGameEvent *>(event)->GetEHandle(keySymbol);
    return eh.IsValid() ? static_cast<uint32_t>(eh.ToInt()) : INVALID_EHANDLE_INDEX;
}

static void __cdecl NativeClientCommand(int slot, const char *command) {
    if (!g_pEngineServer || !command)
        return;
    g_pEngineServer->ClientCommand(CPlayerSlot(slot), "%s", command);
}

static void __cdecl NativeExecuteServerCommand(const char *command) {
    if (!g_pEngineServer || !command)
        return;
    g_pEngineServer->ServerCommand(command);
}

// Same dispatch the engine uses for a command a player sends, minus its checks such as sv_cheats.
static uint8_t __cdecl NativeExecuteCommandAsPlayer(int32_t slot, const char *command) {
    if (!g_pCVar || slot < 0 || slot >= ABSOLUTE_PLAYER_LIMIT || !command || !command[0])
        return 0;

    CCommand args;
    if (!args.Tokenize(command) || args.ArgC() == 0)
        return 0;

    ConCommandRef cmd = g_pCVar->FindConCommand(args[0]);
    if (!cmd.IsValidRef())
        return 0;

    CCommandContext context(CT_NO_TARGET, CPlayerSlot(slot));
    g_pCVar->DispatchConCommand(cmd, context, args);
    return 1;
}

// Runs the normal client-connect path for a client that has no netchannel, allocating a player
// slot and a controller. Returns the slot, or -1 when the engine had none to give - which is the
// usual answer on a Deadlock server that was never handed a match, since an unreserved server
// reports "0 max" and keeps no slots around.
static int32_t __cdecl NativeCreateFakeClient(const char *name) {
    if (!g_pEngineServer || !name || !*name)
        return -1;
    return g_pEngineServer->CreateFakeClient(name).Get();
}

static void __cdecl NativeDisconnectClient(int32_t slot, int32_t reason) {
    if (!g_pEngineServer || slot < 0)
        return;
    g_pEngineServer->DisconnectClient(CPlayerSlot(slot), static_cast<ENetworkDisconnectionReason>(reason));
}

static uint8_t __cdecl NativeIsClientAuthenticated(int32_t slot) {
    if (!g_pEngineServer || slot < 0)
        return 0;
    return g_pEngineServer->IsClientFullyAuthenticated(CPlayerSlot(slot)) ? 1 : 0;
}

static void __cdecl NativeKickClient(int32_t slot, const char *reason, int32_t code) {
    if (!g_pEngineServer || slot < 0)
        return;
    g_pEngineServer->KickClient(CPlayerSlot(slot), reason ? reason : "", static_cast<ENetworkDisconnectionReason>(code));
}

static uint8_t __cdecl NativeIsMapValid(const char *map) {
    if (!g_pEngineServer || !map || !map[0])
        return 0;
    return g_pEngineServer->IsMapValid(map) != 0 ? 1 : 0;
}

static std::string g_connectRejectReason;

static void __cdecl NativeSetConnectRejectReason(const char *reason) {
    g_connectRejectReason = reason ? reason : "";
}

std::string deadworks::TakeConnectRejectReason() {
    std::string reason = std::move(g_connectRejectReason);
    g_connectRejectReason.clear();
    return reason;
}

// --- Engine log forwarding to managed code ---
static void(__cdecl *g_ManagedLogCallback)(const char *message) = nullptr;

class ManagedLoggingListener : public ILoggingListener {
public:
    void Log(const LoggingContext_t *pContext, const tchar *pMessage) override {
        if (g_ManagedLogCallback && pMessage)
            g_ManagedLogCallback(pMessage);
    }
};

static ManagedLoggingListener g_ManagedLoggingListener;
static bool g_ManagedListenerRegistered = false;

static void __cdecl NativeSetEngineLogCallback(void(__cdecl *callback)(const char *message)) {
    g_ManagedLogCallback = callback;
    if (callback && !g_ManagedListenerRegistered) {
        LoggingSystem_RegisterLoggingListener(&g_ManagedLoggingListener);
        g_ManagedListenerRegistered = true;
    } else if (!callback && g_ManagedListenerRegistered) {
        LoggingSystem_UnregisterLoggingListener(&g_ManagedLoggingListener);
        g_ManagedListenerRegistered = false;
    }
}

static void __cdecl NativeSetModel(void *entity, const char *modelName) {
    if (!entity || !modelName)
        return;
    using SetModelFn = void(__thiscall *)(void *, const char *);
    static const auto fn = reinterpret_cast<SetModelFn>(
        MemoryDataLoader::Get().GetOffset("CBaseModelEntity::SetModel").value());
    fn(entity, modelName);
}

static const char *__cdecl NativeGetModelName(void *entity) {
    if (!entity)
        return nullptr;
    using GetModelNameFn = void(__thiscall *)(void *, const char **);
    static const auto fn = reinterpret_cast<GetModelNameFn>(
        MemoryDataLoader::Get().GetOffset("CBaseModelEntity::GetModelName").value());
    const char *out = nullptr;
    fn(entity, &out);
    return out;
}

static void __cdecl NativeRemoveEntity(void *entity) {
    if (!entity)
        return;
    UTIL_Remove(static_cast<CEntityInstance *>(entity));
}

static void __cdecl NativeSetPawn(void *controller, void *pawn, uint8_t bRetainOldPawnTeam, uint8_t bCopyMovementState, uint8_t bAllowTeamMismatch, uint8_t bPreserveMovementState) {
    if (!controller)
        return;
    static_cast<CBasePlayerController *>(controller)->SetPawn(static_cast<CBasePlayerPawn *>(pawn), bRetainOldPawnTeam != 0, bCopyMovementState != 0, bAllowTeamMismatch != 0, bPreserveMovementState != 0);
}

static void __cdecl NativeSpawnObserverPawn(void *controller) {
    if (!controller)
        return;
    using SpawnObserverPawnFn = void *(__thiscall *)(void *);
    static const auto fn = reinterpret_cast<SpawnObserverPawnFn>(
        MemoryDataLoader::Get().GetOffset("CCitadelPlayerController::SpawnObserverPawn").value());
    fn(controller);
}

static uint8_t __cdecl NativeObserverServicesSetTarget(void *observerServices, void *target) {
    if (!observerServices)
        return 0;
    auto idx = MemoryDataLoader::Get().GetVirtual("CPlayer_ObserverServices::SetObserverTarget").value();
    return CallVirtual<uint8_t>(observerServices, static_cast<uint32_t>(idx), target);
}

static void __cdecl NativeObserverServicesSetMode(void *observerServices, int32_t mode) {
    if (!observerServices)
        return;
    auto idx = MemoryDataLoader::Get().GetVirtual("CPlayer_ObserverServices::SetObserverMode").value();
    CallVirtual<void>(observerServices, static_cast<uint32_t>(idx), mode);
}

// --- KV3 ---

static void *__cdecl NativeKV3Create() {
    auto *kv = new KeyValues3();
    kv->SetToEmptyTable();
    return kv;
}

static void __cdecl NativeKV3Destroy(void *kv3) {
    delete static_cast<KeyValues3 *>(kv3);
}

static void __cdecl NativeKV3SetString(void *kv3, const char *key, const char *value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberString(CKV3MemberName::Make(key), value ? value : "");
}

static void __cdecl NativeKV3SetBool(void *kv3, const char *key, uint8_t value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberBool(CKV3MemberName::Make(key), value != 0);
}

static void __cdecl NativeKV3SetInt(void *kv3, const char *key, int32_t value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberInt(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetUInt(void *kv3, const char *key, uint32_t value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberUInt(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetInt64(void *kv3, const char *key, int64_t value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberInt64(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetUInt64(void *kv3, const char *key, uint64_t value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberUInt64(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetFloat(void *kv3, const char *key, float value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberFloat(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetDouble(void *kv3, const char *key, double value) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberDouble(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeKV3SetVector(void *kv3, const char *key, float x, float y, float z) {
    if (!kv3 || !key) return;
    static_cast<KeyValues3 *>(kv3)->SetMemberVector(CKV3MemberName::Make(key), Vector(x, y, z));
}

// --- Subclass registry ---

using SubclassLookupFn = void *(__fastcall *)(void *registry, uint32_t typeFilter, const char *name);
static SubclassLookupFn g_SubclassLookup = nullptr;
static void **g_ppSubclassRegistry = nullptr; // pointer TO the global (deref at call time)

using LookupVDataByHashFn = void *(__fastcall *)(int32_t typeFilter, uint32_t hash);
static LookupVDataByHashFn g_LookupVDataByHash = nullptr;

static void ResolveSubclassStatics() {
    auto &mem = deadworks::MemoryDataLoader::Get();

    g_SubclassLookup = reinterpret_cast<SubclassLookupFn>(
        mem.GetOffset("SubclassRegistry::Lookup").value());

    auto refMatch = mem.GetOffset("SubclassRegistry::GlobalRef").value();
    auto disp = *reinterpret_cast<int32_t *>(refMatch + 3);
    g_ppSubclassRegistry = reinterpret_cast<void **>(refMatch + 7 + disp);

    g_LookupVDataByHash = reinterpret_cast<LookupVDataByHashFn>(
        mem.GetOffset("LookupVDataByHash").value());
}

static void *__cdecl NativeLookupVDataByHash(int32_t typeFilter, uint32_t hash) {
    if (!g_LookupVDataByHash || !hash)
        return nullptr;
    return g_LookupVDataByHash(typeFilter, hash);
}

// Resolve designer name → base entity classname + subclass_id via the subclass registry.
// Returns base classname (e.g. "base_npc") or nullptr if not a designer/subclass name.
static const char *__cdecl NativeResolveDesignerName(const char *designerName, uint32_t *outSubclassId) {
    if (outSubclassId)
        *outSubclassId = 0;
    void *registry = g_ppSubclassRegistry ? *g_ppSubclassRegistry : nullptr;
    if (!designerName || !g_SubclassLookup || !registry)
        return nullptr;

    void *entry = g_SubclassLookup(registry, 0xFFFFFFFF, designerName);
    if (!entry)
        return nullptr;

    // Subclass entry layout
    //   +8  = type (int32)    -1 = unknown, 0 = entity subclass, 2 = ability
    //   +12 = subclass_id hash (uint32)
    //   +24 = base entity classname (const char*)
    auto addr = reinterpret_cast<uintptr_t>(entry);
    if (*reinterpret_cast<int32_t *>(addr + 8) == 2)
        return nullptr;

    if (outSubclassId)
        *outSubclassId = *reinterpret_cast<uint32_t *>(addr + 12);

    const char *baseClassName = *reinterpret_cast<const char **>(addr + 24);
    return (baseClassName && *baseClassName) ? baseClassName : nullptr;
}

// --- Entity creation ---

static void *__cdecl NativeCreateEntityByName(const char *className) {
    if (!className)
        return nullptr;
    return EntitySystemHelper::CreateEntityByName(className);
}

static void __cdecl NativeQueueSpawnEntity(void *entity, void *ekv) {
    if (!entity)
        return;
    EntitySystemHelper::QueueSpawnEntity(static_cast<CEntityInstance *>(entity)->m_pEntity,
                                         static_cast<CEntityKeyValues *>(ekv));
}

static void __cdecl NativeExecuteQueuedCreation() {
    EntitySystemHelper::ExecuteQueuedCreation();
}

static void __cdecl NativeAcceptInput(void *entity, const char *inputName, void *activator, void *caller, const char *value) {
    if (!entity || !inputName)
        return;
    static const auto fn = reinterpret_cast<AcceptInputFn>(
        MemoryDataLoader::Get().GetOffset("CEntityInstance::AcceptInput").value());

    variant_t val(value ? value : "");
    fn(entity, inputName,
       static_cast<CEntityInstance *>(activator),
       static_cast<CEntityInstance *>(caller),
       &val);
}

static void __cdecl NativeSetSchemaString(void *entity, const char *className, const char *fieldName, const char *value) {
    if (!entity || !className || !fieldName)
        return;

    uint32_t classHash = hash_32_fnv1a_const(className);
    uint32_t memberHash = hash_32_fnv1a_const(fieldName);
    SchemaKey key = schema::GetOffset(className, classHash, fieldName, memberHash);
    int16_t chainOffset = schema::FindChainOffset(className, classHash);

    auto p = reinterpret_cast<uintptr_t>(entity);
    *reinterpret_cast<const char **>(p + key.Offset) = _strdup(value ? value : "");

    if (key.Networked) {
        if (chainOffset != 0)
            ChainNetworkStateChanged(p + chainOffset, static_cast<uint32_t>(key.Offset));
        else
            EntityNetworkStateChanged(p, static_cast<uint32_t>(key.Offset));
    }
}

static void *__cdecl NativeCreateEntityKeyValues() {
    void *mem = MemAlloc_Alloc(sizeof(CEntityKeyValues));
    return new (mem) CEntityKeyValues();
}

// --- EKV ---

static void __cdecl NativeEKVSetString(void *ekv, const char *key, const char *value) {
    if (!ekv || !key) return;
    auto *values = static_cast<CEntityKeyValues *>(ekv);
    const auto name = CKV3MemberName::Make(key);
    if (value && *value) {
        values->SetString(name, value);
    } else if (auto *kv = values->SetKeyValue(name)) {
        // CEntityKeyValues::SetString crashes on "": its string table returns null for an empty string.
        kv->SetString("");
    }
}

static void __cdecl NativeEKVSetBool(void *ekv, const char *key, uint8_t value) {
    if (!ekv || !key) return;
    static_cast<CEntityKeyValues *>(ekv)->SetBool(CKV3MemberName::Make(key), value != 0);
}

static void __cdecl NativeEKVSetVector(void *ekv, const char *key, float x, float y, float z) {
    if (!ekv || !key) return;
    static_cast<CEntityKeyValues *>(ekv)->SetVector(CKV3MemberName::Make(key), Vector(x, y, z));
}

static void __cdecl NativeEKVSetFloat(void *ekv, const char *key, float value) {
    if (!ekv || !key) return;
    static_cast<CEntityKeyValues *>(ekv)->SetFloat(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeEKVSetInt(void *ekv, const char *key, int32_t value) {
    if (!ekv || !key) return;
    static_cast<CEntityKeyValues *>(ekv)->SetInt(CKV3MemberName::Make(key), value);
}

static void __cdecl NativeEKVSetColor(void *ekv, const char *key, uint8_t r, uint8_t g, uint8_t b, uint8_t a) {
    if (!ekv || !key) return;
    static_cast<CEntityKeyValues *>(ekv)->SetColor(CKV3MemberName::Make(key), Color(r, g, b, a));
}

static void __cdecl NativeEKVSetStringToken(void *ekv, const char *key, const char *tokenString) {
    if (!ekv || !key || !tokenString) return;
    CUtlStringToken token(tokenString, V_strlen(tokenString));
    static_cast<CEntityKeyValues *>(ekv)->SetStringToken(CKV3MemberName::Make(key), token);
}

// --- Game events ---

static void *__cdecl NativeCreateGameEvent(const char *name, uint8_t bForce) {
    if (!name || !g_pGameEventManager2)
        return nullptr;
    return g_pGameEventManager2->CreateEvent(name, bForce != 0);
}

static uint8_t __cdecl NativeFireGameEvent(void *event, uint8_t bDontBroadcast) {
    if (!event || !g_pGameEventManager2)
        return 0;
    return g_pGameEventManager2->FireEvent(static_cast<IGameEvent *>(event), bDontBroadcast != 0) ? 1 : 0;
}

static void __cdecl NativeFreeGameEvent(void *event) {
    if (!event || !g_pGameEventManager2)
        return;
    g_pGameEventManager2->FreeEvent(static_cast<IGameEvent *>(event));
}

// --- Server Addons ---

static void __cdecl NativeSetServerAddons(const char *addons) {
    g_Deadworks.SetDesiredAddons(addons);
    g_Log->Info("[Addons] Set desired server addons to '{}'", addons ? addons : "");
}

// --- Steam gameserver rules (A2S_RULES key/values) ---
//
// The A2S_INFO response is assembled by Steam from ISteamGameServer state - every field of it
// maps to a setter engine2 calls (SetServerName/SetMapName/SetModDir/SetGameTags/...), and a
// value written to sv_tags round-trips out through the A2S keywords field. A2S_RULES is fed
// the same way, from the key/value store below, which nothing in engine2 or server.dll ever
// touches - hence the empty (silent) rules response.
//
// Resolved out of the already-loaded steam_api64.dll rather than linked, so the module keeps
// no hard dependency on it. Deliberately not cached: CNetworkGameServer re-inits the Steam
// gameserver on port/appid change, which invalidates the interface pointer.
using FnGameServerGetHSteamUser = HSteamUser(S_CALLTYPE *)();
using FnFindOrCreateGameServerInterface = void *(S_CALLTYPE *)(HSteamUser, const char *);

static ISteamGameServer *GetSteamGameServer() {
    HMODULE mod = GetModuleHandleA("steam_api64.dll");
    if (!mod)
        return nullptr;

    auto getUser = reinterpret_cast<FnGameServerGetHSteamUser>(
        GetProcAddress(mod, "SteamGameServer_GetHSteamUser"));
    auto findOrCreate = reinterpret_cast<FnFindOrCreateGameServerInterface>(
        GetProcAddress(mod, "SteamInternal_FindOrCreateGameServerInterface"));
    if (!getUser || !findOrCreate)
        return nullptr;

    return static_cast<ISteamGameServer *>(findOrCreate(getUser(), STEAMGAMESERVER_INTERFACE_VERSION));
}

static uint8_t __cdecl NativeClearServerKeyValues() {
    auto *gs = GetSteamGameServer();
    if (!gs)
        return 0;
    gs->ClearAllKeyValues();
    return 1;
}

static uint8_t __cdecl NativeSetServerKeyValue(const char *key, const char *value) {
    auto *gs = GetSteamGameServer();
    if (!gs || !key || !*key)
        return 0;
    gs->SetKeyValue(key, value ? value : "");
    return 1;
}

static uint8_t __cdecl NativeAddFileSystemSearchPath(const char *path, const char *pathID, int addType) {
    if (!g_pFullFileSystem || !path) return 0;
    g_pFullFileSystem->AddSearchPath(path, pathID ? pathID : "GAME", static_cast<SearchPathAdd_t>(addType));
    g_Log->Info("[FileSystem] Added search path '{}' (pathID='{}', addType={})", path, pathID ? pathID : "GAME", addType);
    return 1;
}

// --- Networking ---

static void __cdecl NativeSendNetMessage(int msgId, const uint8_t *protoBytes, int protoLen, uint64_t recipientMask,
                                         int bufType) {
    if (!g_pNetworkMessages || !protoBytes || protoLen <= 0)
        return;

    auto *serializer = g_pNetworkMessages->FindNetworkMessageById(static_cast<NetworkMessageId>(msgId));
    if (!serializer)
        return;

    CNetMessage *msg = serializer->AllocateMessage();
    if (!msg)
        return;

    auto *pbMsg = const_cast<google::protobuf::Message *>(msg->AsMessage());
    if (pbMsg && pbMsg->ParseFromArray(protoBytes, protoLen)) {
        CRecipientFilter filter(bufType == static_cast<int>(BUF_UNRELIABLE) ? BUF_UNRELIABLE : BUF_RELIABLE);
        for (int i = 0; i < ABSOLUTE_PLAYER_LIMIT; ++i) {
            if (recipientMask & (1ULL << i))
                filter.AddRecipient(CPlayerSlot(i));
        }
        g_pGameEventSystem->PostEventAbstract(-1, false, &filter, serializer, msg, 0);
    }

    // The game allocated it, so its deleting destructor frees it with the game's allocator.
    delete msg;
}

static const char *__cdecl NativeGetNetMessageName(int msgId) {
    if (!g_pNetworkMessages)
        return nullptr;

    auto *serializer = g_pNetworkMessages->FindNetworkMessageById(static_cast<NetworkMessageId>(msgId));
    return serializer ? serializer->GetUnscopedName() : nullptr;
}

// ---------------------------------------------------------------------------
// ConCommand registration for managed plugins
// ---------------------------------------------------------------------------

static std::map<std::string, ConCommand *> g_RegisteredConCommands;
using ManagedConCommandDispatchFn = void(CORECLR_DELEGATE_CALLTYPE *)(int playerSlot, const char *command, int argc, const char **argv);
ManagedConCommandDispatchFn g_ManagedConCommandDispatch = nullptr;

static void ConCommandDispatchCallback(const CCommandContext &context, const CCommand &args) {
    if (!g_ManagedConCommandDispatch)
        return;

    int playerSlot = context.GetPlayerSlot().Get();

    // The engine splits on its break characters ({}()':) as well as spaces, so "STEAM_0:1:11101" arrived as five
    // arguments and "it's" as three. Re-split the raw line on whitespace and quotes only, the way chat commands are.
    static characterset_t s_noBreaks = [] {
        characterset_t set;
        CharacterSetBuild(&set, "");
        return set;
    }();
    CCommand retokenized;
    const CCommand &source = retokenized.Tokenize(args.GetCommandString(), &s_noBreaks) ? retokenized : args;

    int argc = source.ArgC();
    const char *command = argc > 0 ? source[0] : "";
    const char **argv = source.ArgV();

    g_ManagedConCommandDispatch(playerSlot, command, argc, argv);
}

static void __cdecl NativeRegisterConCommand(const char *name, const char *description, uint64_t flags) {
    if (!name)
        return;

    std::string key(name);
    if (g_RegisteredConCommands.count(key))
        return;

    auto *cmd = new ConCommand(
        strdup(name),
        ConCommandDispatchCallback,
        description ? strdup(description) : "",
        flags);

    g_RegisteredConCommands[key] = cmd;
}

static void __cdecl NativeUnregisterConCommand(const char *name) {
    if (!name)
        return;

    auto it = g_RegisteredConCommands.find(name);
    if (it != g_RegisteredConCommands.end()) {
        delete it->second;
        g_RegisteredConCommands.erase(it);
    }
}

static uint64_t __cdecl NativeCreateConVar(const char *name, const char *defaultValue, const char *description, uint64_t flags) {
    if (!name || !g_pCVar)
        return 0;

    ConVarRef ref = g_pCVar->FindConVar(name);
    if (ref.IsValidRef())
        return static_cast<uint64_t>(ref);

    return 0;
}

// ---------------------------------------------------------------------------
// Index-based ConVar / ConCommand access - C# drives the iteration
// ---------------------------------------------------------------------------

struct ConVarInfoResult {
    const char *name;
    const char *typeName;
    const char *value;
    const char *defaultValue;
    const char *description;
    uint64_t flags;
    const char *minValue;   // nullptr when absent
    const char *maxValue;   // nullptr when absent
};

struct ConCommandInfoResult {
    const char *name;
    const char *description;
    uint64_t flags;
};

static uint8_t __cdecl NativeGetConVarAt(uint16_t index, ConVarInfoResult *result) {
    if (!result || !g_pCVar)
        return 0;

    ConVarRef cvBase(index);
    ConVarRefAbstract cvRef(cvBase);
    if (!cvRef.IsValidRef() || !cvRef.IsConVarDataValid())
        return 0;

    // Stable pointers - live in engine memory
    result->name = cvRef.GetName();
    result->description = cvRef.HasHelpText() ? cvRef.GetHelpText() : "";
    result->flags = cvRef.GetFlags();

    EConVarType type = cvRef.GetType();
    result->typeName = (type >= 0 && type < EConVarType_MAX) ? cvRef.TypeTraits()->m_TypeName : "unknown";

    // Stringified values - use static buffers (game thread only)
    static CBufferStringGrowable<256> s_valueBuf, s_defaultBuf;
    static CBufferStringGrowable<64> s_minBuf, s_maxBuf;

    cvRef.GetValueAsString(s_valueBuf);
    result->value = s_valueBuf.Get();

    if (cvRef.HasDefault()) { cvRef.GetDefaultAsString(s_defaultBuf); result->defaultValue = s_defaultBuf.Get(); }
    else                   { result->defaultValue = ""; }

    if (cvRef.HasMin()) { cvRef.GetMinAsString(s_minBuf); result->minValue = s_minBuf.Get(); }
    else               { result->minValue = nullptr; }

    if (cvRef.HasMax()) { cvRef.GetMaxAsString(s_maxBuf); result->maxValue = s_maxBuf.Get(); }
    else               { result->maxValue = nullptr; }

    return 1;
}

static uint8_t __cdecl NativeGetConCommandAt(uint16_t index, ConCommandInfoResult *result) {
    if (!result || !g_pCVar)
        return 0;

    ConCommandRef cmd(index);
    // Default-constructed ConCommandRef gives the sentinel data
    if (cmd.GetRawData() == ConCommandRef().GetRawData())
        return 0;

    const char *name = cmd.GetName();
    if (!name || !name[0])
        return 0;

    result->name = name;
    result->description = cmd.HasHelpText() ? cmd.GetHelpText() : "";
    result->flags = cmd.GetFlags();
    return 1;
}

// OR-in `flags` on the registered ConCommand named `name`. Returns 1 on success,
// 0 if the command isn't registered. Used to retrofit FCVAR_CHEAT onto commands
// that ship without it.
static uint8_t __cdecl NativeAddConCommandFlags(const char *name, uint64_t flags) {
    if (!name || !g_pCVar)
        return 0;
    ConCommandRef cmd(name);
    if (!cmd.IsValidRef())
        return 0;
    cmd.AddFlags(flags);
    return 1;
}

static void __cdecl NativeChangeGameState(void *gameRules, int32_t newState) {
    if (!gameRules)
        return;
    // Bypasses the veto in Hook_ChangeGameState: a plugin driving the transition itself has
    // already decided. OnGameStateChanged still fires for everyone.
    hooks::ChangeGameState(gameRules, newState);
}

static void __cdecl NativeSetMatchStartOnAnyMap(uint8_t enabled) {
    hooks::g_MatchStartOnAnyMap = enabled != 0;
}

static uint8_t __cdecl NativeGetMatchStartOnAnyMap() {
    return hooks::g_MatchStartOnAnyMap ? 1 : 0;
}

static void __cdecl NativeSetWaitingForPlayersRoster(uint32_t readyCount, uint32_t totalCount) {
    hooks::g_LobbyPlayersConnectedOverride = readyCount;
    hooks::g_LobbyPlayersTotalOverride = totalCount;
}

// ---------------------------------------------------------------------------
// Entity virtual function wrappers
// ---------------------------------------------------------------------------

static int32_t __cdecl NativeGetMaxHealth(void *entity) {
    if (!entity)
        return 0;
    return GetVFunc<int(__thiscall *)(void *)>(entity, MemoryDataLoader::Get().GetVirtual("CBaseEntity::GetMaxHealth").value())(entity);
}

static int32_t __cdecl NativeHeal(void *entity, float amount) {
    if (!entity)
        return 0;
    return GetVFunc<int(__thiscall *)(void *, float)>(entity, MemoryDataLoader::Get().GetVirtual("CBaseEntity::Heal").value())(entity, amount);
}

static void __cdecl NativeSetScale(void *entity, float scale) {
    if (!entity)
        return;
    GetVFunc<void(__thiscall *)(void *, float)>(entity, MemoryDataLoader::Get().GetVirtual("CBaseModelEntity::SetScale").value())(entity, scale);
}

// ---------------------------------------------------------------------------
// Entity movement
// ---------------------------------------------------------------------------

using SetMoveTypeFn = void(__fastcall *)(void *entity, uint8_t moveType, uint8_t moveCollide);
using SetGravityScaleFn = void(__fastcall *)(void *entity, float scale);

static SetMoveTypeFn g_pSetMoveType = nullptr;
static SetGravityScaleFn g_pSetGravityScale = nullptr;

// CBaseEntity::SetMoveType(MoveType_t, MoveCollide_t) stores the requested type in m_MoveType,
// then calls the virtual that recomputes m_nActualMoveType, the copy movement code reads. That
// recompute lets the noclip flag, modifiers and a move parent override the request, and refreshes
// collision rules and the physics simulation mode; a schema write of either field skips all of it.
// m_MoveCollide is passed back unchanged.
static void __cdecl NativeSetMoveType(void *entity, uint8_t moveType) {
    if (!entity || !g_pSetMoveType)
        return;
    const uint8_t moveCollide = static_cast<CBaseEntity *>(entity)->m_MoveCollide.Get();
    g_pSetMoveType(entity, moveType, moveCollide);
}

// CBaseEntity::SetGravityScale stores m_flGravityScale, then recomputes m_flActualGravityScale,
// which is what movement and physics multiply gravity by (the stored scale times any modifier
// multiplier, or 0 while gravity is disabled). Heroes also recompute it every movement tick, but
// other entities only do when one of those inputs changes, so a schema write alone leaves them on
// the old gravity.
static void __cdecl NativeSetGravityScale(void *entity, float scale) {
    if (!entity || !g_pSetGravityScale)
        return;
    g_pSetGravityScale(entity, scale);
}

static void *__cdecl NativeGetGlobalVars() {
    if (!g_pEngineServer)
        return nullptr;
    return g_pEngineServer->GetServerGlobals();
}

static uint8_t __cdecl NativeHasCommandLineParm(const char *parm) {
    return CommandLine()->HasParm(CUtlStringToken(parm, static_cast<int>(strlen(parm)))) ? 1 : 0;
}

// --- Variant accessors (for EntityIOValue) ---

static uint8_t __cdecl NativeVariantGetType(const void *variantPtr) {
    if (!variantPtr) return 0; // FIELD_VOID
    return static_cast<uint8_t>(static_cast<const variant_t *>(variantPtr)->FieldType());
}

static const char *__cdecl NativeVariantToCString(const void *variantPtr) {
    if (!variantPtr) return "";
    return static_cast<const variant_t *>(variantPtr)->ToString();
}

// The text of a string variant, or nullptr for any other type. AcceptInput always sends text, and the
// SDK's 64-bit, double and vector conversions don't parse it.
static const char *VariantText(const variant_t *v) {
    switch (v->FieldType()) {
        case FIELD_CSTRING: return v->m_pszString ? v->m_pszString : "";
        case FIELD_STRING: return v->m_stringt.ToCStr();
        default: return nullptr;
    }
}

static int64_t __cdecl NativeVariantToInt64(const void *variantPtr) {
    if (!variantPtr) return 0;
    if (const char *text = VariantText(static_cast<const variant_t *>(variantPtr)))
        return V_atoi64(text);
    int64_t out = 0;
    static_cast<const variant_t *>(variantPtr)->AssignTo(&out);
    return out;
}

static double __cdecl NativeVariantToFloat64(const void *variantPtr) {
    if (!variantPtr) return 0.0;
    if (const char *text = VariantText(static_cast<const variant_t *>(variantPtr)))
        return V_atof(text);
    double out = 0.0;
    static_cast<const variant_t *>(variantPtr)->AssignTo(&out);
    return out;
}

static uint8_t __cdecl NativeVariantToBool(const void *variantPtr) {
    if (!variantPtr) return 0;
    bool out = false;
    static_cast<const variant_t *>(variantPtr)->AssignTo(&out);
    return out ? 1 : 0;
}

static uint32_t __cdecl NativeVariantToEHandle(const void *variantPtr) {
    if (!variantPtr) return 0xFFFFFFFFu;
    CEntityHandle out;
    if (static_cast<const variant_t *>(variantPtr)->AssignTo(&out))
        return static_cast<uint32_t>(out.ToInt());
    return 0xFFFFFFFFu;
}

static void __cdecl NativeVariantToVector(const void *variantPtr, float *outXYZW) {
    if (!outXYZW) return;
    outXYZW[0] = outXYZW[1] = outXYZW[2] = outXYZW[3] = 0.0f;
    if (!variantPtr) return;

    const variant_t *v = static_cast<const variant_t *>(variantPtr);
    if (const char *text = VariantText(v)) {
        bool parsed = false;
        Vector4D vec4(0, 0, 0, 0);
        V_StringToVector4D(text, vec4, &parsed);
        if (parsed) { outXYZW[0] = vec4.x; outXYZW[1] = vec4.y; outXYZW[2] = vec4.z; outXYZW[3] = vec4.w; return; }
        Vector vec3(0, 0, 0);
        V_StringToVector(text, vec3, &parsed);
        if (parsed) { outXYZW[0] = vec3.x; outXYZW[1] = vec3.y; outXYZW[2] = vec3.z; return; }
        Vector2D vec2(0, 0);
        V_StringToVector2D(text, vec2, &parsed);
        if (parsed) { outXYZW[0] = vec2.x; outXYZW[1] = vec2.y; }
        return;
    }
    switch (v->FieldType()) {
        case FIELD_VECTOR:
        case FIELD_QANGLE: {
            Vector vec(0, 0, 0);
            if (v->AssignTo(&vec)) { outXYZW[0] = vec.x; outXYZW[1] = vec.y; outXYZW[2] = vec.z; }
            break;
        }
        case FIELD_VECTOR2D: {
            Vector2D vec(0, 0);
            if (v->AssignTo(&vec)) { outXYZW[0] = vec.x; outXYZW[1] = vec.y; }
            break;
        }
        case FIELD_VECTOR4D:
        case FIELD_QUATERNION: {
            Vector4D vec(0, 0, 0, 0);
            if (v->AssignTo(&vec)) { outXYZW[0] = vec.x; outXYZW[1] = vec.y; outXYZW[2] = vec.z; outXYZW[3] = vec.w; }
            break;
        }
        default: break;
    }
}

static uint32_t __cdecl NativeVariantToColor(const void *variantPtr) {
    if (!variantPtr) return 0;
    Color out(0, 0, 0, 0);
    if (static_cast<const variant_t *>(variantPtr)->AssignTo(&out)) {
        return static_cast<uint32_t>(out.r()) |
               (static_cast<uint32_t>(out.g()) << 8) |
               (static_cast<uint32_t>(out.b()) << 16) |
               (static_cast<uint32_t>(out.a()) << 24);
    }
    return 0;
}

static uint32_t __cdecl NativeTakeSoundEventGuid() {
    if (!g_pSoundSystem)
        return 0;

    auto idx = MemoryDataLoader::Get().GetVirtual("CSoundSystem::TakeGuid").value();
    uint32_t guid = 0;
    CallVirtual<void>(g_pSoundSystem, static_cast<uint32_t>(idx), &guid);
    return guid;
}

// ---------------------------------------------------------------------------
// Resolve statics that PostInit needs
// ---------------------------------------------------------------------------

void deadworks::ResolveNativeStatics() {
    ResolveCollisionStatics();
    ResolveDamageStatics();
    ResolveHeroStatics();
    ResolveSubclassStatics();
    ResolveNpcStatics();
    ResolveNavStatics();
    ResolveBotStatics();
    ResolveAnimGraphStatics();

    g_pSetMoveType = reinterpret_cast<SetMoveTypeFn>(
        MemoryDataLoader::Get().GetOffset("CBaseEntity::SetMoveType").value());
    g_Log->Info("Resolved CBaseEntity::SetMoveType: {:p}", reinterpret_cast<void *>(g_pSetMoveType));

    g_pSetGravityScale = reinterpret_cast<SetGravityScaleFn>(
        MemoryDataLoader::Get().GetOffset("CBaseEntity::SetGravityScale").value());
    g_Log->Info("Resolved CBaseEntity::SetGravityScale: {:p}", reinterpret_cast<void *>(g_pSetGravityScale));
}

// ---------------------------------------------------------------------------
// PopulateNativeCallbacks
// ---------------------------------------------------------------------------

void deadworks::PopulateNativeCallbacks(NativeCallbacks &callbacks) {
    // Core
    callbacks.Log = &ManagedLogCallback;
    callbacks.GetPlayerController = &NativeGetPlayerController;
    callbacks.GetHeroPawn = &NativeGetHeroPawn;
    callbacks.ModifyCurrency = &NativeModifyCurrency;

    // Schema
    callbacks.GetSchemaField = &NativeGetSchemaField;
    callbacks.NotifyStateChanged = &NativeNotifyStateChanged;
    callbacks.SetSchemaString = &NativeSetSchemaString;
    callbacks.GetSchemaClassSize = &NativeGetSchemaClassSize;
    callbacks.GetSchemaClassAlignment = &NativeGetSchemaClassAlignment;
    callbacks.GrowUtlVector = &NativeGrowUtlVector;

    // ConVar
    callbacks.FindConVar = &NativeFindConVar;
    callbacks.SetConVarInt = &NativeSetConVarInt;
    callbacks.SetConVarFloat = &NativeSetConVarFloat;
    callbacks.GetConVarInt = &NativeGetConVarInt;
    callbacks.GetConVarFloat = &NativeGetConVarFloat;
    callbacks.GetConVarString = &NativeGetConVarString;
    callbacks.SetConVarString = &NativeSetConVarString;
    callbacks.GetConVarBool = &NativeGetConVarBool;

    // Entity
    callbacks.GetEntityDesignerName = &NativeGetEntityDesignerName;
    callbacks.GetEntityClassname = &NativeGetEntityClassname;
    callbacks.GetEntityFromHandle = &NativeGetEntityFromHandle;
    callbacks.GetEntityByIndex = &NativeGetEntityByIndex;
    callbacks.FindEntityByName = &NativeFindEntityByName;
    callbacks.GetEntityHandle = &NativeGetEntityHandle;
    callbacks.CreateEntityByName = &NativeCreateEntityByName;
    callbacks.QueueSpawnEntity = &NativeQueueSpawnEntity;
    callbacks.ExecuteQueuedCreation = &NativeExecuteQueuedCreation;
    callbacks.AcceptInput = &NativeAcceptInput;
    callbacks.RemoveEntity = &NativeRemoveEntity;
    callbacks.SetPawn = &NativeSetPawn;
    callbacks.ClientCommand = &NativeClientCommand;
    callbacks.GetUtlVectorSize = &NativeGetUtlVectorSize;
    callbacks.GetUtlVectorData = &NativeGetUtlVectorData;

    // Game events
    callbacks.RegisterGameEvent = &NativeRegisterGameEvent;
    callbacks.GameEventGetBool = &NativeGameEventGetBool;
    callbacks.GameEventGetInt = &NativeGameEventGetInt;
    callbacks.GameEventGetFloat = &NativeGameEventGetFloat;
    callbacks.GameEventGetString = &NativeGameEventGetString;
    callbacks.GameEventSetBool = &NativeGameEventSetBool;
    callbacks.GameEventSetInt = &NativeGameEventSetInt;
    callbacks.GameEventSetFloat = &NativeGameEventSetFloat;
    callbacks.GameEventSetString = &NativeGameEventSetString;
    callbacks.GameEventGetUint64 = &NativeGameEventGetUint64;
    callbacks.GameEventGetPlayerController = &NativeGameEventGetPlayerController;
    callbacks.GameEventGetPlayerPawn = &NativeGameEventGetPlayerPawn;
    callbacks.GameEventGetEHandle = &NativeGameEventGetEHandle;
    callbacks.CreateGameEvent = &NativeCreateGameEvent;
    callbacks.FireGameEvent = &NativeFireGameEvent;
    callbacks.FreeGameEvent = &NativeFreeGameEvent;

    // Networking
    callbacks.SendNetMessage = &NativeSendNetMessage;
    callbacks.GetNetMessageName = &NativeGetNetMessageName;

    // KV3
    callbacks.KV3Create = &NativeKV3Create;
    callbacks.KV3Destroy = &NativeKV3Destroy;
    callbacks.KV3SetString = &NativeKV3SetString;
    callbacks.KV3SetBool = &NativeKV3SetBool;
    callbacks.KV3SetInt = &NativeKV3SetInt;
    callbacks.KV3SetUInt = &NativeKV3SetUInt;
    callbacks.KV3SetInt64 = &NativeKV3SetInt64;
    callbacks.KV3SetUInt64 = &NativeKV3SetUInt64;
    callbacks.KV3SetFloat = &NativeKV3SetFloat;
    callbacks.KV3SetDouble = &NativeKV3SetDouble;
    callbacks.KV3SetVector = &NativeKV3SetVector;

    // Entity KeyValues
    callbacks.CreateEntityKeyValues = &NativeCreateEntityKeyValues;
    callbacks.EKVSetString = &NativeEKVSetString;
    callbacks.EKVSetBool = &NativeEKVSetBool;
    callbacks.EKVSetVector = &NativeEKVSetVector;
    callbacks.EKVSetFloat = &NativeEKVSetFloat;
    callbacks.EKVSetInt = &NativeEKVSetInt;
    callbacks.EKVSetColor = &NativeEKVSetColor;

    // ConCommands
    callbacks.RegisterConCommand = &NativeRegisterConCommand;
    callbacks.UnregisterConCommand = &NativeUnregisterConCommand;
    callbacks.CreateConVar = &NativeCreateConVar;

    // Subsystems
    PopulateAbilityNatives(callbacks);
    PopulateCollisionNatives(callbacks);
    PopulateDamageNatives(callbacks);
    PopulateHeroNatives(callbacks);
    PopulateNpcNatives(callbacks);
    PopulateNavNatives(callbacks);
    PopulateBotNatives(callbacks);
    PopulateAnimGraphNatives(callbacks);

    // Server command execution
    callbacks.ExecuteServerCommand = &NativeExecuteServerCommand;
    callbacks.ExecuteCommandAsPlayer = &NativeExecuteCommandAsPlayer;

    // SetModel
    callbacks.SetModel = &NativeSetModel;
    callbacks.GetModelName = &NativeGetModelName;

    callbacks.TraceShapeFn = reinterpret_cast<void *>(
        MemoryDataLoader::Get().GetOffset("TraceShape").value());
    callbacks.PhysicsQueryPtr = &g_pPhysicsQuery;

    // CVar / ConCommand index-based access
    callbacks.GetConVarAt = reinterpret_cast<decltype(callbacks.GetConVarAt)>(&NativeGetConVarAt);
    callbacks.GetConCommandAt = reinterpret_cast<decltype(callbacks.GetConCommandAt)>(&NativeGetConCommandAt);

    // Entity virtual function wrappers
    callbacks.GetMaxHealth = &NativeGetMaxHealth;
    callbacks.Heal = &NativeHeal;
    callbacks.SetScale = &NativeSetScale;

    // Global vars
    callbacks.GetGlobalVars = &NativeGetGlobalVars;

    // Engine log forwarding
    callbacks.SetEngineLogCallback = &NativeSetEngineLogCallback;

    // Server addons
    callbacks.SetServerAddons = &NativeSetServerAddons;
    callbacks.ClearServerKeyValues = &NativeClearServerKeyValues;
    callbacks.SetServerKeyValue = &NativeSetServerKeyValue;
    callbacks.AddFileSystemSearchPath = &NativeAddFileSystemSearchPath;

    // Fake clients
    callbacks.CreateFakeClient = &NativeCreateFakeClient;
    callbacks.DisconnectClient = &NativeDisconnectClient;
    callbacks.SetMatchStartOnAnyMap = &NativeSetMatchStartOnAnyMap;
    callbacks.GetMatchStartOnAnyMap = &NativeGetMatchStartOnAnyMap;
    callbacks.IsClientAuthenticated = &NativeIsClientAuthenticated;
    callbacks.KickClient = &NativeKickClient;
    callbacks.IsMapValid = &NativeIsMapValid;
    callbacks.SetConnectRejectReason = &NativeSetConnectRejectReason;

    // Command line
    callbacks.HasCommandLineParm = &NativeHasCommandLineParm;

    // EKV extended
    callbacks.EKVSetStringToken = &NativeEKVSetStringToken;

    // Subclass resolution
    callbacks.ResolveDesignerName = &NativeResolveDesignerName;
    callbacks.LookupVDataByHash = &NativeLookupVDataByHash;

    // Observer/spectate
    callbacks.SpawnObserverPawn = &NativeSpawnObserverPawn;
    callbacks.ObserverServicesSetTarget = &NativeObserverServicesSetTarget;
    callbacks.ObserverServicesSetMode = &NativeObserverServicesSetMode;

    // Sound events
    callbacks.TakeSoundEventGuid = &NativeTakeSoundEventGuid;

    // Variant accessors (for entity I/O hooks)
    callbacks.VariantGetType = &NativeVariantGetType;
    callbacks.VariantToCString = &NativeVariantToCString;
    callbacks.VariantToInt64 = &NativeVariantToInt64;
    callbacks.VariantToFloat64 = &NativeVariantToFloat64;
    callbacks.VariantToBool = &NativeVariantToBool;
    callbacks.VariantToEHandle = &NativeVariantToEHandle;
    callbacks.VariantToVector = &NativeVariantToVector;
    callbacks.VariantToColor = &NativeVariantToColor;

    // ConCommand flag mutation
    callbacks.AddConCommandFlags = &NativeAddConCommandFlags;

    // Game state
    callbacks.ChangeGameState = &NativeChangeGameState;
    callbacks.SetWaitingForPlayersRoster = &NativeSetWaitingForPlayersRoster;

    // Entity movement and class checks
    callbacks.SetMoveType = &NativeSetMoveType;
    callbacks.SetGravityScale = &NativeSetGravityScale;
    callbacks.EntityDerivesFrom = &NativeEntityDerivesFrom;
}
