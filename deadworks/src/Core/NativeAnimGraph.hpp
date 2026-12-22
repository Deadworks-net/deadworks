#pragma once

#include "NativeCallbacks.hpp"

namespace deadworks {

void PopulateAnimGraphNatives(NativeCallbacks &cb);

// Resolve AnimGraph2 statics (called from ResolveNativeStatics)
void ResolveAnimGraphStatics();

} // namespace deadworks
