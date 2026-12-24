#pragma once

#include <cstdint>
#include <string>

namespace deadworks {

struct SchemaFieldResult {
    int32_t offset;      // byte offset of the field
    int16_t chainOffset; // __m_pChainEntity offset (0 if none)
    uint8_t networked;   // 1 if MNetworkEnable, else 0
    uint8_t found;       // 1 if the class declares the field, 2 if it does not
};

struct NativeCallbacks {
    void(__cdecl *Log)(const char16_t *);
    void *(__cdecl *GetPlayerController)(int slot);
    void *(__cdecl *GetHeroPawn)(void *controller);
    void(__cdecl *ModifyCurrency)(void *pPawnThis, uint32_t nCurrencyType, int32_t nAmount,
                                  uint32_t nSource, uint8_t bSilent, uint8_t bForceGain,
                                  uint8_t bSpendOnly, void *pSourceAbility, void *pSourceEntity);
    void(__cdecl *GetSchemaField)(const char *className, const char *fieldName, SchemaFieldResult *result);
    void(__cdecl *NotifyStateChanged)(void *entity, int32_t fieldOffset, int16_t chainOffset, int32_t networkStateChangedOffset);
    uint64_t(__cdecl *FindConVar)(const char *name);
    void(__cdecl *SetConVarInt)(uint64_t handle, int32_t value);
    void(__cdecl *SetConVarFloat)(uint64_t handle, float value);
    const char *(__cdecl *GetEntityDesignerName)(void *entity);
    const char *(__cdecl *GetEntityClassname)(void *entity);
    void *(__cdecl *GetEntityFromHandle)(uint32_t handle);
    void(__cdecl *RegisterGameEvent)(const char *name);
    uint8_t(__cdecl *GameEventGetBool)(void *event, const char *key, uint8_t def);
    int32_t(__cdecl *GameEventGetInt)(void *event, const char *key, int32_t def);
    float(__cdecl *GameEventGetFloat)(void *event, const char *key, float def);
    const char *(__cdecl *GameEventGetString)(void *event, const char *key, const char *def);
    void(__cdecl *GameEventSetBool)(void *event, const char *key, uint8_t val);
    void(__cdecl *GameEventSetInt)(void *event, const char *key, int32_t val);
    void(__cdecl *GameEventSetFloat)(void *event, const char *key, float val);
    void(__cdecl *GameEventSetString)(void *event, const char *key, const char *val);
    uint64_t(__cdecl *GameEventGetUint64)(void *event, const char *key, uint64_t def);
    void *(__cdecl *GameEventGetPlayerController)(void *event, const char *key);
    void *(__cdecl *GameEventGetPlayerPawn)(void *event, const char *key);
    uint32_t(__cdecl *GameEventGetEHandle)(void *event, const char *key);
    // bufType is NetChannelBufType_t: BUF_UNRELIABLE = 0, BUF_RELIABLE = 1.
    // Unreliable costs nothing on overflow (the packet is simply dropped),
    // whereas overflowing the reliable stream disconnects the client with
    // NETWORK_DISCONNECT_RELIABLEOVERFLOW — so best-effort traffic should not
    // be sent reliably just because it is convenient.
    void(__cdecl *SendNetMessage)(int msgId, const uint8_t *protoBytes, int protoLen, uint64_t recipientMask, int bufType);
    void(__cdecl *ClientCommand)(int slot, const char *command);
    void(__cdecl *RemoveEntity)(void *entity);
    void(__cdecl *SetPawn)(void *controller, void *pawn, uint8_t bRetainOldPawnTeam, uint8_t bCopyMovementState, uint8_t bAllowTeamMismatch, uint8_t bPreserveMovementState);
    void *(__cdecl *AddModifier)(void *entity, const char *modifierName, void *kv3, void *caster, void *ability, int32_t team,
                                 const char *const *overrideNames, const float *overrideValues, int32_t overrideCount);
    uint8_t(__cdecl *RemoveModifier)(void *entity, void *modifier);
    void *(__cdecl *KV3Create)();
    void(__cdecl *KV3Destroy)(void *kv3);
    void(__cdecl *KV3SetString)(void *kv3, const char *key, const char *value);
    void(__cdecl *KV3SetBool)(void *kv3, const char *key, uint8_t value);
    void(__cdecl *KV3SetInt)(void *kv3, const char *key, int32_t value);
    void(__cdecl *KV3SetUInt)(void *kv3, const char *key, uint32_t value);
    void(__cdecl *KV3SetInt64)(void *kv3, const char *key, int64_t value);
    void(__cdecl *KV3SetUInt64)(void *kv3, const char *key, uint64_t value);
    void(__cdecl *KV3SetFloat)(void *kv3, const char *key, float value);
    void(__cdecl *KV3SetDouble)(void *kv3, const char *key, double value);
    void(__cdecl *KV3SetVector)(void *kv3, const char *key, float x, float y, float z);
    void *(__cdecl *GetEntityByIndex)(int32_t index);
    void *(__cdecl *FindEntityByName)(void *pStart, const char *name);
    uint32_t(__cdecl *GetEntityHandle)(void *entity);
    void *(__cdecl *CreateEntityByName)(const char *className);
    void(__cdecl *QueueSpawnEntity)(void *entity, void *ekv);
    void(__cdecl *ExecuteQueuedCreation)();
    void(__cdecl *Teleport)(void *entity, const float *position, const float *angles, const float *velocity);
    void(__cdecl *AcceptInput)(void *entity, const char *inputName, void *activator, void *caller, const char *value);
    void(__cdecl *SetSchemaString)(void *entity, const char *className, const char *fieldName, const char *value);
    void *(__cdecl *CreateEntityKeyValues)();
    void(__cdecl *EKVSetString)(void *ekv, const char *key, const char *value);
    void(__cdecl *EKVSetBool)(void *ekv, const char *key, uint8_t value);
    void(__cdecl *EKVSetVector)(void *ekv, const char *key, float x, float y, float z);
    void(__cdecl *EKVSetFloat)(void *ekv, const char *key, float value);
    void(__cdecl *EKVSetInt)(void *ekv, const char *key, int32_t value);
    void(__cdecl *EKVSetColor)(void *ekv, const char *key, uint8_t r, uint8_t g, uint8_t b, uint8_t a);
    void(__cdecl *PrecacheResource)(const char *path);
    void(__cdecl *EmitSound)(void *entity, const char *soundName, int32_t pitch, float volume, float delay);
    void *(__cdecl *CreateGameEvent)(const char *name, uint8_t bForce);
    uint8_t(__cdecl *FireGameEvent)(void *event, uint8_t bDontBroadcast);
    void(__cdecl *FreeGameEvent)(void *event);
    void(__cdecl *ResetHero)(void *pawn, uint8_t bReset);
    void *(__cdecl *GetHeroData)(const char *heroName);
    void(__cdecl *ChangeTeam)(void *controller, int32_t teamNum, uint8_t bKeepHero);
    void(__cdecl *SelectHero)(void *controller, const char *heroName);
    int32_t(__cdecl *GetUtlVectorSize)(void *vec);
    void *(__cdecl *GetUtlVectorData)(void *vec);
    uint8_t(__cdecl *RemoveAbility)(void *pawn, const char *abilityName);
    uint8_t(__cdecl *RemoveAbilityByEntity)(void *pawn, void *ability);
    void *(__cdecl *FindAbilityByName)(void *abilityComponent, const char *abilityName);
    void *(__cdecl *AddAbility)(void *pawn, const char *abilityName, uint16_t slot);
    void *(__cdecl *AddItem)(void *pawn, const char *itemName, int32_t upgradeTier);
    uint8_t(__cdecl *SellItem)(void *pawn, const char *itemName, uint8_t bFullRefund, uint8_t bForceSellPrice);
    void *(__cdecl *CreateDamageInfo)(void *inflictor, void *attacker, void *ability, float damage, int32_t damageType);
    void(__cdecl *DestroyDamageInfo)(void *info);
    void(__cdecl *TakeDamage)(void *victim, void *info);
    void(__cdecl *ApplyDamage)(void *victim, void *info);
    void(__cdecl *PrecacheHero)(const char *heroName);
    void(__cdecl *RegisterConCommand)(const char *name, const char *description, uint64_t flags);
    void(__cdecl *UnregisterConCommand)(const char *name);
    uint64_t(__cdecl *CreateConVar)(const char *name, const char *defaultValue, const char *description, uint64_t flags);
    void(__cdecl *ExecuteServerCommand)(const char *command);
    void(__cdecl *SetModel)(void *entity, const char *modelName);
    const char *(__cdecl *GetModelName)(void *entity);
    void *TraceShapeFn;   // Raw function pointer to TraceShape (called directly from C#)
    void **PhysicsQueryPtr; // Pointer to g_pPhysicsQuery (C# dereferences to get current value)
    uint8_t(__cdecl *GetConVarAt)(uint16_t index, void *result);      // ConVarInfoResult*
    uint8_t(__cdecl *GetConCommandAt)(uint16_t index, void *result);  // ConCommandInfoResult*
    int32_t(__cdecl *ExecuteAbilityBySlot)(void *abilityComponent, int16_t slot, uint8_t altCast, uint8_t flags);
    int32_t(__cdecl *ExecuteAbilityByID)(void *abilityComponent, int32_t abilityID, uint8_t altCast, uint8_t flags);
    int32_t(__cdecl *ExecuteAbility)(void *abilityComponent, void *ability, uint8_t altCast, uint8_t flags);
    void *(__cdecl *GetAbilityBySlot)(void *abilityComponent, int16_t slot);
    void(__cdecl *ToggleActivate)(void *ability, uint8_t activate);
    int32_t(__cdecl *GetMaxHealth)(void *entity);
    int32_t(__cdecl *Heal)(void *entity, float amount);
    void(__cdecl *SetScale)(void *entity, float scale);
    void *(__cdecl *GetGlobalVars)();
    void(__cdecl *SetEngineLogCallback)(void(__cdecl *callback)(const char *message));
    void(__cdecl *SetUpgradeBits)(void *ability, int32_t newBits);
    void(__cdecl *SetServerAddons)(const char *addons);
    uint8_t(__cdecl *AddFileSystemSearchPath)(const char *path, const char *pathID, int addType);
    int32_t(__cdecl *GetConVarInt)(uint64_t handle);
    float(__cdecl *GetConVarFloat)(uint64_t handle);
    const char *(__cdecl *GetConVarString)(uint64_t handle);
    uint8_t(__cdecl *HasCommandLineParm)(const char *parm);
    void(__cdecl *EKVSetStringToken)(void *ekv, const char *key, const char *tokenString);
    const char *(__cdecl *ResolveDesignerName)(const char *designerName, uint32_t *outSubclassId);
    void *(__cdecl *LookupVDataByHash)(int32_t typeFilter, uint32_t hash);
    void(__cdecl *SpawnObserverPawn)(void *controller);
    uint8_t(__cdecl *ObserverServicesSetTarget)(void *observerServices, void *target);
    void(__cdecl *ObserverServicesSetMode)(void *observerServices, int32_t mode);
    uint32_t(__cdecl *TakeSoundEventGuid)();
    // Variant accessors — used by EntityIOValue for entity I/O hooks.
    uint8_t(__cdecl *VariantGetType)(const void *variantPtr);
    const char *(__cdecl *VariantToCString)(const void *variantPtr);
    int64_t(__cdecl *VariantToInt64)(const void *variantPtr);
    double(__cdecl *VariantToFloat64)(const void *variantPtr);
    uint8_t(__cdecl *VariantToBool)(const void *variantPtr);
    uint32_t(__cdecl *VariantToEHandle)(const void *variantPtr);
    void(__cdecl *VariantToVector)(const void *variantPtr, float *outXYZW);  // populates 4 floats; zero-pads unused components
    uint32_t(__cdecl *VariantToColor)(const void *variantPtr);  // packed RGBA (R in low byte)
    uint8_t(__cdecl *AddConCommandFlags)(const char *name, uint64_t flags);
    // Item imbuement — see the "Item imbuement" block in NativeAbility.cpp.
    int32_t(__cdecl *GetItemImbueEffects)(const char *itemName);
    uint8_t(__cdecl *CanImbueAbility)(void *targetAbility, const char *itemName);
    uint8_t(__cdecl *ImbueAbility)(void *item, void *targetAbility);
    // Game state — see Hooks/ChangeGameState.hpp and Hooks/AreAllLobbyPlayersConnected.hpp.
    void(__cdecl *ChangeGameState)(void *gameRules, int32_t newState);
    void(__cdecl *SetWaitingForPlayersRoster)(uint32_t readyCount, uint32_t totalCount);
    // Pawn force-respawn — see NativeForceRespawn in NativeHero.cpp.
    void(__cdecl *ForceRespawn)(void *pawn, uint8_t bReleaseButtons);
    // Fake clients — see NativeCreateFakeClient. Returns the player slot, or -1.
    int32_t(__cdecl *CreateFakeClient)(const char *name);
    // Entity movement — see the "Entity movement" block in NativeCallbacks.cpp.
    void(__cdecl *SetMoveType)(void *entity, uint8_t moveType);
    void(__cdecl *SetGravityScale)(void *entity, float scale);
    // 1 when the entity's class is baseClassName or derives from it.
    uint8_t(__cdecl *EntityDerivesFrom)(void *entity, const char *baseClassName);
    // ConVar string set. Returns 1 if the engine accepted (parsed) the value.
    uint8_t(__cdecl *SetConVarString)(uint64_t handle, const char *value);
    // ConVar bool get, converted from the cvar's own type — see NativeGetConVarBool.
    uint8_t(__cdecl *GetConVarBool)(uint64_t handle);
    // Ends an ability's cooldown and refills its charges, like the Refresher item.
    void(__cdecl *ResetAbilityCooldown)(void *ability);
    // Most charges an ability can hold, 0 if it doesn't use charges.
    int32_t(__cdecl *GetAbilityMaxCharges)(void *ability);
    // Engine's name for the net message registered under msgId ("CCitadelUserMsg_ChatMsg [314]"), or nullptr.
    const char *(__cdecl *GetNetMessageName)(int msgId);
    // Drops a client. The ENetworkDisconnectionReason reaches the disconnect hooks, not the player.
    void(__cdecl *DisconnectClient)(int32_t slot, int32_t reason);
    // Run the matchmade start (pre-game countdown, zipline launch) on any map. See Hooks/MatchMapOverride.hpp.
    void(__cdecl *SetMatchStartOnAnyMap)(uint8_t enabled);
    uint8_t(__cdecl *GetMatchStartOnAnyMap)();
    // Collision — see NativeCollision.cpp. mask: 0 = InteractsAs, 1 = InteractsWith, 2 = InteractsExclude.
    void(__cdecl *AddCollisionLayers)(void *collision, uint8_t mask, uint64_t layers);
    void(__cdecl *RemoveCollisionLayers)(void *collision, uint8_t mask, uint64_t layers);
    void(__cdecl *SetCollisionGroup)(void *collision, uint8_t group);
    void(__cdecl *SetSolid)(void *collision, uint8_t solidType);
    void(__cdecl *SetSolidFlags)(void *collision, uint8_t flags);
    void(__cdecl *SetCollisionEnabled)(void *collision, uint8_t enabled);
    void(__cdecl *SetEntityCollisionsWith)(void *entity, void *other, uint8_t enabled);
    // 1 once Steam has validated the client in this slot's ticket, so its SteamID can be trusted.
    uint8_t(__cdecl *IsClientAuthenticated)(int32_t slot);
    // Disconnects a client with a reason string, which the engine can pass on to the client.
    void(__cdecl *KickClient)(int32_t slot, const char *reason, int32_t code);
    // 1 if the engine can load the named map.
    uint8_t(__cdecl *IsMapValid)(const char *map);
    // Called by managed code while it rejects a ClientConnect; the text becomes the engine's reject reason.
    void(__cdecl *SetConnectRejectReason)(const char *reason);
    // Steam gameserver rules store, surfaced by A2S_RULES. Both return 0 if the Steam
    // gameserver interface could not be resolved.
    uint8_t(__cdecl *ClearServerKeyValues)();
    uint8_t(__cdecl *SetServerKeyValue)(const char *key, const char *value);
    // sizeof a schema class in the server module, or 0 if the schema has no such class.
    int32_t(__cdecl *GetSchemaClassSize)(const char *className);
    // alignof a schema class in the server module, or 0 if the schema has no such class.
    int32_t(__cdecl *GetSchemaClassAlignment)(const char *className);
    // Makes room for count elements of elementSize bytes in a CUtlVector, keeping what it holds. Returns 0 if
    // the vector does not own its memory.
    uint8_t(__cdecl *GrowUtlVector)(void *vec, int32_t elementSize, int32_t count);
    // Runs a ConCommand on the server with the player in slot as the caller. Returns 0 if there is no such command.
    uint8_t(__cdecl *ExecuteCommandAsPlayer)(int32_t slot, const char *command);
    // NPC orders and state — see NativeNpc.cpp. npc is always a CAI_BaseNPC.
    void(__cdecl *NpcMoveTo)(void *npc, const float *goal, uint8_t run, float tolerance);
    void(__cdecl *NpcStopMoving)(void *npc, uint8_t instant);
    void(__cdecl *NpcSetEnemy)(void *npc, void *enemy);
    void(__cdecl *NpcSetState)(void *npc, int32_t state);
    uint8_t(__cdecl *NpcSetSchedule)(void *npc, const char *name);
    void(__cdecl *NpcSetMinion)(void *npc, uint8_t minion);
    void *(__cdecl *NpcGetSummoner)(void *npc);
    void(__cdecl *NpcSetSummoner)(void *npc, uint32_t handle);
    // Navmesh queries — see NativeNav.cpp.
    uint8_t(__cdecl *NavGetNearestPoint)(const float *pos, float maxDistance, int32_t hull, float *out);
    // flags: 1 = allow a partial path, 2 = optimize. outTypes gets each waypoint's segment type.
    int32_t(__cdecl *NavFindPath)(const float *start, const float *goal, int32_t hull, uint32_t flags,
                                  float *outPoints, int32_t *outTypes, int32_t maxPoints);
    uint8_t(__cdecl *NavGetArea)(const float *pos, float maxDistance, int32_t hull, void *outInfo);
    uint8_t(__cdecl *NavGetGroundHeight)(const float *pos, float maxDistance, int32_t hull, float *outZ);
    uint8_t(__cdecl *NavRaycast)(const float *start, const float *end, int32_t hull, float *outEnd, float *outNormal);
    uint8_t(__cdecl *NavGetRandomPoint)(const float *origin, float minDistance, float maxDistance, int32_t hull, float *out);
    // Bot heroes — see NativeBot.cpp.
    void *(__cdecl *BotGetBrain)(void *pawn);
    void *(__cdecl *BotGetPawn)(void *brain);
    uint8_t(__cdecl *BotGetMoveInput)(void *brain, const float *viewAngles, void *outInput);
    int32_t(__cdecl *BotGetMatchFlagOffset)();
    void *(__cdecl *BotCreate)(void *gameRules, const char *heroName, int32_t team, const float *position, uint8_t assignLane);
    uint8_t(__cdecl *BotSetLane)(void *pawn, int32_t lane);
    int32_t(__cdecl *BotGetLane)(void *pawn);
    void *(__cdecl *BotGetDifficulty)(void *pawn);
    void *(__cdecl *NpcCreateTrooper)(const float *origin, const float *angles, int32_t team, int32_t type, int32_t variant, uint8_t snapToGround);
    // AnimGraph2 — see NativeAnimGraph.cpp. Everything but GetInstance takes the instance it returns.
    void *(__cdecl *AnimGraphGetInstance)(void *entity);
    void *(__cdecl *AnimGraphGetDefinition)(void *instance);
    const char *(__cdecl *AnimGraphGetVariation)(void *instance);
    int32_t(__cdecl *AnimGraphGetParameters)(void *instance, const char **names, uint8_t *types, int32_t max);
    uint8_t(__cdecl *AnimGraphGetValue)(void *instance, int32_t index, void *out);
    uint8_t(__cdecl *AnimGraphSetOverride)(void *instance, int32_t index, const void *value);
    uint8_t(__cdecl *AnimGraphClearOverride)(void *instance, int32_t index);
    void(__cdecl *AnimGraphForget)(void *instance);
    int32_t(__cdecl *AnimGraphGetKnownValues)(void *instance, int32_t index, const char **out, int32_t max);
    // On the pawn's modifier_christmas_broker. Both return 0 if the game has no Broker.
    uint8_t(__cdecl *BrokerOffer)(void *modifier, uint8_t tier);
    uint8_t(__cdecl *BrokerSkip)(void *modifier);
};

void PopulateNativeCallbacks(NativeCallbacks &callbacks);

// Resolve function pointers needed by Native* callbacks (called from PostInit)
void ResolveNativeStatics();

// Returns and clears the reason managed code set with SetConnectRejectReason.
std::string TakeConnectRejectReason();

} // namespace deadworks
