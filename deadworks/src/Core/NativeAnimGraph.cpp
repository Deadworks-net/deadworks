#include "NativeAnimGraph.hpp"
#include "Deadworks.hpp"

#include <algorithm>
#include <cstring>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "../Memory/MemoryDataLoader.hpp"
#include "../SDK/CBaseEntity.hpp"
#include "../SDK/CEntitySystem.hpp"
#include <entity2/entityclass.h>
#include <server_class.h>
#include "../SDK/Schema/Schema.hpp"

using namespace deadworks;

// AnimGraph2 (AG2) is Valve's port of the Esoterica animation runtime (CNm* classes). An entity's graph
// instance holds one runtime node per graph node; the first nodes are the control parameters, in the
// order of the definition's m_controlParameterIDs. The game writes every bound parameter each tick
// right before the graph runs, so a plain write is lost. An override instead swaps the parameter
// node's vtable for a copy whose GetValueInternal returns the override, which the graph reads at
// evaluation time. All of this runs on the game thread, except GetValueInternal itself, which can run
// on the parallel animation update's worker threads.

namespace {

// NmGraphValueType_t
enum class ValueType : uint8_t {
    Unknown = 0,
    Bool = 1,
    ID = 2,
    Float = 3,
    Vector = 4,
    Target = 5,
};

// Raw layouts, none in the schema except where noted. Same on 6909 and 6916.
constexpr uintptr_t kInstanceBinding = 0x0;    // CNmGraphInstance: resource binding of its CNmGraphDefinition
constexpr uintptr_t kInstanceNodes = 0x10;     // CNmGraphInstance: runtime node pointer array
constexpr uintptr_t kNodeDefinition = 0x8;     // runtime node: its CNmGraphNode::CDefinition
constexpr uintptr_t kNodeValue = 0x18;         // control parameter node: Bool/ID/Float/Vector value
constexpr uintptr_t kDefVariation = 0;         // CNmGraphDefinition::m_variationID (schema)
constexpr uintptr_t kDefParamIds = 80;         // CNmGraphDefinition::m_controlParameterIDs (schema)
constexpr uintptr_t kDefReferencedSlots = 152; // CNmGraphDefinition::m_referencedGraphSlots (schema)
constexpr uintptr_t kDefNodeDefs = 256;        // CUtlVector<CNmGraphNode::CDefinition *>
constexpr uintptr_t kDefResources = 360;       // CNmGraphDefinition::m_resources (schema)
constexpr int kMaxParams = 512;
constexpr int kMaxNodes = 8192;
constexpr int kMaxSlots = 64;

// Node definitions that compare a parameter against IDs: their input node and the IDs (schema offsets).
struct IdNodeLayout {
    const char *rttiName;
    uintptr_t inputIndex;   // int16
    uintptr_t ids;          // CUtlLeanVectorFixedGrowable<CGlobalSymbol, inlineCount>
    int inlineCount;
};
// RTTI names without the ".?AU" (struct) / ".?AV" (class) prefix.
constexpr IdNodeLayout kIdNodes[] = {
    {"CDefinition@CNmIDComparisonNode@@", 16, 24, 4},
    {"CDefinition@CNmIDBasedSelectorNode@@", 88, 40, 5},
    {"CDefinition@CNmIDBasedClipSelectorNode@@", 88, 40, 5},
    {"CDefinition@CNmIDToFloatNode@@", 16, 24, 5},
};

struct UtlVector {
    int32_t size;
    int32_t pad;
    void *memory;
};

template <typename T> T Read(const void *base, uintptr_t offset) {
    T value;
    std::memcpy(&value, static_cast<const uint8_t *>(base) + offset, sizeof(T));
    return value;
}

using GetValueFn = void(__fastcall *)(void *node, void *context, void *out);
using GetValueTypeFn = ValueType(__fastcall *)(void *node);
using MakeGlobalSymbolFn = const char *(*)(const char *name);

int g_getValueTypeSlot = -1;
int g_getValueSlot = -1;
MakeGlobalSymbolFn g_pMakeGlobalSymbol = nullptr;

// Only for telling the two halves of CAnimGraph2InstancePtr apart.
bool TryReadPointer(const void *address, void **out) {
    __try {
        *out = *static_cast<void *const *>(address);
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

int SchemaOffset(const char *className, const char *fieldName) {
    return schema::GetOffset(className, hash_32_fnv1a_const(className), fieldName, hash_32_fnv1a_const(fieldName)).Offset;
}

size_t ValueSize(ValueType type) {
    switch (type) {
    case ValueType::Bool: return 1;
    case ValueType::ID: return 8;
    case ValueType::Float: return 4;
    case ValueType::Vector: return 12;
    default: return 0;
    }
}

// --- Override vtables ---

// One per control parameter node class, created on first use and never freed: a node may still point
// at it after its override ends, until the node is destroyed.
struct Shim {
    void **original;
    GetValueFn getValue;
    ValueType type;
    void *table[kMaxSlots + 1]; // [0] = RTTI locator, then the slots. Nodes point at &table[1].

    void **Vtable() { return &table[1]; }
};

struct Override {
    void *instance;
    alignas(8) uint8_t value[16];
};

std::vector<Shim *> g_shims;
SRWLOCK g_overridesLock = SRWLOCK_INIT;
std::unordered_map<void *, Override> g_overrides; // keyed by node

Shim *ShimOf(void **vtable) {
    return reinterpret_cast<Shim *>(reinterpret_cast<uint8_t *>(vtable) - offsetof(Shim, table) - sizeof(void *));
}

Shim *FindShim(void **vtable) {
    for (Shim *shim : g_shims)
        if (shim->Vtable() == vtable)
            return shim;
    return nullptr;
}

void __fastcall ShimGetValue(void *node, void *context, void *out) {
    Shim *shim = ShimOf(*static_cast<void ***>(node));
    shim->getValue(node, context, out);
    AcquireSRWLockShared(&g_overridesLock);
    if (auto it = g_overrides.find(node); it != g_overrides.end())
        std::memcpy(out, it->second.value, ValueSize(shim->type));
    ReleaseSRWLockShared(&g_overridesLock);
}

bool IsExecutable(const void *address) {
    MEMORY_BASIC_INFORMATION info;
    if (!VirtualQuery(address, &info, sizeof(info)) || info.State != MEM_COMMIT)
        return false;
    return (info.Protect & (PAGE_EXECUTE | PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY)) != 0;
}

Shim *ShimFor(void **original, ValueType type) {
    for (Shim *shim : g_shims)
        if (shim->original == original)
            return shim;

    int slots = 0;
    while (slots < kMaxSlots && IsExecutable(original[slots]))
        slots++;
    if (slots <= g_getValueSlot) {
        g_Log->Warning("AnimGraph: parameter node vtable {:p} has {} slots, GetValueInternal is slot {}",
                       static_cast<void *>(original), slots, g_getValueSlot);
        return nullptr;
    }

    auto *shim = new Shim{};
    shim->original = original;
    shim->getValue = reinterpret_cast<GetValueFn>(original[g_getValueSlot]);
    shim->type = type;
    std::memcpy(shim->table, original - 1, (slots + 1) * sizeof(void *));
    shim->table[1 + g_getValueSlot] = reinterpret_cast<void *>(&ShimGetValue);
    g_shims.push_back(shim);
    return shim;
}

// --- Graph walking ---

void *Definition(void *instance) {
    void *binding = Read<void *>(instance, kInstanceBinding);
    return binding ? Read<void *>(binding, 0) : nullptr;
}

int ParamCount(void *definition) {
    if (!definition) return 0;
    int count = Read<UtlVector>(definition, kDefParamIds).size;
    return count >= 0 && count <= kMaxParams ? count : 0;
}

const char *ParamName(void *definition, int index) {
    return static_cast<const char **>(Read<UtlVector>(definition, kDefParamIds).memory)[index];
}

void *ParamNode(void *instance, int index) {
    if (!instance || index < 0 || index >= ParamCount(Definition(instance)))
        return nullptr;
    auto **nodes = Read<void **>(instance, kInstanceNodes);
    return nodes ? nodes[index] : nullptr;
}

ValueType TypeOf(void *node) {
    return reinterpret_cast<GetValueTypeFn>((*static_cast<void ***>(node))[g_getValueTypeSlot])(node);
}

// MSVC RTTI: the decorated class name of a polymorphic object.
const char *RttiName(const void *object) {
    auto *vtable = *static_cast<const uintptr_t *const *>(object);
    auto *locator = reinterpret_cast<const uint32_t *>(vtable[-1]);
    if (!locator || locator[0] != 1)
        return "";
    const uintptr_t imageBase = reinterpret_cast<uintptr_t>(locator) - locator[5];
    return reinterpret_cast<const char *>(imageBase + locator[3] + 16);
}

// CUtlLeanVectorFixedGrowable<CGlobalSymbol, N>: count, then allocated:31 + external:1, then either the
// inline elements or a pointer to them.
void ReadIds(const uint8_t *vector, int inlineCount, std::vector<const char *> &out) {
    const int count = Read<int32_t>(vector, 0);
    const uint32_t allocated = Read<uint32_t>(vector, 4) & 0x7FFFFFFF;
    const bool external = (Read<uint32_t>(vector, 4) >> 31) != 0;
    if (count <= 0 || count > 1024 || allocated == 0)
        return;
    auto *ids = external || allocated > static_cast<uint32_t>(inlineCount)
                    ? Read<const char *const *>(vector, 8)
                    : reinterpret_cast<const char *const *>(vector + 8);
    for (int i = 0; i < count; i++)
        if (ids[i] && *ids[i] && std::find(out.begin(), out.end(), ids[i]) == out.end())
            out.push_back(ids[i]);
}

// Every ID the graph (and the graphs it references) compares the named parameter against.
void CollectKnownIds(void *definition, const char *param, std::vector<const char *> &out,
                     std::unordered_set<void *> &visited) {
    if (!definition || !visited.insert(definition).second)
        return;

    int paramIndex = -1;
    for (int i = 0, n = ParamCount(definition); i < n; i++) {
        const char *name = ParamName(definition, i);
        if (name == param || (name && std::strcmp(name, param) == 0)) {
            paramIndex = i;
            break;
        }
    }

    const auto nodeDefs = Read<UtlVector>(definition, kDefNodeDefs);
    if (paramIndex >= 0 && nodeDefs.size > 0 && nodeDefs.size <= kMaxNodes) {
        auto **defs = static_cast<uint8_t **>(nodeDefs.memory);
        for (int i = 0; i < nodeDefs.size; i++) {
            if (!defs[i]) continue;
            const char *rtti = RttiName(defs[i]);
            if (std::strncmp(rtti, ".?A", 3) != 0 || !rtti[3]) continue;
            for (const auto &layout : kIdNodes) {
                if (std::strcmp(rtti + 4, layout.rttiName) != 0) continue;
                if (Read<int16_t>(defs[i], layout.inputIndex) == paramIndex)
                    ReadIds(defs[i] + layout.ids, layout.inlineCount, out);
                break;
            }
        }
    }

    // Referenced graphs: each slot's data slot indexes m_resources, a strong handle to the child definition.
    const auto slots = Read<UtlVector>(definition, kDefReferencedSlots);
    const auto resources = Read<UtlVector>(definition, kDefResources);
    for (int i = 0; i < slots.size && i < 256; i++) {
        const int16_t dataSlot = static_cast<const int16_t *>(slots.memory)[i * 2 + 1];
        if (dataSlot < 0 || dataSlot >= resources.size) continue;
        void *binding = static_cast<void **>(resources.memory)[dataSlot];
        if (binding)
            CollectKnownIds(Read<void *>(binding, 0), param, out, visited);
    }
}

// --- Natives ---

// The entity's graph instance, or null if it isn't a CBaseAnimGraph running an AnimGraph2 graph.
void *__cdecl NativeAnimGraphGetInstance(void *entity) {
    static const int kBody = SchemaOffset("CBaseEntity", "m_CBodyComponent");
    static const int kController = SchemaOffset("CBodyComponentBaseAnimGraph", "m_animationController");
    static const int kInstancePtr = SchemaOffset("CBaseAnimGraphController", "m_pGraphInstanceAG2");
    static const int kDefinitionHandle = SchemaOffset("CBaseAnimGraphController", "m_hGraphDefinitionAG2");
    if (!entity || g_getValueSlot < 0)
        return nullptr;

    auto *ent = static_cast<CBaseEntity *>(entity);
    if (!ent->m_pEntity || !ent->m_pEntity->m_pClass || !ent->m_pEntity->m_pClass->m_pServerClass)
        return nullptr;
    const char *className = ent->m_pEntity->m_pClass->m_pServerClass->m_pDLLClassName;
    if (!className || !schema::IsDerivedFrom(className, "CBaseAnimGraph"))
        return nullptr;

    auto *body = Read<uint8_t *>(entity, kBody);
    if (!body)
        return nullptr;
    uint8_t *controller = body + kController;
    void *binding = Read<void *>(controller, kDefinitionHandle);
    if (!binding)
        return nullptr;
    // CAnimGraph2InstancePtr: the instance is the half that points back at the graph's definition.
    for (uintptr_t half : {8, 0}) {
        void *instance = Read<void *>(controller, kInstancePtr + half);
        void *instanceBinding = nullptr;
        if (instance && TryReadPointer(static_cast<uint8_t *>(instance) + kInstanceBinding, &instanceBinding) &&
            instanceBinding == binding)
            return instance;
    }
    return nullptr;
}

void *__cdecl NativeAnimGraphGetDefinition(void *instance) {
    return instance ? Definition(instance) : nullptr;
}

const char *__cdecl NativeAnimGraphGetVariation(void *instance) {
    void *definition = instance ? Definition(instance) : nullptr;
    const char *variation = definition ? Read<const char *>(definition, kDefVariation) : nullptr;
    return variation ? variation : "";
}

// Fills up to max names and types, and returns how many parameters the graph has.
int32_t __cdecl NativeAnimGraphGetParameters(void *instance, const char **names, uint8_t *types, int32_t max) {
    void *definition = instance ? Definition(instance) : nullptr;
    const int count = ParamCount(definition);
    for (int i = 0; i < count && i < max; i++) {
        void *node = ParamNode(instance, i);
        names[i] = ParamName(definition, i);
        types[i] = static_cast<uint8_t>(node ? TypeOf(node) : ValueType::Unknown);
    }
    return count;
}

// The value the game last wrote, ignoring overrides. An ID comes back as its interned string, or null.
// Returns the parameter's type, or 0.
uint8_t __cdecl NativeAnimGraphGetValue(void *instance, int32_t index, void *out) {
    void *node = ParamNode(instance, index);
    if (!node || !out)
        return 0;
    const ValueType type = TypeOf(node);
    const size_t size = ValueSize(type);
    if (!size)
        return 0;
    std::memcpy(out, static_cast<uint8_t *>(node) + kNodeValue, size);
    return static_cast<uint8_t>(type);
}

// Makes the graph read value for the parameter until cleared. An ID is passed as a string pointer
// (null or "" for none). Calling it again replaces the value.
uint8_t __cdecl NativeAnimGraphSetOverride(void *instance, int32_t index, const void *value) {
    void *node = ParamNode(instance, index);
    if (!node || !value)
        return 0;

    void **vtable = *static_cast<void ***>(node);
    Shim *shim = FindShim(vtable);
    if (!shim) {
        const ValueType type = TypeOf(node);
        if (!ValueSize(type))
            return 0;
        shim = ShimFor(vtable, type);
        if (!shim)
            return 0;
    }

    Override entry{instance, {}};
    if (shim->type == ValueType::ID) {
        const char *text = Read<const char *>(value, 0);
        const char *symbol = text && *text && g_pMakeGlobalSymbol ? g_pMakeGlobalSymbol(text) : nullptr;
        std::memcpy(entry.value, &symbol, sizeof(symbol));
    } else {
        std::memcpy(entry.value, value, ValueSize(shim->type));
    }

    AcquireSRWLockExclusive(&g_overridesLock);
    g_overrides[node] = entry;
    ReleaseSRWLockExclusive(&g_overridesLock);
    *static_cast<void ***>(node) = shim->Vtable();
    return 1;
}

// Hands the parameter back to the game. Returns 1 if it was overridden.
uint8_t __cdecl NativeAnimGraphClearOverride(void *instance, int32_t index) {
    void *node = ParamNode(instance, index);
    if (!node)
        return 0;
    AcquireSRWLockExclusive(&g_overridesLock);
    const bool erased = g_overrides.erase(node) != 0;
    ReleaseSRWLockExclusive(&g_overridesLock);
    if (Shim *shim = FindShim(*static_cast<void ***>(node)))
        *static_cast<void ***>(node) = shim->original;
    return erased ? 1 : 0;
}

// Drops the overrides of a graph instance that no longer exists, without touching its memory. Null drops all.
void __cdecl NativeAnimGraphForget(void *instance) {
    AcquireSRWLockExclusive(&g_overridesLock);
    if (!instance)
        g_overrides.clear();
    else
        std::erase_if(g_overrides, [instance](const auto &entry) { return entry.second.instance == instance; });
    ReleaseSRWLockExclusive(&g_overridesLock);
}

// The IDs the graph compares an ID parameter against, including in referenced graphs. Fills up to max
// interned strings and returns how many there are.
int32_t __cdecl NativeAnimGraphGetKnownValues(void *instance, int32_t index, const char **out, int32_t max) {
    void *definition = instance ? Definition(instance) : nullptr;
    if (!definition || index < 0 || index >= ParamCount(definition))
        return 0;
    std::vector<const char *> ids;
    std::unordered_set<void *> visited;
    CollectKnownIds(definition, ParamName(definition, index), ids, visited);
    for (int i = 0; i < static_cast<int>(ids.size()) && i < max; i++)
        out[i] = ids[i];
    return static_cast<int32_t>(ids.size());
}

} // namespace

void deadworks::ResolveAnimGraphStatics() {
    auto &loader = MemoryDataLoader::Get();
    g_getValueTypeSlot = loader.GetVirtual("CNmGraphNode::GetValueType").value();
    g_getValueSlot = loader.GetVirtual("CNmValueNode::GetValueInternal").value();
    if (HMODULE tier0 = GetModuleHandleA("tier0.dll"))
        g_pMakeGlobalSymbol = reinterpret_cast<MakeGlobalSymbolFn>(GetProcAddress(tier0, "_MakeGlobalSymbol"));
}

void deadworks::PopulateAnimGraphNatives(NativeCallbacks &cb) {
    cb.AnimGraphGetInstance = &NativeAnimGraphGetInstance;
    cb.AnimGraphGetDefinition = &NativeAnimGraphGetDefinition;
    cb.AnimGraphGetVariation = &NativeAnimGraphGetVariation;
    cb.AnimGraphGetParameters = &NativeAnimGraphGetParameters;
    cb.AnimGraphGetValue = &NativeAnimGraphGetValue;
    cb.AnimGraphSetOverride = &NativeAnimGraphSetOverride;
    cb.AnimGraphClearOverride = &NativeAnimGraphClearOverride;
    cb.AnimGraphForget = &NativeAnimGraphForget;
    cb.AnimGraphGetKnownValues = &NativeAnimGraphGetKnownValues;
}
