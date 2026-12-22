// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

/// Windows meter ballistics, driven by submitted source frames rather than a UI timer.
/// A spectrum word contains the held peak above the level, both rounded to 8 bits.
public final class Instruments {
   private let rate: Int
   private let meter: Meter
   private var last: UInt64?
   private var visual = Visual.off
   private var levels = [Float](repeating: 0, count: 24)
   private var peaks = [Float](repeating: 0, count: 24)
   private var holds = [Float](repeating: 0, count: 24)
   private var velocity = SIMD2<Float>.zero
   private var needle = SIMD2<Float>.zero
   public private(set) var values = [Float](repeating: 0, count: 24)

   public init(rate: Int) {
      self.rate = rate
      meter = Meter(rate: rate)
   }

   public func reset() {
      last = nil
      values = Array(repeating: 0, count: 24)
      peaks = values
      holds = values
      levels = values
      needle = .zero
      velocity = .zero
   }

   public func update(_ samples: [Float], frame: UInt64, visual: Visual, reduced: Bool) {
      if visual != self.visual {
         reset()
         self.visual = visual
      }
      guard frame != last, samples.count == meter.length * 2 else { return }
      let step = last.map { frame >= $0 ? frame - $0 : frame } ?? UInt64(rate * 2)
      last = frame
      if visual == .vu {
         let count = min(Int(step), meter.length)
         guard count > 0 else { return }
         if step > count {
            velocity = .zero
            needle = mean(samples, start: 0, count: count)
         }
         else {
            for start in stride(from: meter.length - count, to: meter.length, by: rate / 1000) {
               let size = min(rate / 1000, meter.length - start)
               move(mean(samples, start: start, count: size), Float(size) / Float(rate), reduced)
            }
         }
         values[0] = needle.x
         values[1] = needle.y
      }
      else if visual == .spectrum {
         let elapsed = Float(step) / Float(rate)
         for (band, target) in meter.read(samples, vu: false).enumerated() {
            let speed: Float = target > levels[band] ? (reduced ? 5 : 65) : (reduced ? 3 : 9)
            levels[band] += (target - levels[band]) * (1 - exp(-speed * elapsed))
            if levels[band] >= peaks[band] {
               peaks[band] = levels[band]
               holds[band] = 0.32
            }
            else {
               let fall = max(0, elapsed - holds[band])
               holds[band] = max(0, holds[band] - elapsed)
               peaks[band] = max(levels[band], peaks[band] - fall * 0.85)
            }
            values[band] = round(levels[band] * 255) + 256 * round(peaks[band] * 255)
         }
      }
   }

   private func mean(_ data: [Float], start: Int, count: Int) -> SIMD2<Float> {
      var sum = SIMD2<Float>.zero
      for i in start..<(start + count) {
         sum += SIMD2(abs(data[2*i]), abs(data[2*i+1]))
      }
      let result = sum * (.pi / (0.4 * Float(count)))
      return SIMD2(min(1.42, result.x), min(1.42, result.y))
   }

   private func move(_ target: SIMD2<Float>, _ seconds: Float, _ reduced: Bool) {
      let omega: Float = reduced ? 7 : 13.1
      let damping = 0.8 * omega
      let frequency = 0.6 * omega
      let decay = exp(-seconds * damping)
      let cosine = cos(seconds * frequency)
      let sine = sin(seconds * frequency) / frequency
      let offset = needle - target
      let travel = target + decay * (offset * cosine + (velocity + damping * offset) * sine)
      needle = SIMD2(max(0, min(travel.x, 1.42)), max(0, min(travel.y, 1.42)))
      velocity = decay * (velocity * cosine - (omega * omega * offset + damping * velocity) * sine)
   }

   public var reading: String {
      func value(_ linear: Float) -> String {
         linear < 0.001 ? "below scale" : String(format: "%.1f VU", 20 * log10(linear))
      }
      if visual == .vu { return "Left \(value(needle.x)), right \(value(needle.y))" }
      guard let maxLevel = levels.max(), maxLevel > 0, let band = levels.firstIndex(of: maxLevel) else { return "No signal" }
      return "Strongest band \(band+1) of 24, \(Int(round(maxLevel * 68 - 74))) decibels"
   }
}
