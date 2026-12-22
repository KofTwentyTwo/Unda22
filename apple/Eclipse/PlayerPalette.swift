// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

/// Resolve the entire player together, even when a hosting controller
/// supplies a different system appearance from the saved preference.
public struct PlayerPalette: Sendable {
   public let dark: Bool
   public var ink: Int { dark ? 0xFFFFFF : 0x182132 }
   public var surface: Int { dark ? 0x0D1016 : 0xF7F6F3 }
   public var button: Int { dark ? 0x1D222B : 0xFFFFFF }

   public init(theme: String, systemDark: Bool) {
      switch theme {
      case "Dark": dark = true
      case "Light": dark = false
      default: dark = systemDark
      }
   }
}
