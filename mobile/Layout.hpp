/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#pragma once

#include <algorithm>

namespace mobile
{
struct Layout
{
   bool split;
   bool row;
   double stageWidth;
   double stageHeight;
};

// Sizes are safe-area points. Leave 40 for margins and 24 between columns.
inline Layout layout(bool tablet, double width, double height, bool largeText)
{
   const bool split = !largeText && width > height && (tablet ? width >= 900 : width >= 640 && height < 460);
   const double controls = tablet ? std::clamp(width * 0.40, 370.0, 490.0) : std::min(355.0, std::max(300.0, width * 0.45));
   const double stage = split ? width - controls - 64 : std::min(width - 40, 760.0);
   const double target = split ? std::min(height - 76, stage * 0.82) : std::min(height * 0.39, stage * (tablet || largeText || height < 820 ? 0.565 : 0.74));
   return {split, !largeText && (split || width >= 350), stage,
           std::clamp(target, 160.0, tablet ? 620.0 : 350.0)};
}
}
