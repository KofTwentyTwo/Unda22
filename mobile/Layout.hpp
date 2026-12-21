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
   const bool split = !largeText && (tablet ? width >= 760 : width >= 640 && height < 460);
   const double controls = tablet ? std::clamp(width * 0.35, 340.0, 420.0) : 300.0;
   const double stage = split ? width - controls - 64 : width - 40;
   const double target = split ? height - 36 : height * (tablet ? 0.38 : 0.30);
   return {split, !largeText && (split || width >= 360), stage,
           std::clamp(target, 160.0, tablet ? 900.0 : 420.0)};
}
}
