// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

// A graph stop can deliver callbacks for discarded buffers. Keep the last
// confirmed position and reject completions from every previous graph.
struct OutputClock {
   private(set) var generation: UInt64 = 0
   private(set) var lateCallbacks = 0
   private var confirmed: UInt64 = 0
   private var previous: UInt64?

   mutating func invalidate() {
      generation &+= 1
      previous = nil
   }

   mutating func accept(token: UInt64, end: UInt64, now: UInt64) -> Bool {
      guard token == generation, end > confirmed else { return false }
      if let previous, now > previous, now - previous > 250_000_000 {
         lateCallbacks += 1
      }
      previous = now
      confirmed = end
      return true
   }
}
