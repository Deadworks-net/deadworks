#include "NativeAnimGraph.hpp"
#include "Deadworks.hpp"

#include <algorithm>
#include <charconv>
#include <cstring>
#include <format>
#include <string>
#include <string_view>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "../Memory/MemoryDataLoader.hpp"
#include "../SDK/CBaseEntity.hpp"
#include "../SDK/CEntitySystem.hpp"
#include <entity2/entityclass.h>
#include <schemasystem/schemasystem.h>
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
//
// Update resilience: schema-described layouts are resolved from the schema at first use, parameter
// nodes and node definitions are recognised by their RTTI names, and GetValueInternal's slot is checked
// against the vtable. Anything that doesn't match disables the feature with a warning instead of
// reading the wrong memory.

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

// Raw layouts the schema doesn't describe. Same on 6909, 6916 and 6940.
constexpr uintptr_t kInstanceBinding = 0x0; // CNmGraphInstance: resource binding of its CNmGraphDefinition
constexpr uintptr_t kInstanceNodes = 0x10;  // CNmGraphInstance: runtime node pointer array
constexpr uintptr_t kNodeValue = 0x18;      // control parameter node: the value Get/SetValueInternal read and write
constexpr uintptr_t kDefNodeDefs = 256;     // CNmGraphDefinition: CUtlVector<CNmGraphNode::CDefinition *>
constexpr int kMaxParams = 512;
constexpr int kMaxNodes = 8192;
constexpr int kMaxSlots = 64;

// Schema scopes that declare AG2's classes: animlib.dll on 6916, although the code is compiled into server.dll.
constexpr const char *kAnimScopes[] = {"animlib.dll", "animationsystem.dll"};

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

UtlVector ReadVector(const void *base, uintptr_t offset) {
    UtlVector vector = Read<UtlVector>(base, offset);
    if (vector.size < 0 || (vector.size > 0 && !vector.memory))
        vector.size = 0;
    return vector;
}

using GetValueFn = void(__fastcall *)(void *node, void *context, void *out);
using MakeGlobalSymbolFn = const char *(*)(const char *name);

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

size_t ValueSize(ValueType type) {
    switch (type) {
    case ValueType::Bool: return 1;
    case ValueType::ID: return 8;
    case ValueType::Float: return 4;
    case ValueType::Vector: return 12;
    default: return 0;
    }
}

// --- RTTI ---

// MSVC RTTI: the decorated class name behind a vtable without its ".?AV" / ".?AU" prefix, such as
// "CNmControlParameterFloatNode@@", or "".
std::string_view RttiNameOfVtable(const void *vtablePtr) {
    auto *vtable = static_cast<const uintptr_t *>(vtablePtr);
    auto *locator = reinterpret_cast<const uint32_t *>(vtable[-1]);
    if (!locator || locator[0] != 1)
        return {};
    const uintptr_t imageBase = reinterpret_cast<uintptr_t>(locator) - locator[5];
    std::string_view name(reinterpret_cast<const char *>(imageBase + locator[3] + 16));
    return name.size() > 4 && name.starts_with(".?A") ? name.substr(4) : std::string_view{};
}

std::string_view RttiName(const void *object) {
    return RttiNameOfVtable(*static_cast<const void *const *>(object));
}

// "Float" from "CNmControlParameterFloatNode@@" and the like.
ValueType ParameterTypeFromRtti(std::string_view name, std::string_view prefix) {
    if (!name.starts_with(prefix) || !name.ends_with("Node@@"))
        return ValueType::Unknown;
    const std::string_view kind = name.substr(prefix.size(), name.size() - prefix.size() - 6);
    if (kind == "Bool") return ValueType::Bool;
    if (kind == "ID") return ValueType::ID;
    if (kind == "Float") return ValueType::Float;
    if (kind == "Vector") return ValueType::Vector;
    if (kind == "Target") return ValueType::Target;
    return ValueType::Unknown;
}

// A runtime node's parameter type, or Unknown if it isn't a control parameter node. Keyed by vtable, which
// an override's copy keeps the RTTI of.
ValueType TypeOf(const void *node) {
    static std::unordered_map<const void *, ValueType> cache;
    const void *vtable = *static_cast<const void *const *>(node);
    auto [it, added] = cache.try_emplace(vtable, ValueType::Unknown);
    if (added)
        it->second = ParameterTypeFromRtti(RttiName(node), "CNmControlParameter");
    return it->second;
}

bool IsParameterDefinition(const void *definition) {
    return ParameterTypeFromRtti(RttiName(definition), "CDefinition@CNmControlParameter") != ValueType::Unknown;
}

// The raw layouts below aren't in the schema. These probes check them without faulting if an update moved them.

// The instance's node array starts with the parameter nodes.
bool NodesStartWithParameter(const void *instance) {
    __try {
        auto *const *nodes = *reinterpret_cast<void *const *const *>(static_cast<const uint8_t *>(instance) + kInstanceNodes);
        return nodes && nodes[0] && TypeOf(nodes[0]) != ValueType::Unknown;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

// The definition's node definitions start with the parameters'.
bool NodeDefinitionsStartWithParameter(void *const *defs) {
    __try {
        return defs[0] && IsParameterDefinition(defs[0]);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

// --- Schema ---

struct SchemaField {
    int32_t offset = -1;
    const char *typeName = "";
};

SchemaField FindField(const char *scope, const char *className, const char *fieldName) {
    auto *typeScope = g_pSchemaSystem->FindTypeScopeForModule(scope);
    auto *classInfo = typeScope ? typeScope->FindDeclaredClass(className).Get() : nullptr;
    if (!classInfo)
        return {};
    for (int i = 0; i < classInfo->m_nFieldCount; i++) {
        const auto &field = classInfo->m_pFields[i];
        if (std::strcmp(field.m_pszName, fieldName) == 0)
            return {field.m_nSingleInheritanceOffset, field.m_pType ? field.m_pType->m_sTypeName.Get() : ""};
    }
    return {};
}

SchemaField FindAnimField(const char *className, const char *fieldName) {
    for (const char *scope : kAnimScopes)
        if (SchemaField field = FindField(scope, className, fieldName); field.offset >= 0)
            return field;
    return {};
}

// N of "CUtlLeanVectorFixedGrowable< CGlobalSymbol, N >", or -1.
int InlineCount(std::string_view typeName) {
    const size_t comma = typeName.rfind(',');
    const size_t close = typeName.rfind('>');
    if (comma == std::string_view::npos || close == std::string_view::npos || close < comma)
        return -1;
    std::string_view digits = typeName.substr(comma + 1, close - comma - 1);
    while (!digits.empty() && digits.front() == ' ')
        digits.remove_prefix(1);
    int count = -1;
    std::from_chars(digits.data(), digits.data() + digits.size(), count);
    return count;
}

// Node definitions that compare a parameter against IDs.
struct IdNode {
    const char *rttiName;    // without ".?AU"
    const char *className;   // schema name
    const char *inputField;  // int16 index of the node it reads
    const char *idsField;    // CUtlLeanVectorFixedGrowable<CGlobalSymbol, N>
    int input = -1;
    int ids = -1;
    int inlineCount = -1;
};

struct Layout {
    bool ok = false;
    // Entity to graph instance (server scope)
    int body = -1, controller = -1, instancePtr = -1, definitionHandle = -1;
    // CNmGraphDefinition
    int variation = -1, paramIds = -1, referencedSlots = -1, resources = -1;
    IdNode idNodes[4] = {
        {"CDefinition@CNmIDComparisonNode@@", "CNmIDComparisonNode::CDefinition", "m_nInputValueNodeIdx", "m_comparisionIDs"},
        {"CDefinition@CNmIDBasedSelectorNode@@", "CNmIDBasedSelectorNode::CDefinition", "m_nParameterNodeIdx", "m_optionIDs"},
        {"CDefinition@CNmIDBasedClipSelectorNode@@", "CNmIDBasedClipSelectorNode::CDefinition", "m_nParameterNodeIdx", "m_optionIDs"},
        {"CDefinition@CNmIDToFloatNode@@", "CNmIDToFloatNode::CDefinition", "m_nInputValueNodeIdx", "m_IDs"},
    };
};

// Resolved once, at first use, when every module has registered its schema.
const Layout &GetLayout() {
    static const Layout layout = [] {
        Layout l;
        std::string missing;
        auto require = [&](SchemaField field, const char *className, const char *fieldName) {
            if (field.offset < 0)
                missing += std::format("{}{}::{}", missing.empty() ? "" : ", ", className, fieldName);
            return field.offset;
        };
        auto server = [&](const char *className, const char *fieldName) {
            return require(FindField("server.dll", className, fieldName), className, fieldName);
        };
        auto anim = [&](const char *className, const char *fieldName) {
            return require(FindAnimField(className, fieldName), className, fieldName);
        };

        l.body = server("CBaseEntity", "m_CBodyComponent");
        l.controller = server("CBodyComponentBaseAnimGraph", "m_animationController");
        l.instancePtr = server("CBaseAnimGraphController", "m_pGraphInstanceAG2");
        l.definitionHandle = server("CBaseAnimGraphController", "m_hGraphDefinitionAG2");
        l.variation = anim("CNmGraphDefinition", "m_variationID");
        l.paramIds = anim("CNmGraphDefinition", "m_controlParameterIDs");
        l.referencedSlots = anim("CNmGraphDefinition", "m_referencedGraphSlots");
        l.resources = anim("CNmGraphDefinition", "m_resources");
        l.ok = missing.empty();

        // Optional: a missing ID node only shortens KnownValues.
        for (auto &node : l.idNodes) {
            node.input = FindAnimField(node.className, node.inputField).offset;
            const SchemaField ids = FindAnimField(node.className, node.idsField);
            node.ids = ids.offset;
            node.inlineCount = InlineCount(ids.typeName);
            if (node.input < 0 || node.ids < 0 || node.inlineCount <= 0) {
                node.input = -1;
                g_Log->Warning("AnimGraph: {} not found in the schema, its IDs are left out of KnownValues", node.className);
            }
        }

        if (!l.ok)
            g_Log->Warning("AnimGraph: disabled, the schema has no {}", missing);
        return l;
    }();
    return layout;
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
std::unordered_set<void **> g_refusedVtables;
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
    // The game thread can hand the node its original table back between this call and here.
    void **vtable = *static_cast<void ***>(node);
    if (vtable[g_getValueSlot] != reinterpret_cast<void *>(&ShimGetValue)) {
        reinterpret_cast<GetValueFn>(vtable[g_getValueSlot])(node, context, out);
        return;
    }
    const Shim *shim = ShimOf(vtable);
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
    if (g_refusedVtables.contains(original))
        return nullptr;

    // GetValueInternal is the second-to-last virtual of a parameter node, before SetValueInternal. A slot
    // that isn't there means a game update moved it.
    int slots = 0;
    while (slots < kMaxSlots && IsExecutable(original[slots]))
        slots++;
    if (slots == kMaxSlots || g_getValueSlot != slots - 2) {
        g_Log->Warning("AnimGraph: {} has {} virtuals, so GetValueInternal isn't slot {}. Overrides of it are disabled.",
                       RttiNameOfVtable(original), slots, g_getValueSlot);
        g_refusedVtables.insert(original);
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
    if (!definition || !GetLayout().ok) return 0;
    const int count = ReadVector(definition, GetLayout().paramIds).size;
    return count <= kMaxParams ? count : 0;
}

const char *ParamName(void *definition, int index) {
    return static_cast<const char **>(Read<UtlVector>(definition, GetLayout().paramIds).memory)[index];
}

void *ParamNode(void *instance, int index) {
    if (!instance || index < 0 || index >= ParamCount(Definition(instance)))
        return nullptr;
    auto **nodes = Read<void **>(instance, kInstanceNodes);
    return nodes ? nodes[index] : nullptr;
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
    if (!ids)
        return;
    for (int i = 0; i < count; i++)
        if (ids[i] && *ids[i] && std::find(out.begin(), out.end(), ids[i]) == out.end())
            out.push_back(ids[i]);
}

// Every ID the graph (and the graphs it references) compares the named parameter against.
void CollectKnownIds(void *definition, const char *param, std::vector<const char *> &out,
                     std::unordered_set<void *> &visited) {
    if (!definition || !visited.insert(definition).second)
        return;
    const Layout &layout = GetLayout();

    int paramIndex = -1;
    const int paramCount = ParamCount(definition);
    for (int i = 0; i < paramCount; i++) {
        const char *name = ParamName(definition, i);
        if (name == param || (name && std::strcmp(name, param) == 0)) {
            paramIndex = i;
            break;
        }
    }

    const auto nodeDefs = ReadVector(definition, kDefNodeDefs);
    auto **defs = static_cast<uint8_t **>(nodeDefs.memory);
    const bool nodeDefsValid = nodeDefs.size >= paramCount && nodeDefs.size <= kMaxNodes &&
                               (paramCount == 0 || NodeDefinitionsStartWithParameter(reinterpret_cast<void *const *>(defs)));
    if (!nodeDefsValid) {
        static bool warned = false;
        if (!warned)
            g_Log->Warning("AnimGraph: CNmGraphDefinition's node definitions moved, so KnownValues is empty");
        warned = true;
    } else if (paramIndex >= 0) {
        for (int i = paramCount; i < nodeDefs.size; i++) {
            if (!defs[i]) continue;
            const std::string_view rtti = RttiName(defs[i]);
            for (const auto &node : layout.idNodes) {
                if (node.input < 0 || rtti != node.rttiName) continue;
                if (Read<int16_t>(defs[i], node.input) == paramIndex)
                    ReadIds(defs[i] + node.ids, node.inlineCount, out);
                break;
            }
        }
    }

    // Referenced graphs: each slot's data slot indexes m_resources, a strong handle to the child definition.
    const auto slots = ReadVector(definition, layout.referencedSlots);
    const auto resources = ReadVector(definition, layout.resources);
    for (int i = 0; i < slots.size && i < 256; i++) {
        const int16_t dataSlot = static_cast<const int16_t *>(slots.memory)[i * 2 + 1]; // ReferencedGraphSlot_t
        if (dataSlot < 0 || dataSlot >= resources.size) continue;
        if (void *binding = static_cast<void **>(resources.memory)[dataSlot])
            CollectKnownIds(Read<void *>(binding, 0), param, out, visited);
    }
}

// --- Natives ---

// The entity's graph instance, or null if it isn't a CBaseAnimGraph running an AnimGraph2 graph.
void *__cdecl NativeAnimGraphGetInstance(void *entity) {
    if (!entity || g_getValueSlot < 0)
        return nullptr;
    const Layout &layout = GetLayout();
    if (!layout.ok)
        return nullptr;

    auto *ent = static_cast<CBaseEntity *>(entity);
    if (!ent->m_pEntity || !ent->m_pEntity->m_pClass || !ent->m_pEntity->m_pClass->m_pServerClass)
        return nullptr;
    const char *className = ent->m_pEntity->m_pClass->m_pServerClass->m_pDLLClassName;
    if (!className || !schema::IsDerivedFrom(className, "CBaseAnimGraph"))
        return nullptr;

    auto *body = Read<uint8_t *>(entity, layout.body);
    if (!body)
        return nullptr;
    uint8_t *controller = body + layout.controller;
    void *binding = Read<void *>(controller, layout.definitionHandle);
    if (!binding)
        return nullptr;
    // CAnimGraph2InstancePtr: the instance is the half that points back at the graph's definition.
    for (uintptr_t half : {8, 0}) {
        void *instance = Read<void *>(controller, layout.instancePtr + half);
        void *instanceBinding = nullptr;
        if (!instance || !TryReadPointer(static_cast<uint8_t *>(instance) + kInstanceBinding, &instanceBinding) ||
            instanceBinding != binding)
            continue;
        if (ParamCount(Definition(instance)) > 0 && !NodesStartWithParameter(instance)) {
            static bool warned = false;
            if (!warned)
                g_Log->Warning("AnimGraph: disabled, CNmGraphInstance's node array moved");
            warned = true;
            return nullptr;
        }
        return instance;
    }
    return nullptr;
}

void *__cdecl NativeAnimGraphGetDefinition(void *instance) {
    return instance ? Definition(instance) : nullptr;
}

const char *__cdecl NativeAnimGraphGetVariation(void *instance) {
    void *definition = instance && GetLayout().ok ? Definition(instance) : nullptr;
    const char *variation = definition ? Read<const char *>(definition, GetLayout().variation) : nullptr;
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
// (null or "" for none). Calling it again replaces the value. Returns 1 on success.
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
        const char *symbol = nullptr;
        if (text && *text) {
            if (!g_pMakeGlobalSymbol)
                return 0;
            symbol = g_pMakeGlobalSymbol(text);
        }
        std::memcpy(entry.value, &symbol, sizeof(symbol));
    } else {
        std::memcpy(entry.value, value, ValueSize(shim->type));
    }

    // Value first, then the table, so a worker that reaches the shim always finds it.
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
    g_getValueSlot = MemoryDataLoader::Get().GetVirtual("CNmValueNode::GetValueInternal").value_or(-1);
    if (g_getValueSlot < 0)
        g_Log->Warning("AnimGraph: disabled, deadworks_mem.jsonc has no CNmValueNode::GetValueInternal");
    if (HMODULE tier0 = GetModuleHandleA("tier0.dll"))
        g_pMakeGlobalSymbol = reinterpret_cast<MakeGlobalSymbolFn>(GetProcAddress(tier0, "_MakeGlobalSymbol"));
    if (!g_pMakeGlobalSymbol)
        g_Log->Warning("AnimGraph: tier0 has no _MakeGlobalSymbol, so ID parameters can't be overridden");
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
