// SPDX-License-Identifier: MIT
#pragma once

#include "kiln_native.h"

namespace minimap {
bool start_lore_progress(const KilnNativeContext& context, uintptr_t journal_query, uintptr_t knowledge_version);
void reset_lore_progress();
}
