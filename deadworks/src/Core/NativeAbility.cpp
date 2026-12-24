#include "NativeAbility.hpp"
#include "NativeOffsets.hpp"
#include "Deadworks.hpp"

#include "../Memory/MemoryDataLoader.hpp"
#include "../SDK/CBaseEntity.hpp"
#include "../SDK/CBaseModifier.hpp"
#include "../SDK/CCitadelBaseAbility.hpp"
#include "../SDK/CCitadelModifierVData.hpp"
#include "../SDK/CitadelAbilityProperty.hpp"
#include "../SDK/CitadelAbilityVData.hpp"
#include "../SDK/CCitadelPlayerPawn.hpp"
#include "../SDK/CEntitySystem.hpp"
#include "../SDK/CModifierProperty.hpp"
#include "../SDK/Core.hpp"
#include "../SDK/Enums.hpp"
#include "../SDK/Util.hpp"

#include <entity2/entitynetwork.h>
#include <tier0/utlstring.h>
#include <tier0/utlstringtoken.h>
#include <tier1/keyvalues3.h>
#include <tier1/utlvector.h>
#include <safetyhook.hpp>
#include <cstring>

#include <tier0/memdbgon.h>

using namespace deadworks;
using namespace deadworks::offsets;

// --- Ability system types ---

using FindSlotEntryFn = int(__fastcall *)(void *slotTable, uint16_t *slot);
using RemoveSlotEntryFn = void(__fastcall *)(void *slotTable, int entryIndex);
using LookupSubclassDefFn = void *(__fastcall *)(int typeIndex, const char *name);

// --- Modifier system types ---

// CModifierVData is forward-declared in CModifierProperty.hpp

// --- Modifier ability value override system ---
//
// Modifiers read ability property values LAZILY every tick via m_nAbilitySubclassID
// → ability VData lookup → m_mapAbilityProperties[propertyName].
//
// For per-instance overrides, we clone the ability VData, modify the property
// values in the clone, register it under a unique hash, and set the modifier's
// m_nAbilitySubclassID to that hash. Each modifier reads from its own VData clone.
//
// The modifier VData's auto-register list (m_vecAutoRegisterModifierValueFromAbilityPropertyName)
// is temporarily expanded to include any override properties not already in the list.

namespace {

struct ModifierOverrideState {
    const char *const *names = nullptr;
    const float *values = nullptr;
    int32_t count = 0;
    uint32_t abilityHash = 0;
    uint32_t clonedVDataHash = 0;
};
thread_local ModifierOverrideState g_modOverride;

safetyhook::InlineHook g_Hook_AutoRegisterValues;
safetyhook::InlineHook g_Hook_LookupVDataByHash;

// Cloned VData storage. Each per-instance modifier gets its own VData clone.
std::unordered_map<uint32_t, void *> g_clonedVDataMap;
std::atomic<uint32_t> g_nextCloneHash{0xDE000001};

static std::string ExtractParentAbilityName(const char *scopedName) {
    const char *slash = strchr(scopedName, '/');
    if (!slash) return {};
    return std::string(scopedName, slash - scopedName);
}

// Hook for VData lookup - intercepts lookups for our cloned VData entries.
static __int64 __fastcall Hook_LookupVDataByHash(int typeIndex, int hash) {
    if (hash != 0) {
        auto it = g_clonedVDataMap.find(static_cast<uint32_t>(hash));
        if (it != g_clonedVDataMap.end())
            return reinterpret_cast<__int64>(it->second);
    }
    return g_Hook_LookupVDataByHash.call<__int64>(typeIndex, hash);
}

// Clone ability VData and modify property values for per-instance overrides.
// Accesses CitadelAbilityVData::m_mapAbilityProperties (CUtlOrderedMap) via schema,
// then iterates AbilityPropertyMapEntry/CitadelAbilityProperty_t to find and override values.
static uint32_t CloneAbilityVDataWithOverrides(
    uint32_t abilityHash,
    const char *const *overrideNames, const float *overrideValues, int32_t overrideCount)
{
    auto originalVData = g_Hook_LookupVDataByHash.call<__int64>(
        static_cast<int>(EntitySubclassScope_t::SUBCLASS_SCOPE_ABILITIES), static_cast<int>(abilityHash));
    if (!originalVData) {
        g_Log->Warning("CloneVData: ability VData not found for hash 0x{:X}", abilityHash);
        return 0;
    }

    // We don't know the exact VData subclass size at runtime without RTTI.
    // Use a generous fixed buffer that covers all known ability VData subclasses.
    constexpr int kVDataCloneSize = 16384;

    auto *clone = reinterpret_cast<uint8_t *>(malloc(kVDataCloneSize));
    if (!clone) return 0;
    memcpy(clone, reinterpret_cast<void *>(originalVData), kVDataCloneSize);

    // Deep-copy the tree's node array so modifications don't affect the original.
    // We use the original map's SDK API for iteration (safe tree state), and manually
    // deep-copy the node array for the clone. CopyFrom doesn't work because the
    // engine's CUtlString keys use interned storage that doesn't survive re-copy.
    auto *originalVDataTyped = reinterpret_cast<CitadelAbilityVData *>(originalVData);
    auto *origMap = originalVDataTyped->m_mapAbilityProperties.Get();
    if (!origMap || origMap->Count() <= 0) {
        free(clone);
        return 0;
    }

    // The ability property map is a CUtlOrderedMap<CUtlString, CitadelAbilityProperty_t> whose
    // elements live in a flat CUtlRBTree node array: element count at map+0x08, node-array
    // pointer at map+0x10. Each node is laid out as
    //     [ UtlRBTreeLinks_t<int> (16) | CUtlString key (8) | CitadelAbilityProperty_t elem ]
    // The elem size (and therefore the node stride) grows across game updates, so it must be
    // read from the schema at runtime. Trusting sizeof(CitadelAbilityProperty_t) here is what
    // made this path crash after an update: the stale compile-time stride walked the array with
    // the wrong pitch and dereferenced garbage CUtlString keys.
    auto *cloneVData = reinterpret_cast<CitadelAbilityVData *>(clone);
    auto *cloneMapBytes = reinterpret_cast<uint8_t *>(cloneVData->m_mapAbilityProperties.Get());
    int nodeCount = *reinterpret_cast<int *>(cloneMapBytes + 0x08);
    auto *origNodeData = *reinterpret_cast<uint8_t **>(cloneMapBytes + 0x10);
    if (!origNodeData || nodeCount <= 0) {
        free(clone);
        return 0;
    }

    constexpr int kRBTreeLinksSize = 16;                                        // UtlRBTreeLinks_t<int> = 4 * int
    constexpr int kKeyOffset = kRBTreeLinksSize;                                // CUtlString key follows the links
    const int kElemOffset = kKeyOffset + static_cast<int>(sizeof(CUtlString));  // elem follows the key

    int elemSize = schema::GetClassSize("CitadelAbilityProperty_t");
    if (elemSize <= 0)
        elemSize = static_cast<int>(sizeof(CitadelAbilityProperty_t));          // fallback to last-known size
    const int nodeStride = kElemOffset + elemSize;

    auto *clonedNodes = static_cast<uint8_t *>(malloc(static_cast<size_t>(nodeCount) * nodeStride));
    if (!clonedNodes) {
        free(clone);
        return 0;
    }
    memcpy(clonedNodes, origNodeData, static_cast<size_t>(nodeCount) * nodeStride);
    *reinterpret_cast<uint8_t **>(cloneMapBytes + 0x10) = clonedNodes;

    // Walk the node array with the runtime stride, overriding matching properties' parsed floats.
    for (int i = 0; i < nodeCount; i++) {
        uint8_t *origNode = origNodeData + static_cast<size_t>(i) * nodeStride;
        // Free-slot guard: a live RB-tree node's left-child link (first int) never equals its own index.
        if (*reinterpret_cast<int32_t *>(origNode) == i) continue;

        const char *keyStr = *reinterpret_cast<const char *const *>(origNode + kKeyOffset); // CUtlString::m_pString
        if (!keyStr) continue;

        for (int oi = 0; oi < overrideCount; oi++) {
            if (overrideNames[oi] && _stricmp(keyStr, overrideNames[oi]) == 0) {
                uint8_t *cloneElem = clonedNodes + static_cast<size_t>(i) * nodeStride + kElemOffset;
                float *parsed = reinterpret_cast<CitadelAbilityProperty_t *>(cloneElem)->As().GetParsedFloats();
                g_Log->Info("ModifierOverride: {}={} (was {})", overrideNames[oi], overrideValues[oi], parsed[0]);
                parsed[0] = overrideValues[oi];
                parsed[1] = overrideValues[oi];
                break;
            }
        }
    }

    uint32_t cloneHash = g_nextCloneHash.fetch_add(1);
    g_clonedVDataMap[cloneHash] = clone;
    return cloneHash;
}

// Hook for the auto-register processor - fixes up m_nAbilitySubclassID and
// temporarily expands the auto-register property list for override entries.
static __int64 __fastcall Hook_AutoRegisterValues(__int64 *modifierRaw) {
    auto &ov = g_modOverride;

    if (ov.abilityHash == 0 || ov.count <= 0 || !ov.names)
        return g_Hook_AutoRegisterValues.call<__int64>(modifierRaw);

    auto *modifier = reinterpret_cast<CBaseModifier *>(modifierRaw);
    uint32_t savedSubclassID = modifier->m_nAbilitySubclassID.Get();

    if (savedSubclassID == 0 && ov.abilityHash != 0)
        modifier->m_nAbilitySubclassID = ov.abilityHash;

    // Temporarily expand the modifier VData's auto-register list with any
    // override property names not already present (e.g., "DebuffAccuracy").
    // The modifier's VData pointer is at +0x10 (not in schema, internal field).
    auto *modVData = *reinterpret_cast<CCitadelModifierVData **>(
        reinterpret_cast<uintptr_t>(modifierRaw) + 0x10);
    auto &autoRegVec = modVData->m_vecAutoRegisterModifierValueFromAbilityPropertyName.Get();

    int extraCount = 0;
    if (modVData && ov.count > 0 && ov.names) {
        for (int oi = 0; oi < ov.count; oi++) {
            if (!ov.names[oi]) continue;
            bool found = false;
            for (int ri = 0; ri < autoRegVec.Count(); ri++) {
                if (V_stricmp(autoRegVec[ri].Get(), ov.names[oi]) == 0) {
                    found = true;
                    break;
                }
            }
            if (!found) {
                autoRegVec.AddToTail(CUtlString(ov.names[oi]));
                ++extraCount;
            }
        }
    }

    auto result = g_Hook_AutoRegisterValues.call<__int64>(modifierRaw);

    // Remove the temporarily added entries
    if (extraCount > 0)
        autoRegVec.RemoveMultipleFromTail(extraCount);

    // Set the cloned VData hash for per-instance lazy reads
    if (ov.clonedVDataHash != 0)
        modifier->m_nAbilitySubclassID = ov.clonedVDataHash;
    else if (savedSubclassID != 0)
        modifier->m_nAbilitySubclassID = savedSubclassID;

    return result;
}

} // namespace

// ---------------------------------------------------------------------------
// Resolved wrappers
// ---------------------------------------------------------------------------

static void *LookupSubclassDefinitionByName(EntitySubclassScope_t scope, const char *name) {
    static const auto fn = reinterpret_cast<LookupSubclassDefFn>(
        MemoryDataLoader::Get().GetOffset("GetVDataInstanceByName").value());
    return fn(static_cast<int>(scope), name);
}

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

static void ResolveSlotTableFns(FindSlotEntryFn &findFn, RemoveSlotEntryFn &removeFn) {
    auto addr = MemoryDataLoader::Get().GetOffset("CCitadelAbilityComponent::OnAbilityRemoved").value();
    findFn = reinterpret_cast<FindSlotEntryFn>(ResolveE8Call(addr + kOnAbilityRemoved_FindSlotCall));
    removeFn = reinterpret_cast<RemoveSlotEntryFn>(ResolveE8Call(addr + kOnAbilityRemoved_RemoveSlotCall));
    g_Log->Info("SlotTable: FindEntry={} RemoveEntry={}", (void *)findFn, (void *)removeFn);
}

// ---------------------------------------------------------------------------
// Native implementations
// ---------------------------------------------------------------------------

static uint8_t RemoveAbilityImpl(CCitadelPlayerPawn *pPawn, CCitadelBaseAbility *ability) {
    auto *comp = pPawn->m_CCitadelAbilityComponent.Get();
    auto compAddr = reinterpret_cast<uintptr_t>(comp);

    uint32_t rawHandle = static_cast<uint32_t>(ability->GetRefEHandle().ToInt());

    static FindSlotEntryFn findSlotFn = nullptr;
    static RemoveSlotEntryFn removeSlotFn = nullptr;
    if (!findSlotFn)
        ResolveSlotTableFns(findSlotFn, removeSlotFn);
    uint16_t slot = ability->m_eAbilitySlot.Get();
    auto *slotTable = reinterpret_cast<void *>(compAddr + kAbilityCompSlotTable);
    int entryIdx = findSlotFn(slotTable, &slot);
    if (entryIdx != -1)
        removeSlotFn(slotTable, entryIdx);

    auto &vecAbilities = comp->m_vecAbilities.Get();
    int removedIdx = -1;
    for (int i = 0; i < vecAbilities.Count(); i++) {
        if (vecAbilities[i] == rawHandle) {
            vecAbilities.Remove(i);
            removedIdx = i;
            break;
        }
    }

    // The component is not an entity: report on the pawn, the count first and then every handle that moved down.
    if (removedIdx != -1) {
        auto vecOffset = static_cast<uint32_t>(reinterpret_cast<uintptr_t>(&vecAbilities) - reinterpret_cast<uintptr_t>(pPawn));
        pPawn->NetworkStateChanged(NetworkStateChanged_t(vecOffset));
        for (int i = removedIdx; i < vecAbilities.Count(); i++)
            pPawn->NetworkStateChanged(NetworkStateChanged_t(vecOffset, i));
    }
    // Not networked. The component's Think rebuilds the thinkable list when this is set.
    comp->m_bThinkableAbilitiesDirty.Get() = true;

    UTIL_Remove(static_cast<CEntityInstance *>(ability));
    return 1;
}

static uint8_t __cdecl NativeRemoveAbility(void *pawn, const char *abilityName) {
    if (!pawn || !abilityName)
        return 0;

    auto *pPawn = static_cast<CCitadelPlayerPawn *>(pawn);
    auto *comp = pPawn->m_CCitadelAbilityComponent.Get();

    auto *ability = static_cast<CCitadelBaseAbility *>(comp->FindAbilityByName(abilityName));
    if (!ability)
        return 0;

    return RemoveAbilityImpl(pPawn, ability);
}

static uint8_t __cdecl NativeRemoveAbilityByEntity(void *pawn, void *ability) {
    if (!pawn || !ability)
        return 0;
    return RemoveAbilityImpl(static_cast<CCitadelPlayerPawn *>(pawn),
                             static_cast<CCitadelBaseAbility *>(ability));
}

static void *__cdecl NativeFindAbilityByName(void *abilityComponent, const char *abilityName) {
    if (!abilityComponent || !abilityName)
        return nullptr;
    return static_cast<CCitadelAbilityComponent *>(abilityComponent)->FindAbilityByName(abilityName);
}

static void *__cdecl NativeAddAbility(void *pawn, const char *abilityName, uint16_t slot) {
    if (!pawn || !abilityName)
        return nullptr;

    auto *pPawn = static_cast<CCitadelPlayerPawn *>(pawn);
    auto *comp = pPawn->m_CCitadelAbilityComponent.Get();

    auto *def = LookupSubclassDefinitionByName(EntitySubclassScope_t::SUBCLASS_SCOPE_ABILITIES, abilityName);
    if (!def) {
        g_Log->Info("AddAbility: LookupSubclassDefinitionByName returned null for '{}'", abilityName);
        return nullptr;
    }
    if (*reinterpret_cast<uint8_t *>(reinterpret_cast<uintptr_t>(def) + kSubclassDefDisabled)) {
        g_Log->Info("AddAbility: ability '{}' is disabled", abilityName);
        return nullptr;
    }

    return comp->CreateAndRegisterAbility(def, slot);
}

static void *__cdecl NativeAddItem(void *pawn, const char *itemName, int nInitialUpgradeBits) {
    if (!pawn || !itemName) return nullptr;
    return static_cast<CCitadelPlayerPawn *>(pawn)->AddItem(itemName, static_cast<uint16_t>(nInitialUpgradeBits));
}

static uint8_t __cdecl NativeSellItem(void *pawn, const char *itemName, uint8_t bFullRefund, uint8_t bForceSellPrice) {
    if (!pawn || !itemName) return 0;
    return static_cast<CCitadelPlayerPawn *>(pawn)->SellItem(itemName, bFullRefund, bForceSellPrice);
}

// What citadel_christmas_broker_offer uses. A restock doesn't replace this kind.
static constexpr int32_t kBrokerOfferKindCheat = 3;

static uint8_t __cdecl NativeBrokerOffer(void *modifier, uint8_t tier) {
    static const auto fn = MemoryDataLoader::Get().GetOffset("CCitadel_Modifier_ChristmasBroker::Offer");
    if (!modifier || !fn) return 0;
    reinterpret_cast<void(__fastcall *)(void *, uint8_t, int32_t)>(*fn)(modifier, tier, kBrokerOfferKindCheat);
    return 1;
}

static uint8_t __cdecl NativeBrokerSkip(void *modifier) {
    static const auto fn = MemoryDataLoader::Get().GetOffset("CCitadel_Modifier_ChristmasBroker::Skip");
    if (!modifier || !fn) return 0;
    reinterpret_cast<void(__fastcall *)(void *)>(*fn)(modifier);
    return 1;
}

// ---------------------------------------------------------------------------
// Item imbuement
//
// An imbuable item ("upgrade_echo_shard", ...) attaches itself to one of the hero's
// abilities; the engine records that in CCitadelBaseAbility::m_vecImbuedAbilities on the
// item entity. Only the game's imbue path fills that in, so an item handed out through
// AddItem alone stays unattached. These three natives are the pieces `giveitem <item>
// <slot>` uses, exposed separately so the managed side can validate before it grants.
// ---------------------------------------------------------------------------

static CitadelAbilityVData *LookupItemVData(const char *itemName) {
    return reinterpret_cast<CitadelAbilityVData *>(
        LookupSubclassDefinitionByName(EntitySubclassScope_t::SUBCLASS_SCOPE_ABILITIES, itemName));
}

static CitadelAbilityVData *GetAbilityVData(void *ability) {
    return reinterpret_cast<CitadelAbilityVData *>(static_cast<CBaseEntity *>(ability)->GetSubclassVData());
}

// Returns the item's ECitadelTargetAbilityEffects (0 when the item cannot be imbued),
// or -1 when no ability/item definition by that name exists.
static int32_t __cdecl NativeGetItemImbueEffects(const char *itemName) {
    if (!itemName) return -1;
    auto *vdata = LookupItemVData(itemName);
    if (!vdata) return -1;
    return static_cast<int32_t>(vdata->m_TargetAbilityEffectsToApply.Get());
}

// Whether the item named itemName may be imbued into the given ability entity.
static uint8_t __cdecl NativeCanImbueAbility(void *targetAbility, const char *itemName) {
    if (!targetAbility || !itemName) return 0;

    auto *itemVData = LookupItemVData(itemName);
    if (!itemVData || !itemVData->CanBeImbued()) return 0;

    auto *targetVData = GetAbilityVData(targetAbility);
    if (!targetVData) return 0;

    return targetVData->CanImbueAbility(itemVData) ? 1 : 0;
}

// Imbues an already-granted item entity into targetAbility. Returns 0 without touching
// either entity when the pairing is not allowed.
static uint8_t __cdecl NativeImbueAbility(void *item, void *targetAbility) {
    if (!item || !targetAbility) return 0;

    auto *itemVData = GetAbilityVData(item);
    auto *targetVData = GetAbilityVData(targetAbility);
    if (!itemVData || !targetVData) return 0;
    if (!itemVData->CanBeImbued()) return 0;
    if (!targetVData->CanImbueAbility(itemVData)) return 0;

    static_cast<CCitadelBaseAbility *>(item)->ImbueAbility(targetAbility);
    return 1;
}

static void *__cdecl NativeAddModifier(void *entity, const char *modifierName, void *kv3,
                                       void *caster, void *ability, int32_t team,
                                       const char *const *overrideNames, const float *overrideValues, int32_t overrideCount) {
    if (!entity || !modifierName)
        return nullptr;

    auto *vdata = reinterpret_cast<CModifierVData *>(
        LookupSubclassDefinitionByName(EntitySubclassScope_t::SUBCLASS_SCOPE_MODIFIERS, modifierName));
    if (!vdata) {
        g_Log->Error("AddModifier: VData not found for '{}'", modifierName);
        return nullptr;
    }

    auto *ent = static_cast<CBaseEntity *>(entity);
    CModifierProperty *modProp = ent->m_pModifierProp;
    if (!modProp) {
        g_Log->Error("AddModifier: Entity has no modifier property");
        return nullptr;
    }

    bool savedPredictedOwner = modProp->m_bPredictedOwner.Get();
    modProp->m_bPredictedOwner = true;

    auto *pCaster = caster ? static_cast<CBaseEntity *>(caster) : ent;
    uint32_t hAbility = 0xFFFFFFFF;
    if (ability) {
        auto *pAbility = static_cast<CBaseEntity *>(ability);
        hAbility = static_cast<uint32_t>(pAbility->GetRefEHandle().ToInt());
    }

    // Set up per-call overrides for the auto-register hook
    auto &ov = g_modOverride;
    ov.names = overrideNames;
    ov.values = overrideValues;
    ov.count = overrideCount;
    ov.abilityHash = 0;

    // Extract parent ability name hash from scoped modifier name (e.g. "ability_doorman_bomb/debuff")
    if (overrideCount > 0 || hAbility == 0xFFFFFFFF) {
        auto parentName = ExtractParentAbilityName(modifierName);
        if (!parentName.empty()) {
            ov.abilityHash = CUtlStringToken(parentName.c_str(), static_cast<int>(parentName.size()));

            if (overrideCount > 0 && g_Hook_LookupVDataByHash) {
                ov.clonedVDataHash = CloneAbilityVDataWithOverrides(
                    ov.abilityHash, overrideNames, overrideValues, overrideCount);
            }
            /* g_Log->Info("AddModifier: parent='{}' hash=0x{:X} cloneHash=0x{:X} hookValid={}",
                        parentName, ov.abilityHash, ov.clonedVDataHash,
                        static_cast<bool>(g_Hook_LookupVDataByHash));*/
        } else {
            // g_Log->Info("AddModifier: no scope in '{}', overrides={}", modifierName, overrideCount);
        }
    }

    auto *result = modProp->AddModifier(pCaster, hAbility, team, vdata, static_cast<KeyValues3 *>(kv3));

    // Clear overrides
    ov = {};

    modProp->m_bPredictedOwner = savedPredictedOwner;

    return result;
}

static uint8_t __cdecl NativeRemoveModifier(void *entity, void *modifier) {
    if (!entity || !modifier)
        return 0;

    auto *ent = static_cast<CBaseEntity *>(entity);
    CModifierProperty *modProp = ent->m_pModifierProp;
    if (!modProp) {
        g_Log->Error("RemoveModifier: Entity has no modifier property");
        return 0;
    }

    auto destroyFn = GetVFunc<void(__fastcall *)(void *, uint32_t, void *, void *)>(modifier, MemoryDataLoader::Get().GetVirtual("CBaseModifier::Destroy").value());
    destroyFn(modifier, 6, nullptr, nullptr);
    // Build 6712 removed m_bModifierStatesDirty. Destroy runs the engine's
    // modifier-property removal path; do not write through a missing schema field.

    return 1;
}

// ---------------------------------------------------------------------------
// Ability execution natives
// ---------------------------------------------------------------------------

static int32_t __cdecl NativeExecuteAbilityBySlot(void *abilityComponent, int16_t slot, uint8_t altCast, uint8_t flags) {
    if (!abilityComponent) return -1;
    return static_cast<CCitadelAbilityComponent *>(abilityComponent)->ExecuteAbilityBySlot(slot, altCast, flags);
}

static int32_t __cdecl NativeExecuteAbilityByID(void *abilityComponent, int32_t abilityID, uint8_t altCast, uint8_t flags) {
    if (!abilityComponent) return -1;
    return static_cast<CCitadelAbilityComponent *>(abilityComponent)->ExecuteAbilityByID(abilityID, altCast, flags);
}

static int32_t __cdecl NativeExecuteAbility(void *abilityComponent, void *ability, uint8_t altCast, uint8_t flags) {
    if (!abilityComponent || !ability) return -1;
    return static_cast<CCitadelAbilityComponent *>(abilityComponent)->ExecuteAbility(ability, altCast, flags);
}

static void *__cdecl NativeGetAbilityBySlot(void *abilityComponent, int16_t slot) {
    if (!abilityComponent) return nullptr;
    return static_cast<CCitadelAbilityComponent *>(abilityComponent)->GetAbilityBySlot(slot);
}

static void __cdecl NativeToggleActivate(void *ability, uint8_t activate) {
    if (!ability) return;
    static_cast<CCitadelBaseAbility *>(ability)->ToggleActivate(activate);
}

static void __cdecl NativeSetUpgradeBits(void *ability, int32_t newBits) {
    if (!ability) return;
    static_cast<CCitadelBaseAbility *>(ability)->SetUpgradeBits(newBits);
}

// What the Refresher item does to each ability (CCitadel_Modifier_HeroRefresh): end the cooldown, then
// refill the charges. Charges matter because the cast check refuses an ability that uses them and has none.
static void __cdecl NativeResetAbilityCooldown(void *ability) {
    if (!ability) return;
    auto *pAbility = static_cast<CCitadelBaseAbility *>(ability);
    pAbility->EndCooldown();
    if (pAbility->UsesCharges())
        pAbility->AddCharges(pAbility->GetMaxCharges());
}

static int32_t __cdecl NativeGetAbilityMaxCharges(void *ability) {
    if (!ability) return 0;
    auto *pAbility = static_cast<CCitadelBaseAbility *>(ability);
    return pAbility->UsesCharges() ? pAbility->GetMaxCharges() : 0;
}

// ---------------------------------------------------------------------------
// Populate
// ---------------------------------------------------------------------------

void deadworks::PopulateAbilityNatives(NativeCallbacks &cb) {
    cb.RemoveAbility = &NativeRemoveAbility;
    cb.RemoveAbilityByEntity = &NativeRemoveAbilityByEntity;
    cb.FindAbilityByName = &NativeFindAbilityByName;
    cb.AddAbility = &NativeAddAbility;
    cb.AddItem = &NativeAddItem;
    cb.SellItem = &NativeSellItem;
    cb.BrokerOffer = &NativeBrokerOffer;
    cb.BrokerSkip = &NativeBrokerSkip;
    cb.GetItemImbueEffects = &NativeGetItemImbueEffects;
    cb.CanImbueAbility = &NativeCanImbueAbility;
    cb.ImbueAbility = &NativeImbueAbility;
    cb.AddModifier = &NativeAddModifier;
    cb.RemoveModifier = &NativeRemoveModifier;
    cb.ExecuteAbilityBySlot = &NativeExecuteAbilityBySlot;
    cb.ExecuteAbilityByID = &NativeExecuteAbilityByID;
    cb.ExecuteAbility = &NativeExecuteAbility;
    cb.GetAbilityBySlot = &NativeGetAbilityBySlot;
    cb.ToggleActivate = &NativeToggleActivate;
    cb.SetUpgradeBits = &NativeSetUpgradeBits;
    cb.ResetAbilityCooldown = &NativeResetAbilityCooldown;
    cb.GetAbilityMaxCharges = &NativeGetAbilityMaxCharges;

    g_Hook_AutoRegisterValues = safetyhook::create_inline(
        MemoryDataLoader::Get().GetOffset("CCitadelModifier::AutoRegisterAbilityValues").value(),
        &Hook_AutoRegisterValues);
    g_Log->Info("Hooked CCitadelModifier::AutoRegisterAbilityValues");

    g_Hook_LookupVDataByHash = safetyhook::create_inline(
        MemoryDataLoader::Get().GetOffset("LookupVDataByHash").value(),
        &Hook_LookupVDataByHash);
    g_Log->Info("Hooked LookupVDataByHash for per-instance modifier value overrides");
}
