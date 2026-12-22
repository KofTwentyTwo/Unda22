// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

/// A value snapshot freezes the same rows for reading and copying when Follow is off.
struct ActivityLog {
   struct Entry: Identifiable {
      let id = UUID()
      let clock: String
      let message: String
      let error: Bool

      var line: String { "\(clock)   \(message)" }
   }

   private var entries: [Entry] = []
   private static let limit = 250

   mutating func record(_ clock: String, _ message: String, error: Bool = false) {
      entries.append(Entry(clock: clock, message: message, error: error))
      if entries.count > Self.limit { entries.removeFirst() }
   }

   func visible(errorsOnly: Bool) -> [Entry] {
      entries.reversed().filter { !errorsOnly || $0.error }
   }
}
