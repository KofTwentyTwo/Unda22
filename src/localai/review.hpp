/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#pragma once
#include "suggestions.h"
#include <string>
#include <string_view>

namespace studio
{
bool valid(unda_settings s);
bool same(unda_settings a, unda_settings b);
struct proposal
{
   unda_review review{};
   std::string json;
};
proposal parse(unda_settings current, std::string_view request);
bool accept(const proposal& candidate, std::string_view answer);
}
