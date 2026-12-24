// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

/// A route can temporarily have no usable format during an interruption.
public struct OutputDetails: Equatable, Sendable {
   public let rate: Int
   public let channels: Int

   public init?(rate: Double, channels: Int) {
      guard channels > 0, let hz = Int(exactly: rate.rounded()), hz > 0 else { return nil }
      self.rate = hz
      self.channels = channels
   }

   public var label: String {
      let khz = Double(rate) / 1000
      return "\(khz.formatted(.number.precision(.fractionLength(0...3)))) kHz"
   }

   public var channelLabel: String { channels == 1 ? "1 channel" : "\(channels) channels" }
}
