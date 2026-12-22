// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

public enum Eclipse {
   public static func source() throws -> String {
      guard let url = Bundle.main.url(forResource: "Eclipse", withExtension: "metal.txt")
         ?? Bundle.module.url(forResource: "Eclipse", withExtension: "metal.txt") else {
         throw CocoaError(.fileNoSuchFile)
      }
      return try String(contentsOf: url, encoding: .utf8)
   }
}

// Match SceneMotion on Windows. Only advance after a packet reaches the output.
public struct Motion: Sendable {
   private var last: UInt64?
   private var arc: Float = 0
   private var harmonic: Float = 0
   private var glow: Float = 0
   private var pluck: Float = 0
   private var lead: Float = 0
   private var bass: Float = 0
   private var seconds: Float = 0

   public init() {}

   public mutating func advance(frame: UInt64, rate: UInt32, event: UInt32) {
      guard frame > (last ?? 0), rate >= 8 else { return }
      let elapsed = last.map { Float(frame - $0) / Float(rate) } ?? 60
      last = frame
      seconds = Float(frame) / Float(rate)
      let energy = event == 0 ? 0.18 : Float(event >> 24) / 255
      let harmony = min(1, max(0, (Float(event & 255) - 27) / 14))
      arc += (energy - arc) * (1 - exp(-elapsed / 3))
      harmonic += (harmony - harmonic) * (1 - exp(-elapsed / 1.6))
      glow += (arc - glow) * (1 - exp(-elapsed / 11))
      func age(_ divisor: UInt32) -> Float {
         Float(1 + (frame - 1) % UInt64(rate / divisor)) / Float(rate)
      }
      pluck = max(pluck * exp(-elapsed * 3), event & 0xff00 == 0 ? 0 : exp(-age(8) * 3))
      lead = max(lead * exp(-elapsed * 1.4), event & 0xff0000 == 0 ? 0 : exp(-age(8) * 1.4))
      bass = event == 0 ? 0 : exp(-6 * age(2))
   }

   public func uniforms(width: Float, height: Float, reduced: Bool) -> [Float] {
      [width, height, reduced ? 0 : seconds, arc, reduced ? 0 : bass,
       reduced ? 0 : pluck, reduced ? 0 : lead, harmonic, glow]
   }
}
